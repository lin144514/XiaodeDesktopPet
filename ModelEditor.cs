using System;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Xiaode {
    sealed class ModelEditor:DockPanel {
        ApiConfig original;
        readonly TextBox preset,vision;
        readonly ComboBox visual=new ComboBox();
        readonly CheckBox streaming=new CheckBox{Content="流式输出  ·  逐段显示聊天回复",Foreground=Ui.Fore,Margin=new Thickness(0,7,0,7)};
        readonly WrapPanel saved=new WrapPanel();
        List<ApiConfig> Available(){
            if(!Program.Demo)return Profiles.Read().Items;
            return new List<ApiConfig>{original,new ApiConfig{Name="视觉示例",Endpoint="https://vision.invalid/v1",Model="image-only",Key="demo-key"}};
        }
        void Presets(){
            saved.Children.Clear();visual.Items.Clear();visual.Items.Add("跟随主聊天接口");
            var list=Available();
            foreach(var item in list){
                var choice=item;
                var b=Ui.Button(choice.Name,()=>SwitchTo(choice),choice.Name==original.Name);b.MaxWidth=155;saved.Children.Add(b);
                visual.Items.Add(choice.Name);
            }
            visual.SelectedIndex=Math.Max(0,visual.Items.IndexOf(original.VisionName));
        }
        void SwitchTo(ApiConfig c){
            if(Busy||Program.Demo)return;
            if(Dirty&&MessageBox.Show(host,"放弃未保存的修改并启用此预设？","切换预设",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try{
                c.SaveHistory=original.SaveHistory;c.Save();original=c;apply(c);preset.Text=c.Name;ep.Text=c.Endpoint;model.Text=c.Model;persona.Text=c.Persona;
                budget.Text=c.Budget.ToString();key.Clear();clearKey.IsChecked=false;streaming.IsChecked=c.Stream;
                vision.Text=c.VisionModel;Presets();Changed();Dirty=false;
                Status("已启用  ·  "+c.Name,"当前话题和记忆继续保留。",Ui.Gold);
            }catch{Error("切换失败","无法读取或写入本机预设。");}
        }
        readonly Window host;
        readonly Action<ApiConfig> apply;
        readonly Action<bool> testing;
        readonly TextBox ep,model,persona,budget;
        readonly PasswordBox key;
        readonly CheckBox clearKey;
        readonly TextBlock info,headline,detail;
        readonly Button test,testImage,save,stop;
        bool visualTest;
        readonly ProgressBar progress;
        readonly StackPanel root;
        readonly ScrollViewer messages;
        readonly DispatcherTimer clock=new DispatcherTimer();
        readonly Stopwatch watch=new Stopwatch();
        CancellationTokenSource request;
        public bool Dirty {get;private set;}
        public bool Busy {get{return request!=null;}}
        public ModelEditor(Window owner,ApiConfig c,Action<ApiConfig> accepted,Action<bool> state){
            host=owner;original=c;apply=accepted;testing=state;
            var footer=new StackPanel{Margin=new Thickness(0,10,0,0)};
            DockPanel.SetDock(footer,Dock.Bottom);Children.Add(footer);
            var summary=new StackPanel();headline=Ui.Text("",14,Ui.Gold);headline.FontWeight=FontWeights.SemiBold;
            headline.Margin=new Thickness(0,1,0,3);summary.Children.Add(headline);
            detail=Ui.Text("",12,Ui.Muted);detail.Margin=new Thickness(0,1,0,2);
            messages=new ScrollViewer{MaxHeight=88,Content=detail,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};summary.Children.Add(messages);
            progress=new ProgressBar{Foreground=Ui.Accent,Background=Ui.Line,BorderThickness=new Thickness(0),Height=3,Margin=new Thickness(0,6,0,0),Visibility=Visibility.Collapsed};
            summary.Children.Add(progress);
            footer.Children.Add(new Border{Background=Ui.Panel,CornerRadius=new CornerRadius(10),Padding=new Thickness(13,9,13,9),Child=summary});
            var actions=new DockPanel{Margin=new Thickness(-3,6,-3,0)};
            save=Ui.Button("保存配置",Save,true);test=Ui.Button("测试对话",()=>Begin(false));testImage=Ui.Button("测试视觉",()=>Begin(true));stop=Ui.Button("停止测试",Cancel);stop.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(save,Dock.Right);actions.Children.Add(save);
            var left=new StackPanel{Orientation=Orientation.Horizontal};left.Children.Add(test);left.Children.Add(testImage);left.Children.Add(stop);
            actions.Children.Add(left);footer.Children.Add(actions);
            root=new StackPanel{Margin=new Thickness(0,0,10,2)};
            Children.Add(new ScrollViewer{Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            root.Children.Add(Ui.Text("常用预设  ·  点击启用，改名保存可新增",13,Ui.Gold));root.Children.Add(saved);
            preset=Ui.Edit(c.Name);root.Children.Add(preset);
            root.Children.Add(Ui.Text("聊天共享近期上下文和相关记忆。切换前请确认你信任目标服务。",12,Ui.Muted));
            root.Children.Add(Ui.Text("OpenAI 兼容的 Chat Completions 接口  ·  截图另需识图支持",12,Ui.Muted));
            var providers=new WrapPanel{Margin=new Thickness(-3,4,0,6)};
            root.Children.Add(providers);
            root.Children.Add(Ui.Text("API Base URL"));ep=Ui.Edit(c.Endpoint);root.Children.Add(ep);
            root.Children.Add(Ui.Text("模型 ID（在服务商控制台查看）"));model=Ui.Edit(c.Model);root.Children.Add(model);
            root.Children.Add(Ui.Text("API Key（仅本机加密保存）"));
            key=new PasswordBox{Padding=new Thickness(8),Background=Ui.Panel,Foreground=Ui.Fore,BorderBrush=Ui.Line};root.Children.Add(key);
            
            info=Ui.Text(String.IsNullOrEmpty(c.Key)?"尚未设置密钥。":"已保存密钥。相同接口留空即可保留。",12,Ui.Muted);root.Children.Add(info);
            clearKey=new CheckBox{Content="清除之前保存的密钥",Foreground=Ui.Fore,Margin=new Thickness(0,4,0,6)};root.Children.Add(clearKey);
            root.Children.Add(Ui.Text("回复 token 上限（0 使用服务商默认值）"));budget=Ui.Edit(c.Budget.ToString());root.Children.Add(budget);
            streaming.IsChecked=c.Stream;root.Children.Add(streaming);
            root.Children.Add(Ui.Text("截图吐槽  ·  视觉接口预设",13,Ui.Gold));visual.Height=30;root.Children.Add(visual);
            root.Children.Add(Ui.Text("视觉模型 ID（留空沿用上方所选接口的模型）",12,Ui.Muted));vision=Ui.Edit(c.VisionModel);root.Children.Add(vision);
            try{Presets();}catch{root.IsEnabled=false;save.IsEnabled=test.IsEnabled=testImage.IsEnabled=false;Error("预设不可读取","原文件已保留，请检查当前 Windows 账户。");return;}
            preset.TextChanged+=(s,e)=>Changed();vision.TextChanged+=(s,e)=>Changed();visual.SelectionChanged+=(s,e)=>Changed();streaming.Click+=(s,e)=>Changed();
            root.Children.Add(Ui.Text("小德的人设"));persona=Ui.Edit(c.Persona,true);persona.Height=74;root.Children.Add(persona);
            var names=new[]{"OpenAI","DeepSeek","Gemini","OpenRouter","Ollama"};
            for(int i=0;i<names.Length;i++){
                int choice=i+1;
                var pick=Ui.Button(names[i],()=>{
                switch(choice){
                    case 1:ep.Text="https://api.openai.com/v1";model.Text="";break;
                    case 2:ep.Text="https://api.deepseek.com";model.Text="";break;
                    case 3:ep.Text="https://generativelanguage.googleapis.com/v1beta/openai";model.Text="";break;
                    case 4:ep.Text="https://openrouter.ai/api/v1";model.Text="";break;
                    case 5:ep.Text="http://127.0.0.1:11434/v1";model.Text="";break;
                }
                key.Clear();clearKey.IsChecked=false;Changed();model.Focus();
                });
                pick.Padding=new Thickness(8,6,8,6);pick.FontSize=12;providers.Children.Add(pick);
            }
        
            ep.TextChanged+=(s,e)=>{key.Clear();Changed();};model.TextChanged+=(s,e)=>Changed();
            key.PasswordChanged+=(s,e)=>Changed();clearKey.Click+=(s,e)=>{if(clearKey.IsChecked==true)key.Clear();key.IsEnabled=clearKey.IsChecked!=true;Changed();};
            persona.TextChanged+=(s,e)=>Changed();budget.TextChanged+=(s,e)=>Changed();
            clock.Interval=TimeSpan.FromMilliseconds(200);clock.Tick+=(s,e)=>{if(Busy&&!request.IsCancellationRequested)Tick();};
            Reset();
        }
        void Status(string title,string message,Brush color){
            headline.Text=title;headline.Foreground=color;detail.Text=message;
            messages.ScrollToTop();
        }
        void Reset(){Status("连接测试  ·  使用当前填写的配置","对话测试发短消息，视觉测试发生成的纯色图。均需确认，可能产生少量费用。不截屏，不附带人设或记忆。",Ui.Accent);}
        void Changed(){
            if(Busy)return;
            Dirty=true;Reset();
            bool same=false;try{same=ApiConfig.CompletionUri(ep.Text).Equals(ApiConfig.CompletionUri(original.Endpoint));}catch(ArgumentException){}
            key.IsEnabled=clearKey.IsChecked!=true;
            info.Text=!key.IsEnabled?"保存后清除原密钥。":!String.IsNullOrWhiteSpace(key.Password)?"将使用本次填写的密钥。":same&&!String.IsNullOrEmpty(original.Key)?"已保存密钥。相同接口留空即可保留。":"请填写当前接口的密钥，本机服务可留空。";
        }
        ApiConfig Draft(bool probe,bool image=false){
            string target=visual.SelectedIndex>0?(string)visual.SelectedItem:"";
            if(image&&target!=""&&target==preset.Text.Trim()&&target!=original.Name)throw new ArgumentException("预设名称已存在。请换个名称，或点击对应预设再编辑。");
            if(image&&target!=""&&target!=preset.Text.Trim()){
                var routing=new ApiConfig{Name=preset.Text.Trim(),VisionName=target,VisionModel=vision.Text.Trim(),Persona=""};
                var resolved=Profiles.ResolveVision(routing,Available());
                resolved.Validate();return resolved;
            }
            var uri=ApiConfig.CompletionUri(ep.Text.Trim());
            int cap;if(!Int32.TryParse(budget.Text.Trim(),out cap)||cap<0||cap>32768)throw new ArgumentException("回复 token 上限请输入 0 至 32768 的整数。");
            string secret=clearKey.IsChecked==true?"":!String.IsNullOrWhiteSpace(key.Password)?key.Password.Trim():
                uri.Equals(ApiConfig.CompletionUri(original.Endpoint))?original.Key:"";
            if(secret.Contains("\n")||secret.Contains("\r")||secret.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请只填写密钥本身，去掉换行及 Bearer 前缀。");
            if(String.IsNullOrWhiteSpace(preset.Text)||preset.Text.Trim().Length>30)throw new ArgumentException("预设名称请填写 1–30 个字符。");
            var c=new ApiConfig{Name=preset.Text.Trim(),Stream=streaming.IsChecked==true,VisionName=target,VisionModel=vision.Text.Trim(),Endpoint=ep.Text.Trim(),Model=model.Text.Trim(),Key=secret,Persona=probe?"":persona.Text,
                Budget=probe?Math.Min(cap==0?512:cap,1024):cap,SaveHistory=original.SaveHistory};
            if(image)c=Profiles.ResolveVision(c,new ApiConfig[0]);
            if(!probe&&clearKey.IsChecked==true){if(c.Model=="")throw new ArgumentException("请填写模型 ID。");}
            else c.Validate();
            return c;
        }
        void Save(){
            if(Busy||Program.Demo)return;
            try{
                var c=Draft(false);
                if(c.Name!=original.Name&&Profiles.Read().Items.Exists(x=>x.Name==c.Name))throw new ArgumentException("该预设已存在，请点击它切换后再编辑。");
                c.Save();original=c;apply(c);Presets();
                clearKey.IsChecked=false;key.Clear();Changed();Dirty=false;
                Status("已保存配置","下次聊天将使用当前配置。",Ui.Gold);
            }catch(ArgumentException e){Error("无法保存",e.Message);}
            catch{Error("无法保存","请检查本机存储权限和 Windows 加密服务。");}
        }
        void Error(string title,string why){Status(title,why,Ui.Ink("#FFABA9"));}
        void Tick(){headline.Text=(visualTest?"正在测试视觉…    ":"正在测试对话…    ")+watch.Elapsed.TotalSeconds.ToString("0.0")+" 秒";}
        void Cancel(){if(!Busy)return;stop.IsEnabled=false;headline.Text="正在停止测试…";request.Cancel();}
        public void Stop(){clock.Stop();Cancel();}
        void Begin(bool image){
            if(Busy||Program.Demo)return;
            ApiConfig c;try{c=Draft(true,image);}catch(ArgumentException e){Error("请检查配置",e.Message);return;}
            catch{Error("预设不可用","请重新选择视觉接口，检查预设是否可以读取。");return;}
            string what=image?"发送一张程序生成的 64 × 64 纯色图，验证颜色识别。不截取屏幕。":"发送一条简短的文字测试消息。";
            if(MessageBox.Show(host,ApiConfig.CompletionUri(c.Endpoint).Authority+"  ·  "+c.Model+"\n\n"+what+"\n不带对话、人设或记忆。可能产生少量 API 费用，继续吗？",image?"测试视觉":"测试对话",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                Status("未发起测试","本次没有发送请求。",Ui.Muted);return;
            }
            Run(c,null,45000,image);
        }
        async void Run(ApiConfig c,HttpMessageHandler mock,int timeout,bool image=false){
            if(Busy||Program.Demo&&mock==null)return;
            visualTest=image;
            request=new CancellationTokenSource();var local=request;
            test.IsEnabled=testImage.IsEnabled=save.IsEnabled=root.IsEnabled=false;test.Visibility=testImage.Visibility=Visibility.Collapsed;stop.IsEnabled=true;stop.Visibility=Visibility.Visible;
            progress.Visibility=Visibility.Visible;progress.IsIndeterminate=true;testing(true);
            watch.Restart();Status("",(image?"正在验证合成纯色图。":"等待文字回复。")+"最长 45 秒，停止等待不会撤回已提交的请求。",Ui.Gold);Tick();clock.Start();
            using(var limit=new CancellationTokenSource(timeout))
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(local.Token,limit.Token)){
                try{
                    await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                    linked.Token.ThrowIfCancellationRequested();
                    bool verified=true;
                    if(image)verified=await VisionProbe.Send(c,linked.Token,mock);
                    else await ApiClient.Send(c,new List<ChatMessage>{new ChatMessage("user","请只回复 OK")},linked.Token,mock);
                    linked.Token.ThrowIfCancellationRequested();
                    string elapsed="    ·    "+watch.ElapsedMilliseconds+" ms";
                    if(!verified)Status("已连接，颜色未验证"+elapsed,"模型有回复，但未按要求答对颜色。请核对模型 ID、图片输入支持及输出格式。",Ui.Gold);
                    else Status((image?"视觉测试成功":"对话连接成功")+elapsed,(image?"已正确识别合成图的颜色。":"收到有效文字回复。")+(Dirty?"记得保存配置。":""),Ui.Ink("#83E3BF"));
                }catch(Exception ex){
                    if(local.IsCancellationRequested)Status("已停止测试","当前配置未更改。",Ui.Muted);
                    else if(limit.IsCancellationRequested||ex is OperationCanceledException)Error("连接超时","未在 45 秒内收到有效响应，请检查网络或模型负载。");
                    else {
                        bool apiError=ex is InvalidOperationException&&ex.Message.StartsWith("API 请求失败");
                        bool responseReceived=apiError&&ex.Message.Contains("HTTP 200");
                        Error((responseReceived?"已连接 · 回复异常":"连接失败")+"    ·    "+watch.ElapsedMilliseconds+" ms",apiError?ex.Message:ChatDiagnostics.Network(ex));
                    }
                }finally{
                    clock.Stop();watch.Stop();request=null;local.Dispose();testing(false);
                    progress.IsIndeterminate=false;progress.Visibility=stop.Visibility=Visibility.Collapsed;
                    test.Visibility=testImage.Visibility=Visibility.Visible;test.IsEnabled=testImage.IsEnabled=save.IsEnabled=root.IsEnabled=true;
                }
            }
        }

        sealed class Mock:HttpMessageHandler{
            public int Calls;
            public int Code;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
                Calls++;var body=await req.Content.ReadAsStringAsync();
                string reply="OK";
                if(body.Contains("image_url")){
                    if(req.RequestUri.Host!="vision.invalid"||req.Headers.Authorization.Parameter!="demo-key"||!body.Contains("probe-vision"))throw new Exception("visual model");
                    reply=VisionProbe.ReadFixture(body);
                    if(Code==201)reply="看不清";
                }else if(body.Contains("private-persona")||!body.Contains("只回复 OK"))throw new Exception("test contents");
                if(Code==0)await Task.Delay(3500,token);
                return new HttpResponseMessage((System.Net.HttpStatusCode)Code){Content=new StringContent(Code==200||Code==201?
                    "{\"choices\":[{\"message\":{\"content\":\""+reply+"\"}}]}":"{\"error\":{\"code\":\"model_not_found\",\"message\":\"Model does not exist\"}}")};
            }
        }
        // Synthetic visual fixtures only; never read real settings or contact a provider.
        internal void DemoVisual(string state){
            if(!Program.Demo)throw new InvalidOperationException();
            if(state=="vision")Status("视觉测试成功    ·    236 ms","已正确识别合成图的颜色。",Ui.Ink("#83E3BF"));
            else if(state=="success")Status("连接成功    ·    183 ms","收到有效文字回复。记得保存配置。图片能力需另行确认。",Ui.Ink("#83E3BF"));
            else if(state=="pending"){
                test.IsEnabled=testImage.IsEnabled=save.IsEnabled=root.IsEnabled=false;test.Visibility=testImage.Visibility=Visibility.Collapsed;
                stop.Visibility=Visibility.Visible;stop.IsEnabled=true;
                progress.Visibility=Visibility.Visible;progress.IsIndeterminate=true;
                Status("正在测试连接…    2.4 秒","等待文字回复，最长 45 秒。停止等待不会撤回已提交的请求。",Ui.Gold);
            }else{
                Error("连接失败    ·    1.4 秒","API 请求失败：HTTP 429  ·  请求过于频繁或达到限额，检查额度并稍后再试。\n服务摘要  ·  rate_limit_exceeded：请求速率、令牌上限或当前账户的模型服务额度已达到限制。请检查服务商控制台的用量和速率限制，适当延长请求间隔后再手动测试连接。");
            }
        }
        public void Verify(){
            if(!Program.Demo)throw new Exception();
            model.Text="";try{Draft(true);throw new Exception("missing model");}catch(ArgumentException){}
            visual.SelectedIndex=2;
            var independent=Draft(true,true);
            if(independent.Key!="demo-key"||independent.Model!="image-only"||independent.Endpoint!="https://vision.invalid/v1")throw new Exception("independent visual preset");
            vision.Text="probe-vision";
            visual.SelectedIndex=0;
            if(Draft(true,true).Key!=original.Key||Draft(true,true).Model!=vision.Text)throw new Exception("same endpoint override");
            model.Text="example-model";
            original.SaveHistory=false;
            if(Draft(false).SaveHistory)throw new Exception("memory switch lost");
            original.SaveHistory=true;
            visual.SelectedIndex=2;
            foreach(bool image in new[]{false,true})foreach(var code in new[]{200,0,-1,404,201}){
                if(!image&&code==201)continue;
                var mock=new Mock{Code=Math.Max(0,code)};var c=Draft(true,image);
                Run(c,mock,code==0?65:3500,image);
                Run(c,mock,1000);
                if(!Busy||testImage.IsEnabled||test.IsEnabled||save.IsEnabled||!headline.Text.StartsWith("正在测试"))throw new Exception("pending state");
                if(code<0)Cancel();
                var frame=new DispatcherFrame();var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};var span=Stopwatch.StartNew();
                t.Tick+=(s,e)=>{if(!Busy||span.ElapsedMilliseconds>4500)frame.Continue=false;};
                t.Start();Dispatcher.PushFrame(frame);t.Stop();
                if(Busy||!testImage.IsEnabled||!test.IsEnabled||!save.IsEnabled||mock.Calls>1||!headline.Text.Contains(code==201?"未验证":code==200?"成功":code==0?"超时":code<0?"停止":"失败")||
                    code==404&&!detail.Text.Contains("HTTP 404"))throw new Exception("probe "+code+" "+headline.Text);
            }
            vision.Clear();visual.SelectedIndex=0;Dirty=false;Reset();
        }
    }
}
