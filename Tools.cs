using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Input;

namespace Xiaode {
    public class LocalReminder {
        public string Label{get;set;}
        public long DueTicks{get;set;}
        public string Id{get;set;}
        public int Repeat{get;set;}
        public int Duration{get;set;}
        public long Paused{get;set;}
        public bool Session{get;set;}
    }
    sealed class FocusProfile {
        public int Selected=1,CustomFocus=25,CustomBreak=5;
        public static readonly string[] Names={"轻度","标准","深度","自定义"};
        static readonly int[] Focus={15,25,50},Break={3,5,10};
        public int Work{get{return Selected==3?CustomFocus:Focus[Selected];}}
        public int Rest{get{return Selected==3?CustomBreak:Break[Selected];}}
        static string FilePath{get{return Path.Combine(ApiConfig.DataDir,"focus-profile.json");}}
        public static FocusProfile Load(){
            if(Program.Demo)return new FocusProfile();
            try{var p=new JavaScriptSerializer().Deserialize<FocusProfile>(File.ReadAllText(FilePath));if(p==null||p.Selected<0||p.Selected>3||p.CustomFocus<1||p.CustomFocus>720||p.CustomBreak<1||p.CustomBreak>720)throw new InvalidDataException();return p;}
            catch{return new FocusProfile();}
        }
        public void Save(){if(Program.Demo)return;Directory.CreateDirectory(ApiConfig.DataDir);File.WriteAllText(FilePath,new JavaScriptSerializer().Serialize(this));}
        public void Test(){Selected=0;if(Work!=15||Rest!=3)throw new Exception("light profile");Selected=2;if(Work!=50||Rest!=10)throw new Exception("deep profile");Selected=3;CustomFocus=42;CustomBreak=7;if(Work!=42||Rest!=7)throw new Exception("custom profile");}
    }
    sealed class ToolsWindow : Window {
        readonly List<LocalReminder> reminders=new List<LocalReminder>();
        readonly Action<string> notify;
        public Action<string,bool> Completed;
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly ListBox list;
        readonly TextBox label,minutes;
        readonly TextBlock timerStatus,caption;
        readonly ProgressBar progress;
        readonly Button pause,cancel,focusStart,restStart;
        readonly FocusProfile profile;
        readonly Button[] profiles=new Button[4];
        readonly TextBox customFocus,customBreak;
        readonly TextBlock profileState;
        readonly StackPanel customInputs;
        public int DefaultFocus{get{return profile.Work;}}
        public int DefaultBreak{get{return profile.Rest;}}
        readonly CheckBox repeat;
        static string ReminderPath {get{return Path.Combine(ApiConfig.DataDir,"reminders.json");}}
        LocalReminder Session{get{return reminders.Find(x=>x.Session);}}
        public bool DueSoon {get{
            long limit=DateTime.UtcNow.AddSeconds(60).Ticks;
            return reminders.Exists(r=>r.Paused==0&&r.DueTicks<=limit);
        }}
        public bool FocusedNow{get{var r=Session;return r!=null&&r.Paused==0&&!r.Label.StartsWith("休息");}}
        public string Countdown{
            get{
                var r=Session;if(r==null)return "";
                var t=TimeSpan.FromTicks(r.Paused>0?r.Paused:Math.Max(0,r.DueTicks-DateTime.UtcNow.Ticks));
                return String.Format("{0:00}:{1:00}",(int)Math.Ceiling(t.TotalSeconds)/60,(int)Math.Ceiling(t.TotalSeconds)%60);
            }
        }
        public ToolsWindow(Action<string> n,bool preview=false){
            notify=n;profile=FocusProfile.Load();Ui.Init(this,"小德 · 日常工具",520,590);MinWidth=435;MinHeight=435;
            var root=new StackPanel{Margin=new Thickness(19,14,19,16)};
            Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var hero=new StackPanel();
            var row=new DockPanel();
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            pause=Ui.Button("暂停",Pause);cancel=Ui.Button("结束",()=>{if(Session!=null){reminders.Remove(Session);Commit();}});
            controls.Children.Add(pause);controls.Children.Add(cancel);DockPanel.SetDock(controls,Dock.Right);row.Children.Add(controls);
            var left=new StackPanel();caption=Ui.Text("",13,Ui.Gold);left.Children.Add(caption);
            timerStatus=Ui.Text("",36);timerStatus.FontFamily=new System.Windows.Media.FontFamily("Consolas");
            left.Children.Add(timerStatus);row.Children.Add(left);hero.Children.Add(row);
            progress=new ProgressBar{Minimum=0,Maximum=1,Height=4,BorderThickness=new Thickness(0),Foreground=Ui.Accent,Background=Ui.Line,Margin=new Thickness(0,2,0,12)};
            hero.Children.Add(progress);
            var preset=new WrapPanel();
            for(int i=0;i<4;i++){int id=i;profiles[i]=Ui.Button(new[]{"轻度 15/3","标准 25/5","深度 50/10","自定义"}[i],()=>ChooseProfile(id));profiles[i].FontSize=12;profiles[i].Padding=new Thickness(9,6,9,6);preset.Children.Add(profiles[i]);}
            hero.Children.Add(preset);
            customInputs=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,4,0,2)};
            customInputs.Children.Add(Ui.Text("专注",12,Ui.Muted));customFocus=Ui.Edit(profile.CustomFocus.ToString());customFocus.Width=55;customInputs.Children.Add(customFocus);
            customInputs.Children.Add(Ui.Text(" 分 · 休息",12,Ui.Muted));customBreak=Ui.Edit(profile.CustomBreak.ToString());customBreak.Width=55;customInputs.Children.Add(customBreak);
            customInputs.Children.Add(Ui.Text(" 分",12,Ui.Muted));customInputs.Children.Add(Ui.Button("应用",ApplyCustom,true));hero.Children.Add(customInputs);
            profileState=Ui.Text("",12,Ui.Muted);hero.Children.Add(profileState);
            var quick=new WrapPanel();
            focusStart=Ui.Button("",()=>Report(Start("专注",profile.Work)),true);restStart=Ui.Button("",()=>Report(Start("休息",profile.Rest)));
            quick.Children.Add(focusStart);quick.Children.Add(restStart);quick.Children.Add(Ui.Button("每小时喝水",()=>Report(Add("喝口水，放松一下。",60,true))));
            hero.Children.Add(quick);
            RefreshProfile();
            root.Children.Add(new Border{CornerRadius=new CornerRadius(16),Background=Ui.Ink("#21263B"),Padding=new Thickness(16,10,16,12),Child=hero});
            var section=new DockPanel{Margin=new Thickness(0,10,0,2)};
            var remove=Ui.Button("取消选中",()=>{
                var item=list.SelectedItem as ListBoxItem;if(item==null)return;
                reminders.RemoveAll(r=>r.Id==(string)item.Tag);Commit();
            });
            DockPanel.SetDock(remove,Dock.Right);section.Children.Add(remove);section.Children.Add(Ui.Text("日常提醒",18));root.Children.Add(section);
            var fields=new DockPanel();
            var add=Ui.Button("添加",()=>{
                int m;if(!Int32.TryParse(minutes.Text.Trim(),out m)||m<1||m>43200){Report("请输入 1 至 43200 分钟。");return;}
                Report(Add(String.IsNullOrWhiteSpace(label.Text)?"时间到啦":label.Text.Trim(),m,repeat.IsChecked==true));
            },true);
            DockPanel.SetDock(add,Dock.Right);fields.Children.Add(add);
            var suffix=Ui.Text(" 分钟后 ",12,Ui.Muted);suffix.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(suffix,Dock.Right);fields.Children.Add(suffix);
            minutes=Ui.Edit("15");minutes.Width=65;minutes.Margin=new Thickness(6,0,0,0);
            DockPanel.SetDock(minutes,Dock.Right);fields.Children.Add(minutes);
            label=Ui.Edit("起来走走");label.MaxLength=100;fields.Children.Add(label);root.Children.Add(fields);
            repeat=new CheckBox{Content="按这个间隔重复",Foreground=Ui.Muted,Margin=new Thickness(0,9,0,9)};root.Children.Add(repeat);
            list=new ListBox{Height=84,Background=Ui.Panel,BorderThickness=new Thickness(0),Foreground=Ui.Fore,Padding=new Thickness(4)};root.Children.Add(list);
            root.Children.Add(Ui.Text("退出期间的到期事项会在下次启动时提醒一次。",11,Ui.Muted));
            Closing+=(s,e)=>{e.Cancel=true;Hide();};
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){Hide();e.Handled=true;}
            };
            if(!preview){
                try{var old=new JavaScriptSerializer().Deserialize<List<LocalReminder>>(File.ReadAllText(ReminderPath));if(old!=null)reminders.AddRange(old.FindAll(x=>x!=null&&x.DueTicks>0&&x.DueTicks<=DateTime.MaxValue.Ticks));}catch{}
                timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>Check();timer.Start();
            }
            Refresh();Tick();
        }
        void ChooseProfile(int id){profile.Selected=id;SaveProfile();RefreshProfile();if(Session==null)Tick();}
        void ApplyCustom(){
            int work,rest;if(!Int32.TryParse(customFocus.Text,out work)||!Int32.TryParse(customBreak.Text,out rest)||work<1||work>720||rest<1||rest>720){profileState.Text="请填写 1–720 之间的整数分钟。";return;}
            profile.CustomFocus=work;profile.CustomBreak=rest;profile.Selected=3;SaveProfile();RefreshProfile();if(Session==null)Tick();
        }
        void SaveProfile(){try{profile.Save();}catch{MessageBox.Show("档位未能保存到本机。");}}
        void RefreshProfile(){
            for(int i=0;i<4;i++){profiles[i].Background=i==profile.Selected?Ui.Accent:Ui.Panel;profiles[i].Foreground=i==profile.Selected?Ui.Bg:Ui.Fore;}
            customInputs.Visibility=profile.Selected==3?Visibility.Visible:Visibility.Collapsed;
            focusStart.Content="开始专注 "+profile.Work+" 分";restStart.Content="开始休息 "+profile.Rest+" 分";
            profileState.Text="当前组合："+profile.Work+" / "+profile.Rest+" 分钟；切换档位不改变正在计时的任务。";
        }
        public void Open(){if(!IsVisible){Show();Ui.Fade(this,true);}Activate();Tick();}
        void Report(string msg){if(msg.StartsWith("请")||msg.StartsWith("已有"))MessageBox.Show(this,msg,"小德");else notify(msg);}
        public string Start(string kind,int m){
            if(Session!=null)return "已有计时，请先在日常工具中结束它。";
            if(m<1||m>720)return "请输入 1 到 720 分钟。";
            reminders.Add(new LocalReminder{Label=kind+"结束",Session=true,Duration=m,DueTicks=DateTime.UtcNow.AddMinutes(m).Ticks,Id=Guid.NewGuid().ToString()});
            Commit();return kind+" "+m+" 分钟。到点叫你。";
        }
        void Pause(){
            var r=Session;if(r==null)return;
            if(r.Paused==0)r.Paused=Math.Max(1,r.DueTicks-DateTime.UtcNow.Ticks);
            else{r.DueTicks=DateTime.UtcNow.Ticks+r.Paused;r.Paused=0;}
            Commit();
        }
        public string Add(string text,int m,bool recurring=false){
            if(m<1||m>43200||reminders.Count>=50)return "请设置 1 至 43200 分钟，最多 50 项。";
            reminders.Add(new LocalReminder{Label=text.Length>100?text.Substring(0,100):text,Repeat=recurring?m:0,DueTicks=DateTime.UtcNow.AddMinutes(m).Ticks,Id=Guid.NewGuid().ToString()});
            Commit();return recurring?"每 "+m+" 分钟提醒一次。":"好，"+m+" 分钟后提醒你。";
        }
        internal void DemoTest(){
            if(!Program.Demo)throw new Exception();
            new FocusProfile().Test();ChooseProfile(2);if(DefaultFocus!=50||DefaultBreak!=10)throw new Exception("preset");Start("专注",DefaultFocus);if(!FocusedNow||Session.Duration!=50)throw new Exception("focus");ChooseProfile(0);if(Session.Duration!=50)throw new Exception("active timer changed");
            Pause();if(FocusedNow)throw new Exception("pause");Pause();
            if(!FocusedNow)throw new Exception("resume");reminders.Clear();
            Add("sample",30,true);reminders[0].DueTicks=DateTime.UtcNow.AddHours(-1).Ticks;
            Check();if(reminders.Count!=1||reminders[0].DueTicks<=DateTime.UtcNow.Ticks)throw new Exception("repeat");
            reminders.Clear();ChooseProfile(3);customFocus.Text="37";customBreak.Text="8";ApplyCustom();if(DefaultFocus!=37||DefaultBreak!=8)throw new Exception("custom minutes");Start("休息",DefaultBreak);if(FocusedNow||Session.Duration!=8)throw new Exception("break mode");reminders.Clear();ChooseProfile(1);Commit();
        }
        void Commit(){
            if(Program.Demo){Refresh();Tick();return;}
            try{Directory.CreateDirectory(ApiConfig.DataDir);File.WriteAllText(ReminderPath,new JavaScriptSerializer().Serialize(reminders));}
            catch{MessageBox.Show("提醒未能保存到本机。");}
            Refresh();Tick();
        }
        void Check(){
            var now=DateTime.UtcNow.Ticks;var due=reminders.FindAll(r=>r.Paused==0&&r.DueTicks<=now);
            if(due.Count>0){
                var lines=new List<string>();
                foreach(var r in due){
                    lines.Add(r.Label);
                    if(r.Repeat>0&&r.Repeat<=43200){
                        long span=TimeSpan.FromMinutes(r.Repeat).Ticks;
                        r.DueTicks+=((now-r.DueTicks)/span+1)*span;
                    }else reminders.Remove(r);
                }
                Commit();var session=due.Find(i=>i.Session);var line=String.Join(" · ",lines);
                if(session!=null&&Completed!=null)Completed(line,!session.Label.StartsWith("休息"));else notify(line);
            }
            if(IsVisible)Tick();
        }
        void Tick(){
            var r=Session;
            timerStatus.Text=r==null?String.Format("{0:00}:00",profile.Work):Countdown;
            caption.Text=r==null?"✦   专注时光":(r.Paused>0?"暂停中":r.Label.Replace("结束","中"));
            focusStart.IsEnabled=restStart.IsEnabled=r==null;pause.IsEnabled=cancel.IsEnabled=r!=null;pause.Content=r!=null&&r.Paused>0?"继续":"暂停";
            progress.Value=r==null||r.Duration<=0?0:Anchor.Fit(1-(r.Paused>0?r.Paused:r.DueTicks-DateTime.UtcNow.Ticks)/(double)TimeSpan.FromMinutes(r.Duration).Ticks,0,1);
        }
        void Refresh(){
            reminders.Sort((a,b)=>a.DueTicks.CompareTo(b.DueTicks));
            list.Items.Clear();foreach(var r in reminders){
                if(r.Session)continue;
                var time=new DateTime(r.DueTicks,DateTimeKind.Utc).ToLocalTime();
                list.Items.Add(new ListBoxItem{Content=time.ToString("MM/dd  HH:mm")+"    "+r.Label+(r.Repeat>0?"    ↻ 每 "+r.Repeat+" 分钟":""),Tag=r.Id});
            }
            if(list.Items.Count==0)list.Items.Add(new ListBoxItem{Content="暂无提醒",IsEnabled=false,Foreground=Ui.Muted});
        }
        internal void DemoCustom(){if(!Program.Demo)throw new InvalidOperationException();ChooseProfile(3);customFocus.Text="37";customBreak.Text="8";ApplyCustom();}
        public void Shutdown(){timer.Stop();Hide();}
    }
}


