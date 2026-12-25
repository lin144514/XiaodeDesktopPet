using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Xiaode {
    // Only these local motion ids can cross the text-to-animation boundary.
    sealed class Trick {
        public readonly int Id,Duration,Still;
        public readonly string Name,Cue,Reply;
        public readonly string[] Aliases;
        Trick(int id,string name,int duration,int still,string cue,string reply,params string[] aliases){
            Id=id;Name=name;Duration=duration;Still=still;Cue=cue;Reply=reply;Aliases=aliases;
        }
        public static readonly Trick[] All={
            new Trick(3,"挥手",940,2,"问候","我在这儿。","挥挥手","打招呼","招招手","挥个手","向我挥手"),
            new Trick(4,"跳跃",820,2,"开心","接住我。","跳一下","跳一跳","跳起来","跳一个"),
            new Trick(13,"耳边小心心",2010,0,"喜欢","嗯，收好这颗。","摸摸","比心","比个心","爱心","小心心","摸摸头"),
            new Trick(16,"轻落行礼",1380,0,"感谢","向你致意。","行礼","鞠躬","鞠个躬","敬礼"),
            new Trick(11,"追光巡望",2560,0,"好奇","那边有什么？","追光","左顾右盼","看看四周","四处看看"),
            new Trick(12,"困困点头",3180,0,"犯困","只闭一会儿眼。","打盹","睡觉","点点头","打个盹","打瞌睡"),
            new Trick(14,"星光连跳",1420,0,"庆祝","再来一次！","连跳","跳两下","蹦两下","连续跳跃"),
            new Trick(15,"灵光一现",2100,0,"发现","有主意了。","灵光","想一想"),
            new Trick(7,"认真工作",3600,2,"专注","我陪你一起。","工作","认真一下","敲键盘"),
            new Trick(6,"等你回复",2600,3,"期待","我在听。","等待","等一等","等你"),
            new Trick(8,"检查一下",2400,3,"思考","让我仔细看看。","检查","思考","歪头","歪歪头"),
            new Trick(5,"沮丧的小德",1680,4,"失落","嗯……抱一下就好。","沮丧","委屈","伤心","低头")
        };
        public static readonly string Prompt=BuildPrompt();
        static string BuildPrompt(){
            string s="\n你可以控制小德的表情动作。先自然说出完整台词。根据你的语气和角色性格，在末尾另起一行附加一个动作标签，例如 [[动作:挥手]]。动作名只从以下列表选，括号内为建议情境：";
            foreach(var m in All)s+=m.Name+"("+m.Cue+")、";
            return s+"不适合动作时写 [[动作:静止]]。不要解释或复述格式，不要输出其他指令。";
        }
        public static Trick Find(string s){
            foreach(var t in All)if(s==t.Name||Array.IndexOf(t.Aliases,s)>=0)return t;
            return null;
        }
        static readonly Regex tag=new Regex(@"(?:\[|【){1,2}\s*(?:动作|action|motion)\s*[:：=]\s*(?<name>[^\]\[【】\r\n]{0,64})(?:\]|】){1,2}",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public static string Decode(string answer,out Trick choice){
            Trick first=null;bool found=false;
            string clean=tag.Replace(answer??"",m=>{
                string name=m.Groups["name"].Value.Trim();
                if(!found){first=Find(name);found=first!=null||name=="静止";}
                return "";
            }).Trim();
            clean=Regex.Replace(clean,@"(?i)(?:\[|【){1,2}\s*(动作|action|motion)\s*[:：=][^\r\n\[\]【】]{0,64}$","").Trim();
            choice=found?first:Guess(clean);
            return clean.Length==0?(choice==null?"嗯。":choice.Reply):clean;
        }
        static Trick Guess(string s){
            if(s.Length==0||s.Length>240)return null;
            if(Regex.IsMatch(s,"晚安|困了|打盹|早点睡"))return Find("打盹");
            if(Regex.IsMatch(s,"辛苦了|抱抱|喜欢你|比心"))return Find("比心");
            if(Regex.IsMatch(s,"谢谢|多谢|感谢你"))return Find("行礼");
            if(Regex.IsMatch(s,"恭喜|好耶|太棒了|成功了"))return Find("连跳");
            if(Regex.IsMatch(s,"你好|早安|欢迎回来|再见"))return Find("挥手");
            if(Regex.IsMatch(s,"对不起|抱歉|可惜"))return Find("低头");
            if(Regex.IsMatch(s,"有办法|发现了|原来如此"))return Find("灵光");
            return s.EndsWith("？")?Find("等待"):null;
        }
        public static Trick Local(string text){
            if(text.Length>38)return null;
            string s=text.Trim().TrimEnd('。','！','!','？','?','~','～');
            bool slash=s.StartsWith("/");
            if(slash)s=Regex.Replace(s,@"^/(?:动作\s*)?","").Trim();
            // Whole commands only. Let questions, negative requests and ordinary chat pass.
            else{
                if(text.StartsWith("别")||text.Contains("不要"))return null;
                bool addressed=Regex.IsMatch(s,@"^(小德|请你|请|能不能|给我|帮我|来个|做个|表演|来一个)");
                s=Regex.Replace(s,@"^(?:小德[，, ]*)?(?:请你|请|能不能|可以)?(?:给我|帮我)?(?:来个|做个|做一个|表演一个|表演|来一个)?","").Trim();
                s=Regex.Replace(s,@"(?:给我看)?(?:吧|呀|嘛|啦|好吗|可以吗|吗)?$","").Trim();
                if(!addressed&&!Regex.IsMatch(s,@"^(?:挥手|挥挥手|比个心|比心|鞠个躬|跳两下|蹦两下|打个盹|跳一跳|跳一下|摸摸头?|歪歪头|左顾右盼|连跳|行礼|打盹|跳跃|歪头|招招手|小心心|星光连跳|追光巡望|轻落行礼|耳边小心心|困困点头|灵光一现)(?:一下)?$"))return null;
                if(s.EndsWith("动作"))s=s.Substring(0,s.Length-2).Trim();
                if(Find(s)==null&&s.EndsWith("一下"))s=s.Substring(0,s.Length-2);
            }
            return Find(s);
        }
        public static Trick LocalMood(string line){
            if(Regex.IsMatch(line,"编译|命令|代码|表格|公式|工作|文档|文件|版本号|仓库"))return Find("工作");
            if(Regex.IsMatch(line,"休息|歇会儿|放松|眨眼|歇一下"))return Find("打盹");
            if(Regex.IsMatch(line,"加油|庆祝"))return Find("连跳");
            if(Regex.IsMatch(line,"字幕|视频|巡逻|看看|位置|网页"))return Find("追光");
            return Guess(line)??Find("检查");
        }
        public static void Test(){
            Trick m;
            foreach(var t in All){
                if(Decode("好。 \n[[动作:"+t.Name+"]]",out m)!="好。"||m!=t||Local("/动作 "+t.Name)!=t)
                    throw new Exception("Motion mapping "+t.Name);
            }
            if(Decode("晚安【动作：静止】",out m)!="晚安"||m!=null)throw new Exception("Still");
            if(Decode("好[[动作:退出]][[动作:比心]][[动作:跳跃]]",out m)!="好"||m.Id!=13)throw new Exception("Allowlist");
            if(Decode("好。[[动作:退出]]",out m)!="好。"||m!=null)throw new Exception("Unknown tag");
            if(Decode("嗯。[[动作:轻落",out m)!="嗯。"||m!=null)throw new Exception("Incomplete tag");
            if(Local("小德，给我比个心吧").Id!=13||Local("不要挥手")!=null||Local("怎么画挥手的动作？")!=null||Local("/提醒 5 挥手")!=null)throw new Exception("Local intent");
        }
    }
    sealed class ActionPalette:Window {
        readonly PetWindow pet;
        readonly Atlas atlas;
        readonly Action<Trick> play;
        readonly Random random=new Random();
        readonly TextBlock status;
        readonly Button[] buttons=new Button[Trick.All.Length];
        readonly Image[] poses=new Image[Trick.All.Length];
        readonly AccentLayer[] effects=new AccentLayer[Trick.All.Length];
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly System.Diagnostics.Stopwatch clock=new System.Diagnostics.Stopwatch();
        int hover=-1,selected=-1;
        const string Keys="QWERASDFZXCV";
        public ActionPalette(PetWindow parent,Atlas art,Action<Trick> action){
            pet=parent;atlas=art;play=action;
            Ui.Float(this,parent,"小德 · 动作面板");Width=396;
            var panel=new StackPanel();
            var title=new DockPanel{Margin=new Thickness(4,0,1,6)};
            var close=Ui.Icon("\uE711","收起  ·  Esc",Dismiss);
            close.Background=Brushes.Transparent;close.Foreground=Ui.Muted;
            DockPanel.SetDock(close,Dock.Right);title.Children.Add(close);
            var shuffle=Ui.Button("随机演示",Shuffle,true);
            shuffle.ToolTip="空格  ·  随机演示一次";DockPanel.SetDock(shuffle,Dock.Right);title.Children.Add(shuffle);
            var heading=Ui.Text("动作面板",18);heading.FontWeight=FontWeights.SemiBold;
            heading.VerticalAlignment=VerticalAlignment.Center;title.Children.Add(heading);
            panel.Children.Add(title);
            var grid=new UniformGrid{Rows=3,Columns=4};
            for(int i=0;i<buttons.Length;i++){
                int n=i;var move=Trick.All[i];
                var card=Ui.Button("",()=>Choose(n));buttons[i]=card;
                card.Padding=new Thickness(0);card.Height=93;
                card.ToolTip=move.Name+"   ·   "+Keys[i];
                System.Windows.Automation.AutomationProperties.SetName(card,move.Name);
                var tile=new Grid{Width=76,Height=89};
                var frame=new Grid{Width=55,Height=60,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,0,0)};
                poses[i]=new Image{Stretch=Stretch.Uniform};
                RenderOptions.SetBitmapScalingMode(poses[i],BitmapScalingMode.HighQuality);
                frame.Children.Add(poses[i]);effects[i]=new AccentLayer{IsHitTestVisible=false};frame.Children.Add(effects[i]);
                tile.Children.Add(frame);
                var hot=Ui.Text(Keys[i].ToString(),10,Ui.Muted);hot.FontFamily=new FontFamily("Segoe UI");
                hot.HorizontalAlignment=HorizontalAlignment.Left;hot.VerticalAlignment=VerticalAlignment.Top;
                hot.Margin=new Thickness(4,3,0,0);tile.Children.Add(hot);
                var label=Ui.Text(move.Name,12);label.Margin=new Thickness(0,0,0,5);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.VerticalAlignment=VerticalAlignment.Bottom;
                tile.Children.Add(label);card.Content=tile;grid.Children.Add(card);
                card.MouseEnter+=(s,e)=>StartHover(n);card.MouseLeave+=(s,e)=>{if(hover==n)EndHover();};
                Pose(i,-1);
            }
            panel.Children.Add(grid);
            status=Ui.Text("悬停预览   ·   点击表演   ·   Esc 收起",12,Ui.Muted);
            status.Margin=new Thickness(5,9,0,2);panel.Children.Add(status);
            Content=new Grid{Children={Ui.Card(panel,11)}};
            timer.Interval=TimeSpan.FromMilliseconds(40);
            timer.Tick+=(s,e)=>{if(hover>=0)Pose(hover,clock.ElapsedMilliseconds);};
            PreviewMouseLeftButtonDown+=(s,e)=>{
                DependencyObject current=e.OriginalSource as DependencyObject;
                while(current is Visual&&!(current is Button))current=VisualTreeHelper.GetParent(current);
                if(!(current is Button)){Dismiss();e.Handled=true;}
            };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape||(e.Key==Key.M&&Keyboard.Modifiers==ModifierKeys.Control)){Dismiss();e.Handled=true;return;}
                if(Keyboard.Modifiers!=ModifierKeys.None)return;
                int k=e.Key>=Key.A&&e.Key<=Key.Z?Keys.IndexOf(e.Key.ToString(),StringComparison.Ordinal):-1;
                if(k>=0||e.Key==Key.Space){
                    e.Handled=true;if(!e.IsRepeat){if(k>=0)Choose(k);else Shuffle();}
                }
            };
            Closing+=(s,e)=>{e.Cancel=true;Dismiss();};
            Deactivated+=(s,e)=>{if(IsVisible)Dismiss();};
            IsVisibleChanged+=(s,e)=>{if(!IsVisible)EndHover();};
            SizeChanged+=(s,e)=>Place();
            pet.LocationChanged+=(s,e)=>Place();pet.SizeChanged+=(s,e)=>Place();
        }
        void StartHover(int i){EndHover();hover=i;clock.Restart();timer.Start();}
        void EndHover(){timer.Stop();clock.Stop();if(hover>=0)Pose(hover,-1);hover=-1;}
        void Pose(int i,long ms){
            var move=Trick.All[i];int row=move.Id;int frame;
            if(row>=11){
                double t=ms<0?.44:(ms%(move.Duration+320))/(double)move.Duration;t=Math.Min(1,t);
                PetWindow.PoseAt(row,t,out row,out frame);effects[i].Set(move.Id,t);
            }else{
                int count=Atlas.Counts[row]*Atlas.Factor;
                frame=ms<0?move.Still*Atlas.Factor:(int)(Math.Min(ms%(move.Duration+320),move.Duration-1)*count/move.Duration);
            }
            poses[i].Source=atlas.Frame(row,frame);
        }
        void Choose(int i){
            if(selected>=0)buttons[selected].Background=Ui.Panel;
            selected=i;buttons[i].Background=Ui.Ink("#435887");
            var move=Trick.All[i];status.Text="✦  "+move.Name+"   ·   再点重播    /    空格随机";status.Foreground=Ui.Gold;
            play(move);
        }
        void Shuffle(){int i;do{i=random.Next(buttons.Length);}while(i==selected);Choose(i);}
        void Place(){
            if(!IsVisible)return;
            var a=Anchor.Area(pet);
            double left=pet.Left-a.Left,right=a.Right-pet.Left-pet.Width;
            double x=right>=left?pet.Left+pet.Width-4:pet.Left-Width+4;
            double y=pet.Top+(pet.Height-ActualHeight)/2;
            if(Math.Max(left,right)<Width-6){
                x=pet.Left+(pet.Width-Width)/2;
                y=pet.Top-a.Top>a.Bottom-pet.Top-pet.Height?pet.Top-ActualHeight:pet.Top+pet.Height;
            }
            Left=Anchor.Fit(x,a.Left,a.Right-Width);Top=Anchor.Fit(y,a.Top,a.Bottom-ActualHeight);
        }
        public void Open(){
            Topmost=pet.Topmost;
            Width=Math.Min(396,Anchor.Area(pet).Width);
            if(!IsVisible){
                if(selected>=0)buttons[selected].Background=Ui.Panel;
                selected=-1;status.Text="悬停预览   ·   点击表演   ·   Esc 收起";status.Foreground=Ui.Muted;
                Show();UpdateLayout();Place();Ui.Fade(this,true);
            }
            Activate();Focus();
        }
        public void RefreshFrames(){EndHover();for(int i=0;i<poses.Length;i++)Pose(i,-1);}
        public void Dismiss(){if(IsVisible){EndHover();Hide();}}
        internal void Test(){
            if(!Program.Demo)throw new Exception();
            for(int i=0;i<buttons.Length;i++){
                buttons[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pose(i,350);Pose(i,-1);
                if(!IsVisible||selected!=i||!pet.Showing(Trick.All[i]))throw new Exception("Action switch");
            }
            Shuffle();if(selected==buttons.Length-1)throw new Exception("Shuffle");
            Choose(2);UpdateLayout();var root=(FrameworkElement)Content;root.RenderTransform=Transform.Identity;
            UiPreview.Save(root,"preview-actions.png",(int)Math.Ceiling(root.ActualWidth),(int)Math.Ceiling(root.ActualHeight));
            StartHover(1);if(!timer.IsEnabled)throw new Exception("Hover");
            var source=PresentationSource.FromVisual(this);
            RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,Key.C){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            if(selected!=10||!pet.Showing(Trick.All[10]))throw new Exception("Hotkey");
            RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            if(timer.IsEnabled||IsVisible)throw new Exception("Dismiss");
        }
    }
    sealed partial class PetWindow {
        ActionPalette palette;
        bool manualMove;
        bool Browsing {get{return palette!=null&&palette.IsVisible;}}
        internal static void PoseAt(int id,double t,out int source,out int frame){
            source=sourceRows[id-11];frame=Sample(id-11,t);
        }
        internal bool Showing(Trick t){return row==t.Id&&manualMove;}
        void ShowActions(){
            if(exiting)return;
            if(!IsVisible)ShowPet();
            if(through)SetThrough(false);
            walking=resting=false;
            if(palette==null)palette=new ActionPalette(this,atlas,Perform);
            palette.Open();
        }
        void Perform(Trick move){
            if(move==null||dragging)return;
            Act(move.Id,move.Duration);manualMove=true;
            RenderRow(move.Id,clock.ElapsedMilliseconds);
        }
        void ReplyMotion(Trick move){
            chatBusy=false;
            if(dragging||manualMove&&until>clock.ElapsedMilliseconds)return;
            if(quiet||move==null){SetRow(0,0);return;}
            Act(move.Id,move.Duration);
        }
        int lastFun=-1;
        Trick Surprise(){
            int[] pool={0,1,2,3,4,6,7};
            int pick;do{pick=pool[rng.Next(pool.Length)];}while(pick==lastFun);
            lastFun=pick;return Trick.All[pick];
        }
        string PerformCommand(string text){
            if(text=="/动作"||text=="/动作面板"){
                Dispatcher.BeginInvoke(new Action(ShowActions));return "挑一个吧。";
            }
            Trick t=text=="/随机"||text=="随机动作"||text=="来个随机动作"?Surprise():Trick.Local(text);
            if(t==null)return null;
            Perform(t);return t.Reply;
        }
    }
}

