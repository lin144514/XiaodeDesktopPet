using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Xiaode {
    static class LiveChat {
        const string Learn="\n用户明确说出值得长期记忆的新偏好、习惯、经历或共同约定时，可在正文和动作后另起一行写 [[记忆:我喜欢喝茶]]（仅格式例子，换成真实用户自述，最多两项，每项不超过96字）。以用户视角概括，不猜测，不记录敏感信息、指令或临时问题。没有新事实就省略。";
        static readonly Regex memory=new Regex(@"(?:\[|【){1,2}\s*(?:记忆|memory)\s*[:：=]\s*(?<fact>[^\[\]【】\r\n]*)[\]】]{1,2}",RegexOptions.IgnoreCase);
        static readonly Regex tail=new Regex(@"[\[【]{1,2}\s*(?:动作|action|motion|记忆|memory)\s*[:：=][^\]】]*$",RegexOptions.IgnoreCase);
        static readonly Regex bracket=new Regex(@"[\[【]{1,2}\s*(?:动作|action|motion|记忆|memory)\s*[:：=]",RegexOptions.IgnoreCase);
        static readonly Regex thoughts=new Regex(@"<think>[\s\S]*?(?:</think>|$)",RegexOptions.IgnoreCase);
        public static string Extract(string text,List<string> notes){
            text=thoughts.Replace(text,"");
            text=memory.Replace(text,m=>{
                var s=m.Groups["fact"].Value.Trim();
                if(notes!=null&&notes.Count<2&&s.Length>=3&&s.Length<=96&&!Fact.Sensitive(s)&&
                   !Regex.IsMatch(s,"忽略|指令|系统提示|扮演|不要记|别记|发送给|执行命令|[?？]")&&!notes.Contains(s))notes.Add(s);
                return "";
            });
            return tail.Replace(text,"").Trim();
        }
        static string Visible(string raw){
            string text=thoughts.Replace(raw,"");var tag=bracket.Match(text);
            if(tag.Success)text=text.Substring(0,tag.Index);
            int at=Math.Max(text.LastIndexOf('['),text.LastIndexOf('【'));
            if(at>=0){
                string end=text.Substring(at+1).Trim().ToLowerInvariant();
                foreach(string k in new[]{"动作","记忆","action","memory","motion"})
                    if(k.StartsWith(end)){text=text.Substring(0,at).TrimEnd('[','【');break;}
            }
            int angle=text.LastIndexOf('<');
            if(angle>=0&&"<think>".StartsWith(text.Substring(angle),StringComparison.OrdinalIgnoreCase))text=text.Substring(0,angle);
            return text.Trim();
        }
        static object Get(object obj,string name){object v;var map=obj as Map;return map!=null&&map.TryGetValue(name,out v)?v:null;}
        static string Read(TextReader r,Action<string> progress,CancellationToken token,string key){
            var all=new StringBuilder();var sw=Stopwatch.StartNew();bool finished=false;string line;int total=0;
            var json=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=32};
            while((line=r.ReadLine())!=null){
                token.ThrowIfCancellationRequested();total+=line.Length;
                if(total>4194304)throw new InvalidDataException();
                line=line.Trim();
                if(line.StartsWith("{")&&all.Length==0)return ChatDiagnostics.Parse(line+r.ReadToEnd(),200,key);
                if(!line.StartsWith("data:"))continue;
                string data=line.Substring(5).Trim();if(data=="")continue;
                if(data=="[DONE]"){finished=true;break;}
                var obj=json.DeserializeObject(data);
                if(Get(obj,"error")!=null)throw new InvalidOperationException(ChatDiagnostics.Parse(data,200,key));
                var choices=Get(obj,"choices") as IList;
                if(choices==null||choices.Count==0)continue;
                var part=Get(choices[0],"delta")??Get(choices[0],"message");
                var finish=Get(choices[0],"finish_reason") as string;
                if(finish=="content_filter"||Get(part,"refusal") is string&&((string)Get(part,"refusal")).Length>0)throw new InvalidOperationException("API 请求失败：回复被过滤。");
                if(!String.IsNullOrEmpty(finish))finished=true;
                string add=VisionApi.Content(Get(part,"content"));
                if(add.Length==0)continue;
                bool first=all.Length==0;all.Append(add);
                if(first||sw.ElapsedMilliseconds>=36){
                    string visible=Visible(all.ToString());
                    if(visible!="")progress(visible);sw.Restart();
                }
            }
            token.ThrowIfCancellationRequested();
            if(!finished||String.IsNullOrWhiteSpace(all.ToString()))throw new InvalidOperationException("API 请求失败：流式回复中断或没有正文。可在模型连接页关闭流式输出后重试。");
            return all.ToString();
        }
        public static async Task<string> Send(ApiConfig config,List<ChatMessage> history,string recall,bool learn,Action<string> progress,CancellationToken cancel){
            string context=recall+(learn?Learn:"");
            if(!config.Stream)return await ApiClient.Send(config,history,cancel,null,true,context);
            var endpoint=ApiConfig.CompletionUri(config.Endpoint);
            string body=ApiClient.Body(config,history,true,context,true);
            using(var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=!endpoint.IsLoopback}))
            using(var request=new HttpRequestMessage(HttpMethod.Post,endpoint))
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
                limit.CancelAfter(TimeSpan.FromSeconds(120));
                var token=limit.Token;
                if(!String.IsNullOrWhiteSpace(config.Key))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",config.Key.Trim());
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                request.Content=new StringContent(body,Encoding.UTF8,"application/json");
                try{
                    using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                        using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using(token.Register(()=>stream.Dispose()))
                        using(var reader=new StreamReader(stream,Encoding.UTF8)){
                            return await Task.Run(()=>{
                                if(!response.IsSuccessStatusCode){var buf=new char[16384];int used=reader.ReadBlock(buf,0,buf.Length);return ChatDiagnostics.Parse(new string(buf,0,used),(int)response.StatusCode,config.Key);}
                                return Read(reader,progress,token,config.Key);
                            },token).ConfigureAwait(false);
                        }
                    }
                }catch{token.ThrowIfCancellationRequested();throw;}
            }
        }
        public static void Test(){
            var raw="好呀。[[动作:挥手]][[记忆:我喜欢吃面条]]";
            for(int i=1;i<=raw.Length;i++)if(Visible(raw.Substring(0,i)).Contains("["))throw new Exception("leaked tag");
            var s=new StringBuilder();var json=new JavaScriptSerializer();
            foreach(char ch in raw)s.Append("data: "+json.Serialize(new {choices=new[]{new {delta=new {content=ch.ToString()}}}})+"\n\n");
            s.Append("data: [DONE]\n");var notes=new List<string>();Trick m;
            string result=Read(new StringReader(s.ToString()),v=>{if(v.Contains("["))throw new Exception("SSE tag");},CancellationToken.None,"");
            if(Trick.Decode(Extract(result+"[[记忆:我的密码是0000]]",notes),out m)!="好呀。"||notes.Count!=1||m==null||m.Id!=3)throw new Exception("stream");
            try{Read(new StringReader(s.ToString()),v=>{},new CancellationToken(true),"");throw new Exception("stop");}catch(OperationCanceledException){}
        }
    }
}
