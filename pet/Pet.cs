using System;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using F=System.Windows.Forms;

namespace LemonPet {
internal sealed class Pet:Window {
  readonly Image sprite=new Image {Stretch=Stretch.Uniform,Cursor=Cursors.Hand};
  readonly TextBlock tip=new TextBlock{FontSize=13,TextWrapping=TextWrapping.Wrap,MaxWidth=210,MaxHeight=60,Foreground=Brushes.DarkSlateGray};
  readonly Border balloon=new Border();
  readonly Dictionary<int,ImageSource> cache=new Dictionary<int,ImageSource>();
  readonly F.NotifyIcon tray=new F.NotifyIcon();
  readonly ScaleTransform scale=new ScaleTransform(1,1);
  readonly RotateTransform tilt=new RotateTransform();
  readonly DispatcherTimer poll=new DispatcherTimer(), idle=new DispatcherTimer();
  readonly Random rand=new Random();
  readonly string prefs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LemonPet","preferences.json");
  readonly List<Dictionary<string,object>> messages=new List<Dictionary<string,object>>();
  Link link;
  Chat chat;
  Devices devices;
  bool admin,refreshing,sending,busy,online,quiet,first=true,drag,pressed,paused;
  int size=156,face,baseFace=11;
  readonly Canvas sparkles=new Canvas {IsHitTestVisible=false,ClipToBounds=false};
  long until,tipUntil,nextIdle;
  Point down;
  string status="连接中",activity="",last="";
  long Now { get{return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();} }

