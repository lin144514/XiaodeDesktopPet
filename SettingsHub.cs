using System.IO;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Xiaode {
    sealed partial class PetWindow {
        SettingsHub hub;
        public void OpenSettings(int section=0,int bookPage=0){
            if(exiting)return;
            if(hub!=null){hub.Activate();return;}
            if(photo!=null)AbortPhoto();
            walking=resting=false;
            hub=new SettingsHub(this,section,bookPage);
            Action after=null;
            try{hub.ShowDialog();after=hub.After;}
            finally{hub=null;}
            if(after!=null&&!exiting)Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,after);
        }
        void Persist(){if(!Program.Demo)p.Save();}
        void ChangeTop(){
            p.Topmost=!p.Topmost;Topmost=p.Topmost;topMenu.IsChecked=p.Topmost;
            if(hub!=null)hub.Topmost=p.Topmost;
            if(toolsWindow!=null)toolsWindow.Topmost=p.Topmost;
            Persist();
        }
        void ReturnHome(){
            if(!IsVisible)ShowPet();
            Fold();var area=Anchor.Area(this);Left=area.Right-Width-24;Top=area.Bottom-Height-20;
            Clamp();SavePos();
        }
        int Interval(int low,int high){
            double f=p.Pace==0?1.75:p.Pace==2?.65:1;
            return (int)(rng.Next(low,high)*f);
        }

        sealed class SettingsHub:Window {
            readonly PetWindow pet;
            readonly Preferences p;
            readonly Button[] nav=new Button[5];
            readonly Image art;
            public void RefreshArt(){art.Source=pet.atlas.Neutral;}
            readonly TextBlock title;
            readonly ContentControl region=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
            readonly string[] sections={"桌面与动作","日常关怀","屏幕观察","模型连接","记忆与备份"};
            readonly TextBlock footer;
            StackPanel list;
            int current;
            ModelEditor model;
            MemoryBook memory;
            int firstBookPage;
            void LockNav(bool busy){foreach(var btn in nav)btn.IsEnabled=!busy;}

            public Action After;
            public SettingsHub(PetWindow owner,int start,int bookPage=0){
                firstBookPage=bookPage;
                pet=owner;p=owner.p;
                Ui.Init(this,"小德  ·  设置",724,666);
                MinWidth=650;MinHeight=Math.Min(478,SystemParameters.WorkArea.Height);
                if(owner.IsVisible)Owner=owner;Topmost=owner.Topmost;
                var layout=new DockPanel();Content=layout;
                var rail=new DockPanel{Width=168,Background=Ui.Ink("#202538")};
                DockPanel.SetDock(rail,Dock.Left);layout.Children.Add(rail);
                var brand=Ui.Text("小德   /   设置",17,Ui.Gold);brand.Margin=new Thickness(22,26,8,19);
                DockPanel.SetDock(brand,Dock.Top);rail.Children.Add(brand);
                var portrait=new StackPanel{Margin=new Thickness(10,0,10,15)};
                art=new Image{Source=pet.atlas.Neutral,Width=72,Height=78};
                portrait.Children.Add(art);
                var name=Ui.Text("小德   ·   V1.0",12,Ui.Muted);name.HorizontalAlignment=HorizontalAlignment.Center;
                portrait.Children.Add(name);DockPanel.SetDock(portrait,Dock.Bottom);rail.Children.Add(portrait);
                var tabs=new StackPanel{Margin=new Thickness(9,0,9,0)};
                rail.Children.Add(tabs);
                for(int i=0;i<sections.Length;i++){
                    int at=i;var b=Ui.Button("",()=>SelectPage(at));b.Height=42;b.Padding=new Thickness(0);
                    var line=new StackPanel{Orientation=Orientation.Horizontal,Width=118};
                    var glyph=new TextBlock{Text=new[]{"\uE7F4","\uE823","\uE7F8","\uE839","\uE8F1"}[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),Width=28,FontSize=15,VerticalAlignment=VerticalAlignment.Center};
                    line.Children.Add(glyph);line.Children.Add(new TextBlock{Text=sections[i],FontSize=14});
                    b.Content=line;nav[i]=b;tabs.Children.Add(b);
                }
                var body=new DockPanel{Margin=new Thickness(23,18,18,16)};layout.Children.Add(body);
                var header=new DockPanel{Margin=new Thickness(0,0,0,9)};
                var close=Ui.Button("完成",()=>Close());DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
                title=Ui.Text("",21,Ui.Fore);title.FontWeight=FontWeights.SemiBold;header.Children.Add(title);
                DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
                footer=Ui.Text("",12,Ui.Muted);DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
                body.Children.Add(region);
                PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(current==0&&Keyboard.FocusedElement is Button&&((Button)Keyboard.FocusedElement).Content as string=="按下新组合键…")return;e.Handled=true;if(model!=null&&model.Busy)model.Stop();else Close();}};
                Closing+=(s,e)=>{
                    if(memory!=null&&memory.Writing){After=null;e.Cancel=true;return;}
                    
                    if(model!=null&&model.Dirty&&MessageBox.Show(this,"模型配置还没有保存，放弃这些更改？","关闭设置",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){e.Cancel=true;After=null;return;}
                    if(model!=null)model.Stop();
                };
                SelectPage(start);
            }
            void Leave(Action action){After=action;Close();}
            void Row(string label,string hint,FrameworkElement control){
                var dp=new DockPanel();
                control.VerticalAlignment=VerticalAlignment.Center;control.Margin=new Thickness(10,0,0,0);
                DockPanel.SetDock(control,Dock.Right);dp.Children.Add(control);
                var body=new StackPanel();var titleText=Ui.Text(label,14);titleText.FontWeight=FontWeights.SemiBold;
                titleText.Margin=new Thickness(0,0,0,3);body.Children.Add(titleText);
                var sub=Ui.Text(hint,12,Ui.Muted);sub.Margin=new Thickness(0,1,0,0);body.Children.Add(sub);dp.Children.Add(body);
                list.Children.Add(new Border{Background=Ui.Panel,CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,6,8),Padding=new Thickness(14,12,12,12),Child=dp});
            }
            void Switch(string label,string hint,Func<bool> check,Action action,bool enabled=true){
                var b=Ui.Button("",()=>{action();SelectPage(current);});
                bool on=check();b.Content=on?"●  开启":"○  关闭";b.Width=78;
                b.Background=on?Ui.Ink("#3B4766"):Ui.Bg;b.Foreground=on?Ui.Gold:Ui.Muted;
                b.IsEnabled=enabled;b.Opacity=enabled?1:.5;
                System.Windows.Automation.AutomationProperties.SetName(b,label+" "+b.Content);
                Row(label,hint,b);
            }
            void Link(string label,string hint,string name,Action action,bool enabled=true){
                var b=Ui.Button(name,action);b.Background=Ui.Bg;b.Foreground=Ui.Accent;b.IsEnabled=enabled;
                b.Opacity=enabled?1:.5;Row(label,hint,b);
            }
            void Options(string label,string hint,string[] names,int index,Action<int> update){
                var line=new StackPanel{Orientation=Orientation.Horizontal};
                for(int i=0;i<names.Length;i++){
                    int choice=i;var b=Ui.Button(names[i],()=>{update(choice);pet.Persist();SelectPage(current);},i==index);
                    b.Padding=new Thickness(7,6,7,6);b.Margin=new Thickness(2,0,0,0);b.FontSize=12;
                    if(i!=index)b.Background=Ui.Bg;line.Children.Add(b);
                }
                Row(label,hint,line);
            }
            void Desk(){
                Switch("始终置顶","让小德保持在其他窗口前面。",()=>p.Topmost,pet.ChangeTop);
                var size=new StackPanel{Orientation=Orientation.Horizontal};
                var field=Ui.Text(((int)p.Size)+" px",13,Ui.Gold);field.Width=62;field.TextAlignment=TextAlignment.Center;
                var slider=new Slider{Minimum=100,Maximum=360,Value=p.Size,TickFrequency=4,IsSnapToTickEnabled=true,Width=121,VerticalAlignment=VerticalAlignment.Center};
                slider.ValueChanged+=(s,e)=>{pet.ResizePet(Math.Round(e.NewValue));field.Text=((int)p.Size)+" px";};
                var reset=Ui.Button("重置",()=>slider.Value=192);reset.Padding=new Thickness(6,4,6,4);reset.Background=Ui.Bg;
                size.Children.Add(slider);size.Children.Add(field);size.Children.Add(reset);
                Row("角色大小","也可用 Ctrl + 滚轮。",size);
                list.Children.Add(Ui.Text("全局热键",15,Ui.Gold));
                Shortcuts();
                list.Children.Add(Ui.Text("活动与交互",15,Ui.Gold));
                Switch("随机动作","待机时偶尔挥手、打盹或比心。",()=>p.Auto,pet.ToggleRandom);
                Switch("自由散步","闲下来时在桌面上走走。锁定拖动时暂停。",()=>p.Wander,()=>{p.Wander=!p.Wander;pet.walking=false;pet.Persist();});
                Options("活动频率","调整随机动作与散步的间隔。",new[]{"悠闲","自然","活泼"},p.Pace,i=>{
                    p.Pace=i;pet.nextAuto=pet.clock.ElapsedMilliseconds+pet.Interval(22000,45000);
                    pet.nextWalk=pet.clock.ElapsedMilliseconds+pet.Interval(30000,60000);
                });
                Switch("跟随鼠标视线","让小德看向附近的鼠标。",()=>p.Follow,()=>{p.Follow=!p.Follow;pet.Persist();});
                Switch("高帧率动画","使用六倍插帧，关闭后显示原始帧。",()=>p.Smooth,()=>pet.SwitchAtlas());
                Switch("锁定拖动","本次运行有效。",()=>pet.locked,()=>{pet.locked=!pet.locked;pet.walking=false;});
                Switch("鼠标穿透","双击托盘图标即可恢复交互。",()=>pet.through,()=>pet.SetThrough(!pet.through));
                Link("桌面位置","移动至当前屏幕的右下角。","归位",pet.ReturnHome);
                Switch("开机自动启动","登录 Windows 后启动小德。",()=>!Program.Demo&&pet.StartupEnabled(),()=>pet.ToggleStartup());
            }
            void Shortcuts(){
                list.Children.Add(Ui.Text("即使焦点在其他应用，也能呼出小德。点组合键后按下新按键，Esc 取消。",13,Ui.Muted));
                for(int i=0;i<2;i++){
                    int at=i;
                    var currentKey=pet.hotkeys==null?new HotKeys.Binding{Mod=3,Vk=i==0?68:83}:pet.hotkeys.Keys[i];
                    var line=new StackPanel{Orientation=Orientation.Horizontal};
                    var capture=Ui.Button(currentKey.ToString(),()=>{});capture.MinWidth=120;capture.Background=Ui.Bg;
                    bool listening=false;
                    capture.Click+=(s,e)=>{listening=true;capture.Content="按下新组合键…";capture.Focus();};
                    capture.LostKeyboardFocus+=(s,e)=>{listening=false;capture.Content=currentKey.ToString();};
                    capture.PreviewKeyDown+=(s,e)=>{
                        if(!listening||pet.hotkeys==null)return;
                        e.Handled=true;Key k=e.Key==Key.System?e.SystemKey:e.Key;
                        if(k==Key.LeftAlt||k==Key.RightAlt||k==Key.LeftCtrl||k==Key.RightCtrl||k==Key.LeftShift||k==Key.RightShift)return;
                        if(k!=Key.Escape)pet.hotkeys.Set(at,new HotKeys.Binding{On=currentKey.On,Mod=(int)Keyboard.Modifiers,Vk=KeyInterop.VirtualKeyFromKey(k)});
                        SelectPage(0);
                    };
                    var toggle=Ui.Button(currentKey.On?"开启":"关闭",()=>{
                        if(pet.hotkeys!=null)pet.hotkeys.Set(at,new HotKeys.Binding{On=!currentKey.On,Mod=currentKey.Mod,Vk=currentKey.Vk});
                        SelectPage(0);
                    },currentKey.On);
                    line.Children.Add(capture);line.Children.Add(toggle);
                    Row(i==0?"呼出对话":"截图吐槽",i==0?"显示小德并聚焦输入框。":"5 秒后截图，需预览确认才发送。",line);
                }
                list.Children.Add(Ui.Text("Ctrl、Alt、Shift 至少选两个，再按字母、数字或 F1–F11。默认关闭。",13,Ui.Muted));
                if(pet.hotkeys!=null)list.Children.Add(Ui.Text(pet.hotkeys.Notice,13,Ui.Gold));
            }
            void ClockPage(){
                Switch("安静陪伴","暂停主动搭话与随机动作，计时和提醒照常。",()=>pet.quiet,pet.ChangeQuiet);
                Switch("整点报时","忙碌时会避让，错过的整点不补报。",()=>p.Hourly,()=>pet.ChangeCare(true));
                Switch("日常关怀","早安、午晚餐、晚安和深夜提醒，每个时段一次。",()=>p.Care,()=>pet.ChangeCare(false));
                Options("午饭","前 45 分钟内问候。",new[]{"11:00","12:00","13:00"},p.LunchAt-11,i=>p.LunchAt=11+i);
                Options("晚饭","与整点重合时合并。",new[]{"17:00","18:00","19:00"},p.DinnerAt-17,i=>p.DinnerAt=17+i);
                Options("晚安","凌晨 1 点起改为催睡。",new[]{"21:00","22:00","23:00"},p.NightAt-21,i=>p.NightAt=21+i);
            }
            void ScreenPage(){
                Switch("偶尔搭话","仅在本机判断前台应用，最多每小时 3 次。可在气泡上忽略应用。",()=>p.Observe,pet.ToggleGlance);
                Switch("看不懂时先问我","不认识的软件可邀请你截图，预览确认后才会上传。",()=>p.Invite,pet.ToggleInvites,p.Observe);
                Link("忽略列表与高级规则","管理应用分类、忽略列表和元数据权限。","编辑规则",()=>{
                    var w=new ObservationEditor{Owner=this,Topmost=Topmost};
                    if(!Program.Demo&&w.ShowDialog()==true){pet.glance.Reset(pet.clock.ElapsedMilliseconds);SelectPage(2);}
                });
                Link("截图吐槽","5 秒后截取前台窗口，可裁剪。仅在你确认后发送给视觉模型。","准备截图",()=>Leave(pet.LookPicture),!pet.chatBusy);
                Link("看图诊断日志","查看脱敏的请求状态、错误摘要及截图尺寸。","打开日志",()=>Leave(VisionApi.ShowLog));
            }
            void MemoryPage(){
                int page=firstBookPage;firstBookPage=0;
                if(Program.Demo){
                    var demo=new MemoryStore(System.IO.Path.GetTempPath(),"https://demo.invalid/v1");
                    demo.Data.Notes.Add(new Fact("我喜欢喝乌龙茶。",true));
                    demo.Data.Notes.Add(new Fact("我们约好周末看星星。",false));
                    demo.Data.Log.Add(new ChatMessage("user","今天喝什么？"));
                    demo.Data.Log.Add(new ChatMessage("assistant","泡壶乌龙茶？"));
                    memory=new MemoryBook(this,null,demo,page,LockNav);
                }else{
                    pet.EnsureChat();
                    memory=new MemoryBook(this,pet.chat,null,page,LockNav);
                }
                region.Content=memory;
            }
            void SelectPage(int at){
                if(model!=null&&model.Busy||memory!=null&&memory.Writing)return;
                current=at;title.Text=sections[at];
                for(int i=0;i<nav.Length;i++){nav[i].Background=at==i?Ui.Accent:Brushes.Transparent;nav[i].Foreground=at==i?Ui.Bg:Ui.Muted;}
                footer.Visibility=at>=3?Visibility.Collapsed:Visibility.Visible;
                footer.Text="开关和选项即时生效。";
                if(at==4&&!pet.chatBusy){MemoryPage();return;}
                if(at==3&&!pet.chatBusy){
                    if(model==null){
                        Action<bool> block=LockNav;
                        if(Program.Demo)model=new ModelEditor(this,new ApiConfig{Endpoint="https://demo.invalid/v1",Model="example-model",Persona="private-persona",Key="dummy"},c=>{},block);
                        else{pet.EnsureChat();model=pet.chat.ModelPage(this,block);}
                    }
                    region.Content=model;return;
                }
                var previous=region.Content as ScrollViewer;double offset=previous!=null&&previous.Tag is int&&(int)previous.Tag==at?previous.VerticalOffset:0;
                list=new StackPanel();
                if(at==0)Desk();else if(at==1)ClockPage();else if(at==2)ScreenPage();
                else Link("正在回复","等当前对话完成后再试。","重新检查",()=>SelectPage(at));
                var scroll=new ScrollViewer{Tag=at,Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                region.Content=scroll;if(offset>0)scroll.ScrollToVerticalOffset(offset);
            }
            internal void PreviewModel(string state){if(!Program.Demo)throw new InvalidOperationException();SelectPage(3);model.DemoVisual(state);}
            public void Check(){
                if(!Program.Demo)throw new InvalidOperationException();
                foreach(var b in nav)b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                SelectPage(3);model.Verify();
            }
        }
        void SettingsTests(){
            if(!Program.Demo)return;
            var preview=new SettingsHub(this,0);
            UiPreview.Capture(preview,"preview-hub.png",708,628);
            var connection=new SettingsHub(this,3);connection.Check();
            UiPreview.Capture(connection,"preview-settings.png",708,628);
            var care=new SettingsHub(this,1);UiPreview.Capture(care,"preview-schedule.png",708,628);
            var screen=new SettingsHub(this,2);UiPreview.Capture(screen,"preview-screen.png",708,628);
            UiPreview.Capture(new ObservationEditor(),"preview-observation-rules.png",598,588);
            UiPreview.Capture(new SettingsHub(this,4),"preview-memory.png",708,628);
            UiPreview.Capture(new SettingsHub(this,4,1),"preview-archive.png",708,628);
            UiPreview.Capture(new SettingsHub(this,4,2),"preview-memory-settings.png",708,628);
            UiPreview.Capture(new SettingsHub(this,4,2),"preview-memory-small.png",634,440);
            var visual=new SettingsHub(this,3);visual.PreviewModel("vision");UiPreview.Capture(visual,"preview-test-vision.png",708,628);
            var ok=new SettingsHub(this,3);ok.PreviewModel("success");UiPreview.Capture(ok,"preview-test-success.png",708,628);
            var pending=new SettingsHub(this,3);pending.PreviewModel("pending");UiPreview.Capture(pending,"preview-test-pending.png",708,628);
            var narrow=new SettingsHub(this,3);narrow.PreviewModel("error");UiPreview.Capture(narrow,"preview-test-small.png",634,440);
        }
    }
}
