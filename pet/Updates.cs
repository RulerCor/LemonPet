using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyTitle("LemonPet")]
[assembly: AssemblyProduct("LemonPet")]
[assembly: AssemblyCompany("RulerCor")]

namespace LemonPet {
    internal static class Updates {
        const string Source = "https://github.com/RulerCor/LemonPet/releases/";
        const string PublicKey = "<RSAKeyValue><Modulus>ymwuKOiE/CNWiMG9DPlTG87Td6eqDfdWC/W7ONBEBFgLkvO536Harj9HUfv91cCOnyvq0r4Uk+I7GKLc6/IaKtj9e+LTWwaNOGHxLv5rifE/EEqq8o7prPeCqkhCBHcZeno/jym2JxSQ0xpanpCqfmBzBJEviSQku7d5IChP2nGzddEb4fCvRG3z1ZeovP6169bD37IYSyeMUOrzaD85m3dmDJt5HfohAnUia+UokgoCtQOHaagrtQuQNlg3vj3QZF4PGRI/ljfCaPmO5aYjbn3aG+OPUI7hYTY2S2HBGA1YpQQVXV2PwEnUc26ubBREyasjkTYV/xKcVNdaKKQ9OtLT5jcV4t+dsoql0c0bxp0nv1VaZUUhhC2Jd1zyqA1CstoVzozFDFK5mOINJLOrMCKr5bNTYSr4Q/ByzaW1gZjFtttuvtr8jcaouASn9oAMooxRUECO7Ey2Sp82c1njCvP2vT2pKTSJk8sIHGuQaW1RFlPMAs4WOlYQYBZhlA8Z</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        const int Limit = 32 * 1024 * 1024;
        static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LemonPet", "updates");
        static readonly string Marker = Path.Combine(Root, "current.json");
        static readonly string Disabled = Path.Combine(Root, "disabled");
        static int working;
        internal static readonly Version Current = Assembly.GetExecutingAssembly().GetName().Version;
        internal static string VersionText { get { return Current.ToString(3); } }
        internal static bool Enabled {
            get {
#if OFFICIAL
                return !File.Exists(Disabled);
#else
                return false;
#endif
            }
            set {
                Directory.CreateDirectory(Root);
                if(value) File.Delete(Disabled);
                else File.WriteAllText(Disabled,"");
            }
        }
        internal sealed class Manifest {
            public string version {get;set;}
            public string sha256 {get;set;}
            public string signature {get;set;}
            public Version Number {get{return new Version(version+".0");}}
        }
        internal static Manifest Parse(byte[] input){
            if(input.Length>8192)throw new InvalidDataException();
            var m=new JavaScriptSerializer().Deserialize<Manifest>(Encoding.UTF8.GetString(input));
            if(m==null || !Regex.IsMatch(m.version??"",@"\A(?:0|[1-9][0-9]{0,3})(?:\.(?:0|[1-9][0-9]{0,3})){2}\z") ||
               !Regex.IsMatch(m.sha256??"",@"\A[0-9a-f]{64}\z"))throw new InvalidDataException();
            var bytes=Encoding.ASCII.GetBytes("LemonPet-Windows-v1|"+m.version+"|"+m.sha256);
            using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
                rsa.FromXmlString(PublicKey);
                if(!rsa.VerifyData(bytes,"SHA256",Convert.FromBase64String(m.signature)))throw new InvalidDataException();
            }
            return m;
        }
        static string FileFor(Manifest m){return Path.Combine(Root,m.version,"LemonPet.exe");}
        internal static void Verify(Manifest m, Stream file){
            if(file.Length>Limit)throw new InvalidDataException();
            using(var hash=SHA256.Create()){
                var text=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                if(text!=m.sha256)throw new InvalidDataException();
            }
        }
        static Manifest Saved(){
            if(!File.Exists(Marker)||new FileInfo(Marker).Length>8192)return null;
            return Parse(File.ReadAllBytes(Marker));
        }
        internal static bool StartSaved(){
#if OFFICIAL
            try{
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--original")>=0)return false;
                var m=Saved();
                if(m==null||m.Number<=Current)return false;
                var exe=FileFor(m);
                using(var file=File.OpenRead(exe)){
                    Verify(m,file);
                    if(AssemblyName.GetAssemblyName(exe).Version!=m.Number)return false;
                    return Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)})!=null;
                }
            }catch{return false;}
#else
            return false;
#endif
        }
        static byte[] Fetch(string path,int limit){
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=WebRequest.CreateHttp(Source+path);
            request.UserAgent="LemonPet/"+VersionText;
            request.Timeout=30000;
            request.ReadWriteTimeout=30000;
            request.MaximumAutomaticRedirections=5;
            using(var response=(HttpWebResponse)request.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK||response.ResponseUri.Scheme!="https"||response.ContentLength>limit)throw new InvalidDataException();
                using(var stream=response.GetResponseStream())
                using(var result=new MemoryStream()){
                    var buffer=new byte[32768];
                    int n;
                    while((n=stream.Read(buffer,0,buffer.Length))>0){
                        if(result.Length+n>limit)throw new InvalidDataException();
                        result.Write(buffer,0,n);
                    }
                    return result.ToArray();
                }
            }
        }
        static void Publish(string path,byte[] bytes){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllBytes(tmp,bytes);
                if(File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }finally{File.Delete(tmp);}
        }
        internal static string Check(){
            byte[] data=Fetch("latest/download/update.json",8192);
            Manifest m=Parse(data);
            Manifest saved=null;
            try{saved=Saved();}catch{}
            if(saved!=null&&saved.Number>m.Number)throw new InvalidDataException();
            if(m.Number<=Current)return null;
            string path=FileFor(m);
            bool ready=false;
            if(File.Exists(path)){
                try{using(var existing=File.OpenRead(path))Verify(m,existing);ready=true;}catch{}
            }
            if(!ready){
                var bytes=Fetch("download/v"+m.version+"/LemonPet.exe",Limit);
                using(var stream=new MemoryStream(bytes))Verify(m,stream);
                Publish(path,bytes);
            }
            if(AssemblyName.GetAssemblyName(path).Version!=m.Number)throw new InvalidDataException();
            Publish(Marker,data);
            return m.version;
        }
        internal static async Task<string> Run(){
            if(Interlocked.Exchange(ref working,1)!=0)return "正在检查更新";
            try{
                var next=await Task.Run(new Func<string>(Check));
                return next==null?"已是最新版本 "+VersionText:"已验证 "+next+"，退出桌宠后重新打开即可使用";
            }catch(InvalidDataException){return "更新校验未通过，保留当前版本";}
            catch{return "暂时无法获取更新，保留当前版本";}
            finally{Interlocked.Exchange(ref working,0);}
        }
    }
}