  [STAThread] static void Main(){
    if(Updates.StartSaved())return;
    bool primary;
    using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LemonPet_Open_01",out primary)){
      if(!primary){signal.Set();return;}
      var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
      var pet=new Pet();
      var sub=ThreadPool.RegisterWaitForSingleObject(signal,delegate(object o,bool t){pet.Dispatcher.BeginInvoke(new Action(pet.Reveal));},null,-1,false);
      app.Run(pet); sub.Unregister(null);
    }
  }
  ImageSource Art(int n){
    if(!cache.ContainsKey(n)){
      using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("pet."+n.ToString("00")+".png")){
        if(stream==null){if(n==11)throw new InvalidOperationException("缺少常驻形象");return Art(11);}
        var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=stream;b.EndInit();b.Freeze();cache[n]=b;
      }
    }
    return cache[n];
  }
  Pet(){
    Title="乐柠 · 桌宠"; WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=null;
    ResizeMode=ResizeMode.NoResize;Topmost=true;ShowInTaskbar=false;ShowActivated=false;
    FontFamily=new FontFamily("Microsoft YaHei UI");WindowStartupLocation=WindowStartupLocation.Manual;
    Width=256;var area=SystemParameters.WorkArea;Left=area.Right-Width-12;Top=area.Bottom-268;
    try{if(File.Exists(prefs)){
      var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(prefs));
      Left=Convert.ToDouble(data["x"]);Top=Convert.ToDouble(data["y"]);size=Math.Max(92,Math.Min(230,Convert.ToInt32(data["size"])));
      quiet=(bool)data["quiet"]; Topmost=(bool)data["top"];
    }}catch{}
    var grid=new Grid();Content=grid;
    var transforms=new TransformGroup();transforms.Children.Add(scale);transforms.Children.Add(tilt);
    sprite.RenderTransform=transforms;sprite.RenderTransformOrigin=new Point(.5,.93);
    sprite.VerticalAlignment=VerticalAlignment.Bottom;sprite.Margin=new Thickness(0,0,0,10);
    sprite.Effect=new DropShadowEffect{ShadowDepth=4,Direction=270,BlurRadius=10,Opacity=.19,Color=Color.FromRgb(13,44,38)};
    RenderOptions.SetBitmapScalingMode(sprite,BitmapScalingMode.HighQuality);
    grid.Children.Add(sprite);grid.Children.Add(sparkles);
    balloon.Child=tip;balloon.Background=new SolidColorBrush(Color.FromRgb(247,248,243));
    balloon.CornerRadius=new CornerRadius(4);balloon.HorizontalAlignment=HorizontalAlignment.Center;
    balloon.Padding=new Thickness(14,8,14,8);balloon.VerticalAlignment=VerticalAlignment.Top;
    balloon.Effect=new DropShadowEffect{BlurRadius=9,Opacity=.13,ShadowDepth=2};
    balloon.Visibility=Visibility.Hidden;balloon.Cursor=Cursors.Hand;balloon.MouseLeftButtonUp+=(s,e)=>ToggleChat();
    grid.Children.Add(balloon);
    Resize(0);ShowFace(11);
    sprite.MouseLeftButtonDown+=(s,e)=>{
      if(e.ClickCount==2){pressed=false;sprite.ReleaseMouseCapture();ToggleChat();return;}
      drag=false;pressed=true;down=e.GetPosition(this);sprite.CaptureMouse();
    };
    sprite.MouseMove+=(s,e)=>{
      if(!pressed||e.LeftButton!=MouseButtonState.Pressed)return;
      var d=e.GetPosition(this)-down;if(d.Length<5&&!drag)return;
      if(!drag){drag=true;ShowFace(29);}
      Left+=d.X;Top+=d.Y;
    };
    sprite.MouseLeftButtonUp+=(s,e)=>{
      if(!pressed)return;pressed=false;sprite.ReleaseMouseCapture();
      if(drag){Clamp();Save();PositionChat();ShowFace(baseFace);}
      else Touch(new[]{1,28,26,30}[rand.Next(4)]);
    };
    sprite.LostMouseCapture+=(s,e)=>pressed=false;
    sprite.MouseWheel+=(s,e)=>{Resize(Math.Sign(e.Delta)*12);Save();};
    BuildMenu();
    tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
    tray.Text="乐柠 · 双击打开聊天";tray.Visible=true;
    tray.DoubleClick+=(s,e)=>{Reveal();ToggleChat();};
    var menu=new F.ContextMenuStrip();
    menu.Items.Add("显示乐柠",null,(s,e)=>Reveal());
    menu.Items.Add("一起聊天",null,(s,e)=>{Reveal();ToggleChat();});
    menu.Items.Add("设备与配对",null,(s,e)=>Settings());
    menu.Items.Add("检查更新  ·  "+Updates.VersionText,null,(s,e)=>CheckUpdates(true));
    menu.Items.Add("退出桌宠",null,(s,e)=>Quit());tray.ContextMenuStrip=menu;
    try{link=Link.Load();}catch{status="本机配对凭据无法读取";}
    chat=new Chat(Send,Settings,Art);
    idle.Interval=TimeSpan.FromMilliseconds(220);idle.Tick+=(s,e)=>Idle();
    poll.Interval=TimeSpan.FromSeconds(2);poll.Tick+=(s,e)=>Sync();
    Loaded+=(s,e)=>{
      Clamp();idle.Start();poll.Start();nextIdle=Now+17000;
      if(link==null)Say("单击摸摸头 · 双击配对聊天",6000);else{Say("摸摸头 · 双击聊天 · 右键菜单",5000);Sync();}
      AutoUpdates();
    };
    Closing+=(s,e)=>{if(tray.Visible){e.Cancel=true;Hide();}};
    Application.Current.Exit+=(s,e)=>tray.Dispose();
  }
  async void AutoUpdates(){
    await Task.Delay(12000);
    while(tray.Visible){
      if(Updates.Enabled)CheckUpdates(false);
      await Task.Delay(TimeSpan.FromHours(6));
    }
  }
  async void CheckUpdates(bool manual){
    var result=await Updates.Run();
    if(manual)MessageBox.Show(result,"乐柠桌宠  "+Updates.VersionText,MessageBoxButton.OK,MessageBoxImage.Information);
    else if(result.StartsWith("已验证"))Say(result,8000);
  }
  void Save(){
    try{Directory.CreateDirectory(Path.GetDirectoryName(prefs));File.WriteAllText(prefs,new JavaScriptSerializer().Serialize(new{x=Left,y=Top,size=size,quiet=quiet,top=Topmost}));}catch{}
  }
  void Clamp(){
    var work=SystemParameters.WorkArea;
    if(IsLoaded){
      var transform=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
      var screen=F.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
      work=new MatrixTransform(transform).TransformBounds(new Rect(screen.X,screen.Y,screen.Width,screen.Height));
    }
    Left=Math.Max(work.Left+(size-Width)/2,Math.Min(Left,work.Right-(Width+size)/2));
    Top=Math.Max(work.Top,Math.Min(Top,work.Bottom-Height));
  }
  void Resize(int by){var old=size;size=Math.Max(92,Math.Min(230,size+by));Top+=old-size;Height=size+100;sprite.Height=sprite.Width=size;Clamp();PositionChat();}
  void Reveal(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Clamp();}
  void Quit(){Save();tray.Visible=false;Application.Current.Shutdown();}
  void PositionChat(){
    if(chat==null)return;
    var a=SystemParameters.WorkArea;
    if(IsLoaded){
      var t=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
      var r=F.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
      a=new MatrixTransform(t).TransformBounds(new Rect(r.X,r.Y,r.Width,r.Height));
    }
    chat.MaxHeight=a.Height;chat.MaxWidth=a.Width;
    double x=Left+(Width-size)/2-chat.Width-12;
    if(x<a.Left)x=Left+(Width+size)/2+12;
    chat.Left=Math.Max(a.Left,Math.Min(x,a.Right-chat.Width));chat.Top=Math.Max(a.Top,Math.Min(Top+Height-chat.Height,a.Bottom-chat.Height));
  }
  void ToggleChat(){
    if(link==null){Settings();return;}
    if(chat.IsVisible){chat.Hide();return;}
    PositionChat();chat.Topmost=Topmost;chat.Show();chat.Activate();Paint();Sync();
  }
  void Settings(){
    if(devices!=null&&devices.IsVisible){devices.Activate();return;}
    devices=new Devices(link,admin,l=>{link=l;messages.Clear();online=admin=false;first=true;last="";chat.Hide();Paint();if(l!=null)Sync();},Art(29));
    devices.Topmost=true;devices.Show();devices.Activate();
  }
  void BuildMenu(){
    var menu=new ContextMenu{FontFamily=FontFamily,FontSize=14,Padding=new Thickness(4),Background=Arkfield.Stock,Foreground=Arkfield.Ink,BorderBrush=Arkfield.Ink};
    Action<string,Action> item=(label,fn)=>{var m=new MenuItem{Header=label,Padding=new Thickness(9,7,16,7)};m.Click+=(s,e)=>fn();menu.Items.Add(m);};
    item("和乐柠聊天",ToggleChat);
    item("摸摸头",()=>Touch(28));item("送朵花",()=>Touch(8));item("比心",()=>Touch(3));item("抱抱小猫",()=>Touch(30));
    item("晚安",()=>Touch(32));menu.Items.Add(new Separator());
    item("设备与配对",Settings);
    item(quiet?"恢复小动作":"安静陪伴",()=>{quiet=!quiet;Save();if(quiet){balloon.Visibility=Visibility.Hidden;ShowFace(baseFace);}BuildMenu();});
    item(Topmost?"取消置顶":"始终置顶",()=>{Topmost=!Topmost;chat.Topmost=Topmost;Save();BuildMenu();});
    menu.Items.Add(new Separator());
    item("检查更新  ·  "+Updates.VersionText,()=>CheckUpdates(true));
#if OFFICIAL
    item(Updates.Enabled?"关闭自动更新":"开启自动更新",()=>{
      try{Updates.Enabled=!Updates.Enabled;BuildMenu();}
      catch{MessageBox.Show("无法保存更新设置。","乐柠桌宠");}
    });
#endif
    item("收进托盘",()=>{chat.Hide();Hide();});item("退出桌宠",Quit);
    sprite.ContextMenu=menu;
  }
  void Say(string text,int ms=4300){
    if(quiet)return;
    balloon.BorderBrush=Arkfield.Ink;balloon.BorderThickness=new Thickness(1);tip.Text=text;tipUntil=Now+ms;balloon.Visibility=Visibility.Visible;
  }
  void ShowFace(int n){
    if(n==face)return;face=n;sprite.Source=Art(n);
    if(quiet||!SystemParameters.ClientAreaAnimation)return;
    scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.94,1,TimeSpan.FromMilliseconds(280)){EasingFunction=new BackEase{EasingMode=EasingMode.EaseOut,Amplitude=.55}});
  }
  void React(int n,long end){
    until=end;ShowFace(n);
    if(!quiet&&SystemParameters.ClientAreaAnimation)tilt.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(-4,0,TimeSpan.FromMilliseconds(450)){EasingFunction=new ElasticEase{Oscillations=1,Springiness=3,EasingMode=EasingMode.EaseOut}});
  }
  void Spark(int n){
    if(quiet||!SystemParameters.ClientAreaAnimation)return;
    for(int i=0;i<4;i++){
      var icon=new TextBlock{Text=n==32?"z":n==8?"✿":i%2==0?"♥":"✦",FontFamily=new FontFamily("Segoe UI Symbol"),FontSize=14+rand.Next(9),Foreground=new SolidColorBrush(i%2==0?Color.FromRgb(255,129,158):Color.FromRgb(255,205,80)),Opacity=0};
      sparkles.Children.Add(icon);
      var x=Width/2+(i%2==0?-1:1)*size*(i<2?.29:.42)-8;
      Canvas.SetLeft(icon,x);Canvas.SetTop(icon,Height-size+24+i*8);
      var fly=new TranslateTransform();icon.RenderTransform=fly;
      var time=TimeSpan.FromMilliseconds(850+i*90);
      fly.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,-63-i*5,time));
      var fade=new DoubleAnimation(1,0,time){BeginTime=TimeSpan.FromMilliseconds(65*i)};
      fade.Completed+=(s,e)=>sparkles.Children.Remove(icon);
      icon.BeginAnimation(OpacityProperty,fade);
    }
  }
  async void Touch(int n){
    Spark(n);React(n,Now+6500);if(link==null||!online||paused)return;
    try{await link.Call("touch",new{face=n});}catch{Say("这次互动只留在这台电脑");}
  }
  void Idle(){
    if(Now>tipUntil)balloon.Visibility=Visibility.Hidden;
    if(drag&&pressed)return;
    if(Now>until){
      ShowFace(baseFace);
      if(!quiet&&SystemParameters.ClientAreaAnimation&&online&&!paused&&!busy&&Now>nextIdle){
        nextIdle=Now+rand.Next(22000,48000);React(new[]{15,26,29,1,30}[rand.Next(5)],Now+3000);
      }
    }
  }
  void Paint(){
    chat.Refresh(status,online&&!paused,busy||sending,messages.ToList(),activity);
    baseFace=paused||activity.Contains("睡眠")?32:activity.Contains("休息")?31:busy||sending||activity.Contains("专注")?16:!online?13:activity.Contains("游戏")?15:11;
    sprite.ToolTip="乐柠  ·  "+status+(online?"  "+activity:"")+"\n双击聊天　滚轮缩放　右键菜单";
  }
  async void Sync(){
    var l=link;if(refreshing||l==null)return;refreshing=true;
    try{
      var data=await l.Call("state",new{});if(link!=l)return;
      admin=(bool)data["admin"];busy=(bool)data["busy"];paused=(bool)data["paused"];
      online=true;status=paused?"已暂停":admin?"本机在线":"已加密连接";activity=(string)data["activity"];
      messages.Clear();
      foreach(Dictionary<string,object> m in (IEnumerable)data["messages"])messages.Add(m);
      var tail=messages.LastOrDefault();
      if(tail!=null){
        var key=tail["at"]+"|"+tail["text"];
        if(!first&&key!=last&&(string)tail["role"]=="assistant"){
          if(!chat.IsVisible)Say("乐柠有新消息 · 双击看看");
          React(8,Now+3500);
        }
        last=key;
      }
      first=false;
      var r=(Dictionary<string,object>)data["reaction"];long end=Convert.ToInt64(r["until"]);
      if(end>Now&&end<=Now+15000&&end>until)React((int)r["face"],end);
    }catch(Exception e){
      if(l!=link)return;online=busy=admin=false;messages.Clear();activity="";status=e.Message;first=true;last="";
    }finally{refreshing=false;Paint();}
  }
  async void Send(string text){
    var l=link;if(!online||sending||busy||paused||l==null||text.Length>2000){chat.RestoreDraft(text);Say(text.Length>2000?"一次最多 2000 字":"稍等一下再发");return;}
    sending=true;Paint();
    try{
      var reply=await l.Call("chat",new{id=Guid.NewGuid().ToString("N"),text=text});
      if(l==link&&!(bool)reply["answered"])Say("这次没有收到文字回复");
    }catch(Exception e){
      if(link==l){chat.RestoreDraft(text);MessageBox.Show(chat,e.Message+"\n请先核对聊天记录，未自动重发。","乐柠");}
    }finally{sending=false;Paint();Sync();}
  }
}
}
