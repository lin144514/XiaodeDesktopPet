using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace Xiaode {
    static class Anchor {
        public static Rect Area(Window pet){
            var source=PresentationSource.FromVisual(pet);
            if(source==null)return SystemParameters.WorkArea;
            var to=source.CompositionTarget.TransformToDevice;
            var from=source.CompositionTarget.TransformFromDevice;
            var center=to.Transform(new Point(pet.Left+pet.Width/2,pet.Top+pet.Height/2));
            var area=Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X,(int)center.Y)).WorkingArea;
            return new Rect(from.Transform(new Point(area.Left,area.Top)),from.Transform(new Point(area.Right,area.Bottom)));
        }
        public static double Fit(double value,double low,double high){return Math.Max(low,Math.Min(value,high));}
        public static void Align(Window panel,Window pet,bool above){
            var a=Area(pet);
            panel.Left=Fit(pet.Left+(pet.Width-panel.Width)/2,a.Left,a.Right-panel.Width);
            panel.Top=Fit(above?pet.Top-panel.ActualHeight+9:pet.Top+pet.Height-9,a.Top,a.Bottom-panel.ActualHeight);
        }
    }

    sealed class PopupBubble : Window {
        readonly Window pet;
        readonly TextBox body;
        readonly TextBlock title;
        readonly Button pin,copy,talk,camera,quick;
        Action quickAction;
        readonly DispatcherTimer timer=new DispatcherTimer(),pulse=new DispatcherTimer();
        readonly Border card;
        bool held,chat,thinking;
        public bool IsCare {get;private set;}
        int phase;

        public PopupBubble(Window owner,Action openChat,Action takePhoto){
            pet=owner;Ui.Float(this,pet,"小德 · 回应");
            var layout=new StackPanel();
            var header=new DockPanel{LastChildFill=false};
            title=Ui.Text("小德",13,Ui.Gold);title.FontWeight=FontWeights.SemiBold;
            title.VerticalAlignment=VerticalAlignment.Center;title.Margin=new Thickness(4,0,0,0);
            header.Children.Add(title);
            var close=Ui.Icon("\uE711","收起气泡",Dismiss);
            pin=Ui.Icon("\uE718","固定气泡，再点取消",()=>{held=!held;SetPin();});
            copy=Ui.Icon("\uE8C8","复制全文",()=>{
                try{Clipboard.SetText(body.Text);title.Text="已复制全文";}catch{title.Text="剪贴板忙，请重试";}
            });
            talk=Ui.Icon("\uE8BD","和小德聊天",openChat);
            camera=Ui.Icon("\uE722","5 秒后截取前台窗口，预览确认后发送",takePhoto);
            quick=Ui.Button("",()=>{var run=quickAction;quickAction=null;if(run!=null)run();});quick.Foreground=Ui.Gold;quick.Padding=new Thickness(3,0,3,0);
            camera.Foreground=Ui.Gold;
            foreach(var b in new[]{close,pin,copy,talk,camera,quick}){
                b.Width=b.Height=25;b.FontSize=12;b.Margin=new Thickness(2,0,0,0);
                DockPanel.SetDock(b,Dock.Right);header.Children.Add(b);
            }
            layout.Children.Add(header);
            body=Ui.Edit("",true);body.IsReadOnly=true;body.IsReadOnlyCaretVisible=false;
            body.FontSize=15;body.BorderThickness=new Thickness(0);body.Padding=new Thickness(0);
            body.Margin=new Thickness(1,8,0,4);body.Background=Brushes.Transparent;
            TextBlock.SetLineHeight(body,24);
            layout.Children.Add(body);
            var root=new Grid();card=Ui.Card(layout,14);root.Children.Add(card);
            var tail=new Border{Width=12,Height=12,Background=Ui.Bg,BorderThickness=new Thickness(0,0,1,1),BorderBrush=Ui.Line,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(45),
                VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,5)};
            root.Children.Add(tail);Content=root;
            Action place=()=>{
                Anchor.Align(this,pet,true);
                tail.RenderTransform=new TransformGroup{Children={new RotateTransform(45),
                    new TranslateTransform(Anchor.Fit(pet.Left+pet.Width/2-Left-Width/2,34-Width/2,Width/2-34),0)}};
                tail.Visibility=Top+ActualHeight>pet.Top+17?Visibility.Hidden:Visibility.Visible;
            };
            SizeChanged+=(s,e)=>place();pet.LocationChanged+=(s,e)=>{if(IsVisible)place();};
            pet.SizeChanged+=(s,e)=>{if(IsVisible)place();};
            timer.Tick+=(s,e)=>{if(!IsMouseOver&&!held&&!thinking&&body.SelectionLength==0)Dismiss();};
            pulse.Interval=TimeSpan.FromMilliseconds(380);
            pulse.Tick+=(s,e)=>{body.Text="让我想想"+new string('·',1+phase++%3);};
            MouseEnter+=(s,e)=>timer.Stop();MouseLeave+=(s,e)=>Restart();
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){Dismiss();e.Handled=true;}};
            Closing+=(s,e)=>{if(!Application.Current.Dispatcher.HasShutdownStarted){e.Cancel=true;Dismiss();}};
        }
        public void Limit(){body.MaxHeight=chat?Anchor.Fit(pet.Top-Anchor.Area(pet).Top-100,44,226):90;}
        void SetPin(){pin.Foreground=held?Ui.Gold:Ui.Muted;pin.Content=held?"\uE77A":"\uE718";Restart();}
        void Restart(){
            timer.Stop();if(!IsVisible||held||thinking||IsMouseOver)return;
            timer.Interval=TimeSpan.FromSeconds(chat?Math.Max(14,Math.Min(90,body.Text.Length*.24)):quickAction!=null?20:IsCare?16:camera.Visibility==Visibility.Visible?12:4);timer.Start();
        }
        public void Say(string message,bool conversation=false,bool busy=false,string label="小德",bool offerPhoto=false,bool care=false,string shortcut=null,Action invoke=null){
            if(String.IsNullOrWhiteSpace(message)||(!conversation&&IsVisible&&chat))return;
            timer.Stop();pulse.Stop();chat=conversation;thinking=busy;IsCare=care;
            quickAction=invoke;quick.Content=shortcut;quick.Width=80;
            quick.Visibility=invoke==null?Visibility.Collapsed:Visibility.Visible;
            talk.Content=care?"接话":"\uE8BD";
            talk.Width=care?48:25;
            talk.FontFamily=care?new FontFamily("Microsoft YaHei UI"):new FontFamily("Segoe MDL2 Assets");
            talk.Background=care?Ui.Accent:Ui.Panel;
            talk.Foreground=care?Ui.Bg:Ui.Fore;
            talk.ToolTip=care?"接着聊  ·  中键也能回复":"和小德聊天";
            if(!chat)held=false;
            title.Text="✦   "+label;
            body.Text=message;body.ScrollToHome();
            camera.Visibility=offerPhoto?Visibility.Visible:Visibility.Collapsed;
            talk.Visibility=conversation?Visibility.Collapsed:Visibility.Visible;
            copy.Visibility=pin.Visibility=conversation&&!busy?Visibility.Visible:Visibility.Collapsed;
            var area=Anchor.Area(pet);
            Width=Math.Min(area.Width,invoke!=null?350:chat?366:care?304:offerPhoto?298:246);
            Limit();
            card.BorderBrush=chat?Ui.Ink("#58648D"):Ui.Line;
            SetPin();Anchor.Align(this,pet,true);
            if(!IsVisible)Show();
            UpdateLayout();Anchor.Align(this,pet,true);Ui.Fade(this,true);
            if(busy)pulse.Start();Restart();
        }
        public void StreamText(string value){
            if(!IsVisible||!thinking||String.IsNullOrEmpty(value))return;
            pulse.Stop();body.Text=value;body.ScrollToEnd();
        }
        void Dismiss(){timer.Stop();pulse.Stop();if(IsVisible)Ui.Fade(this,false,Conceal);}
        public void Conceal(){quickAction=null;IsCare=false;timer.Stop();pulse.Stop();held=false;Hide();}
    }
}



