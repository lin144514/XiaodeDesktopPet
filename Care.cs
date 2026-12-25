using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace Xiaode {
    sealed class CareLine {
        public int Slot;
        public bool Chime;
        public string Text,Label;
        public Trick Action;
    }

    // Each care day starts at 05:00 so the late shift crosses midnight only once.
    // Slots 0..23 mark spoken hours, 24..29 mark the greeting and five routines.
    sealed class CareSchedule {
        const int Hello=24,Morning=25,Lunch=26,Dinner=27,Night=28,Overtime=29;
        const int Gap=5;
        readonly Preferences p;
        public CareSchedule(Preferences preferences){p=preferences;}
        static readonly string[][] lines={
            new[]{
                "来了？桌角给我留了位置。挺好。","今天想先做点什么？我陪你。",
                "总算碰面了。今天过得怎么样？","嗯，我在。今天有件想跟我说的小事吗？",
                "又见面了。今天打算忙到几点？","今天也来报到了。还是这个位置舒服。"
            },
            new[]{
                "早上好。耳朵醒了，我还差一点。","早。今天想吃什么当早餐？我投热乎的那一票。",
                "早安。先伸个懒腰，别急着把事情全揽过来。","早上好。昨晚睡得怎么样？",
                "早。第一口水喝了吗？咖啡先往后排。","早安。今天最想先做哪件事？",
                "早。今天这班我陪你，早餐你负责。","早上好。要是还没睡醒，就陪我发半分钟呆。"
            },
            new[]{
                "中午了。今天午饭吃什么？","午饭时间。别跟我说你打算拿咖啡凑数。",
                "午饭有着落了吗？我今天有点想吃面。","先把手里的事存一下。趁饭还热，去吧。",
                "到饭点了。食堂，外卖，还是自己做？","午休也算正事。你准备先吃什么？",
                "我来守桌子。你去吃顿像样的午饭。","中午好。今天有想吃的菜吗？"
            },
            new[]{
                "晚上吃啥？别又把「随便」报成菜名。","晚饭想好了吗？我在热汤和烤肉之间犹豫。",
                "到饭点了。今晚自己做，还是出去吃？","晚上吃什么？说来听听，我帮你参谋。",
                "该吃晚饭了。今天想吃点辣的，还是清淡的？","晚饭有安排吗？再忙也给自己留双筷子。",
                "今晚吃啥？我先替你排除一个选项，空着肚子。","今天辛苦了。晚饭想奖励自己点什么？"
            },
            new[]{
                "晚安。剩下那点事，交给明天的我们。","准备睡了吗？我连耳朵都快撑不住了。",
                "夜深了。存好文件，换我在这儿守着。晚安。","今天就到这儿，好吗？晚安，明天见。",
                "该收工了。明早想做的事，先记一笔就好。","我打了个哈欠。你呢，要不要一起休息？",
                "晚安。今天没做完的事，不用带进梦里。"
            },
            new[]{
                "还没睡？「再五分钟」这句话，我可记得。","这个点还醒着。我们商量一下，存完就睡？",
                "夜班我一个人就够了。你去睡。","再熬下去，早安和晚安就要碰头了。",
                "还在忙啊。要是能停，就把今天画个句号吧。","眼睛都快睁不开了……说的是我。你也早点睡。",
                "真打算陪我值到天亮？不用这么讲义气。"
            }
        };
        static readonly string[] hours={
            "{0}了。杯子还空着吗？","已经{0}了。抬头看看远处，我也看看。",
            "{0}。想歇一会儿就歇，我又不催你。","{0}了。肩膀放松一点，没必要一直绷着。",
            "到{0}了。手边那杯水，记得喝。","{0}。下一小时，有什么想做完的小事？",
            "{0}了。起来走两步？我给你看着位置。","现在是{0}。刚才那段挺专心的，歇口气吧。",
            "{0}。我还在这儿。","{0}了。今天有没有一件让你高兴的事？",
            "时针走到{0}了。你也伸伸手腕。","{0}了。这一小时过得比想象中快吗？",
            "{0}。眨眨眼，别跟屏幕较劲。","已经{0}了。要不要换个舒服点的坐姿？",
            "{0}了。忙归忙，别忘了呼吸。","{0}。要是卡住了，可以说给我听。",
            "{0}了。给眼睛放个小假吧。","{0}。下一个小时也一起。","到{0}了。听见没？我可是轻声说的。"
        };
        static readonly string[] numbers={"零","一","两","三","四","五","六","七","八","九","十","十一","十二"};
        static string ClockName(int h){
            if(h==0)return "午夜十二点";
            if(h==12)return "中午十二点";
            return (h<5?"凌晨":h<9?"早上":h<12?"上午":h<18?"下午":"晚上")+numbers[h%12]+"点";
        }
        int Routine(DateTime t){
            int h=t.Hour;
            if(h>=6&&h<11)return Morning;
            if(h==p.LunchAt&&t.Minute<45)return Lunch;
            if(h==p.DinnerAt&&t.Minute<45)return Dinner;
            if(h>=p.NightAt||h==0)return Night;
            if(h>=1&&h<5)return Overtime;
            return -1;
        }
        static int Day(DateTime t){return (int)(t.AddHours(-5).Date.Ticks/TimeSpan.TicksPerDay);}
        bool Spoken(int slot){return (p.CareMask&(1<<slot))!=0;}
        void Rotate(DateTime t){
            int d=Day(t);
            if(p.CareDay!=d){p.CareMask=0;p.CareDay=d;}
        }
        public bool Cooling(DateTime utc){
            long ticks=utc.Ticks-p.LastAmbientUtc;
            return ticks>=0&&ticks<TimeSpan.FromMinutes(Gap).Ticks;
        }
        public void MarkAmbient(DateTime utc){p.LastAmbientUtc=utc.Ticks;}
        public bool Reserve(DateTime local){
            if(local.Minute<55)return false;
            DateTime next=local.AddHours(1).AddMinutes(-local.Minute);
            return p.Hourly||(p.Care&&Routine(next)>=0&&(Day(next)!=Day(local)||!Spoken(Routine(next))));
        }
        public CareLine Due(DateTime local,DateTime utc,bool firstMinutes){
            Rotate(local);
            if(Cooling(utc))return null;
            int h=local.Hour;
            bool chime=p.Hourly&&local.Minute<2&&!Spoken(h);
            int slot=Routine(local);
            if(!p.Care||slot<0||Spoken(slot))slot=-1;
            if(slot<0&&p.Care&&firstMinutes&&!Spoken(Hello))slot=Hello;
            if(!chime&&(slot<0||Reserve(local)))return null;
            string text;int id;
            if(slot>=Hello){
                int index=slot-Hello;
                var pool=lines[index];
                text=pool[(p.CareDay+index*3)%pool.Length];
                id=new[]{3,3,6,6,12,12}[index];
            }else{
                int n=(p.CareDay*5+h*7)%hours.Length;
                text=String.Format(hours[n],ClockName(h));
                id=h<5||h>=23?12:new[]{11,6,3,8,16}[n%5];
            }
            return new CareLine{Slot=slot,Chime=chime,Text=text,Action=Array.Find(Trick.All,m=>m.Id==id),
                Label=chime?"小德  ·  "+h.ToString("00",CultureInfo.InvariantCulture)+":00":"小德  ·  "+new[]{"今天好","早安","午饭时间","晚饭时间","晚安","夜深了"}[slot-Hello]};
        }
        public void Commit(CareLine line,DateTime local,DateTime utc){
            Rotate(local);p.CareMask|=1<<Hello;
            if(line.Slot>=0)p.CareMask|=1<<line.Slot;
            if(line.Chime)p.CareMask|=1<<local.Hour;
            MarkAmbient(utc);
        }
        static void Require(bool pass,string name){if(!pass)throw new Exception("Care: "+name);}
        public static void Test(){
            var prefs=new Preferences();
            var s=new CareSchedule(prefs);
            var d=new DateTime(2026,8,15,0,0,0,DateTimeKind.Utc);
            var shifted=new CareSchedule(new Preferences{LunchAt=11,DinnerAt=19,NightAt=22,Hourly=false});
            Require(shifted.Due(d.AddHours(11),d,false).Slot==Lunch&&shifted.Due(d.AddHours(12),d,false)==null&&shifted.Due(d.AddHours(19),d,false).Slot==Dinner&&shifted.Due(d.AddHours(22),d,false).Slot==Night,"custom hours");
            var morning=d.AddHours(8.5);
            var greet=s.Due(morning,morning,true);
            Require(greet.Slot==Morning&&greet.Action.Id==3,"morning");
            s.Commit(greet,morning,morning);
            Require(new CareSchedule(prefs).Due(morning.AddMinutes(10),morning.AddMinutes(10),true)==null,"restart");
            Require(s.Reserve(d.AddHours(11).AddMinutes(56)),"protected hour");
            foreach(int h in new[]{9,12,18,23,24,25}){
                var t=d.AddHours(h);var line=s.Due(t,t,false);
                Require(line!=null&&line.Chime&&line.Action!=null,"chime "+h);
                if(h==12)Require(line.Slot==Lunch,"lunch");
                if(h==18)Require(line.Slot==Dinner,"dinner");
                if(h==23||h==25)Require(line.Action.Id==12,"sleep");
                if(h==24)Require(line.Slot==-1,"cross midnight");
                s.Commit(line,t,t);
                Require(s.Due(t.AddSeconds(40),t.AddSeconds(40),false)==null,"duplicate");
                Require(s.Due(t.AddSeconds(50),t.AddMinutes(12),false)==null,"same hour after clock adjustment");
                Require(s.Cooling(t.AddMinutes(4))&&!s.Cooling(t.AddMinutes(5)),"gap");
            }
            var first=new CareSchedule(new Preferences());
            var afternoon=d.AddHours(15);
            var welcome=first.Due(afternoon,afternoon,true);
            Require(welcome.Slot==Hello&&welcome.Chime&&welcome.Label.Contains("15:00"),"first launch on hour");
            first.Commit(welcome,afternoon,afternoon);
            Require(first.Due(afternoon.AddMinutes(6),afternoon.AddMinutes(6),true)==null,"first launch once");
            var day2=morning.AddDays(1);
            Require(s.Due(day2,day2,true).Text!=greet.Text,"rotation");
            prefs.Hourly=false;
            var lunch=d.AddDays(1).AddHours(12);
            Require(s.Due(lunch,lunch,false).Slot==Lunch,"care only");
            prefs.Care=false;Require(s.Due(lunch,lunch,true)==null,"off");
            prefs.Hourly=true;Require(s.Due(lunch,lunch,true).Slot==-1,"clock only");
            s.MarkAmbient(lunch.AddMinutes(-1));
            Require(s.Due(lunch,lunch,false)==null&&s.Due(lunch.AddMinutes(7),lunch.AddMinutes(7),false)==null,"no backlog");
        }
    }
    sealed partial class PetWindow {
        CareSchedule care;
        Forms.ToolStripMenuItem quietTray;
        ChatMessage pendingGreeting;
        long hushUntil;
        [StructLayout(LayoutKind.Sequential)]struct ActivityInfo {public uint size,time;}
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref ActivityInfo info);
        [DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int state);
        static bool Available(){
            var activity=new ActivityInfo{size=(uint)Marshal.SizeOf(typeof(ActivityInfo))};
            if(!GetLastInputInfo(ref activity)||unchecked((uint)Environment.TickCount-activity.time)>180000)return false;
            try{int state;if(SHQueryUserNotificationState(out state)==0&&state!=5)return false;}
            catch(EntryPointNotFoundException){}
            return true;
        }
        void SyncCare(){
            quietMenu.IsChecked=quiet;if(quietTray==null)return;
            quietTray.Text="安静陪伴     "+(quiet?"●  开启":"○  关闭");quietTray.Checked=quiet;
        }
        void ChangeCare(bool hourly){
            if(hourly)p.Hourly=!p.Hourly;else p.Care=!p.Care;
            SyncCare();if(!Program.Demo)p.Save();
        }
        void ChangeQuiet(){
            quiet=!quiet;walking=resting=false;
            if(quiet&&bubble!=null&&bubble.IsCare)bubble.Conceal();
            if(!chatBusy)SetRow(0,0);
            SyncCare();
        }
        bool ReadyForCare(long now){
            return !SupplementOpen&&IsVisible&&!exiting&&!quiet&&!through&&!Browsing&&!chatting&&!chatBusy&&photo==null&&
                !pressed&&!walking&&until==0&&!bubble.IsVisible&&!ContextMenu.IsOpen&&
                !toolsWindow.FocusedNow&&!toolsWindow.IsActive&&!toolsWindow.DueSoon&&
                (tray==null||!tray.ContextMenuStrip.Visible)&&now>=hushUntil;
        }
        void CheckCare(long now){
            if(Program.Demo||care==null||toolsWindow==null||now<5500||(!p.Hourly&&!p.Care))return;
            if(!ReadyForCare(now))return;
            var local=DateTime.Now;var utc=DateTime.UtcNow;
            var line=care.Due(local,utc,now<180000);
            if(line==null||!Available())return;
            SpeakCare(line,utc);
            care.Commit(line,local,utc);
            p.Save();
        }
        void SpeakCare(CareLine line,DateTime utc){
            string hint=(DateTime.Today.DayOfYear+line.Slot)%2==0?PreferencesHint:"";
            if(line.Slot==26||line.Slot==27){
                var meal=line.Slot==26?"午饭":"晚饭";
                if(hint.Contains("light"))line.Text=meal+"有着落了吗？清淡点的，我也投一票。";
                if(hint.Contains("noodles"))line.Text=meal+"想吃什么？你喜欢的面条，今天还在候选里吗？";
                if(hint.Contains("spicy"))line.Text=meal+"吃什么？今天也想来点辣的吗？";
            }else if(line.Slot==25&&hint.Contains("tea"))line.Text="早。先吃点东西，再慢慢泡你喜欢的茶。";
            bubble.Say(line.Text,false,false,line.Label,false,true);
            var message=new ChatMessage("assistant",line.Text){CareUtc=utc.Ticks};
            if(chat!=null)chat.Hear(message);else pendingGreeting=message;
            resting=false;stillSince=clock.ElapsedMilliseconds;
            Act(line.Action.Id,line.Action.Duration);
            nextWalk=stillSince+30000;
        }
        void TestCare(){
            if(!Program.Demo)throw new InvalidOperationException();
            var t=DateTime.Today.AddHours(18);
            var line=care.Due(t,DateTime.UtcNow,false);
            SpeakCare(line,DateTime.UtcNow);
            if(!bubble.IsCare||pendingGreeting==null||row!=6)throw new Exception("Dinner greeting");
            bubble.UpdateLayout();
            OpenChat();chat.CheckCareContext(line.Text);
            Fold();SetRow(0,0);
        }
    }
}
