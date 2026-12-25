using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Xiaode {
    public class ChatMessage {
        public string role {get;set;}
        public string content {get;set;}
        // Local metadata, excluded from API payloads.
        public long CareUtc {get;set;}
        public ChatMessage(){}
        public ChatMessage(string r,string c){role=r;content=c;}
    }
    sealed class ApiConfig {
        public string Endpoint="https://api.openai.com/v1", Model="", Key="", Persona="你是小德，一位沉稳、可靠又有点俏皮的私人桌面伙伴。请用用户所用语言简洁自然地聊天。不假装能操作电脑或访问其他服务。";
        public int Budget=1024;
        public bool SaveHistory=true,Stream=true,Unreadable=false;
        public string Name="默认",VisionName="",VisionModel="";
        public static string DataDir {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XiaodeDesktopPet","V2");}}
        static string ConfigPath {get{return Path.Combine(DataDir,"api.json");}}
        static readonly byte[] Entropy=Encoding.UTF8.GetBytes("XiaodeDesktopPet-v2");
        public static ApiConfig Load(){return Profiles.Load();}
        internal static ApiConfig Legacy(){
            var c=new ApiConfig();
            try {
                var d=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(ConfigPath));
                c.Endpoint=Convert.ToString(d["endpoint"]);c.Model=Convert.ToString(d["model"]);c.Persona=Convert.ToString(d["persona"]);
                c.Budget=Convert.ToInt32(d["budget"]);c.SaveHistory=!d.ContainsKey("memory_v1")||Convert.ToBoolean(d["history"]);
                var protectedKey=Convert.ToString(d["protected_key"]);
                if(!String.IsNullOrEmpty(protectedKey))c.Key=Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedKey),Entropy,DataProtectionScope.CurrentUser));
            }catch {if(File.Exists(ConfigPath))c.Unreadable=true;}
            return c;
        }
        public void Save(){Profiles.Save(this);}
        public static Uri CompletionUri(string text){
            Uri u;if(!Uri.TryCreate(text.Trim(),UriKind.Absolute,out u)||!String.IsNullOrEmpty(u.UserInfo)||!String.IsNullOrEmpty(u.Query)||!String.IsNullOrEmpty(u.Fragment))throw new ArgumentException("API 地址不正确：请填写完整 Base URL。");
            if(String.IsNullOrWhiteSpace(u.Host)||text.Trim().Contains(" ")||text.Contains("\\")||!String.IsNullOrEmpty(u.Query))throw new ArgumentException("请核对接口域名和路径，地址中不能包含空格或反斜杠。");
            if(u.Scheme!="https" && !(u.Scheme=="http"&&u.IsLoopback))throw new ArgumentException("远程 API 必须使用 HTTPS；本机 localhost 可使用 HTTP。");
            string url=u.AbsoluteUri.TrimEnd('/');
            return new Uri(url.EndsWith("/chat/completions",StringComparison.OrdinalIgnoreCase)?url:url+"/chat/completions");
        }
        public void Validate(){
            var u=CompletionUri(Endpoint);
            if(String.IsNullOrWhiteSpace(Model)) throw new ArgumentException("请填写模型 ID。");
            if(!u.IsLoopback&&String.IsNullOrWhiteSpace(Key)) throw new ArgumentException("请先填写 API Key。");
            if(Budget<0||Budget>32768)throw new ArgumentException("输出 token 上限应为 0 到 32768。");
        }
    }
    sealed class ApiClient {
        static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=4*1024*1024};}
        public static string Body(ApiConfig config,List<ChatMessage> history,bool motions=false,string recall="",bool stream=false){
            var messages=new List<object>();
            string persona=config.Persona+(motions?Trick.Prompt:"")+(recall??"");
            int start=history.Count,chars=0;
            while(start>0&&history.Count-start<24){
                int size=history[start-1].content.Length;
                if(start<history.Count-1&&chars+size>14000)break;
                start--;chars+=size;
            }
            if(history.Count>=2&&history[history.Count-2].CareUtc>0){
                persona+="\n你上一条消息是你主动向用户搭的话。用户可能用很短的回答接话，请延续刚才的话题，不要重复问候。";
            }
            if(!String.IsNullOrWhiteSpace(persona))messages.Add(new {role="system",content=persona});
            for(int i=start;i<history.Count;i++){
                var m=history[i];
                messages.Add(new {role=m.role,content=m.content});
            }
            var payload=new Dictionary<string,object>{{"model",config.Model},{"messages",messages},{"stream",stream}};
            if(config.Budget>0)payload[ApiConfig.CompletionUri(config.Endpoint).Host.Equals("api.openai.com",StringComparison.OrdinalIgnoreCase)?"max_completion_tokens":"max_tokens"]=config.Budget;
            return Json().Serialize(payload);
        }
        public static string Parse(string text){return ChatDiagnostics.Parse(text,200,"");}
        public static Task<string> Send(ApiConfig c,List<ChatMessage> h,CancellationToken token,HttpMessageHandler mock=null,bool motions=false,string recall=""){
            return Post(c,Body(c,h,motions,recall),token,mock);
        }
        public static Task<string> SendPicture(ApiConfig c,byte[] data,CancellationToken token,HttpMessageHandler mock=null){
            return VisionApi.Send(c,data,token,mock);
        }
        internal static async Task<string> Post(ApiConfig c,string body,CancellationToken token,HttpMessageHandler mock){
            c.Validate(); Uri endpoint=ApiConfig.CompletionUri(c.Endpoint);
            using(var handler=mock??new HttpClientHandler{AllowAutoRedirect=false,UseProxy=!endpoint.IsLoopback})
            using(var client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=4194304})
            using(var request=new HttpRequestMessage(HttpMethod.Post,endpoint)){
                if(!String.IsNullOrWhiteSpace(c.Key))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",c.Key.Trim());
                request.Content=new StringContent(body,Encoding.UTF8,"application/json");
                using(var response=await client.SendAsync(request,token)){
                    string payload=response.Content==null?"":await response.Content.ReadAsStringAsync();
                    return ChatDiagnostics.Parse(payload,(int)response.StatusCode,c.Key);
                }
            }
        }
        sealed class MockHandler:HttpMessageHandler {
            public bool CheckFollowUp;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
                if(request.Method!=HttpMethod.Post||request.RequestUri.ToString()!="https://api.openai.com/v1/chat/completions"||request.Headers.Authorization==null||request.Headers.Authorization.Parameter!="dummy")throw new InvalidDataException("Request validation failed");
                string data=await request.Content.ReadAsStringAsync();
                if(!data.Contains("test")||!data.Contains("max_completion_tokens"))throw new InvalidDataException("Request payload failed");
                if(CheckFollowUp){
                    var root=Json().Deserialize<Dictionary<string,object>>(data);
                    var messages=(System.Collections.IList)root["messages"];
                    var previous=(Dictionary<string,object>)messages[messages.Count-2];
                    var reply=(Dictionary<string,object>)messages[messages.Count-1];
                    if((string)previous["role"]!="assistant"||(string)previous["content"]!="晚上吃啥？"||
                        (string)reply["role"]!="user"||(string)reply["content"]!="面条"||data.Contains("CareUtc"))
                        throw new Exception("Greeting request payload");
                }
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"choices\":[{\"message\":{\"content\":\"Mock OK[[动作:挥手]]\"}}]}",Encoding.UTF8,"application/json")};
            }
        }
        public static void Test(){
            var c=new ApiConfig{Endpoint="https://api.openai.com/v1",Model="test",Key="dummy"};
            if(ApiConfig.CompletionUri(c.Endpoint).ToString()!="https://api.openai.com/v1/chat/completions")throw new Exception("endpoint");
            if(!Body(c,new List<ChatMessage>{new ChatMessage("user","你好")}).Contains("max_completion_tokens"))throw new Exception("payload");
            if(Parse("{\"choices\":[{\"message\":{\"content\":\"你好，link！\"}}]}")!="你好，link！")throw new Exception("parse");
            try { ApiConfig.CompletionUri("http://example.com/v1");throw new Exception("insecure endpoint accepted"); } catch(ArgumentException){}
            var followUp=new List<ChatMessage>{new ChatMessage("assistant","晚上吃啥？"){CareUtc=DateTime.UtcNow.Ticks},new ChatMessage("user","面条")};
            Send(c,followUp,CancellationToken.None,new MockHandler{CheckFollowUp=true},true).GetAwaiter().GetResult();
            var answer=Send(c,new List<ChatMessage>{new ChatMessage("user","你好")},CancellationToken.None,new MockHandler(),true).GetAwaiter().GetResult();
            Trick mapped;if(Trick.Decode(answer,out mapped)!="Mock OK"||mapped.Id!=3)throw new Exception("mock flow");
            if(!Body(c,new List<ChatMessage>(),true).Contains("星光连跳")||Body(c,new List<ChatMessage>()).Contains("星光连跳"))throw new Exception("Chat action prompt");
        }
    }

    static class Ui {
        public static SolidColorBrush Ink(string s) {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze();return b;
        }
        public static readonly Brush Bg=Ink("#191D2C"), Panel=Ink("#272D42"), Fore=Ink("#F2F3FF"),
            Muted=Ink("#B1BAD5"), Accent=Ink("#ADBFFF"), Gold=Ink("#FFD38B"), Line=Ink("#414961");
        public static TextBlock Text(string s,double size=14,Brush color=null){
            return new TextBlock{Text=s,FontSize=size,Foreground=color??Fore,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};
        }
        static readonly ControlTemplate rounded=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
                <Border Name='face' Background='{TemplateBinding Background}' CornerRadius='9' Padding='{TemplateBinding Padding}'>
                  <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='face' Property='Background' Value='#465477'/><Setter Property='Foreground' Value='White'/></Trigger>
                  <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='face' Property='BorderBrush' Value='#FFCE80'/><Setter TargetName='face' Property='BorderThickness' Value='1'/></Trigger>
                  <Trigger Property='IsPressed' Value='True'><Setter TargetName='face' Property='Opacity' Value='.65'/></Trigger>
                  <Trigger Property='IsEnabled' Value='False'><Setter TargetName='face' Property='Opacity' Value='.42'/></Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>");
        public static Button Button(string label,Action onClick,bool primary=false){
            var b=new Button{Content=label,Background=primary?Accent:Panel,Foreground=primary?Bg:Fore,
                Padding=new Thickness(11,7,11,7),Margin=new Thickness(3),FontSize=13,Template=rounded,Cursor=Cursors.Hand};
            b.Click+=(s,e)=>onClick(); return b;
        }
        public static Button Icon(string glyph,string hint,Action action,bool primary=false){
            var b=Button(glyph,action,primary);b.FontFamily=new FontFamily("Segoe MDL2 Assets");
            b.Width=b.Height=32;b.Padding=new Thickness(0);b.FontSize=15;b.ToolTip=hint;
            System.Windows.Automation.AutomationProperties.SetName(b,hint);return b;
        }
        public static TextBox Edit(string value, bool multi=false) {
            return new TextBox{Text=value,Background=Panel,Foreground=Fore,CaretBrush=Gold,SelectionBrush=Accent,BorderBrush=Line,Padding=new Thickness(8),FontSize=14,TextWrapping=TextWrapping.Wrap,AcceptsReturn=multi,VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled};
        }
        public static void Init(Window w,string title,double width,double height){
            w.Title=title;w.Width=width;w.Height=Math.Min(height,SystemParameters.WorkArea.Height);
            w.Background=Bg;w.Foreground=Fore;w.FontFamily=new FontFamily("Microsoft YaHei UI");w.UseLayoutRounding=true;
            w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        }
        public static Border Card(UIElement child,int pad=12){
            return new Border{Background=Bg,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(18),Margin=new Thickness(10),Padding=new Thickness(pad),Child=child,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=15,ShadowDepth=3,Direction=270,Opacity=.35}};
        }
        public static void Float(Window w,Window owner,string name){
            Init(w,name,366,120);w.WindowStyle=WindowStyle.None;w.ResizeMode=ResizeMode.NoResize;
            w.WindowStartupLocation=WindowStartupLocation.Manual;w.AllowsTransparency=true;w.Background=Brushes.Transparent;
            w.ShowInTaskbar=false;w.ShowActivated=false;w.Owner=owner;w.SizeToContent=SizeToContent.Height;
        }
        public static void Fade(Window w,bool enter,Action finish=null){
            var anim=new System.Windows.Media.Animation.DoubleAnimation(enter?0:1,enter?1:0,TimeSpan.FromMilliseconds(enter?180:115));
            if(finish!=null)anim.Completed+=(s,e)=>finish();
            w.BeginAnimation(UIElement.OpacityProperty,anim);
            if(enter){
                var shift=new TranslateTransform();((FrameworkElement)w.Content).RenderTransform=shift;
                shift.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(5,0,TimeSpan.FromMilliseconds(190)){EasingFunction=new System.Windows.Media.Animation.QuadraticEase()});
            }
        }
    }
    sealed class ChatWindow : Window {
        ApiConfig config;
        readonly Window pet;
        readonly PopupBubble bubble;
        readonly Action<int> petState;
        readonly Action<Trick> replyMotion;
        readonly Action tools,collapse;
        readonly Func<string,string> local;
        readonly List<ChatMessage> history=new List<ChatMessage>();
        readonly TextBox input;
        readonly TextBlock status,placeholder;
        readonly Button send,settings,newChat;
        CancellationTokenSource cancellation;
        string last="";
        long greetAt;
        public bool Busy {get{return cancellation!=null;}}
        public ChatWindow(Window owner,PopupBubble reply,Action<int> state,Action openTools,Action close,Func<string,string> command,Action showActions,Action<Trick> react,bool preview=false){
            replyMotion=react;
            config=preview?new ApiConfig():ApiConfig.Load();
            pet=owner;bubble=reply;petState=state;tools=openTools;collapse=close;local=command;
            Ui.Float(this,pet,"小德 · 对话");
            var stack=new StackPanel();
            var line=new DockPanel();
            send=Ui.Icon("\uE724","发送  ·  Enter",Submit,true);
            send.Width=send.Height=38;send.Margin=new Thickness(8,0,0,0);
            send.VerticalAlignment=VerticalAlignment.Bottom;DockPanel.SetDock(send,Dock.Right);line.Children.Add(send);
            var editor=new Grid();
            input=Ui.Edit("",true);input.MaxLength=8000;input.MinLines=1;input.MaxLines=3;input.MaxHeight=78;
            input.VerticalContentAlignment=VerticalAlignment.Center;input.MinHeight=38;
            input.BorderThickness=new Thickness(0);input.Background=Brushes.Transparent;input.Padding=new Thickness(6,7,4,7);
            input.ToolTip="Enter 发送   ·   Shift+Enter 换行   ·   Esc 收起";
            placeholder=Ui.Text("和小德说点什么…",14,Ui.Muted);placeholder.Margin=new Thickness(10,0,0,0);
            placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.IsHitTestVisible=false;
            editor.Children.Add(input);editor.Children.Add(placeholder);
            line.Children.Add(new Border{Background=Ui.Panel,CornerRadius=new CornerRadius(10),Child=editor});
            stack.Children.Add(line);
            var bar=new DockPanel{Margin=new Thickness(1,7,0,0)};
            var buttons=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(buttons,Dock.Right);
            settings=Ui.Icon("\uE713","模型设置",Settings);
            newChat=Ui.Icon("\uE710","归档并开始新话题 · 保留记忆",Clear);
            foreach(var b in new[]{Ui.Icon("\uE916","日常工具  ·  Ctrl+T",tools),
                Ui.Icon("\uE81C","当前话题存档  ·  Ctrl+H",History),Ui.Icon("\uE8F1","小德的记忆本 · Ctrl+B",OpenBook),newChat,settings,Ui.Icon("\uE70D","收起  ·  Esc",collapse)}){
                b.Background=Brushes.Transparent;b.Foreground=Ui.Muted;b.Width=28;b.Height=24;b.Margin=new Thickness(2,0,0,0);b.FontSize=14;
                buttons.Children.Add(b);
            }
            bar.Children.Add(buttons);
            status=Ui.Text("",11,Ui.Muted);status.TextTrimming=TextTrimming.CharacterEllipsis;status.TextWrapping=TextWrapping.NoWrap;
            status.Margin=new Thickness(4,0,0,0);status.VerticalAlignment=VerticalAlignment.Center;
            status.Cursor=Cursors.Hand;status.ToolTip="查看本地指令";status.MouseLeftButtonDown+=(s,e)=>{if(!Busy)Respond(Help);};
            bar.Children.Add(status);stack.Children.Add(bar);
            Content=new Grid{Children={Ui.Card(stack,11)}};
            input.TextChanged+=(s,e)=>{placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
                if(!Busy){Refresh();if(input.Text.Length==1)petState(6);}};
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.OemComma&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;((PetWindow)pet).OpenSettings();}
                else if(e.Key==Key.M&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;showActions();}
                else if(e.Key==Key.Escape){collapse();e.Handled=true;}
                else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.B){OpenBook();e.Handled=true;}
                else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.H){History();e.Handled=true;}
                else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.T){tools();e.Handled=true;}
                else if(input.IsKeyboardFocused&&e.Key==Key.Enter&&(Keyboard.Modifiers&ModifierKeys.Shift)==0){e.Handled=true;if(!Busy)Submit();}
            };
            Closing+=(s,e)=>{e.Cancel=true;collapse();};
            SizeChanged+=(s,e)=>Place();pet.LocationChanged+=(s,e)=>Place();pet.SizeChanged+=(s,e)=>Place();
            if(!preview)LoadHistory();Refresh();
        }
        const string Help="本地指令  ·  不联网\n/记忆   /记住 我喜欢喝茶\n/动作   /随机   /动作 比心\nCtrl + M 打开动作面板\n/专注 25     /休息 5\n/提醒 15 起身走走\n/时间        /跳跃        /摸摸\n\n点齿轮连接模型，Shift + Enter 换行。";
        void Place(){if(IsVisible)Anchor.Align(this,pet,false);}
        internal static bool Recent(ChatMessage msg){
            if(msg==null||msg.CareUtc<=0)return false;
            long age=DateTime.UtcNow.Ticks-msg.CareUtc;
            return age>=0&&age<TimeSpan.FromMinutes(90).Ticks;
        }
        void Expire(){
            if(history.Count==0)return;
            var tail=history[history.Count-1];
            if(tail.CareUtc<=0||Recent(tail))return;
            if(greetAt==tail.CareUtc){last="";greetAt=0;}
            history.RemoveAt(history.Count-1);
        }
        public void Hear(ChatMessage msg){
            if(!Recent(msg)||Busy)return;
            // Only the latest unanswered greeting remains in the current conversation.
            if(history.Count>0&&history[history.Count-1].CareUtc>0)history.RemoveAt(history.Count-1);
            history.Add(msg);
            if(!Enabled&&history.Count>100)history.RemoveRange(0,history.Count-100);
            last=msg.content;greetAt=msg.CareUtc;
            SaveHistory();
        }
        internal void CheckCareContext(string text){
            if(!Program.Demo||last!=text||history.Count!=1||history[0].role!="assistant")throw new Exception("Greeting handoff");
            Hear(new ChatMessage("assistant","晚上吃啥？"){CareUtc=DateTime.UtcNow.Ticks});
            if(history.Count!=1)throw new Exception("Pending greeting collapse");
            var inputData=new List<ChatMessage>(history){new ChatMessage("user","面条")};
            var json=ApiClient.Body(config,inputData,true);
            if(json.Contains("CareUtc")||!json.Contains("晚上吃啥？")||json.IndexOf("面条")<json.IndexOf("晚上吃啥？"))throw new Exception("Care context");
            history[0].CareUtc=greetAt=DateTime.UtcNow.AddHours(-2).Ticks;Expire();
            if(history.Count!=0||last!="")throw new Exception("Expired greeting");
        }
        public void Open(){
            Expire();
            Width=Math.Min(366,Anchor.Area(pet).Width);Anchor.Align(this,pet,false);
            IsHitTestVisible=true;if(!IsVisible)Show();Place();Ui.Fade(this,true);Activate();input.Focus();
            if(Busy){bubble.Say("让我想想…",true,true);if(partial!="")bubble.StreamText(partial);}
            else bubble.Say(last!=""?last:(String.IsNullOrWhiteSpace(config.Model)?
                "我在。试试输入 /专注 25，或点下方齿轮连接模型。":"我在。今天过得怎么样？"),true);
        }
        public void Fold(){if(IsVisible){IsHitTestVisible=false;Ui.Fade(this,false,()=>{Hide();IsHitTestVisible=true;});}}
        void Refresh(){
            status.Text=Busy?"●   思考中…":input.Text.TrimStart().StartsWith("/")?"✦   本地指令  ·  点击查看":
                String.IsNullOrWhiteSpace(config.Model)?"✦   本地模式  ·  指令":"●   "+config.Model;
            status.Foreground=Busy?Ui.Gold:Ui.Accent;
            if(!Busy&&!config.SaveHistory&&!input.Text.StartsWith("/"))status.Text="临时对话 · 不保存";
            if(!Busy&&(saveFailed||book!=null&&(book.Blocked||book.Warning!=""))){
                status.Text=saveFailed?"未保存 · 检查记忆本":book.Warning;status.Foreground=Ui.Gold;status.ToolTip=status.Text;
            }else status.ToolTip="查看本地指令";
            send.Content=Busy?"\uE71A":"\uE724";send.ToolTip=Busy?"停止生成":"发送  ·  Enter";
            input.IsReadOnly=Busy;settings.IsEnabled=newChat.IsEnabled=!Busy;
        }
        void Respond(string text){
            greetAt=0;last=text;if(IsVisible)bubble.Say(text,true);
        }
        internal void DemoTest(){
            if(!Program.Demo)throw new Exception();
            book=new MemoryStore(System.IO.Path.GetTempPath(),"https://demo.invalid/v1");
            book.Data.Log.Add(new ChatMessage("user","之前的话题"));
            book.Data.Start=1;
            book.Data.Log.Add(new ChatMessage("user","我喜欢喝茶"));
            book.Data.Log.Add(new ChatMessage("assistant","哪种茶？"));
            ResumeBook();
            if(last!="哪种茶？"||offset!=1||history.Count!=2)throw new Exception("Resume conversation");
            Fact.Learn(book.Data.Notes,"我喜欢喝茶");
            var next=new List<ChatMessage>(history){new ChatMessage("user","今天喝什么？")};
            string body=ApiClient.Body(config,next,true,Fact.Context(book.Data.Notes,"今天喝什么？"));
            if(body.Contains("之前的话题")||!body.Contains("用户以往自述"))throw new Exception("Context boundary");
            book=null;history.Clear();offset=0;last="";
            input.Text="草稿";Submit();
            if(input.Text!="草稿"||Busy)throw new Exception("unconfigured send");
            input.Text="/时间";Submit();
            if(input.Text!=""||last==""||history.Count!=0)throw new Exception("local command");
            input.Text="小德，给我比个心吧";Submit();
            if(input.Text!=""||history.Count!=0||last!=Trick.Find("比心").Reply)throw new Exception("Action routing");
            AcceptReply("晚安。[[动作:困困点头]]");
            if(history.Count!=1||history[0].content!="晚安。"||last!="晚安。")throw new Exception("Hidden marker");
            history.Clear();
            input.Text="一\n二\n三\n四";UpdateLayout();
            if(Top+ActualHeight>Anchor.Area(pet).Bottom+2)throw new Exception("multiline positioning");
            input.Clear();
        }
        void History(){if(!Busy)((PetWindow)pet).OpenSettings(4,1);}
        MemoryStore book;
        int offset;
        bool saveFailed;
        public string Hints {get{return Enabled&&book.Data.Recall?Fact.Hints(book.Data.Notes):"";}}
        bool Enabled {get{return !Program.Demo&&config.SaveHistory&&book!=null&&!book.Blocked;}}
        void LoadHistory(){
            book=null;history.Clear();offset=0;last="";greetAt=0;saveFailed=false;
            if(Program.Demo)return;
            if(!config.SaveHistory){MemoryStore.CacheHints("");return;}
            try{
                book=MemoryStore.Shared(MemoryStore.Home,config.Endpoint,true);
                if(!book.Blocked)ResumeBook();
                MemoryStore.CacheHints(Hints);
            }catch{saveFailed=true;}
        }
        void ResumeBook(){
            history.Clear();last="";greetAt=0;
            var log=book.Data.Log;
            offset=Math.Max(book.Data.Start,log.Count-100);
            history.AddRange(log.GetRange(offset,log.Count-offset));Expire();
            if(history.Count>0&&history[history.Count-1].role=="assistant"){
                last=history[history.Count-1].content;greetAt=history[history.Count-1].CareUtc;
            }
        }
        void SaveHistory(string prompt=null,List<string> learned=null){
            if(!Enabled)return;
            try{
                var d=book.Data.Copy();
                d.Log.RemoveRange(offset,d.Log.Count-offset);d.Log.AddRange(history);
                if(prompt!=null&&d.Learn&&!Fact.Sensitive(prompt)){
                    if(learned!=null)foreach(var s in learned)if(!d.Notes.Exists(f=>f.Text==s))d.Notes.Add(new Fact(s,false));
                    Fact.Learn(d.Notes,prompt);
                }
                book.Commit(d,false);if(prompt!=null)MemoryStore.CacheHints(Hints);saveFailed=false;
                if(history.Count>100){offset+=history.Count-100;history.RemoveRange(0,history.Count-100);}
            }catch{saveFailed=true;}
            Refresh();
        }
        public void OpenBook(){if(!Busy)((PetWindow)pet).OpenSettings(4);}
        internal bool MissingStore {get{return Saving&&book==null;}}
        internal bool Saving {get{return config.SaveHistory;}}
        internal bool SafeToMove {get{return !Busy&&!saveFailed;}}
        internal MemoryStore CurrentStore(){
            if(!Saving){
                var temp=new MemoryStore(System.IO.Path.GetTempPath(),"https://temporary.invalid/v1");
                temp.Data.Log.AddRange(history);return temp;
            }
            if(book==null&&!saveFailed)LoadHistory();
            if(book!=null)return book;
            var unavailable=new MemoryStore(System.IO.Path.GetTempPath(),"https://unavailable.invalid/v1");
            unavailable.Blocked=true;unavailable.Warning="无法读取记忆目录，请检查磁盘、权限或路径。";
            return unavailable;
        }
        internal void SetSaving(bool on){
            if(config.SaveHistory==on)return;
            if(!SafeToMove)throw new InvalidOperationException();
            config.SaveHistory=on;
            try{config.Save();}catch{config.SaveHistory=!on;throw;}
            SyncMemory(true,false);
        }
        internal void SyncMemory(bool relocate,bool restore){
            if(relocate)LoadHistory();
            else if(restore){ResumeBook();saveFailed=false;}
            MemoryStore.CacheHints(Hints);Refresh();
            if((relocate||restore)&&IsVisible)bubble.Say(last!=""?last:Saving?"记忆本已更新。":"已进入临时会话。",true);
        }
        void Settings(){if(!Busy)((PetWindow)pet).OpenSettings(3);input.Focus();}
        public ModelEditor ModelPage(Window host,Action<bool> testing){
            return new ModelEditor(host,config,next=>{
                bool saved=config.SaveHistory;config=next;
                if(saved!=config.SaveHistory)LoadHistory();
                Refresh();if(IsVisible)Respond("设置已保存。下次聊天将使用新配置。");
            },testing);
        }
        void Clear(){
            if(Busy)return;
            if(config.SaveHistory&&!Enabled){Respond("记忆本暂时不可写。请先检查备份。");return;}
            if(history.Count>0){
                if(MessageBox.Show(this,Enabled?"把当前话题存入回顾，开始新话题？长期记忆会保留。":"结束当前临时对话？本次内容没有保存。","新话题",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                if(Enabled){
                    try{
                        var d=book.Data.Copy();d.Log.RemoveRange(offset,d.Log.Count-offset);d.Log.AddRange(history);
                        d.Start=d.Log.Count;book.Commit(d,true);offset=d.Start;saveFailed=false;
                    }catch{Respond("未能安全归档，当前对话已保留。");return;}
                }
            }
            history.Clear();Respond("新的话题，从这里开始。");
        }
        string MemoryCommand(string prompt){
            if(prompt=="/记忆"){OpenBook();return "可以随时在记忆本里改正我。";}
            if(!prompt.StartsWith("/记住 "))return null;
            if(!Enabled)return "请先在记忆本中开启本机保存。";
            string value=prompt.Substring(4).Trim();
            if(value.Length==0||value.Length>160||Fact.Sensitive(value))return "请写一句不含敏感信息的话，最多 160 字。";
            if(book.Data.Notes.Exists(f=>f.Text==value))return "这件事我已经记着了。";
            try{var d=book.Data.Copy();d.Notes.Add(new Fact(value,true));book.Commit(d,false);MemoryStore.CacheHints(Hints);return "嗯，写进记忆本了。";}
            catch{return "没能写入，原来的记忆还在。请检查备份页。";}
        }
        void AcceptReply(string raw){
            var learned=new List<string>();Trick reaction;string answer=Trick.Decode(LiveChat.Extract(raw,learned),out reaction);if(String.IsNullOrWhiteSpace(answer))throw new InvalidDataException();
            history.Add(new ChatMessage("assistant",answer));
            if(!Enabled&&history.Count>100)history.RemoveRange(0,history.Count-100);
            SaveHistory(history.Count>=2&&history[history.Count-2].role=="user"?history[history.Count-2].content:null,learned);replyMotion(reaction);Respond(answer);
        }
        string partial="";
        public void PictureReply(string text){
            if(Busy)return;
            history.Add(new ChatMessage("assistant",text));SaveHistory();last=text;greetAt=0;
        }
        async void Submit(){
            if(Busy){cancellation.Cancel();return;}
            string prompt=input.Text.Trim();if(prompt==""){input.Focus();return;}
            string result=MemoryCommand(prompt)??local(prompt);
            if(result!=null||prompt.StartsWith("/")){
                if(result!=null)input.Clear();
                Respond(result??Help);input.Focus();return;
            }
            try{config.Validate();}catch(ArgumentException){Respond("先点下方齿轮设置模型吧。消息会留在输入框里，配置好后再发送。");input.Focus();return;}
            Expire();input.Clear();var message=new ChatMessage("user",prompt);history.Add(message);
            cancellation=new CancellationTokenSource();Refresh();petState(7);bubble.Say("让我想想…",true,true);
            try{
                string recall=Enabled&&book.Data.Recall?Fact.Context(book.Data.Notes,prompt):"";
                var active=cancellation;partial="";
                string raw=await LiveChat.Send(config,history,recall,Enabled&&book.Data.Learn,
                    value=>Dispatcher.BeginInvoke(new Action(()=>{
                        if(active!=cancellation||active.IsCancellationRequested)return;
                        partial=value;if(IsVisible)bubble.StreamText(value);
                    })),active.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                AcceptReply(raw);
            }catch(OperationCanceledException){history.Remove(message);input.Text=prompt;Respond(cancellation.IsCancellationRequested?"已停止，草稿还在。":"请求超时，草稿已保留。");petState(0);}
            catch(Exception e){history.Remove(message);input.Text=prompt;Respond(e is InvalidOperationException&&e.Message.StartsWith("API 请求失败")?e.Message:"没收到有效回复。请检查网络、模型和连接设置，草稿已保留。");petState(5);}
            finally{partial="";cancellation.Dispose();cancellation=null;Refresh();if(IsActive)input.Focus();}
        }
        public void Shutdown(){if(Busy)cancellation.Cancel();Hide();}
    }
}
