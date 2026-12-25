using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Xiaode {
    sealed class ObservationRules {
        public bool Metadata=true;
        public Dictionary<string,string> Groups=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Ignore=new List<string>();
        internal bool Blocked;
        static ObservationRules current;
        static string ConfigPath{get{return Path.Combine(ApiConfig.DataDir,"observation-rules.json");}}
        public static readonly string[] CategoryNames={"AI 助手","编程","终端","网页","查资料","看视频","文件","素材","设计","剪辑","三维建模","游戏","文档","表格","音频"};
        static readonly string[] CategoryIds={"agent","code","shell","web","research","video","files","assets","draw","edit","model","playing","write","sheet","music"};
        public static ObservationRules Current{
            get{
                if(Program.Demo)return new ObservationRules();
                if(current!=null)return current;
                try{
                    var r=new JavaScriptSerializer().Deserialize<ObservationRules>(File.ReadAllText(ConfigPath));
                    if(r==null||r.Groups==null||r.Ignore==null||r.Groups.Count>100||r.Ignore.Count>100)throw new InvalidDataException();
                    r.Groups=new Dictionary<string,string>(r.Groups,StringComparer.OrdinalIgnoreCase);
                    if(r.Groups.Any(x=>!ValidName(x.Key)||!CategoryIds.Contains(x.Value))||r.Ignore.Any(x=>!ValidName(x)))throw new InvalidDataException();
                    return current=r;
                }catch(FileNotFoundException){return current=new ObservationRules();}catch(DirectoryNotFoundException){return current=new ObservationRules();}catch{return current=new ObservationRules{Blocked=true};}
            }
        }
        public static string NormalizeProcess(string name){name=(name??"").Trim();return name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?name.Substring(0,name.Length-4).ToLowerInvariant():name.ToLowerInvariant();}
        static bool ValidName(string s){return !String.IsNullOrWhiteSpace(s)&&NormalizeProcess(s).Length>0&&s.Length<=100&&!Regex.IsMatch(s,@"[\\/:<>|?*=\r\n]");}
        public bool IsIgnored(string proc){return Ignore.Any(x=>NormalizeProcess(x)==proc);}
        public string GroupsText(){return String.Join(Environment.NewLine,Groups.Select(x=>x.Key+" = "+CategoryNames[Array.IndexOf(CategoryIds,x.Value)]));}
        public string IgnoreText(){return String.Join(Environment.NewLine,Ignore);}
        internal static ObservationRules Parse(string groups,string ignore,bool metadata){
            var r=new ObservationRules{Metadata=metadata};
            foreach(var raw in groups.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                var line=raw.Trim();if(line==""||line.StartsWith("#"))continue;
                var pair=line.Split(new[]{'='},2);if(pair.Length!=2||!ValidName(pair[0].Trim()))throw new ArgumentException("应用分组格式：进程名 = 类别（每行一条）。");
                string name=NormalizeProcess(pair[0]);int at=Array.IndexOf(CategoryNames,pair[1].Trim());
                if(at<0)throw new ArgumentException("类别不在支持列表中："+pair[1].Trim());
                if(r.Groups.ContainsKey(name))throw new ArgumentException("同一进程只需设置一条分组。");
                r.Groups.Add(name,CategoryIds[at]);
            }
            foreach(var raw in ignore.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                var line=raw.Trim();if(line==""||line.StartsWith("#"))continue;
                if(!ValidName(line))throw new ArgumentException("忽略列表每行只填写一个进程名，不要填写路径。");
                string n=NormalizeProcess(line);if(!r.Ignore.Contains(n))r.Ignore.Add(n);
            }
            if(r.Groups.Count>100||r.Ignore.Count>100)throw new ArgumentException("分组与忽略列表分别最多 100 项。");
            return r;
        }
        public static void IgnoreApp(string name){
            var rules=Current;
            if(rules.Blocked||String.IsNullOrWhiteSpace(name))throw new InvalidDataException();
            if(!rules.IsIgnored(name))Save(Parse(rules.GroupsText(),rules.IgnoreText()+Environment.NewLine+name,rules.Metadata));
        }
        public static void Save(ObservationRules r){
            if(Program.Demo)return;
            Directory.CreateDirectory(ApiConfig.DataDir);
            string temp=ConfigPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(temp,new JavaScriptSerializer().Serialize(r));if(File.Exists(ConfigPath))File.Replace(temp,ConfigPath,null);else File.Move(temp,ConfigPath);current=r;}
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    sealed class WindowScene {
        public string Process="",Title="",Class="",Product="";
        public bool Fullscreen;
    }
    static class ObservationClassifier {
        internal static bool Has(string s,params string[] keys){s=s??"";foreach(var k in keys)if(s.IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0)return true;return false;}
        static bool One(string p,params string[] names){return names.Any(x=>String.Equals(p,x,StringComparison.OrdinalIgnoreCase));}
        static bool Browser(string p){return One(p,"chrome","msedge","firefox","brave","vivaldi","opera","opera_gx","arc","chromium","waterfox","librewolf","thorium","360chrome","qqbrowser","sogouexplorer","zen","floorp","maxthon")||Has(p,"browser","chrome");}
        static bool Agent(string p,string text){
            return One(p,"codex","dsh","claude","claude-code","chatgpt","openai","opencode","aider","gemini","gemini-cli","trae","antigravity","cline","roo-code","copilot","chatbox","cherry-studio","cherrystudio","dify","ollama","lmstudio","lm studio","continue","openclaw","codebuddy","qoder","codewhisperer","deepseek")||
                Has(text,"codex","claude code","claude-code","opencode","open code","gemini cli","agent tool","ai agent","chatgpt","deepseek","copilot","dify","cherry studio","lm studio","openclaw","antigravity","codebuddy","qoder","trae","aider","dsh agent","dsh desktop")||
                Regex.IsMatch(text??"",@"(?i)(^|[^a-z0-9])dsh([^a-z0-9]|$)");
        }
        internal static bool Sensitive(WindowScene w,ObservationRules rules){
            string p=ObservationRules.NormalizeProcess(w.Process),t=w.Title??"";
            if(rules.Blocked||rules.IsIgnored(p)||p==""||Has(p,"xiaode","keepass","1password","bitwarden","authy","lastpass","dashlane","password","credential","wechat","weixin","telegram","whatsapp","outlook","thunderbird","discord","teams","slack","antimalware","taskmgr","lockapp","credentialui"))return true;
            if(One(p,"qq","tim","logonui","winlogon","dwm","sihost","shellexperiencehost","searchhost","startmenuexperiencehost","systemsettings","applicationframehost")&&p!="applicationframehost")return true;
            return Has(t,"无痕","隐私浏览","隐身","InPrivate","Incognito","Private Browsing","密码","验证码","密钥","支付","付款","银行","结算","身份证","医疗","病历","账户安全","登录","Password","Sign in","Log in","Login","Banking","Checkout","Payment","Authenticator","Inbox","Email","邮箱","邮件","私信","微信","Telegram","WhatsApp","Discord","会议","meeting","patient","medical record","secret key","api key","access token");
        }
        internal static string Classify(WindowScene w,ObservationRules rules,bool hybrid){
            string p=ObservationRules.NormalizeProcess(w.Process),t=w.Title??"",klass=w.Class??"",product=rules.Metadata?w.Product??"":"";
            if(Sensitive(w,rules))return null;
            if(p=="explorer"&&!One(klass,"CabinetWClass","ExploreWClass"))return null;
            string custom;if(rules.Groups.TryGetValue(p,out custom))return custom;
            if(Browser(p)){
                if(String.IsNullOrWhiteSpace(t))return null;
                if(Agent("",t))return "agent";
                if(Has(t,"GitHub","GitLab","Gitee","Bitbucket"))return "repo";
                if(Has(t,"Stack Overflow","MDN Web Docs","Microsoft Learn","Read the Docs","开发者文档","API Reference","教程","documentation","reference guide"))return "research";
                if(Has(t,"哔哩哔哩","bilibili","YouTube","爱奇艺","腾讯视频","Netflix","优酷","芒果TV","抖音","Twitch","Vimeo","视频播放"))return "video";
                if(Has(t,"Figma","Canva","Photopea","即时设计","创客贴"))return "draw";
                if(Has(t,"Google Sheets","Google 表格","在线表格","腾讯文档 表格"))return "sheet";
                if(Has(t,"Google Docs","Google 文档","语雀","在线文档","Notion"))return "write";
                if(Has(t,"Wikipedia","维基百科","百度百科",".pdf","Google 搜索","Bing","百度搜索","百度一下","知乎","搜索结果","Search Results","论文","Scholar","CNKI","arXiv","知网"))return "research";
                return "web";
            }
            if(One(p,"explorer","totalcmd","totalcmd64","dopus","files","q-dir","xyplorer","freecommander","everything")||Has(product,"file manager","directory opus","total commander"))
                return Has(t,"素材","卡图","raw","assets","footage","图库","照片","视频素材","captures")?"assets":"files";
            string all=p+" "+t+" "+product;
            if(Agent(p,all))return "agent";
            if(One(p,"windowsterminal","powershell","pwsh","cmd","wezterm-gui","alacritty","conhost","mintty","hyper","tabby","wt","wsl","ubuntu")||Has(product,"terminal emulator","windows terminal"))return "shell";
            if(One(p,"code","code - insiders","devenv","cursor","idea64","pycharm64","rider64","webstorm64","goland64","studio64","sublime_text","windsurf","zed","clion64","eclipse","datagrip64","phpstorm64","nvim","vim","notepad++")||
                Has(all,"visual studio code","visual studio","jetbrains","intellij","pycharm","android studio","code editor","eclipse ide","sublime text","source editor"))return "code";
            if(One(p,"unity","unrealeditor","ue4editor","blender","maya","3dsmax","houdini","zbrush","cinema 4d","c4d","solidworks","sldworks","fusion360","rhino","sketchup","autocad","acad")||
                Has(all,"3d modeling","blender","unreal editor","unity editor","houdini","autodesk maya","solidworks","3ds max","cinema 4d","sketchup","zbrush"))return "model";
            if(One(p,"photoshop","illustrator","krita","figma","mspaint","clipstudiopaint","sai","lightroom","lightroomclassic","captureone","darktable","rawtherapee","affinityphoto","affinitydesigner","paintdotnet","canva")||
                Has(all,"adobe photoshop","adobe illustrator","lightroom","capture one","affinity photo","affinity designer","digital drawing","clip studio","photography editor"))return "draw";
            if(One(p,"adobe premiere pro","resolve","jianyingpro","capcut","afterfx","vegas","edius","shotcut","kdenlive","filmora","obs64","obs32","obs")||
                Has(all,"premiere pro","davinci resolve","after effects","video editor","剪映","快剪辑","屏幕录制","obs studio"))return "edit";
            if(One(p,"winword","wps","notepad","typora","obsidian","notion")||Has(product,"word processor","microsoft word","note editor"))return "write";
            if(One(p,"excel","et")||Has(product,"spreadsheet","microsoft excel"))return "sheet";
            if(One(p,"powerpnt","wpp")||Has(product,"powerpoint","presentation editor"))return "slides";
            if(One(p,"acrobat","acrord32","sumatrapdf","wpspdf","zotero","calibre")||Has(product,"pdf reader","pdf viewer"))return "read";
            if(One(p,"vlc","potplayermini64","potplayer","mpv","bilibili","mpc-hc64","mpc-be64")||Has(product,"media player","video player"))return "video";
            if(One(p,"spotify","cloudmusic","qqmusic","foobar2000","audacity","fl64","reaper","ableton live")||Has(product,"audio editor","music player"))return "music";
            if(One(p,"steam","epicgameslauncher","gog galaxy","galaxyclient","battle.net","ubisoftconnect","riotclientservices","xboxpcapp","eadesktop","playnite"))return "game";
            if(One(p,"masterduel","yugiohmasterduel","valorant-win64-shipping","cs2","dota2","league of legends","eldenring","genshinimpact","yuanshen","starrail","zenlesszonezero","overwatch","minecraft.windows","minecraft","terraria","stardew valley","monsterhunterworld","monsterhunterwilds","eldenring","baldursgate3","bg3","bg3_dx11","cyberpunk2077","forza","palworld","helldivers2","warframe","ffxiv_dx11","wow","apex","r5apex","pubg","tslgame","ark","arkascended","arma3_x64","gta5","rdr2","hollow_knight","hades","hades2","hoyoplay","slaythespire","dead cells")||
                Has(t,"Master Duel","大师决斗","原神","崩坏：星穹铁道","绝区零","艾尔登法环","英雄联盟","Dota 2","Minecraft","博德之门","赛博朋克","怪物猎人","黑神话","影之刃零","明日方舟","终末地","鸣潮","星露谷","Warframe","Counter-Strike")||
                Has(p,"-win64-shipping","-win64-test","game-win64","shipping-win64","_win64_shipping","gameclient","client-win64")||
                Has(klass,"UnityWndClass","UnrealWindow","Godot_Engine","GodotEngine","SDL_app")||
                Has(product,"video game","computer game","game client","游戏客户端","powered by unity","unreal engine game"))return "playing";
            // Fullscreen alone is not proof of a game. Invite only when a visible unidentified window exists.
            if(hybrid&&!String.IsNullOrWhiteSpace(t))return "invite";
            return null;
        }
        internal static void Test(){
            var rules=new ObservationRules();
            Func<string,string,string,string,string> topic=(p,t,c,meta)=>Classify(new WindowScene{Process=p,Title=t,Class=c,Product=meta},rules,true);
            if(topic("chrome","YouTube - Chrome","","")!="video"||topic("msedge","Google 搜索 · 摄影","","")!="research"||
                topic("firefox","普通网页","","")!="web"||topic("chrome","InPrivate - GitHub","","")!=null||
                topic("chrome","支付 - 页面","","")!=null||topic("explorer","卡图素材","CabinetWClass","")!="assets"||
                topic("explorer","Downloads","CabinetWClass","")!="files"||topic("explorer","","Progman","")!=null||
                topic("dsh","DSP","","")!="agent"||topic("Codex","新任务","","")!="agent"||topic("windowsterminal","OpenCode Agent","","")!="agent"||
                topic("code","Project","","")!="code"||topic("UnknownExe","Project","","JetBrains IntelliJ IDE")!="code"||
                topic("resolve","Timeline","","")!="edit"||topic("maya","Untitled","","")!="model"||topic("lightroom","Photo","","")!="draw"||
                topic("MasterDuel","Game","","")!="playing"||topic("unknown-win64-shipping","Window","","")!="playing"||
                topic("NewGame","Title","UnityWndClass","")!="playing"||topic("Unknown","ordinary window","","")!="invite"||
                topic("telegram","Title","","")!=null||topic("codex","API Key 设置","","")!=null)throw new Exception("Expanded observation classifier");
            rules=ObservationRules.Parse("newapp = 三维建模","privateapp.exe",true);
            if(topic("newapp","Title","","")!="model"||topic("privateapp","Title","","")!=null||topic("newapp","密码","","")!=null)throw new Exception("custom rules / denylist");
            rules.Metadata=false;if(topic("UnknownExe","Project","","JetBrains IntelliJ IDE")!="invite")throw new Exception("metadata disabled");
        }
    }
    sealed class ObservationEditor:Window {
        readonly TextBox groups,ignore;
        readonly CheckBox metadata;
        readonly TextBlock status;
        public ObservationEditor(){
            Ui.Init(this,"小德 · 应用分组与忽略",620,625);MinWidth=480;MinHeight=450;
            var r=ObservationRules.Current;var root=new StackPanel{Margin=new Thickness(21,14,21,16)};
            Content=new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            root.Children.Add(Ui.Text("应用识别规则",21,Ui.Gold));
            root.Children.Add(Ui.Text("优先使用本地进程、窗口类型与标题归类；新软件可以手动指定。隐私窗口始终避让，自定义分组不能覆盖隐私规则。",13,Ui.Muted));
            metadata=new CheckBox{Content="允许读取前台应用的本地产品名称/类型（不读取文档内容）",IsChecked=r.Metadata,Foreground=Ui.Fore,Margin=new Thickness(0,8,0,8)};root.Children.Add(metadata);
            root.Children.Add(Ui.Text("自定义分组 · 每行 进程名 = 类别",15));
            root.Children.Add(Ui.Text("例如：myeditor = 编程   /   newgame = 游戏",12,Ui.Muted));
            root.Children.Add(Ui.Text("可用类别："+String.Join("、",ObservationRules.CategoryNames),12,Ui.Muted));
            groups=Ui.Edit(r.GroupsText(),true);groups.Height=125;groups.MaxLength=10000;root.Children.Add(groups);
            root.Children.Add(Ui.Text("忽略列表 · 每行一个进程名（可省略 .exe）",15));
            ignore=Ui.Edit(r.IgnoreText(),true);ignore.Height=100;ignore.MaxLength=10000;root.Children.Add(ignore);
            status=Ui.Text(r.Blocked?"规则文件无法读取，自动观察已暂停。重新保存有效规则可恢复。":"规则只保存在本机；不记录窗口标题、截图或进程历史。",12,Ui.Gold);root.Children.Add(status);
            var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            bar.Children.Add(Ui.Button("取消",()=>Close()));bar.Children.Add(Ui.Button("保存规则",Save,true));root.Children.Add(bar);
        }
        void Save(){
            if(Program.Demo)return;
            try{ObservationRules.Save(ObservationRules.Parse(groups.Text,ignore.Text,metadata.IsChecked==true));DialogResult=true;}
            catch(Exception e){status.Text=e is ArgumentException?e.Message:"规则未能保存，请检查本机存储权限。";}
        }
    }
}


