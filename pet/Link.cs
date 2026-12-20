using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LemonPet
{
    internal sealed class Link
    {
        private const string PairPrefix = "lemonpet:";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex OriginPattern = new Regex(
            @"\A(?i:https)://(\[[0-9a-fA-F:.]+\]|[a-zA-Z0-9.-]+):[1-9][0-9]{0,4}/?\z",
            RegexOptions.CultureInvariant);
        private static readonly Regex DnsLabelPattern = new Regex(
            @"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\z");
        private static readonly Regex PinPattern = new Regex(@"\A[0-9a-f]{64}\z");
        // 32 bytes yield 43 characters with two zero bits in the last character.
        private static readonly Regex TokenPattern = new Regex(@"\A[A-Za-z0-9_-]{42}[AEIMQUYcgkosw048]\z");
        private static readonly Regex MethodPattern = new Regex(@"\A[A-Za-z0-9_-]+\z");

        private readonly string url;
        private readonly string pin;
        private readonly string token;
        private readonly byte[] certificateHash;

        private Link(string url, string pin, string token)
        {
            this.url = url;
            this.pin = pin;
            this.token = token;
            certificateHash = new byte[32];
            for (int i = 0; i < certificateHash.Length; i++)
            {
                certificateHash[i] = byte.Parse(pin.Substring(i * 2, 2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
            }
        }

        public string Url { get { return url; } }

        private static string DevicePath
        {
            get
            {
                string local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                if (string.IsNullOrEmpty(local))
                    local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local))
                    throw new InvalidOperationException("无法定位本机凭据目录。");
                return Path.Combine(local, "LemonPet", "device.bin");
            }
        }

        public static Link Load()
        {
            const string error = "无法读取本机配对凭据。";
            try
            {
                byte[] encrypted;
                using (var file = new FileStream(DevicePath, FileMode.Open, FileAccess.Read,
                    FileShare.Read | FileShare.Delete))
                using (var reader = new BinaryReader(file))
                {
                    if (file.Length > 16384)
                        throw new InvalidOperationException(error);
                    encrypted = reader.ReadBytes((int)file.Length);
                }

                byte[] json = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                return ReadLink(ReadUtf8(json, error), error);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException) { throw new InvalidOperationException(error); }
            catch (UnauthorizedAccessException) { throw new InvalidOperationException(error); }
            catch (CryptographicException) { throw new InvalidOperationException(error); }
        }

        public static async Task<Link> Pair(string code, string deviceName)
        {
            const string error = "配对码无效。";
            if (code == null || code.Length > 8192 || !code.StartsWith(PairPrefix, StringComparison.Ordinal))
                throw new InvalidOperationException(error);

            string encoded = code.Substring(PairPrefix.Length);
            byte[] json;
            try
            {
                string base64 = encoded.Replace('-', '+').Replace('_', '/');
                json = Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
            }
            catch (FormatException) { throw new InvalidOperationException(error); }

            string canonical = Convert.ToBase64String(json).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            if (!string.Equals(encoded, canonical, StringComparison.Ordinal))
                throw new InvalidOperationException(error);

            Link temporary = ReadLink(ReadUtf8(json, error), error);
            Dictionary<string, object> response = await temporary.Call("pair", new { name = deviceName })
                .ConfigureAwait(false);
            string longTermToken = ReadString(response, "token");
            if (!IsToken(longTermToken) || string.Equals(longTermToken, temporary.token, StringComparison.Ordinal))
                throw new InvalidOperationException("服务器返回的配对令牌无效。");

            var paired = new Link(temporary.url, temporary.pin, longTermToken);
            paired.Save();
            return paired;
        }

        public async Task<Dictionary<string, object>> Call(string method, object body)
        {
            if (method == null || !MethodPattern.IsMatch(method))
                throw new ArgumentException("请求方法无效。", "method");

            var serializer = new JavaScriptSerializer();
            byte[] payload;
            try { payload = Utf8.GetBytes(serializer.Serialize(body)); }
            catch (ArgumentException) { throw new InvalidOperationException("请求 JSON 无效。"); }
            catch (InvalidOperationException) { throw new InvalidOperationException("请求 JSON 无效。"); }

            int timeout = method == "chat" ? 200000 : 10000;
            // .NET Framework takes the TLS protocol setting from ServicePointManager.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = WebRequest.CreateHttp(url.TrimEnd('/') + "/v1/" + method);
            request.ServerCertificateValidationCallback = ValidateCertificate;
            request.ConnectionGroupName = Guid.NewGuid().ToString("N");
            request.KeepAlive = false;
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.Method = "POST";
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            request.ContentType = "application/json; charset=utf-8";
            request.Accept = "application/json";
            request.ContentLength = payload.Length;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;

            // HttpWebRequest's async methods need an explicit deadline, including body reads.
            using (var deadline = new CancellationTokenSource(timeout))
            using (deadline.Token.Register(request.Abort))
            {
                try
                {
                    using (Stream stream = await request.GetRequestStreamAsync().ConfigureAwait(false))
                        await stream.WriteAsync(payload, 0, payload.Length).ConfigureAwait(false);

                    using (var response = (HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false))
                    {
                        if (response.StatusCode != HttpStatusCode.OK)
                            throw StatusError(response.StatusCode);

                        string json = await ReadResponse(response.GetResponseStream(), serializer.MaxJsonLength)
                            .ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        return ReadObject(serializer, json, "服务器返回的 JSON 无效。");
                    }
                }
                catch (WebException ex)
                {
                    var response = ex.Response as HttpWebResponse;
                    using (ex.Response)
                    {
                        if (deadline.IsCancellationRequested || ex.Status == WebExceptionStatus.Timeout)
                            throw new TimeoutException("请求超时。");
                        if (response != null)
                            throw StatusError(response.StatusCode);
                    }
                    if (ex.Status == WebExceptionStatus.TrustFailure || ex.Status == WebExceptionStatus.SecureChannelFailure)
                        throw new InvalidOperationException("TLS 连接或证书验证失败。");
                    throw new InvalidOperationException("无法连接服务器。");
                }
                catch (OperationCanceledException) { throw new TimeoutException("请求超时。"); }
                catch (IOException) { throw ReadError(deadline.Token); }
                catch (ObjectDisposedException) { throw ReadError(deadline.Token); }
                catch (DecoderFallbackException) { throw new InvalidOperationException("服务器返回的 JSON 无效。"); }
                finally { request.ServicePoint.CloseConnectionGroup(request.ConnectionGroupName); }
            }
        }

        public static void Forget()
        {
            const string error = "无法删除本机配对凭据。";
            try { File.Delete(DevicePath); }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { throw new InvalidOperationException(error); }
            catch (UnauthorizedAccessException) { throw new InvalidOperationException(error); }
        }

        private void Save()
        {
            const string error = "无法保存本机配对凭据。";
            string path = DevicePath;
            string directory = Path.GetDirectoryName(path);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                string json = new JavaScriptSerializer().Serialize(new { url = url, pin = pin, token = token });
                byte[] encrypted = ProtectedData.Protect(Utf8.GetBytes(json), null, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(directory);
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(encrypted, 0, encrypted.Length);
                    file.Flush(true);
                }
                try { File.Move(temp, path); }
                catch (IOException)
                {
                    if (!File.Exists(path))
                        throw;
                    File.Replace(temp, path, null);
                }
            }
            catch (IOException) { throw new InvalidOperationException(error); }
            catch (UnauthorizedAccessException) { throw new InvalidOperationException(error); }
            catch (CryptographicException) { throw new InvalidOperationException(error); }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private bool ValidateCertificate(object sender, X509Certificate certificate, X509Chain chain,
            SslPolicyErrors errors)
        {
            if (certificate == null)
                return false;

            byte[] actual;
            using (SHA256 sha256 = SHA256.Create())
                actual = sha256.ComputeHash(certificate.GetRawCertData());

            // A matching leaf certificate is the trust anchor for this self-signed connection.
            int difference = 0;
            for (int i = 0; i < certificateHash.Length; i++)
                difference |= certificateHash[i] ^ actual[i];
            return difference == 0;
        }

        private static Link ReadLink(string json, string error)
        {
            var data = ReadObject(new JavaScriptSerializer(), json, error);
            string url = ReadString(data, "url");
            string pin = ReadString(data, "pin");
            string token = ReadString(data, "token");
            if (!IsOrigin(url) || pin == null || !PinPattern.IsMatch(pin) || !IsToken(token))
                throw new InvalidOperationException(error);
            return new Link(url, pin, token);
        }

        private static bool IsOrigin(string value)
        {
            if (value == null || value.Length > 268)
                return false;
            Match origin = OriginPattern.Match(value);
            Uri uri;
            if (!origin.Success || !Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
                return false;

            string host = origin.Groups[1].Value;
            if (uri.HostNameType == UriHostNameType.IPv6)
                return true;
            if (uri.HostNameType == UriHostNameType.IPv4)
                return string.Equals(host, uri.Host, StringComparison.Ordinal);
            if (uri.HostNameType != UriHostNameType.Dns || host.TrimEnd('.').Length > 253)
                return false;
            if (host.EndsWith(".", StringComparison.Ordinal))
                host = host.Substring(0, host.Length - 1);
            foreach (string label in host.Split('.'))
            {
                if (!DnsLabelPattern.IsMatch(label))
                    return false;
            }
            return true;
        }

        private static bool IsToken(string value)
        {
            return value != null && TokenPattern.IsMatch(value);
        }

        private static string ReadString(Dictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value as string : null;
        }

        private static string ReadUtf8(byte[] data, string error)
        {
            try { return Utf8.GetString(data); }
            catch (DecoderFallbackException) { throw new InvalidOperationException(error); }
        }

        private static Dictionary<string, object> ReadObject(JavaScriptSerializer serializer, string json, string error)
        {
            Dictionary<string, object> result;
            try { result = serializer.DeserializeObject(json) as Dictionary<string, object>; }
            catch (ArgumentException) { throw new InvalidOperationException(error); }
            catch (InvalidOperationException) { throw new InvalidOperationException(error); }
            catch (FormatException) { throw new InvalidOperationException(error); }
            catch (OverflowException) { throw new InvalidOperationException(error); }
            if (result == null)
                throw new InvalidOperationException(error);
            return result;
        }

        private static async Task<string> ReadResponse(Stream stream, int maxLength)
        {
            using (var reader = new StreamReader(stream, Utf8, false))
            {
                var json = new StringBuilder();
                var buffer = new char[4096];
                int count;
                while ((count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) != 0)
                {
                    if (count > maxLength - json.Length)
                        throw new InvalidOperationException("服务器返回的数据过大。");
                    json.Append(buffer, 0, count);
                }
                return json.ToString();
            }
        }

        private static Exception ReadError(CancellationToken deadline)
        {
            if (deadline.IsCancellationRequested)
                return new TimeoutException("请求超时。");
            return new InvalidOperationException("无法读取服务器响应。");
        }

        private static Exception StatusError(HttpStatusCode status)
        {
            return new InvalidOperationException("服务器返回 HTTP " + ((int)status).ToString(CultureInfo.InvariantCulture) + "。");
        }
    }
}
