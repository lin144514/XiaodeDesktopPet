using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Forms=System.Windows.Forms;

namespace Xiaode {
    // Only the active window is sampled, at a scheduled opportunity. No images,
    // URLs, window titles or process identifiers enter the chat or settings.
    sealed class Glance {
        const long Minute=60000;
        readonly Random random;
        readonly Queue<long> recent=new Queue<long>();
        readonly Dictionary<string,long> lastTime=new Dictionary<string,long>();
        readonly Dictionary<string,int> lastLine=new Dictionary<string,int>();
        long due;
        public string LastTopic{get;private set;}
        public Glance(Random rng){random=rng;}
        public void Reset(long now){due=now+random.Next(45,91)*1000;}
        public string Poll(long now,bool available,Func<string> sample){
            LastTopic=null;if(now<due)return null;
            due=now+random.Next(2,5)*Minute;
            if(!available)return null;
            while(recent.Count>0&&now-recent.Peek()>=60*Minute)recent.Dequeue();
            if(recent.Count>=3){due=recent.Peek()+60*Minute;return null;}
            string topic=sample();
            if(topic==null)return null;
            long last;
            if(lastTime.TryGetValue(topic,out last)&&now-last<35*Minute)return null;
            string[] pool;if(!lines.TryGetValue(topic,out pool))return null;
            LastTopic=topic;
            int previous,index=random.Next(pool.Length);
            if(lastLine.TryGetValue(topic,out previous)&&index==previous)
                index=(index+random.Next(1,pool.Length))%pool.Length;
            lastLine[topic]=index;
            recent.Enqueue(now);lastTime[topic]=now;
            due=now+random.Next(12,23)*Minute;
            return pool[index];
        }
        static readonly Dictionary<string,string[]> lines=new Dictionary<string,string[]>{
            {"agent",new[]{"又在和 AI 助手交代任务？我可没偷懒。","让它检查一遍，不过最终决定还是你来。","安排得不错。等结果时喝口水吧。","Agent 还在忙吗？别忘了检查输出。"}},
            {"research",new[]{"找到关键资料了吗？先记下出处。","查资料很容易越查越远，试试把问题缩小一点。","看完这页记个小笔记，下次不用重找。","有新线索？我等你讲给我听。"}},
            {"assets",new[]{"素材越多越需要归类，随手命个清楚的名字吧。","又在翻图？先把能用的挑出来。","先把原图和成品分开，下次会方便不少。","这么多素材，记得给最终版本留个位置。"}},
            {"model",new[]{"换个角度看看，正面满意还不一定够。","细节不错。记得保存一下当前版本。","做模型耐心很重要，歇一会儿再看轮廓。","网格和材质慢慢来，别跟自己较劲。"}},
            {"invite",new[]{"想让我看看吗？","要不要我帮你瞧一眼？","在忙什么？让我猜猜。"}},
            {"code",new[]{"写完这段就去喝水。别给我套个循环。","先保存。上次是谁说不会崩的？","少写一个分号，今晚就多一场追捕。","要我帮忙盯着编译吗？我挺擅长等。","注释留两行吧。明天的你会感谢你。"}},
            {"shell",new[]{"黑屏白字。挺配我这身衣服。","命令敲完，先看一眼再回车。","我守着光标。你歇一下手。"}},
            {"web",new[]{"你是来查什么的？……还记得就好。","新标签页也会迷路。记得带它回家。","网页慢慢翻。我替你守着桌面。","又在网上巡逻？算我一个。"}},
            {"docs",new[]{"文档找到了？那就少走点弯路。","别忘了看版本号。这种坑，我见过。","这一页先收藏。下次不用从头翻。"}},
            {"repo",new[]{"看仓库呢。先看看最近一次更新。","提交说明……别只写一个 fix。","看代码之前，先看一眼 README 吧。"}},
            {"video",new[]{"就看一小段？……我先坐下了。","片尾到了记得站起来走走。","给我留个位置。耳朵不会挡字幕的。"}},
            {"draw",new[]{"退远一点看。细节会骗人。","这个配色……要不要试试夜蓝？","图层起个名字吧。以后好找。","先存个副本。大胆改，我看着。"}},
            {"write",new[]{"写不下去就先空一行。","这一段写完，肩膀也该放松了。","不用一遍就写好。草稿就是拿来改的。"}},
            {"sheet",new[]{"表格里那么多格子。给休息留一格。","公式往下拖之前，先确认一下引用。","数字交给表格。你负责眨眼。"}},
            {"slides",new[]{"一页讲一件事。听的人会轻松点。","字再大点？后排也得看得清。","做演示呢。留点空白，挺好的。"}},
            {"read",new[]{"眼睛离屏幕远一点。字不会跑。","这页要是有用，就留个书签。","读到哪儿了？我可以安静一会儿。"}},
            {"edit",new[]{"时间线这么长，别忘了自己的时间。","导出之前，再听一遍接缝吧。","剪完这一段就歇会儿。素材跑不了。"}},
            {"music",new[]{"在挑歌？我不打扰。","播放列表留长点。今天慢慢来。","耳朵比你灵。音量小一点也行。"}},
            {"files",new[]{"找东西呢？试试按修改时间排。","最终版、最终版二……听着有点危险。","文件整理好了，桌面就归我了？"}},
            {"playing",new[]{"我守在角落。下一局之前，记得松松手腕。","你专心玩。我负责安静地加油。","别一直绷着肩膀。我看着都累了。"}},
            {"game",new[]{"在挑游戏？我先占个观众席。","今天玩什么？我负责在旁边加油。","库存慢慢看，不急着做决定。"}}
        };
        [StructLayout(LayoutKind.Sequential)]struct LastInput {public uint size,time;}
        [StructLayout(LayoutKind.Sequential)]struct Bounds {public int left,top,right,bottom;}
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput data);
        [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr window,out Bounds rect);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr window,StringBuilder buffer,int length);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder buffer,int length);
        public static string LastApp{get;private set;}
        public static string Current(bool hybrid=false){
            LastApp=null;
            try{
                var rules=ObservationRules.Current;if(rules.Blocked)return null;
                var input=new LastInput{size=(uint)Marshal.SizeOf(typeof(LastInput))};
                if(!GetLastInputInfo(ref input)||unchecked((uint)Environment.TickCount-input.time)>120000)return null;
                IntPtr h=GetForegroundWindow();uint pid;Bounds r;
                if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out pid)==0||!GetWindowRect(h,out r))return null;
                var screen=Forms.Screen.FromHandle(h).Bounds;
                var caption=new StringBuilder(512);var klass=new StringBuilder(128);
                int used=GetWindowText(h,caption,caption.Capacity);GetClassName(h,klass,klass.Capacity);
                // Titles are sampled locally, never stored, logged, copied to the conversation, or uploaded.
                if(used>=caption.Capacity-1)return null;
                using(var process=Process.GetProcessById((int)pid)){
                    var scene=new WindowScene{Process=process.ProcessName,Title=caption.ToString(),Class=klass.ToString(),Fullscreen=r.left<=screen.Left&&r.right>=screen.Right&&r.top<=screen.Top&&r.bottom>=screen.Bottom};
                    if(ObservationClassifier.Sensitive(scene,rules))return null;
                    string result=ObservationClassifier.Classify(scene,rules,hybrid);
                    if((result==null||result=="invite")&&rules.Metadata){
                        try{var info=process.MainModule.FileVersionInfo;scene.Product=(info.ProductName??"")+" "+(info.FileDescription??"");}catch{}
                        result=ObservationClassifier.Classify(scene,rules,hybrid);
                    }
                    if(h!=GetForegroundWindow())return null;LastApp=ObservationRules.NormalizeProcess(scene.Process);return result;
                }
            }catch{return null;}
        }
        public static void Test(){
            Func<string> forbidden=()=>{throw new Exception("Unexpected title access");};
            ObservationClassifier.Test();
            var g=new Glance(new Random(3));g.Reset(0);
            if(g.Poll(40000,true,forbidden)!=null||g.Poll(92000,false,forbidden)!=null)throw new Exception("Glance muted");
            string first=g.Poll(6*Minute,true,()=>"code");
            if(first==null||g.Poll(7*Minute,true,forbidden)!=null||g.Poll(29*Minute,true,()=>"code")!=null)
                throw new Exception("Glance spacing");
            if(g.Poll(34*Minute,true,()=>"sheet")==null)throw new Exception("Glance topic");
            string second=g.Poll(56*Minute,true,()=>"code");if(second==null||second==first)throw new Exception("Glance variety");
            g.Reset(58*Minute);g.Poll(60*Minute,true,forbidden);
        }
    }
}
