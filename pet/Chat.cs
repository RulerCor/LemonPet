using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace LemonPet
{
    internal sealed class Chat : Window
    {
        private const int Smile = 11;
        private const int Thinking = 16;
        private const int Sleepy = 31;
        private const double BottomTolerance = 12;

        private const string LemonIcon = "M4 12C5 7 9 5 13 6L16 5 17 8C20 10 20 14 17 17C14 20 10 20 7 18L4 18 5 15C4 14 4 13 4 12Z M14 6C14 3 17 2 20 3C19 5 17 6 14 6Z M8 13L8.02 13 M15 12L15.02 12 M10 15Q11.5 16.5 13 14.5";
        private const string SettingsIcon = "M4 7H9 M13 7H20 M4 17H11 M15 17H20 M13 7A2 2 0 1 0 9 7A2 2 0 1 0 13 7 M15 17A2 2 0 1 0 11 17A2 2 0 1 0 15 17";
        private const string CloseIcon = "M6 6L18 18 M18 6L6 18";
        private const string SendIcon = "M20 4L15 20 11 13 4 9 20 4Z M11 13L20 4";
        private const string PatIcon = "M4 16L7 18C9 20 13 20 15 18L20 13C21 12 20 10 18 11L15 13H12 M4 16L8 11C9 10 10 10 12 10H14C16 10 17 13 14 13 M12 3V6 M6 5L8 7 M18 5L16 7";
        private const string HeartIcon = "M12 20L5 13C0 8 7 2 12 8C17 2 24 8 19 13L12 20Z";
        private const string GiftIcon = "M4 11H20V15H4Z M6 15V21H18V15 M12 11V21 M12 11C7 11 5 9 7 6C9 4 12 7 12 11Z M12 11C17 11 19 9 17 6C15 4 12 7 12 11Z";
        private const string ActivityIcon = "M3 12H7L9.5 6 13 18 16 12H21";

        private static readonly Brush Ink = ColorBrush("#171A1A");
        private static readonly Brush Muted = ColorBrush("#23312F");
        private static readonly Brush Green = ColorBrush("#192A27");
        private static readonly Brush BorderColor = ColorBrush("#CED3CF");
        private static readonly Brush Paper = ColorBrush("#FFFFFF");
        private static readonly Brush Mint = ColorBrush("#E1E6E2");
        private static readonly Brush Lemon = ColorBrush("#F6FB24");
        private static readonly Brush Hover = ColorBrush("#E8EBE7");
        private static readonly Brush Pressed = ColorBrush("#D2DBD5");
        private static readonly Brush FocusRing = ColorBrush("#007655");
        private static readonly Brush Warning = ColorBrush("#825039");
        private static readonly Brush OnlineDot = ColorBrush("#C3F65D");
        private static readonly Brush OfflineDot = ColorBrush("#FF9977");
        private static readonly Brush BusyDot = ColorBrush("#F6FB24");

        private readonly Action<string> send;
        private readonly Func<int, ImageSource> art;
        private readonly Dictionary<int, ImageSource> expressions = new Dictionary<int, ImageSource>();
        private readonly List<Button> actions = new List<Button>();
        private List<MessageRow> history = new List<MessageRow>();
        private readonly ScrollViewer transcript;
        private readonly StackPanel messageList;
        private readonly FrameworkElement emptyState;
        private readonly ContentControl headerAvatar;
        private readonly Ellipse statusDot;
        private readonly TextBlock statusText;
        private readonly Border activityBar;
        private readonly TextBlock activityText;
        private readonly TextBlock placeholder;
        private readonly TextBox editor;
        private readonly Button sendButton;
        private bool followLatest = true;
        private bool busy;
        private bool sending;
        private bool draftRestored;
        private string activity = "";
        private int expression = Smile;

        public Chat(Action<string> send, Action settings, Func<int, ImageSource> art)
        {
            if (send == null) throw new ArgumentNullException("send");
            this.send = send;
            this.art = art;

            Title = "与乐柠聊天";
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Foreground = Ink;
            Width = 404;
            Height = 564;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            var frame = new Grid { Margin = new Thickness(8, 6, 8, 10) };
            frame.Children.Add(new Border
            {
                Background = Paper,
                CornerRadius = new CornerRadius(3),
                Effect = new DropShadowEffect
                {
                    Color = (Color)ColorConverter.ConvertFromString("#223D31"),
                    ShadowDepth = 3, BlurRadius = 17, Opacity = 0.24
                }
            });
            var surface = new Grid();
            surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            surface.RowDefinitions.Add(new RowDefinition());
            surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            frame.Children.Add(new Border
            {
                Background = Arkfield.Stock,
                BorderBrush = BorderColor, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3), Child = surface
            });
            Content = frame;

            var header = new DockPanel { Margin = new Thickness(10, 0, 10, 0),MinHeight=82 };
            var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(tools, Dock.Right);
            header.Children.Add(tools);
            var settingsButton = MakeButton(DrawIcon(SettingsIcon, Brushes.White, 20), "设备与配对", 38, Arkfield.Ink,Arkfield.Deep,Brushes.DimGray);
            settingsButton.IsEnabled = settings != null;
            settingsButton.Click += delegate { settings(); };
            tools.Children.Add(settingsButton);
            var close = MakeButton(DrawIcon(CloseIcon, Brushes.White, 17), "收起聊天", 38, Arkfield.Ink,Arkfield.Deep,Brushes.DimGray);
            close.Click += delegate { Hide(); };
            tools.Children.Add(close);

            var identity = new DockPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 5, 0) };
            identity.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            header.Children.Add(identity);
            headerAvatar = new ContentControl
            {
                Content = Avatar(Smile, 81), Focusable = false, Margin = new Thickness(0, 7, 33, -6)
            };
            identity.Children.Add(headerAvatar);
            var identityText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            identityText.Children.Add(Label("乐柠", 26, Brushes.White, FontWeights.Bold));
            var statusLine = new DockPanel { Margin = new Thickness(1, 3, 0, 0) };
            statusDot = new Ellipse
            {
                Fill = OfflineDot, Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            statusLine.Children.Add(statusDot);
            statusText = Label("离线", 13, Brushes.White);
            statusLine.Children.Add(statusText);
            identityText.Children.Add(statusLine);
            identity.Children.Add(identityText);
            surface.Children.Add(new Border
            {
                BorderBrush = BorderColor, BorderThickness = new Thickness(0, 0, 0, 1), Child = Arkfield.Masthead(header)
            });

            var conversation = new Grid { Margin = new Thickness(13, 0, 7, 0) };
            Grid.SetRow(conversation, 1);
            surface.Children.Add(conversation);
            messageList = new StackPanel { Margin = new Thickness(0, 12, 6, 3) };
            transcript = new ScrollViewer
            {
                Content = messageList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
                Template = TranscriptTemplate()
            };
            transcript.ScrollChanged += TranscriptScrolled;
            AutomationProperties.SetName(transcript, "聊天记录");
            conversation.Children.Add(transcript);
            var welcome = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 8), IsHitTestVisible = false
            };
            welcome.Children.Add(Avatar(Smile, 64));
            var greeting = Label("来聊两句吧", 16, Ink, FontWeights.SemiBold);
            greeting.HorizontalAlignment = HorizontalAlignment.Center;
            greeting.Margin = new Thickness(0, 11, 0, 0);
            welcome.Children.Add(greeting);
            var hint = Label("发条消息，或选一个小互动", 13, Muted);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.Margin = new Thickness(0, 4, 0, 0);
            welcome.Children.Add(hint);
            emptyState = welcome;
            conversation.Children.Add(emptyState);

            var footer = new StackPanel { Margin = new Thickness(13, 8, 13, 10) };
            Grid.SetRow(footer, 2);
            surface.Children.Add(footer);

            var activityLine = new DockPanel();
            var pulse = DrawIcon(ActivityIcon, Green, 15);
            pulse.Margin = new Thickness(0, 0, 6, 0);
            activityLine.Children.Add(pulse);
            activityText = Label("", 13, Muted);
            activityLine.Children.Add(activityText);
            activityBar = new Border
            {
                CornerRadius = new CornerRadius(1), Padding = new Thickness(8, 4, 8, 4),
                Background = Hover, Margin = new Thickness(0, 0, 0, 6),
                Child = activityLine, Visibility = Visibility.Collapsed
            };
            footer.Children.Add(activityBar);

            var shortcuts = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
            AddAction(shortcuts, PatIcon, "摸摸头", "（摸摸乐柠的头）");
            AddAction(shortcuts, HeartIcon, "抱一下", "（抱一抱乐柠）");
            AddAction(shortcuts, GiftIcon, "递柠檬", "（递给乐柠一颗柠檬）");
            footer.Children.Add(shortcuts);

            var compose = new DockPanel { Margin = new Thickness(9, 6, 6, 6) };
            sendButton = MakeButton(DrawIcon(SendIcon, Ink, 20), "发送消息", 40,
                Arkfield.Signal, ColorBrush("#E8F520"), Arkfield.Down);
            sendButton.VerticalAlignment = VerticalAlignment.Bottom;
            sendButton.Click += delegate { SendDraft(); };
            DockPanel.SetDock(sendButton, Dock.Right);
            compose.Children.Add(sendButton);
            var input = new Grid { Margin = new Thickness(1, 0, 7, 0) };
            editor = new TextBox
            {
                Background = Brushes.Transparent, Foreground = Ink, CaretBrush = Green,
                SelectionBrush = FocusRing, BorderThickness = new Thickness(0),
                FontSize = 14, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 86,
                Padding = new Thickness(0, 5, 1, 4)
            };
            AutomationProperties.SetName(editor, "消息");
            KeyboardNavigation.SetTabIndex(editor, 0);
            KeyboardNavigation.SetTabIndex(sendButton, 1);
            editor.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
                e.Handled = true;
                SendDraft();
            };
            input.Children.Add(editor);
            placeholder = Label("给乐柠写点什么…", 13, Muted);
            placeholder.Margin = new Thickness(2, 7, 0, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Top;
            placeholder.IsHitTestVisible = false;
            input.Children.Add(placeholder);
            compose.Children.Add(input);
            var composer = new Border
            {
                Background = Paper, CornerRadius = new CornerRadius(2),
                BorderThickness = new Thickness(1), Child = compose
            };
            var composerStyle = new Style(typeof(Border));
            composerStyle.Setters.Add(new Setter(Border.BorderBrushProperty, BorderColor));
            var focused = new Trigger { Property = IsKeyboardFocusWithinProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, FocusRing));
            composerStyle.Triggers.Add(focused);
            composer.Style = composerStyle;
            footer.Children.Add(composer);
            editor.ToolTip="Enter 发送，Shift + Enter 换行";

            editor.TextChanged += delegate
            {
                if (draftRestored) SetActivity(false);
                UpdateComposer();
            };
            UpdateComposer();
            FocusManager.SetFocusedElement(this, editor);
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                Hide();
            };
            IsVisibleChanged += delegate
            {
                if (!IsVisible) return;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    if (IsVisible && IsActive) editor.Focus();
                }));
            };
        }

        public void Refresh(string status, bool online, bool busy,
            List<Dictionary<string, object>> messages, string activity)
        {
            var snapshot = ReadMessages(messages);
            if (Dispatcher.CheckAccess()) ApplyRefresh(status, online, busy, snapshot, activity);
            else Dispatcher.BeginInvoke(new Action(delegate { ApplyRefresh(status, online, busy, snapshot, activity); }));
        }

        public void RestoreDraft(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(delegate { RestoreDraft(text); }));
                return;
            }
            if (editor.Text.Length == 0) editor.Text = text;
            else if (editor.Text != text) editor.AppendText(Environment.NewLine + text);
            editor.CaretIndex = editor.Text.Length;
            SetActivity(true);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            e.Cancel = true;
            Hide();
        }

        private void ApplyRefresh(string status, bool online, bool isBusy, List<Message> messages, string detail)
        {
            busy = isBusy || !online;
            var state = !online ? (status=="已暂停"?"已暂停":"离线") : busy ? "回复中" : "在线";
            status = OneLine(status);
            var caption = status.Length == 0 || status == state ? state
                : online && !busy ? status : state + "  ·  " + status;
            if (statusText.Text != caption)
            {
                statusText.Text = caption;
                statusText.ToolTip = caption;
            }
            statusDot.Fill = !online ? OfflineDot : busy ? BusyDot : OnlineDot;
            var nextExpression = !online ? Sleepy : busy ? Thinking : Smile;
            if (expression != nextExpression)
            {
                headerAvatar.Content = Avatar(nextExpression, 81);
                expression = nextExpression;
            }
            activity = OneLine(detail);
            SetActivity(draftRestored);
            UpdateComposer();
            UpdateHistory(messages);
        }

        private void SetActivity(bool restored)
        {
            draftRestored = restored;
            var text = restored ? "发送失败 · 内容已放回输入框" : activity;
            if (activityText.Text != text)
            {
                activityText.Text = text;
                activityBar.ToolTip = text;
            }
            activityText.Foreground = restored ? Warning : Muted;
            activityBar.Background = restored ? Lemon : Hover;
            activityBar.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateComposer()
        {
            placeholder.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            sendButton.IsEnabled = !busy && !sending && !string.IsNullOrWhiteSpace(editor.Text);
            foreach (var action in actions) action.IsEnabled = !busy && !sending;
        }

        private void SendDraft()
        {
            if (!sendButton.IsEnabled) return;
            SendMessage(editor.Text, true);
        }

        private void SendMessage(string text, bool clearEditor)
        {
            if (busy || sending) return;
            sending = true;
            SetActivity(false);
            if (clearEditor) editor.Clear();
            UpdateComposer();
            try { send(text); }
            catch (Exception) { if (!draftRestored) RestoreDraft(text); }
            finally
            {
                sending = false;
                UpdateComposer();
                if (IsVisible && IsActive) editor.Focus();
            }
        }

        private void AddAction(Panel panel, string glyph, string label, string text)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 0) };
            var icon = DrawIcon(glyph, Green, 14);
            icon.Margin = new Thickness(0, 0, 4, 0);
            content.Children.Add(icon);
            content.Children.Add(Label(label, 13, Green, FontWeights.SemiBold));
            var action = MakeButton(content, label, 34, Paper, Mint, Arkfield.Signal);
            action.ClearValue(WidthProperty);
            action.Margin = new Thickness(0, 0, 6, 0);
            action.ToolTip = "发送 " + text;
            action.Click += delegate { SendMessage(text, false); };
            panel.Children.Add(action);
            actions.Add(action);
        }

        private static List<Message> ReadMessages(List<Dictionary<string, object>> items)
        {
            var list = new List<Message>();
            if (items == null) return list;
            foreach (var item in items)
            {
                object role, text, at;
                if (item == null || !item.TryGetValue("role", out role) || !item.TryGetValue("text", out text)) continue;
                var name = role as string;
                var body = text as string;
                if ((name != "user" && name != "assistant") || string.IsNullOrEmpty(body)) continue;
                item.TryGetValue("at", out at);
                long milliseconds;
                var validTime = long.TryParse(Convert.ToString(at, CultureInfo.InvariantCulture), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out milliseconds)
                    && milliseconds >= -62135596800000L && milliseconds <= 253402300799999L;
                list.Add(new Message { User = name == "user", Text = body, At = validTime ? (long?)milliseconds : null });
            }
            return list;
        }

        private void UpdateHistory(List<Message> messages)
        {
            int common = 0;
            while (common < history.Count && common < messages.Count && history[common].Message.Equals(messages[common]))
                common++;
            if (common == history.Count && common == messages.Count) return;

            // Reuse the controls even when a bounded history drops rows from the top.
            var available = new Dictionary<Message, Queue<MessageRow>>();
            for (int i = common; i < history.Count; i++)
            {
                var row = history[i];
                Queue<MessageRow> matches;
                if (!available.TryGetValue(row.Message, out matches))
                    available.Add(row.Message, matches = new Queue<MessageRow>());
                matches.Enqueue(row);
            }
            var next = history.GetRange(0, common);
            for (int i = common; i < messages.Count; i++)
            {
                Queue<MessageRow> matches;
                var message = messages[i];
                next.Add(available.TryGetValue(message, out matches) && matches.Count != 0
                    ? matches.Dequeue()
                    : new MessageRow { Message = message, View = BuildMessage(message) });
            }

            var keep = new HashSet<MessageRow>(next);
            MessageRow anchor = null;
            var offset = transcript.VerticalOffset;
            double anchorY = 0;
            if (!followLatest && IsVisible && messageList.IsArrangeValid)
            {
                foreach (var row in history)
                {
                    if (!keep.Contains(row)) continue;
                    var top = row.View.TranslatePoint(new Point(), messageList).Y;
                    if (top + row.View.ActualHeight <= offset) continue;
                    anchor = row;
                    anchorY = top - offset;
                    break;
                }
            }
            foreach (var row in history)
                if (!keep.Contains(row)) messageList.Children.Remove(row.View);
            for (int i = common; i < next.Count; i++)
            {
                var view = next[i].View;
                if (i < messageList.Children.Count && messageList.Children[i] == view) continue;
                if (view.Parent == messageList) messageList.Children.Remove(view);
                messageList.Children.Insert(i, view);
            }
            history = next;
            emptyState.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (anchor != null)
            {
                transcript.UpdateLayout();
                transcript.ScrollToVerticalOffset(anchor.View.TranslatePoint(new Point(), messageList).Y - anchorY);
            }
            else if (followLatest) transcript.ScrollToBottom();
        }

        private void TranscriptScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
            {
                if (followLatest) transcript.ScrollToBottom();
                return;
            }
            if (e.VerticalChange != 0) followLatest = transcript.ScrollableHeight - e.VerticalOffset <= BottomTolerance;
        }

        private FrameworkElement BuildMessage(Message message)
        {
            var row = new DockPanel { Margin = new Thickness(message.User ? 38 : 0, 0, message.User ? 0 : 30, 10) };
            if (!message.User)
            {
                var face = Avatar(Smile, 27);
                face.Margin = new Thickness(0, 1, 7, 0);
                face.VerticalAlignment = VerticalAlignment.Top;
                row.Children.Add(face);
            }
            var bubbleAndTime = new StackPanel
            {
                HorizontalAlignment = message.User ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
            var body = new TextBox
            {
                Text = message.Text, IsReadOnly = true, IsTabStop = false,
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = message.User ? Brushes.White : Ink,
                Background = Brushes.Transparent, SelectionBrush = FocusRing,
                Padding = new Thickness(0), BorderThickness = new Thickness(0), Cursor = Cursors.IBeam,
                Template = new ControlTemplate(typeof(TextBox))
                {
                    VisualTree = new FrameworkElementFactory(typeof(Border), "PART_ContentHost")
                }
            };
            AutomationProperties.SetName(body, message.User ? "你" : "乐柠");
            bubbleAndTime.Children.Add(new Border
            {
                HorizontalAlignment = message.User ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                CornerRadius = message.User ? new CornerRadius(6, 0, 6, 6) : new CornerRadius(0, 6, 6, 6),
                Background = message.User ? Arkfield.Deep : Paper,
                BorderBrush = message.User ? Arkfield.Deep : BorderColor,
                BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 7), Child = body
            });
            if (message.At.HasValue)
            {
                var time = DateTimeOffset.FromUnixTimeMilliseconds(message.At.Value).ToLocalTime();
                body.ToolTip = time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            row.Children.Add(bubbleAndTime);
            return row;
        }

        private FrameworkElement Avatar(int index, double size)
        {
            ImageSource image;
            if (!expressions.TryGetValue(index, out image))
            {
                image = art == null ? null : art(index);
                expressions[index] = image;
            }
            if (image == null && index != Smile) image = expressions[Smile];
            var face = new Grid { Width = size, Height = size };
            if(image!=null)face.Children.Add(new Image{Source=image,Stretch=Stretch.Uniform});
            if (image == null) face.Children.Add(DrawIcon(LemonIcon, Green, size * 0.66));
            return face;
        }

        private static TextBlock Label(string text, double size, Brush brush, FontWeight? weight = null)
        {
            return new TextBlock
            {
                Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal,
                Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static string OneLine(string text)
        {
            return (text ?? "").Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static Viewbox DrawIcon(string geometry, Brush brush, double size)
        {
            var sketch = new Canvas { Width = 24, Height = 24 };
            sketch.Children.Add(new Path
            {
                Data = Geometry.Parse(geometry), Stroke = brush, StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            });
            return new Viewbox
            {
                Child = sketch, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
        }

        private static Button MakeButton(object content, string name, double size, Brush background,
            Brush hover = null, Brush pressed = null)
        {
            var chrome = new FrameworkElementFactory(background==Arkfield.Signal?typeof(Bevel):typeof(Border), "Chrome");
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            chrome.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            chrome.SetValue(Border.BorderBrushProperty, background==Arkfield.Signal?Ink:background==Paper?BorderColor:Brushes.Transparent);
            chrome.SetValue(Border.BackgroundProperty, background);
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = chrome };
            template.Triggers.Add(ButtonState(IsMouseOverProperty, true, Border.BackgroundProperty, hover ?? Hover));
            template.Triggers.Add(ButtonState(Button.IsPressedProperty, true, Border.BackgroundProperty, pressed ?? Pressed));
            template.Triggers.Add(ButtonState(IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, background==Arkfield.Ink?Arkfield.Signal:FocusRing));
            template.Triggers.Add(ButtonState(IsEnabledProperty, false, OpacityProperty, 0.62));
            var button = new Button
            {
                Content = content, Width = size, Height = size, Cursor = Cursors.Hand,
                ToolTip = name, Template = template, FocusVisualStyle = null
            };
            AutomationProperties.SetName(button, name);
            return button;
        }

        private static Trigger ButtonState(DependencyProperty state, bool value, DependencyProperty property, object appearance)
        {
            var trigger = new Trigger { Property = state, Value = value };
            trigger.Setters.Add(new Setter(property, appearance, "Chrome"));
            return trigger;
        }

        private static ControlTemplate TranscriptTemplate()
        {
            return (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate TargetType='ScrollViewer' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <DockPanel>
        <ScrollBar x:Name='PART_VerticalScrollBar' DockPanel.Dock='Right' Width='7' Focusable='False'
                   Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'
                   Maximum='{TemplateBinding ScrollableHeight}' Value='{TemplateBinding VerticalOffset}'
                   ViewportSize='{TemplateBinding ViewportHeight}'>
            <ScrollBar.Template>
                <ControlTemplate TargetType='ScrollBar'>
                    <Track x:Name='PART_Track' IsDirectionReversed='True'>
                        <Track.Resources>
                            <Style TargetType='RepeatButton'>
                                <Setter Property='Focusable' Value='False'/>
                                <Setter Property='Template'>
                                    <Setter.Value>
                                        <ControlTemplate TargetType='RepeatButton'>
                                            <Border Background='Transparent'/>
                                        </ControlTemplate>
                                    </Setter.Value>
                                </Setter>
                            </Style>
                        </Track.Resources>
                        <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}'/></Track.DecreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb>
                                <Thumb.Template>
                                    <ControlTemplate TargetType='Thumb'>
                                        <Border Background='#23312F' CornerRadius='3' Margin='1,0' MinHeight='16'/>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}'/></Track.IncreaseRepeatButton>
                    </Track>
                </ControlTemplate>
            </ScrollBar.Template>
        </ScrollBar>
        <ScrollContentPresenter x:Name='PART_ScrollContentPresenter' Content='{TemplateBinding Content}'/>
    </DockPanel>
</ControlTemplate>");
        }

        private static Brush ColorBrush(string value)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }

        private sealed class Message : IEquatable<Message>
        {
            public bool User;
            public string Text;
            public long? At;

            public bool Equals(Message other)
            {
                return other != null && User == other.User && At == other.At && Text == other.Text;
            }

            public override bool Equals(object obj) { return Equals(obj as Message); }
            public override int GetHashCode() { return Text.GetHashCode() ^ At.GetHashCode() ^ User.GetHashCode(); }
        }

        private sealed class MessageRow
        {
            public Message Message;
            public FrameworkElement View;
        }
    }
}
