using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("小德桌宠")]
[assembly: AssemblyDescription("Xiaode AI desktop companion with optional API chat")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Xiaode {
    static class Program {
        public static bool Demo;
        [STAThread] public static void Main(string[] args) {
            if (args.Length > 0 && args[0] == "--ui-preview") { try { Demo=true;UiPreview.Run(); } catch(Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ui-error.txt"),e.ToString()); Environment.Exit(1); } return; }
            if (args.Length > 0 && args[0] == "--self-test") {
                try { new Atlas(false).Validate();var atlas = new Atlas(true);
                atlas.Validate(); LiveChat.Test();Profiles.Test();VisionProbe.Test();HotKeys.Test();ApiClient.Test();ChatDiagnostics.Test();Glance.Test();Vision.Test();VisionApi.Test();PetWindow.VerifyMoves();Trick.Test();CareSchedule.Test();MemoryStore.Test();MemoryLocation.Test();new FocusProfile().Test();
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"), "PASS: 73 original frames, 438 smooth frames, 96 gaze frames, native alpha, API request/response contract, local glance filters and scheduling, adaptive JPEG, black frame detection, vision parser, rate retry, six motion tracks, 12 action mappings and hidden reply tags, clock and care timing, shared archive merge, legacy preservation, recovery and portable backup, API error classification and redaction, focus presets, verified migration and conflict protection, expanded observation classes and privacy rules, SSE, hidden tags, model presets, hotkeys, single atlas, synthetic vision probe and routing."); } catch(Exception e) { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"self-test.txt"), e.ToString()); Environment.Exit(1); }
                return;
            }
            bool first;
            using (var mutex = new Mutex(true, "Local\\XiaodeDesktopPet-v1", out first)) {
                if (!first) return;
                try {
                    var app = new Application();
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    var pet = new PetWindow();
                    app.Run(pet);
                } catch (Exception e) {
                    try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"startup-error.txt"), e.ToString()); } catch {}
                    MessageBox.Show("小德启动失败：" + e.Message, "小德桌宠", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
    }
    sealed class Atlas {
        public static readonly int[] Counts = {6,8,8,4,5,8,6,6,6,8,8};
        BitmapSource[][] Frames;
        public BitmapSource Neutral {get;private set;}
        public const int Factor=6;
        public static readonly int[] Offsets={0,36,84,132,156,186,234,270,306,342};
        BitmapSource[] SmoothFrames;
        public Atlas(bool smoothMode) {
            if(!smoothMode){
            Frames=new BitmapSource[11][];
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("xiaode-atlas.png")) {
                if (s == null) throw new InvalidDataException("找不到小德动画素材");
                BitmapDecoder decoder = BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapSource atlas=decoder.Frames[0];
                if (atlas.PixelWidth!=1536 || atlas.PixelHeight!=2288) throw new InvalidDataException("动画素材尺寸错误");
                for (int row=0;row<11;row++) {
                    Frames[row]=new BitmapSource[Counts[row]];
                    for(int col=0;col<Counts[row];col++) Frames[row][col]=Crop(atlas, row, col);
                }
                Neutral=Crop(atlas,0,6);
            }
            return;}
            SmoothFrames=new BitmapSource[438];
            using(var ss=Assembly.GetExecutingAssembly().GetManifestResourceStream("xiaode-smooth.png")){
                if(ss==null)throw new InvalidDataException("缺少高帧率动作素材");
                BitmapSource smooth=BitmapDecoder.Create(ss,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
                if(smooth.PixelWidth!=3072||smooth.PixelHeight!=5824)throw new InvalidDataException("高帧率素材尺寸错误");
                for(int i=0;i<SmoothFrames.Length;i++){var frame=new CroppedBitmap(smooth,new Int32Rect(i%16*192,i/16*208,192,208));frame.Freeze();SmoothFrames[i]=frame;}
                Neutral=SmoothFrames[0];
            }
        }
        public BitmapSource Frame(int row,int frame){
            if(SmoothFrames!=null)return SmoothFrames[Offsets[row]+frame];
            if(row==9){int dir=(int)Math.Round(frame/6.0)%16;return Frames[9+dir/8][dir%8];}
            return Frames[row][frame/Factor];
        }
        public void Swap(bool useSmooth){
            var next=new Atlas(useSmooth);Frames=next.Frames;SmoothFrames=next.SmoothFrames;Neutral=next.Neutral;
        }
        static BitmapSource Crop(BitmapSource a,int row,int col) {
            var b=new CroppedBitmap(a,new Int32Rect(col*192,row*208,192,208)); b.Freeze(); return b;
        }
        public void Validate() {
            if((Frames==null)==(SmoothFrames==null))throw new Exception("single atlas");
            for(int i=0;i<96;i++)if(Frame(9,i)==null)throw new Exception("gaze");
            if(Frames!=null)foreach (var row in Frames) foreach (var frame in row) Check(frame);
            Check(Neutral); if(SmoothFrames!=null)foreach(var frame in SmoothFrames)Check(frame);
        }
        static void Check(BitmapSource source) {
            var b=new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            byte[] pixels=new byte[192*208*4]; b.CopyPixels(pixels,192*4,0);
            int nonempty=0, transparent=0;
            for(int i=3;i<pixels.Length;i+=4) { if(pixels[i]>0) nonempty++; else transparent++; }
            if(nonempty==0||transparent==0) throw new InvalidDataException("素材透明度或帧异常");
        }
    }
    sealed class Preferences {
        public double Size=192, Left=double.NaN, Top=double.NaN;
        public bool Topmost=true, Follow=true, Auto=true, Smooth=true, Wander=false, Observe=false, Invite=false;
        public bool Hourly=true,Care=true;
        public int CareDay,CareMask,Pace=1,LunchAt=12,DinnerAt=18,NightAt=23;
        public long LastAmbientUtc;
        static string FilePath { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XiaodeDesktopPet","settings.txt");} }
        public static Preferences Load() {
            var p=new Preferences();
            try {
                foreach(var line in File.ReadAllLines(FilePath)) {
                    var kv=line.Split(new[]{'='},2); if(kv.Length!=2) continue;
                    double x; bool b;int n;
                    if(Int32.TryParse(kv[1],out n)){
                        if(kv[0]=="pace"&&n>=0&&n<=2)p.Pace=n;
                        if(kv[0]=="lunch"&&n>=11&&n<=13)p.LunchAt=n;
                        if(kv[0]=="dinner"&&n>=17&&n<=19)p.DinnerAt=n;
                        if(kv[0]=="night"&&n>=21&&n<=23)p.NightAt=n;
                    }
                    if(kv[0]=="care_day")Int32.TryParse(kv[1],out p.CareDay);
                    if(kv[0]=="care_mask")Int32.TryParse(kv[1],out p.CareMask);
                    if(kv[0]=="ambient_utc")Int64.TryParse(kv[1],out p.LastAmbientUtc);
                    if(double.TryParse(kv[1],NumberStyles.Float,CultureInfo.InvariantCulture,out x)) {
                        if(kv[0]=="size" && x>=100 && x<=360) p.Size=x;
                        if(kv[0]=="left") p.Left=x; if(kv[0]=="top") p.Top=x;
                    }
                    if(bool.TryParse(kv[1],out b)) {
                        if(kv[0]=="hourly")p.Hourly=b;if(kv[0]=="care")p.Care=b;
                        if(kv[0]=="topmost") p.Topmost=b; if(kv[0]=="follow") p.Follow=b; if(kv[0]=="auto") p.Auto=b; if(kv[0]=="smooth")p.Smooth=b; if(kv[0]=="invite")p.Invite=b; if(kv[0]=="glance_v1")p.Observe=b; if(kv[0]=="wander")p.Wander=b;
                    }
                }
            } catch {}
            return p;
        }
        public void Save() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath,new[]{
                    "pace="+Pace,"lunch="+LunchAt,"dinner="+DinnerAt,"night="+NightAt,
                    "hourly="+Hourly,"care="+Care,"care_day="+CareDay,"care_mask="+CareMask,"ambient_utc="+LastAmbientUtc,
                    "size="+Size.ToString(CultureInfo.InvariantCulture),
                    "left="+Left.ToString(CultureInfo.InvariantCulture),
                    "top="+Top.ToString(CultureInfo.InvariantCulture),
                    "topmost="+Topmost, "follow="+Follow, "auto="+Auto,"smooth="+Smooth,"invite="+Invite,"glance_v1="+Observe,"wander="+Wander});
            } catch {}
        }
    }

    sealed partial class PetWindow : Window {
        readonly Atlas atlas;
        readonly Preferences p = Program.Demo?new Preferences():Preferences.Load();
        readonly Image sprite = new Image();
        readonly DispatcherTimer tick = new DispatcherTimer();
        readonly Random rng = new Random();
        ChatWindow chat; ToolsWindow toolsWindow;
        PopupBubble bubble;
        bool chatBusy=false, walking=false;
        double walkTarget,walkOrigin;
        long walkStart,walkEnd,nextWalk=30000;
        int lookCurrent=-1;
        readonly Stopwatch clock=Stopwatch.StartNew();
        Forms.NotifyIcon tray;
        long rowStart=0, until=0, lastClick=-10000, nextAuto=23000;
        int row=0, previousRow=-1, previousFrame=-1, dragRow=1;
        bool pressed=false, dragging=false, exiting=false;
        Drawing.Point pressScreen, lastDrag;
        double pressLeft,pressTop;
        MenuItem autoMenu,topMenu;
        public PetWindow() {
            atlas=new Atlas(p.Smooth);
            care=new CareSchedule(p);
            Title="小德";
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Background=Brushes.Transparent;
            ShowInTaskbar=false; ShowActivated=false; Topmost=p.Topmost;
            WindowStartupLocation=WindowStartupLocation.Manual;
            sprite.Stretch=Stretch.Uniform; sprite.Source=atlas.Neutral;
            RenderOptions.SetBitmapScalingMode(sprite,BitmapScalingMode.HighQuality);
            SizePet(p.Size);
            ContextMenu=CreateMenu();BuildScene();
            MouseLeftButtonDown+=OnDown; MouseLeftButtonUp+=OnUp; MouseMove+=OnMove; MouseDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Middle){OpenChat();e.Handled=true;}};
            LostMouseCapture+=(s,e)=>{if(pressed){pressed=false;dragging=false;Settle();}};
            KeyDown+=(s,e)=>{if(e.Key==Key.OemComma&&Keyboard.Modifiers==ModifierKeys.Control){OpenSettings();e.Handled=true;}else if(e.Key==Key.B&&Keyboard.Modifiers==ModifierKeys.Control){ShowBook();e.Handled=true;}else if(e.Key==Key.H&&Keyboard.Modifiers==ModifierKeys.Control){ShowBook(1);e.Handled=true;}else if(e.Key==Key.M&&Keyboard.Modifiers==ModifierKeys.Control){ShowActions();e.Handled=true;}else if(e.Key==Key.T&&Keyboard.Modifiers==ModifierKeys.Control){OpenTools();e.Handled=true;}else if(e.Key==Key.Enter){OpenChat();e.Handled=true;}else if(e.Key==Key.Space){Act(4,900);e.Handled=true;}else if(e.Key==Key.Escape){if(chatting)Fold();else HidePet();e.Handled=true;}};
            Loaded+=(s,e)=>{Place();glance.Reset(clock.ElapsedMilliseconds);if(!Program.Demo){MakeTray();hotkeys=new HotKeys(this,HandleHotKey);}bubble=new PopupBubble(this,OpenChat,LookPicture);toolsWindow=new ToolsWindow(Notify,Program.Demo);toolsWindow.Completed=CycleDone;tick.Start();if(Array.IndexOf(Environment.GetCommandLineArgs(),"--show-chat")>=0)Dispatcher.BeginInvoke(new Action(OpenChat));};
            Closing+=(s,e)=>{if(!exiting){e.Cancel=true;HidePet();}else{if(hotkeys!=null)hotkeys.Dispose();tick.Stop();SavePos();if(tray!=null){tray.Visible=false;tray.Dispose();}}};
            tick.Interval=TimeSpan.FromMilliseconds(16);tick.Tick+=(s,e)=>Update();
            Left=SystemParameters.WorkArea.Right-Width-24;
            Top=SystemParameters.WorkArea.Bottom-Height-20;
        }
        internal void DemoTest(){
            if(!Program.Demo)throw new InvalidOperationException();
            var a=Anchor.Area(this);double left=Left,top=Top;
            Left=a.Left+(a.Width-Width)/2;
            TestCare();
            OpenChat();chat.UpdateLayout();bubble.UpdateLayout();
            if(!chat.IsVisible||!bubble.IsVisible||chat.Top+chat.ActualHeight>a.Bottom+2||bubble.Top<a.Top-2)
                throw new InvalidOperationException("Anchor failed");
            if(Command("/时间")==null||Command("/跳跃")==null)throw new Exception("commands");
            ChatState(7);Update();if(row!=7)throw new Exception("thinking");
            ReplyMotion(Trick.Find("挥手"));Update();
            bubble.Say("这么晚了，还在忙吗？\n我陪你专注一会儿。到点了，就一起休息。",true);
            UpdateLayout();chat.UpdateLayout();bubble.UpdateLayout();
            Display(0,0);
            Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
            UiPreview.Scene(this,chat,bubble);MotionSheet();
            chat.DemoTest();
            bubble.Say(new string('长',1200),true);bubble.UpdateLayout();
            if(bubble.Top<a.Top-2||bubble.ActualHeight>370)throw new Exception("long reply");
            Fold();if(Math.Abs(Top-top)>2)throw new Exception("return position");
            Left=left;
            Top=a.Top;OpenChat();bubble.Say(new string('x',700),true);bubble.UpdateLayout();
            if(bubble.Top<a.Top-2||bubble.Left+bubble.Width>a.Right+2||bubble.Top+bubble.ActualHeight>Top+15)throw new Exception("upper edge");
            Fold();
            MakeTray();SetThrough(true);if(!through)throw new Exception("click through");
            ShowPet();if(through)throw new Exception("restore");
            ChangeCare(true);if(p.Hourly)throw new Exception("hour sync");ChangeCare(true);
            ChangeCare(false);if(p.Care)throw new Exception("care sync");ChangeCare(false);
            ChangeTop();if(p.Topmost||topMenu.IsChecked)throw new Exception("topmost sync");ChangeTop();
            SettingsTests();
            quietTray.PerformClick();if(!quiet||ReadyForCare(600000))throw new Exception("quiet");
            quietTray.PerformClick();
            randomTray.PerformClick();
            if(autoMenu.IsChecked||p.Auto)throw new Exception("Random tray sync");
            autoMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(!randomTray.Checked||!p.Auto)throw new Exception("Random menu sync");
            ToggleGlance();if(!observeTray.Checked||!p.Observe)throw new Exception("Observation sync");
            ToggleInvites();if(!p.Invite)throw new Exception("Glance invites");
            UiPreview.Tray(tray.ContextMenuStrip);
            tray.Visible=false;tray.Dispose();tray=null;
            ContextMenu.IsOpen=true;ContextMenu.UpdateLayout();
            Dispatcher.Invoke(new Action(()=>{}),DispatcherPriority.ApplicationIdle);
            UiPreview.Menu(ContextMenu);

            ContextMenu.IsOpen=false;
            ShowActions();palette.Test();
            if(Command("小德，给我比个心吧")==null||row!=13)throw new Exception("Local motion");
            SetRow(0,0);ReplyMotion(Trick.Find("认真工作"));Update();
            if(row!=7||chatBusy)throw new Exception("Work vs thinking");
        }
        void SizePet(double w) {
            p.Size=w;Width=w;Height=w*208.0/192.0;
        }
        void Place() {
            if(!double.IsNaN(p.Left)&&!double.IsNaN(p.Top)){Left=p.Left;Top=p.Top;}
            Clamp();
        }
        Matrix FromDevice() {
            var ps=PresentationSource.FromVisual(this);
            return ps==null?Matrix.Identity:ps.CompositionTarget.TransformFromDevice;
        }
        void Clamp() {
            var ps=PresentationSource.FromVisual(this);
            Matrix from=FromDevice();
            Matrix to=ps==null?Matrix.Identity:ps.CompositionTarget.TransformToDevice;
            var physical=to.Transform(new Point(Left+Width/2,Top+Height/2));
            var area=Forms.Screen.FromPoint(new Drawing.Point((int)physical.X,(int)physical.Y)).WorkingArea;
            Point tl=from.Transform(new Point(area.Left,area.Top)); Point br=from.Transform(new Point(area.Right,area.Bottom));
            Left=Math.Max(tl.X,Math.Min(Left,br.X-Width)); Top=Math.Max(tl.Y,Math.Min(Top,br.Y-Height));
        }
        void SavePos(){if(Program.Demo)return;p.Left=chatting?homeX:Left;p.Top=chatting?homeY:Top;p.Save();}
        void SetRow(int r,long duration) {
            long now=clock.ElapsedMilliseconds;
            autoPlaying=false;manualMove=false;accents.Set(0,0);
            if(row!=r || duration>0){row=r;rowStart=now;previousRow=-1;}
            until=duration>0?now+duration:0;
        }
        void Act(int r,long duration){if(dragging)return;walking=false;lookCurrent=-1;SetRow(r,duration);nextAuto=clock.ElapsedMilliseconds+Interval(22000,45000);}
        void ChatState(int state){chatBusy=state==7;if(chatBusy){walking=false;SetRow(7,0);}else if(state==6)Act(6,1300);else if(state==5)Act(5,1600);else SetRow(0,0);}
        bool chatting,quiet,locked,through,resting,leveling;
        double homeX,homeY;
        readonly RotateTransform tilt=new RotateTransform();
        readonly TextBlock badge=Ui.Text("",11,Ui.Gold);
        readonly Border badgeBox=new Border();
        long lastMotion,lastTouch=-20000,lastStroke,nextBlink=8000,lastStatus,lastMove,stillSince;
        Point stroke;
        double strokes;
        Drawing.Point seen;
        int lastMood=-1;
        MenuItem quietMenu;
        Forms.ToolStripMenuItem throughTray;
        void BuildScene(){
            var scene=new Grid();scene.Children.Add(sprite);scene.Children.Add(accents);
            sprite.RenderTransformOrigin=new Point(.5,.8);sprite.RenderTransform=tilt;
            badge.Margin=new Thickness(9,3,9,4);badgeBox.Child=badge;
            badgeBox.Background=Ui.Bg;badgeBox.CornerRadius=new CornerRadius(10);
            badgeBox.VerticalAlignment=VerticalAlignment.Bottom;badgeBox.HorizontalAlignment=HorizontalAlignment.Center;
            badgeBox.Visibility=Visibility.Collapsed;badgeBox.IsHitTestVisible=false;scene.Children.Add(badgeBox);
            Content=scene;
            MouseWheel+=(s,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.Control)return;
                ResizePet(Anchor.Fit(Width+Math.Sign(e.Delta)*12,100,360));e.Handled=true;
            };
            ContextMenu.Opened+=(s,e)=>{walking=false;resting=false;};
            IsVisibleChanged+=(s,e)=>{if(IsVisible)tick.Start();else tick.Stop();};
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=ScreenChanged;
        }
        void ScreenChanged(object sender,EventArgs e){
            Dispatcher.BeginInvoke(new Action(()=>{if(!exiting){Clamp();if(chatting)Reserve();}}));
        }
        void ResizePet(double w){
            if(pressed)return;
            if(chatting){Left=homeX;Top=homeY;}
            Left+=(Width-w)/2;Top+=Height-w*208/192;SizePet(w);Clamp();
            if(chatting){homeX=Left;homeY=Top;Reserve();}SavePos();
        }
        void Reserve(){
            var area=Anchor.Area(this);
            Top=Anchor.Fit(Top,area.Top+Math.Min(312,Math.Max(0,area.Height-Height-162)),area.Bottom-Height-151);
            Clamp();bubble.Limit();
        }
        bool SupplementOpen {get{return hub!=null;}}
        void EnsureChat(){
            if(chat==null)chat=new ChatWindow(this,bubble,ChatState,OpenTools,Fold,Command,ShowActions,ReplyMotion,Program.Demo);
        }
        void ShowBook(int page=0){
            if(chatBusy){ShowBubble("等我把这句说完，再翻记忆本吧。");return;}
            if(!IsVisible)ShowPet();
            OpenSettings(4,page);
        }
        string PreferencesHint {get{return chat!=null?chat.Hints:Program.Demo?"":MemoryStore.ReadHints();}}
        void OpenChat(){
            AbortPhoto();
            if(through)SetThrough(false);
            if(!IsVisible)ShowPet();
            walking=resting=false;
            if(!chatting){homeX=Left;homeY=Top;chatting=true;Reserve();}
            EnsureChat();
            if(pendingGreeting!=null){chat.Hear(pendingGreeting);pendingGreeting=null;}
            
            chat.Open();if(!chatBusy)Act(6,1100);
        }
        void Fold(){
            if(!chatting)return;
            hushUntil=clock.ElapsedMilliseconds+60000;chatting=false;chat.Fold();bubble.Conceal();Left=homeX;Top=homeY;Clamp();
            if(!chatBusy)SetRow(0,0);
        }
        string Command(string prompt){
            string motionReply=PerformCommand(prompt);if(motionReply!=null)return motionReply;
            if(!prompt.StartsWith("/"))return null;
            var parts=prompt.Split(new[]{' ','　','\t'},3,StringSplitOptions.RemoveEmptyEntries);
            int m=0;if(parts.Length>1&&!Int32.TryParse(parts[1],out m))return null;
            switch(parts[0]){
                case "/时间":return DateTime.Now.ToString("M 月 d 日  HH:mm");
                case "/专注":case "/休息":
                    return toolsWindow.Start(parts[0].Substring(1),parts.Length>1?m:(parts[0]=="/专注"?toolsWindow.DefaultFocus:toolsWindow.DefaultBreak));
                case "/提醒":if(parts.Length==3)return toolsWindow.Add(parts[2],m);break;
            }
            return null;
        }
        void SetThrough(bool on){
            if(on){Fold();walking=false;}
            var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int flags=GetWindowLong(handle,-20);
            SetWindowLong(handle,-20,on?flags|32:flags&~32);
            through=(GetWindowLong(handle,-20)&32)!=0;
            throughTray.Checked=through;throughTray.Text=through?"鼠标穿透     ●  开启":"鼠标穿透     ○  关闭";
            if(through)ShowBubble("鼠标已穿透。双击托盘里的小德即可恢复。");
        }
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        void Stroke(MouseEventArgs e){
            if(pressed||chatBusy||quiet||through)return;
            long now=clock.ElapsedMilliseconds;
            var pt=e.GetPosition(this);
            if(pt.Y>Height*.44||now-lastStroke>400){strokes=0;}
            else strokes+=Math.Min(24,(pt-stroke).Length);
            stroke=pt;lastStroke=now;
            if(strokes>Width*.85&&now-lastTouch>4500){
                lastTouch=now;strokes=0;MoveSet(13);
                ShowBubble(rng.Next(2)==0?"再摸一下？":"耳朵也要休息一下。");
            }
        }
        void Lean(double angle,int ms){
            tilt.BeginAnimation(RotateTransform.AngleProperty,new System.Windows.Media.Animation.DoubleAnimation(angle,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new System.Windows.Media.Animation.QuadraticEase()});
        }
        void Settle(){
            Lean(0,210);Clamp();
            if(chatting){homeX=Left;homeY=Top;Reserve();}
            SavePos();if(!quiet&&!chatBusy&&photo==null)MoveSet(16);else SetRow(0,0);
        }
        void Life(long now){
            if(now-lastStatus>500){
                if(pendingCycle!=null&&!chatBusy&&photo==null&&!bubble.IsVisible){var pending=pendingCycle;pendingCycle=null;pending();}
                CheckCare(now);CheckGlance(now);
                lastStatus=now;
                string label=toolsWindow==null?"":toolsWindow.Countdown;
                badgeBox.Visibility=label==""?Visibility.Collapsed:Visibility.Visible;
                badge.Text=label==""?"":(toolsWindow.FocusedNow?"◷  ":"Ⅱ  ")+label;
                if(tray!=null)tray.Text="小德桌宠  "+label+(through?"  ·  双击恢复交互":"");
            }
            var current=Forms.Cursor.Position;
            if(current!=seen)lastMotion=now;
            if(current!=seen||pressed||chatting||Browsing||ContextMenu.IsOpen){
                seen=current;stillSince=now;
                if(resting){nextAuto=now+15000;nextBlink=now+2600;nextWalk=now+25000;}
                resting=false;
            }
            else if(p.Auto&&now-stillSince>90000&&!quiet&&!chatBusy&&!walking&&until==0)resting=true;
            if(dragging&&now-lastMove>125&&Math.Abs(tilt.Angle)>.5&&!leveling){Lean(0,130);leveling=true;}
            int interval=dragging||walking?16:resting?140:quiet&&!chatBusy&&until==0?68:!p.Smooth?42:20;
            if(tick.Interval.TotalMilliseconds!=interval)tick.Interval=TimeSpan.FromMilliseconds(interval);
        }
        void Idle(long now){
            if(resting){Display(0,18);return;}
            if(quiet){Display(0,0);return;}
            // Stretch the open-eyed part of each idle cycle, keep the original blink speed.
            if(now>=nextBlink){
                long elapsed=now-nextBlink;
                if(elapsed<820){Display(0,12+(int)(elapsed*24/820));return;}
                nextBlink=now+rng.Next(3000,7800);
            }
            int phase=(int)(now/115%22);
            Display(0,phase<=11?phase:22-phase);
        }

        void OpenTools(){toolsWindow.Topmost=Topmost;toolsWindow.Open();}
        void ShowBubble(string message){if(IsVisible&&bubble!=null)bubble.Say(message);}
        void CycleDone(string message,bool workDone){
            Notify(message);
            if(chatBusy||photo!=null||!IsVisible){
                pendingCycle=()=>PresentCycle(message,workDone);return;
            }
            PresentCycle(message,workDone);
        }
        Action pendingCycle;
        void PresentCycle(string message,bool workDone){
            if(toolsWindow.Countdown!="")return;
            string kind=workDone?"休息":"专注";
            bubble.Say(message,chatting,false,"小德 · 计时",false,false,workDone?"开始休息":"再来一轮",()=>{
                string line=toolsWindow.Start(kind,workDone?toolsWindow.DefaultBreak:toolsWindow.DefaultFocus);
                bubble.Say(line,chatting);
            });
        }
        void Notify(string message){hushUntil=clock.ElapsedMilliseconds+90000;ShowBubble(message);if(tray!=null){tray.BalloonTipTitle="小德提醒你";tray.BalloonTipText=message.Length>120?message.Substring(0,120)+"…":message;tray.ShowBalloonTip(3500);}if(!chatBusy)Act(3,1000);}
        bool StartupEnabled(){try{using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&k.GetValue("XiaodeDesktopPet")!=null;}catch{return false;}}
        void ToggleStartup(){if(Program.Demo)return;bool enable=!StartupEnabled();try{using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){if(enable)k.SetValue("XiaodeDesktopPet","\""+Assembly.GetExecutingAssembly().Location+"\"");else k.DeleteValue("XiaodeDesktopPet",false);}}catch{MessageBox.Show(hub,"开机启动设置失败。");}}
        void Update() {
            if(!IsVisible||bubble==null)return;
            long now=clock.ElapsedMilliseconds;Life(now);
            if(dragging){if(now-lastMove>260)RenderRow(6,now);else RenderRow(dragRow,now);return;}
            if(manualMove&&until>now){RenderRow(row,now);return;}
            if(photo!=null){if(until>0&&now>=until)SetRow(0,0);RenderRow(row,now);return;}
            if(chatBusy){if(row!=7)SetRow(7,0);RenderRow(7,now);return;}
            if(walking){
                var cp0=Forms.Cursor.Position;var lc=PointFromScreen(new Point(cp0.X,cp0.Y));
                if(now>=walkEnd||Math.Abs(lc.X-Width/2)<Width && Math.Abs(lc.Y-Height/2)<Height){
                    walking=false;Clamp();SavePos();SetRow(0,0);nextWalk=now+Interval(30000,60000);
                }else{
                    double t=(double)(now-walkStart)/(walkEnd-walkStart);t=t*t*(3-2*t);Left=walkOrigin+(walkTarget-walkOrigin)*t;RenderRow(walkTarget>walkOrigin?1:2,now);return;
                }
            }
            if(until>0&&now>=until)SetRow(0,0);
            if(until>0){RenderRow(row,now);return;}
            if(Browsing){Idle(now);return;}
            var cp=Forms.Cursor.Position;
            Point local=PointFromScreen(new Point(cp.X,cp.Y));
            double dx=local.X-Width/2,dy=local.Y-Height*.43;
            double distance=Math.Sqrt(dx*dx+dy*dy);
            if(p.Follow&&!resting&&!quiet&&!through&&now-lastMotion<3800 && distance>28 && distance<Math.Max(Width*2.5,350)) {
                double angle=(Math.Atan2(dx,-dy)*180.0/Math.PI+360)%360;
                int dir=((int)Math.Round(angle/360*96))%96;
                if(lookCurrent<0)lookCurrent=dir;
                else{int d=(dir-lookCurrent+144)%96-48;lookCurrent=(lookCurrent+Math.Max(-4,Math.Min(4,d))+96)%96;}
                Display(9,lookCurrent);return;
            }
            lookCurrent=-1;
            if(p.Wander&&!SupplementOpen&&!through&&!locked&&!chatting&&!resting&&!quiet&&!pressed&&!ContextMenu.IsOpen&&!toolsWindow.FocusedNow&&now>=nextWalk&&distance>Width*3){
                nextWalk=now+Interval(30000,60000);
                walkOrigin=Left;walkTarget=Left+(rng.Next(2)==0?-1:1)*rng.Next(65,145);
                var ps=PresentationSource.FromVisual(this);Matrix to=ps==null?Matrix.Identity:ps.CompositionTarget.TransformToDevice;var center=to.Transform(new Point(Left+Width/2,Top+Height/2));
                var area=Forms.Screen.FromPoint(new Drawing.Point((int)center.X,(int)center.Y)).WorkingArea;var from=FromDevice();
                var a=from.Transform(new Point(area.Left,area.Top));var b=from.Transform(new Point(area.Right,area.Bottom));
                walkTarget=Math.Max(a.X,Math.Min(walkTarget,b.X-Width));if(Math.Abs(walkTarget-walkOrigin)<30)walkTarget=Math.Max(a.X,Math.Min(walkOrigin+(walkOrigin>a.X+100?-100:100),b.X-Width));walkStart=now;walkEnd=now+1600;
                walking=true;SetRow(walkTarget>walkOrigin?1:2,0);return;
            }
            if(p.Auto&&!SupplementOpen&&!quiet&&!resting&&!pressed&&!ContextMenu.IsOpen&&now>=nextAuto){
                int hour=DateTime.Now.Hour;
                int[] moods=chatting?new[]{6,8,15,11}:toolsWindow.FocusedNow?new[]{7,8,11,15}:(hour>=23||hour<6)?new[]{6,8,11,12,12,12,13,16}:new[]{3,4,6,7,8,11,12,13,14,15,16};
                int pick;do{pick=moods[rng.Next(moods.Length)];}while(pick==lastMood);
                lastMood=pick;if(pick>=11)MoveSet(pick);else Act(pick,pick==3?840:pick==4?790:pick==7?3800:2100);autoPlaying=true;RenderRow(row,now);return;
            }
            Idle(now);
        }
        void RenderRow(int r,long now) {
            if(r>=11){RenderMove(r,Anchor.Fit((now-rowStart)/(double)Track(r).Duration,0,1));return;}
            int count=Atlas.Counts[r]*Atlas.Factor; double interval=(r==0?220:(r==4?155:(r==3?205:125)))/(double)Atlas.Factor;
            int frame=(int)(Math.Max(0,now-rowStart)/interval);
            if(r==4)frame=Math.Min(count-1,frame);else frame%=count;
            Display(r,frame);
        }
        void SwitchAtlas(){
            try{
                atlas.Swap(!p.Smooth);p.Smooth=!p.Smooth;previousRow=-1;Display(0,0);
                if(palette!=null)palette.RefreshFrames();if(hub!=null)hub.RefreshArt();Persist();
            }catch{MessageBox.Show("无法切换图集，请检查可用内存。");}
        }
        void Display(int r,int frame) {
            if(previousRow==r&&previousFrame==frame)return;
            sprite.Source=atlas.Frame(r,frame);
            previousRow=r;previousFrame=frame;
        }
        void OnDown(object sender,MouseButtonEventArgs e) {
            if(e.ChangedButton!=MouseButton.Left)return;
            if(Keyboard.Modifiers==ModifierKeys.Shift){ShowActions();e.Handled=true;return;}
            walking=resting=false;pressed=true;dragging=false;pressScreen=Forms.Cursor.Position;lastDrag=pressScreen;
            pressLeft=Left;pressTop=Top;CaptureMouse();e.Handled=true;
        }
        void OnMove(object sender,MouseEventArgs e) {
            if(!pressed){Stroke(e);return;}
            if(locked||e.LeftButton!=MouseButtonState.Pressed)return;
            var cp=Forms.Cursor.Position;
            int dx=cp.X-pressScreen.X,dy=cp.Y-pressScreen.Y;
            if(!dragging && Math.Abs(dx)+Math.Abs(dy)<8)return;
            lastMove=clock.ElapsedMilliseconds;leveling=false;
            if(!dragging){dragging=true;if(!chatting)bubble.Conceal();dragRow=dx<0?2:1;SetRow(dx<0?2:1,0);}
            if(Math.Abs(cp.X-lastDrag.X)>1) {
                Lean(Anchor.Fit((lastDrag.X-cp.X)*.48,-8,8),95);
                int d=cp.X<lastDrag.X?2:1;
                if(d!=dragRow){dragRow=d;rowStart=clock.ElapsedMilliseconds;}
            }
            var delta=FromDevice().Transform(new Vector(dx,dy));
            Left=pressLeft+delta.X;Top=pressTop+delta.Y;lastDrag=cp;
            e.Handled=true;
        }
        void OnUp(object sender,MouseButtonEventArgs e) {
            if(!pressed)return;
            bool moved=dragging;pressed=false;dragging=false;ReleaseMouseCapture();
            if(moved){Settle();}else{
                long now=clock.ElapsedMilliseconds;
                if(now-lastClick<420){var surprise=Surprise();Perform(surprise);ShowBubble(surprise.Reply);lastClick=-10000;}else{Act(3,900);ShowBubble(new[]{"我在呢。","嗯？叫我吗？","今天也一起吧。","我在听。"}[rng.Next(4)]);lastClick=now;}
            }e.Handled=true;
        }

        MenuItem Item(string label,Action action) {
            var m=new MenuItem{Header=label};m.Click+=(s,e)=>action();return m;
        }
        readonly Glance glance=new Glance(new Random());
        
        Forms.ToolStripMenuItem randomTray,observeTray;
        bool autoPlaying;
        void SyncControls(){
            autoMenu.IsChecked=p.Auto;
            autoMenu.InputGestureText=p.Auto?"开启":"关闭";

            SyncPhoto();
            if(randomTray==null)return;
            randomTray.Text="随机动作     "+(p.Auto?"●  开启":"○  关闭");
            observeTray.Text="屏幕吐槽     "+(p.Observe?"●  开启":"○  关闭");
            randomTray.Checked=p.Auto;observeTray.Checked=p.Observe;

        }
        void ToggleRandom(){
            p.Auto=!p.Auto;resting=false;nextAuto=clock.ElapsedMilliseconds+rng.Next(6000,13000);
            if(autoPlaying){SetRow(0,0);autoPlaying=false;}
            SyncControls();if(!Program.Demo)p.Save();
        }
        void ToggleGlance(){
            if(!p.Observe&&!Program.Demo){
                var answer=MessageBox.Show((Window)hub??this,"允许小德偶尔根据前台应用搭话吗？\n\n只在本机识别应用名。常见浏览器还会短暂读取当前窗口标题来匹配关键词。自动观察不截图、不保存标题、不上传。另选「截图吐槽」时会先预览，由你确认后才发送。\n\n每小时最多主动搭话 3 次。开启状态会保留，随时可在设置或托盘菜单关闭。","小德 · 屏幕吐槽",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No);
                if(answer!=MessageBoxResult.Yes){SyncControls();return;}
            }
            p.Observe=!p.Observe;glance.Reset(clock.ElapsedMilliseconds);
            SyncControls();if(!Program.Demo)p.Save();
        }
        void CheckGlance(long now){
            if(SupplementOpen||!p.Observe||Program.Demo||toolsWindow==null||photo!=null)return;
            if((care.Cooling(DateTime.UtcNow)||care.Reserve(DateTime.Now)||now<hushUntil||toolsWindow.DueSoon))return;
            bool ready=!Browsing&&!quiet&&!chatting&&!chatBusy&&!toolsWindow.FocusedNow&&!toolsWindow.IsActive&&
                !pressed&&!walking&&until==0&&!bubble.IsVisible&&!ContextMenu.IsOpen&&
                (tray==null||!tray.ContextMenuStrip.Visible)&&!IsMouseOver;
            string line=glance.Poll(now,ready,()=>Glance.Current(p.Invite));
            if(line==null)return;
            care.MarkAmbient(DateTime.UtcNow);p.Save();
            resting=false;stillSince=now;
            bool inviting=glance.LastTopic=="invite";
            if(p.Auto){var mood=inviting?Trick.Find("等待"):Trick.LocalMood(line);Act(mood.Id,mood.Duration);autoPlaying=true;}
            var app=Glance.LastApp;
            Action ignore=()=>{
                try{ObservationRules.IgnoreApp(app);bubble.Say("好，以后在这个应用里就不打扰你了。");}
                catch{bubble.Say("暂时没能保存，可以去屏幕观察里检查忽略列表。");}
            };
            if(String.IsNullOrWhiteSpace(app))ignore=null;
            if(inviting)bubble.Say(line+"点相机，5 秒后截图给你确认。",false,false,"小德 · 看图邀请",true,false,"忽略此应用",ignore);
            else{
                if(PreferencesHint.Contains("tea")&&DateTime.Now.Hour<18&&rng.Next(3)==0)line+=" 要不要顺便泡杯茶？";
                bubble.Say(line,false,false,"小德 · 本机观察",true,false,"忽略此应用",ignore);
            }
        }
        sealed class TrayStyle:Forms.ToolStripProfessionalRenderer{
            public TrayStyle(){RoundedEdges=false;}
            protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e){
                e.Graphics.Clear(Drawing.Color.FromArgb(25,29,44));
            }
            protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e){
                if(e.Item.Selected)using(var brush=new Drawing.SolidBrush(Drawing.Color.FromArgb(54,68,102)))
                    e.Graphics.FillRectangle(brush,3,1,e.Item.Width-6,e.Item.Height-2);
            }
            protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e){
                using(var pen=new Drawing.Pen(Drawing.Color.FromArgb(65,73,97)))
                    e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            }
            protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e){
                var item=e.Item as Forms.ToolStripMenuItem;
                e.TextColor=item!=null&&item.Checked?Drawing.Color.FromArgb(255,211,139):Drawing.Color.FromArgb(233,238,255);
                base.OnRenderItemText(e);
            }
        }
        static Separator Divider(){
            return new Separator{Height=1,Margin=new Thickness(10,5,10,5),Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'><Border Background='#363D56'/></ControlTemplate>")};
        }
        ContextMenu CreateMenu(){
            var menu=new ContextMenu{Background=Ui.Bg,Foreground=Ui.Fore,BorderBrush=Ui.Line,
                Padding=new Thickness(6),FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=13};
            menu.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
              @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>
                  <Border Background='#191D2C' CornerRadius='12' Padding='6' BorderThickness='1' BorderBrush='#414961'>
                    <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled' CanContentScroll='False'>
                      <ItemsPresenter/>
                    </ScrollViewer>
                  </Border>
                </ControlTemplate>");
            var style=(Style)System.Windows.Markup.XamlReader.Parse(
             @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='MenuItem'>
               <Setter Property='Foreground' Value='#E9EEFF'/>
               <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
                 <Border Name='face' Background='Transparent' CornerRadius='7' Padding='9,7'>
                   <Grid>
                    <Grid.ColumnDefinitions><ColumnDefinition Width='*' MinWidth='146'/><ColumnDefinition Width='Auto' MinWidth='46'/></Grid.ColumnDefinitions>
                    <ContentPresenter ContentSource='Header' VerticalAlignment='Center'/>
                    <TextBlock Name='arrow' Grid.Column='1' HorizontalAlignment='Right' Text='{TemplateBinding InputGestureText}' FontSize='12' Foreground='#B1BAD5' VerticalAlignment='Center'/>
                    <Popup Name='PART_Popup' Placement='Right' AllowsTransparency='True' IsOpen='{Binding IsSubmenuOpen,RelativeSource={RelativeSource TemplatedParent}}' PopupAnimation='Fade'>
                     <Border Background='#191D2C' BorderBrush='#414961' BorderThickness='1' Padding='5' CornerRadius='10'><ItemsPresenter/></Border>
                    </Popup>
                   </Grid>
                 </Border>
                 <ControlTemplate.Triggers>
                  <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='face' Property='Background' Value='#364466'/></Trigger>
                  <Trigger Property='IsCheckable' Value='True'><Setter TargetName='arrow' Property='Text' Value='○  关闭'/></Trigger>
                  <Trigger Property='IsChecked' Value='True'><Setter TargetName='arrow' Property='Foreground' Value='#FFD38B'/><Setter TargetName='arrow' Property='Text' Value='●  开启'/></Trigger>
                  <Trigger Property='HasItems' Value='True'><Setter TargetName='arrow' Property='Text' Value='  › '/></Trigger>
                 </ControlTemplate.Triggers>
               </ControlTemplate></Setter.Value></Setter>
             </Style>");
            menu.Resources[typeof(MenuItem)]=style;
            var actions=Item("动作面板",()=>Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(ShowActions)));
            actions.InputGestureText="Ctrl + M";actions.Foreground=Ui.Gold;actions.ToolTip="也可按住 Shift 点击小德";menu.Items.Add(actions);
            var open=Item("和小德聊天",OpenChat);open.InputGestureText="中键";menu.Items.Add(open);
            var tools=Item("日常工具",OpenTools);tools.InputGestureText="Ctrl + T";menu.Items.Add(tools);
            photoMenu=Item("截图吐槽",LookPicture);menu.Items.Add(photoMenu);
            menu.Items.Add(Divider());
            autoMenu=Item("随机动作",ToggleRandom);autoMenu.IsCheckable=true;menu.Items.Add(autoMenu);
            quietMenu=Item("安静陪伴",ChangeQuiet);quietMenu.IsCheckable=true;menu.Items.Add(quietMenu);
            topMenu=Item("始终置顶",ChangeTop);topMenu.IsCheckable=true;topMenu.IsChecked=p.Topmost;menu.Items.Add(topMenu);
            SyncCare();SyncControls();
            menu.Items.Add(Divider());
            var settings=Item("设置",()=>Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>OpenSettings())));
            settings.InputGestureText="Ctrl + ,";settings.Foreground=Ui.Gold;menu.Items.Add(settings);
            menu.Items.Add(Item("隐藏至托盘",HidePet));menu.Items.Add(Item("退出小德",Exit));
            return menu;
        }
        Drawing.Icon petIcon;
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        void MakeTray(){
            tray=new Forms.NotifyIcon{Text="小德桌宠",Visible=true};
            try {
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(atlas.Neutral));
                using(var ms=new MemoryStream()){
                    encoder.Save(ms);ms.Position=0;
                    using(var original=new Drawing.Bitmap(ms))
                    using(var scaled=new Drawing.Bitmap(original,new Drawing.Size(32,35))){
                        IntPtr h=scaled.GetHicon();
                        using(var tmp=Drawing.Icon.FromHandle(h)) petIcon=(Drawing.Icon)tmp.Clone();
                        DestroyIcon(h);
                    }
                }
                tray.Icon=petIcon;
            }catch{tray.Icon=Drawing.SystemIcons.Application;}
            var items=new Forms.ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=false,Renderer=new TrayStyle(),
                BackColor=Drawing.Color.FromArgb(25,29,44),ForeColor=Drawing.Color.White,Padding=new Forms.Padding(5)};
            randomTray=new Forms.ToolStripMenuItem("随机动作",null,(s,e)=>ToggleRandom());
            observeTray=new Forms.ToolStripMenuItem("屏幕吐槽",null,(s,e)=>ToggleGlance());
            photoTray=new Forms.ToolStripMenuItem("截图吐槽",null,(s,e)=>LookPicture());
            quietTray=new Forms.ToolStripMenuItem("安静陪伴",null,(s,e)=>ChangeQuiet());
            throughTray=new Forms.ToolStripMenuItem("鼠标穿透     ○  关闭",null,(s,e)=>SetThrough(!through));
            items.Items.Add("动作面板",null,(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(ShowActions)));
            items.Items.Add("和小德聊天",null,(s,e)=>OpenChat());items.Items.Add("日常工具",null,(s,e)=>OpenTools());
            items.Items.Add(photoTray);items.Items.Add(randomTray);items.Items.Add(observeTray);items.Items.Add(quietTray);items.Items.Add(throughTray);
            items.Items.Add("设置",null,(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>OpenSettings())));
            var visible=items.Items.Add("隐藏小德",null,(s,e)=>{if(IsVisible)HidePet();else ShowPet();});
            items.Items.Add("退出小德",null,(s,e)=>Exit());
            items.Opening+=(s,e)=>{if(hub!=null){e.Cancel=true;hub.Activate();return;}visible.Text=IsVisible?"隐藏小德":"显示小德";};
            SyncCare();SyncControls();
            foreach(Forms.ToolStripItem entry in items.Items)entry.Padding=new Forms.Padding(9,5,9,5);
            tray.ContextMenuStrip=items;tray.DoubleClick+=(s,e)=>{if(hub!=null)hub.Activate();else ShowPet();};
        }
        void ShowPet(){if(through)SetThrough(false);if(!IsVisible){Show();Clamp();}if(bubble!=null&&!chatting)bubble.Conceal();Act(3,950);}
        void HidePet(){if(Browsing)palette.Dismiss();AbortPhoto();Fold();SavePos();if(bubble!=null)bubble.Conceal();Hide();}
        void Exit(){exiting=true;AbortPhoto();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=ScreenChanged;SavePos();if(chat!=null)chat.Shutdown();if(toolsWindow!=null)toolsWindow.Shutdown();if(bubble!=null)bubble.Hide();Close();if(petIcon!=null)petIcon.Dispose();Application.Current.Shutdown();}
    }
}
