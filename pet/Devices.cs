using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LemonPet
{
    internal sealed class Devices : Window
    {
        private const string Loopback = "127.0.0.1";
        private const string ProtectedHost = "这台电脑保存着主机凭据，无法在这里解除配对或加入另一台主机。";
        private const string PairingNotice = "配对码限用一次，有效期 5 分钟。配对后可查看本人最近 60 条私聊，并以本人权限操作乐柠。请只把配对码交给自己信任的电脑。";
        private static readonly Brush Canvas = Arkfield.Stock;
        private static readonly Brush Paper = Arkfield.Light;
        private static readonly Brush Line = Arkfield.Line;
        private static readonly Brush Ink = Arkfield.Ink;
        private static readonly Brush Muted = Arkfield.Deep;
        private static readonly Brush Accent = ColorBrush(0x006143);
        private static readonly Brush Error = ColorBrush(0x8B3B31);
        private static readonly Regex OriginPattern = new Regex(
            @"\Ahttps://(?<host>[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*\.?):[1-9][0-9]{0,4}\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly Link current;
        private readonly Action<Link> changed;
        private readonly StackPanel body = new StackPanel();
        private readonly TextBlock status = new TextBlock();
        private readonly DispatcherTimer inviteTimer = new DispatcherTimer();
        private bool busy;
        private ComboBox addresses;
        private TextBox publicUrl;
        private TextBox inviteCode;
        private StackPanel inviteResult;
        private StackPanel peers;
        private TextBlock emptyPeers;
        private TextBlock listener;
        private Button invite;
        private Button disable;
        private int port;
        private string listeningIp;

        public Devices(Link current, bool admin, Action<Link> changed, ImageSource portrait=null)
        {
            this.current = current;
            this.changed = changed;
            this.portrait=portrait;
            Title = "乐柠 · 设备配对";
            Width = 536;
            MinWidth = 336;
            MaxHeight = Math.Max(180, SystemParameters.WorkArea.Height - 24);
            MinHeight = Math.Min(240, MaxHeight);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Canvas;
            Foreground = Ink;
            FontFamily = new FontFamily("Inter, Microsoft YaHei UI, Segoe UI");
            FontSize = 14;
            UseLayoutRounding = true;

            var root = new DockPanel { Background=Canvas };
            status.Margin = new Thickness(24, 8, 24, 12);
            status.TextWrapping = TextWrapping.Wrap;
            status.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(status, Dock.Bottom);
            root.Children.Add(status);
            body.Margin = new Thickness(22, 18, 22, 20);
            root.Children.Add(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = body
            });
            Content = root;
            Closing += (sender, e) => { if (busy) e.Cancel = true; };
            Closed += (sender, e) => inviteTimer.Stop();
            inviteTimer.Tick += (sender, e) =>
            {
                ClearInvite();
                SetStatus("配对码已到期，可以生成新码。");
            };

            if (current != null && admin)
            {
                Height = Math.Min(720, MaxHeight);
                BuildManager();
            }
            else if (HasHostCredentials())
            {
                Height = Math.Min(290, MaxHeight);
                AddHeading("本机是乐柠主机", ProtectedHost);
            }
            else if (current == null)
            {
                Height = Math.Min(480, MaxHeight);
                BuildPairing();
            }
            else
            {
                Height = Math.Min(340, MaxHeight);
                BuildRemote();
            }
        }

        private void BuildPairing()
        {
            AddHeading(current == null ? "加入乐柠" : "更换主机", "在主机的设备管理中生成配对码，然后粘贴到这台电脑。");
            var card = AddCard();
            var deviceName = Input(card, "设备名称", false);
            deviceName.MaxLength = 48;
            deviceName.Text = Environment.MachineName;
            var input = Input(card, "配对码", true);
            input.MaxLength = 8192;
            var join = MakeButton("配对并加入", true);
            join.IsDefault = true;
            join.IsEnabled = false;
            join.Margin = new Thickness(0, 12, 0, 0);
            card.Children.Add(join);
            card.Children.Add(Note(PairingNotice));
            Action updateJoin = () => join.IsEnabled = !string.IsNullOrWhiteSpace(input.Text)
                && !string.IsNullOrWhiteSpace(deviceName.Text);
            input.TextChanged += (sender, e) => updateJoin();
            deviceName.TextChanged += (sender, e) => updateJoin();
            if (current != null)
            {
                var back = MakeButton("返回已配对的主机", false);
                back.Margin = new Thickness(0, 8, 0, 0);
                back.Click += (sender, e) => { body.Children.Clear(); Height = Math.Min(380, MaxHeight); BuildRemote(); };
                card.Children.Add(back);
            }
            ContentRendered += (sender, e) => input.Focus();
            join.Click += async (sender, e) =>
            {
                if (HasHostCredentials())
                {
                    SetStatus(ProtectedHost, true);
                    return;
                }
                Link paired = null;
                if (await Run("正在配对…", "配对失败。请确认配对码仍有效，并检查组网和主机防火墙。", async () =>
                {
                    paired = await Link.Pair(input.Text.Trim(), deviceName.Text.Trim());
                }))
                {
                    Complete(paired);
                }
            };
        }

        private void BuildRemote()
        {
            AddHeading("已配对", "这台电脑已保存乐柠主机的配对凭据。");
            var card = AddCard();
            card.Children.Add(Label("主机地址", 14, Ink, true));
            card.Children.Add(Label(current.Url, 14, Muted, false));
            var test = MakeButton("测试连接", false);
            test.Margin = new Thickness(0, 14, 0, 0);
            test.Click += async (sender, e) => await Run("正在连接主机…", "连接失败。", async () =>
            {
                await current.Call("state", new { });
                SetStatus("主机在线，配对有效。");
            });
            card.Children.Add(test);
            var change = MakeButton("更换主机", false);
            change.Margin = new Thickness(0, 8, 0, 0);
            change.Click += (sender, e) => { body.Children.Clear(); Height = Math.Min(520, MaxHeight); BuildPairing(); };
            card.Children.Add(change);
            var forget = MakeButton("解除配对", false);
            forget.Margin = new Thickness(0, 14, 0, 0);
            card.Children.Add(forget);
            forget.Click += (sender, e) =>
            {
                if (!Confirm("解除配对", "要移除这台电脑保存的配对凭据吗？再次连接需要新的配对码。"))
                    return;
                if (HasHostCredentials())
                {
                    SetStatus(ProtectedHost, true);
                    return;
                }
                try { Link.Forget(); }
                catch (InvalidOperationException ex)
                {
                    SetStatus(ex.Message, true);
                    return;
                }
                Complete(null);
            };
        }

        private void BuildManager()
        {
            AddHeading("设备管理", "");
            var pairing = AddCard();
            pairing.Children.Add(Label("邀请设备", 18, Ink, true));
            pairing.Children.Add(Note(PairingNotice));
            pairing.Children.Add(FieldLabel("主机监听地址"));
            addresses = new ComboBox { MinHeight = 34, Padding = new Thickness(8, 4, 8, 4), SelectedValuePath = "Tag" };
            AutomationProperties.SetName(addresses, "主机监听地址");
            pairing.Children.Add(addresses);
            publicUrl = Input(pairing, "远端访问地址", false);
            publicUrl.MaxLength = 300;
            pairing.Children.Add(Note("同一局域网或私有组网内，请确认防火墙允许目标电脑接入。用 TCP 转发时选 127.0.0.1，填入可访问的转发域名和端口。"));

            invite = MakeButton("生成配对码", true);
            invite.Margin = new Thickness(0, 12, 0, 0);
            invite.IsEnabled = false;
            pairing.Children.Add(invite);
            inviteResult = new StackPanel { Visibility = Visibility.Collapsed };
            inviteCode = Input(inviteResult, "一次性配对码", true);
            inviteCode.IsReadOnly = true;
            var copy = MakeButton("复制配对码", false);
            copy.Margin = new Thickness(0, 8, 0, 0);
            inviteResult.Children.Add(copy);
            pairing.Children.Add(inviteResult);

            var management = AddCard();
            var header = new DockPanel();
            var refresh = MakeButton("刷新", false);
            DockPanel.SetDock(refresh, Dock.Right);
            header.Children.Add(refresh);
            var heading = Label("已配对设备", 18, Ink, true);
            heading.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(heading);
            management.Children.Add(header);
            listener = Note("远端访问状态待刷新。");
            management.Children.Add(listener);
            peers = new StackPanel();
            management.Children.Add(peers);
            emptyPeers = Note("暂无已配对设备。");
            emptyPeers.Visibility = Visibility.Collapsed;
            management.Children.Add(emptyPeers);
            disable = MakeButton("关闭远端访问", false);
            disable.IsEnabled = false;
            disable.Margin = new Thickness(0, 14, 0, 0);
            management.Children.Add(disable);

            addresses.SelectionChanged += (sender, e) => FillAddress();
            invite.Click += async (sender, e) => await CreateInvite();
            copy.Click += (sender, e) => CopyInvite();
            disable.Click += async (sender, e) => await DisableAccess();
            refresh.Click += async (sender, e) => await RefreshManager();
            Loaded += async (sender, e) => await RefreshManager();
        }

        private async Task RefreshManager()
        {
            await Run("正在读取设备…", "无法读取设备管理信息。", async () =>
            {
                var data = await current.Call("manage", new { });
                int newPort;
                if (!int.TryParse(Value(data, "port"), NumberStyles.None, CultureInfo.InvariantCulture, out newPort)
                    || newPort < 1 || newPort > 65535)
                    throw new InvalidOperationException("主机返回的监听端口无效。");

                string previousIp = addresses.SelectedValue as string;
                string previousUrl = publicUrl.Text;
                bool samePort = port == newPort;
                port = newPort;
                addresses.Items.Clear();
                ComboBoxItem firstNetwork = null;
                ComboBoxItem firstLan = null;
                ComboBoxItem previous = null;
                var seen = new HashSet<string>(StringComparer.Ordinal) { Loopback };
                foreach (object value in ArrayValue(data, "addresses"))
                {
                    var ip = value as string;
                    if (string.IsNullOrWhiteSpace(ip) || !seen.Add(ip))
                        continue;
                    var item = AddressItem(ip, ip);
                    if (firstNetwork == null)
                        firstNetwork = item;
                    if (firstLan == null && !ip.StartsWith("100.", StringComparison.Ordinal))
                        firstLan = item;
                    if (ip == previousIp)
                        previous = item;
                }
                var loopback = AddressItem(Loopback, Loopback + "（TCP 转发）");
                if (previousIp == Loopback)
                    previous = loopback;
                addresses.SelectedItem = previous ?? firstLan ?? firstNetwork ?? loopback;
                if (previous != null && samePort)
                    publicUrl.Text = previousUrl;

                listeningIp = Value(data, "ip");
                if (string.IsNullOrEmpty(listeningIp))
                    ClearInvite();
                peers.Children.Clear();
                foreach (object value in ArrayValue(data, "devices"))
                {
                    var device = value as Dictionary<string, object>;
                    if (device != null && !string.IsNullOrEmpty(Value(device, "id")))
                        AddPeer(device);
                }
                UpdateManagerStatus();
                SetStatus("");
            });
        }

        private ComboBoxItem AddressItem(string ip, string caption)
        {
            var item = new ComboBoxItem { Content = caption, Tag = ip };
            addresses.Items.Add(item);
            return item;
        }

        private void FillAddress()
        {
            var ip = addresses.SelectedValue as string;
            publicUrl.Text = ip == null ? "" : "https://" + ip + ":" + port.ToString(CultureInfo.InvariantCulture);
            invite.IsEnabled = ip != null;
        }

        private async Task CreateInvite()
        {
            var ip = addresses.SelectedValue as string;
            string url = NormalizeOrigin(publicUrl.Text);
            if (url == null)
            {
                SetStatus("请输入 HTTPS 地址及端口，例如 https://pet.example.com:43762。", true);
                publicUrl.Focus();
                return;
            }

            publicUrl.Text = url;
            ClearInvite();
            var started = DateTime.UtcNow;
            await Run("正在生成配对码…", "无法生成配对码。", async () =>
            {
                var data = await current.Call("invite", new { ip, url });
                listeningIp = ip;
                UpdateManagerStatus();
                string code = Value(data, "code");
                if (string.IsNullOrWhiteSpace(code))
                    throw new InvalidOperationException("主机未返回配对码。");
                TimeSpan remaining = started.AddMinutes(5) - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    throw new InvalidOperationException("配对码已到期，请重新生成。");
                inviteCode.Text = code;
                inviteResult.Visibility = Visibility.Visible;
                inviteTimer.Interval = remaining;
                inviteTimer.Start();
                SetStatus("配对码已生成。生成新码会替换旧码。");
            });
        }

        private static string NormalizeOrigin(string text)
        {
            string url = text.Trim();
            if (url.IndexOf("://", StringComparison.Ordinal) < 0)
                url = "https://" + url;
            if (url.EndsWith("/", StringComparison.Ordinal))
                url = url.Substring(0, url.Length - 1);
            Match match = OriginPattern.Match(url);
            Uri parsed;
            if (!match.Success || match.Groups["host"].Value.TrimEnd('.').Length > 253
                || !Uri.TryCreate(url, UriKind.Absolute, out parsed) || parsed.Port < 1
                || (parsed.HostNameType == UriHostNameType.IPv4 && match.Groups["host"].Value != parsed.Host))
                return null;
            return url;
        }

        private void CopyInvite()
        {
            if (inviteCode.Text.Length == 0)
                return;
            try
            {
                Clipboard.SetText(inviteCode.Text);
                SetStatus("配对码已复制。请只粘贴到自己信任的电脑。");
            }
            catch (ExternalException)
            {
                inviteCode.Focus();
                inviteCode.SelectAll();
                SetStatus("剪贴板暂不可用。已选中配对码，可按 Ctrl+C 再试。", true);
            }
        }

        private void ClearInvite()
        {
            inviteTimer.Stop();
            inviteCode.Clear();
            inviteResult.Visibility = Visibility.Collapsed;
        }

        private void AddPeer(Dictionary<string, object> device)
        {
            string id = Value(device, "id");
            string name = Value(device, "name");
            if (string.IsNullOrWhiteSpace(name))
                name = "Windows 设备";

            var details = new StackPanel();
            details.Children.Add(Label(name, 14, Ink, true));
            long timestamp;
            string seen = Value(device, "seen_at");
            string timeValue = string.IsNullOrEmpty(seen) ? Value(device, "at") : seen;
            if (long.TryParse(timeValue, NumberStyles.None, CultureInfo.InvariantCulture, out timestamp)
                && timestamp <= 253402300799999L)
            {
                var time = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                    .AddMilliseconds(timestamp).ToLocalTime();
                details.Children.Add(Label((string.IsNullOrEmpty(seen) ? "已配对 " : "最近连接 ")
                    + time.ToString("yyyy-MM-dd HH:mm"), 12, Muted, false));
            }
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var revoke = MakeButton("撤销", false);
            AutomationProperties.SetName(revoke, "撤销 " + name + " 的授权");
            DockPanel.SetDock(revoke, Dock.Right);
            revoke.Margin = new Thickness(12, 0, 0, 0);
            row.Children.Add(revoke);
            row.Children.Add(details);
            peers.Children.Add(row);
            revoke.Click += async (sender, e) =>
            {
                if (!Confirm("撤销设备授权", "要撤销「" + name + "」的配对授权吗？"))
                    return;
                await Run("正在撤销授权…", "无法撤销设备授权。", async () =>
                {
                    await current.Call("revoke", new { id });
                    peers.Children.Remove(row);
                    UpdateManagerStatus();
                    SetStatus("已撤销「" + name + "」的授权。");
                });
            };
        }

        private async Task DisableAccess()
        {
            if (!Confirm("关闭远端访问", "关闭后会撤销所有远端设备的授权，并让尚未使用的配对码失效。要继续吗？"))
                return;
            await Run("正在关闭远端访问…", "无法关闭远端访问。", async () =>
            {
                await current.Call("disable", new { });
                ClearInvite();
                listeningIp = "";
                peers.Children.Clear();
                UpdateManagerStatus();
                SetStatus("已关闭远端访问，并撤销所有远端设备的授权。");
            });
        }

        private void UpdateManagerStatus()
        {
            listener.Text = string.IsNullOrEmpty(listeningIp)
                ? "远端访问已关闭。"
                : "远端监听 " + listeningIp + ":" + port.ToString(CultureInfo.InvariantCulture)
                    + (listeningIp == Loopback ? "（TCP 转发）" : "");
            emptyPeers.Visibility = peers.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            disable.IsEnabled = !string.IsNullOrEmpty(listeningIp) || peers.Children.Count != 0;
        }

        private async Task<bool> Run(string pending, string failure, Func<Task> action)
        {
            if (busy)
                return false;
            busy = true;
            body.IsEnabled = false;
            SetStatus(pending);
            try
            {
                await action();
                return true;
            }
            catch (InvalidOperationException ex) { SetStatus(failure + " " + ex.Message, true); }
            catch (TimeoutException ex) { SetStatus(failure + " " + ex.Message, true); }
            finally
            {
                body.IsEnabled = true;
                busy = false;
            }
            return false;
        }

        private void Complete(Link link)
        {
            changed(link);
            Close();
        }

        private static bool HasHostCredentials()
        {
            string local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(local))
                local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return File.Exists(Path.Combine(local, "LemonPet", "host.bin"));
        }

        private bool Confirm(string title, string message)
        {
            return MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        private void SetStatus(string message, bool error = false)
        {
            status.Text = message;
            status.Foreground = error ? Error : Muted;
            status.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private static string Value(Dictionary<string, object> data, string name)
        {
            object value;
            return data.TryGetValue(name, out value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : "";
        }

        private static object[] ArrayValue(Dictionary<string, object> data, string name)
        {
            object value;
            return data.TryGetValue(name, out value) && value is object[] ? (object[])value : new object[0];
        }

        private readonly ImageSource portrait;
        private void AddHeading(string title, string subtitle)
        {
            body.Children.Add(Arkfield.DeviceHeading(title,portrait));
            if(!String.IsNullOrEmpty(subtitle))body.Children.Add(Note(subtitle));
        }

        private StackPanel AddCard()
        {
            var panel = new StackPanel();
            body.Children.Add(new Border
            {
                Background = Paper,
                BorderBrush = Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 14, 0, 0),
                Child = panel
            });
            return panel;
        }

        private static TextBlock Label(string text, double size, Brush color, bool strong)
        {
            return new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                FontSize = size,
                Foreground = color,
                FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
            };
        }

        private static TextBlock Note(string text)
        {
            var label = Label(text, 13, Muted, false);
            label.Margin = new Thickness(0, 7, 0, 0);
            return label;
        }

        private static TextBlock FieldLabel(string text)
        {
            var label = Label(text, 13, Ink, true);
            label.Margin = new Thickness(0, 12, 0, 5);
            return label;
        }

        private static TextBox Input(StackPanel panel, string title, bool wrapped)
        {
            panel.Children.Add(FieldLabel(title));
            var field = new TextBox
            {
                MinHeight = wrapped ? 57 : 34,
                MaxHeight = wrapped ? 92 : double.PositiveInfinity,
                Padding = new Thickness(9, 6, 9, 6),
                Background = Brushes.White,
                BorderBrush = Line,
                Foreground = Ink,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = wrapped ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                TextWrapping = wrapped ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalContentAlignment = wrapped ? VerticalAlignment.Top : VerticalAlignment.Center
            };
            AutomationProperties.SetName(field, title);
            panel.Children.Add(field);
            return field;
        }

        private static Button MakeButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Left,
                MinHeight = 34,
                Padding = new Thickness(13, 5, 13, 5),
                FontWeight = FontWeights.SemiBold,
                Background = primary ? Arkfield.Signal : Arkfield.Stock,
                Foreground = Ink
            };
            var surface = new FrameworkElementFactory(primary?typeof(Bevel):typeof(Border), "Surface");
            surface.SetValue(Border.BorderBrushProperty,primary?Ink:Line);
            surface.SetValue(Border.BorderThicknessProperty,new Thickness(1));
            surface.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
            surface.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            surface.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            label.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            surface.AppendChild(label);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = surface };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, primary ? Arkfield.Down : Line, "Surface"));
            template.Triggers.Add(hover);
            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, Ink, "Surface"));
            pressed.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            template.Triggers.Add(pressed);
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "Surface"));
            template.Triggers.Add(disabled);
            button.Template = template;
            return button;
        }

        private static Brush ColorBrush(int rgb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            brush.Freeze();
            return brush;
        }
    }
}
