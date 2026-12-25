using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Xiaode {
    sealed class PictureFault:Exception {
        public readonly string Kind;
        public PictureFault(string kind,string message):base(message){Kind=kind;}
    }
    static class VisionApi {
        static string LogPath {get{return Path.Combine(ApiConfig.DataDir,"vision.log");}}
        public static void ShowLog(){
            try{
                if(!File.Exists(LogPath)){System.Windows.MessageBox.Show("还没有看图诊断记录。","小德");return;}
                Process.Start(new ProcessStartInfo(LogPath){UseShellExecute=true});
            }catch{System.Windows.MessageBox.Show("无法打开日志，请查看 "+LogPath);}
        }
        static string Identifier(string raw,string key){
            if(String.IsNullOrWhiteSpace(raw)||raw.Length>100||(!String.IsNullOrEmpty(key)&&raw.Contains(key))||
                !Regex.IsMatch(raw,@"^[a-zA-Z0-9_:.\-]+$")||raw.StartsWith("sk-",StringComparison.OrdinalIgnoreCase))return "-";
            return raw;
        }
        static readonly object gate=new object();
        public static void Log(string line){
            if(Program.Demo)return;
            try{lock(gate){
                Directory.CreateDirectory(ApiConfig.DataDir);
                if(File.Exists(LogPath)&&new FileInfo(LogPath).Length>=512*1024){
                    File.Copy(LogPath,LogPath+".1",true);
                    File.WriteAllText(LogPath,"");
                }
                File.AppendAllText(LogPath,DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz")+" "+line+Environment.NewLine,Encoding.UTF8);
            }}catch{}
        }
        // Only provider error fields are eligible. Never log bodies, titles, prompts,
        // response text, model reasoning, URLs or authentication headers.
        internal static string Safe(string value,string key){
            if(String.IsNullOrWhiteSpace(value))return "-";
            if(!String.IsNullOrEmpty(key))value=value.Replace(key,"[key]");
            if(value.Length>4096||Regex.IsMatch(value,@"(?i)base64|data:image|image_url|messages\s*[:=]|prompt\s*[:=]|reasoning_content"))return "[omitted]";
            value=Regex.Replace(value,@"(?i)(https?://\S+|bearer\s+\S+|sk-\S+|[\w.+-]+@[\w.-]+|[A-Za-z0-9_/+=-]{30,})","[redacted]");
            value=Regex.Replace(value,@"(?i)(api[ _-]?key|authorization|password|token\s*[:=]|secret|密钥|密码)\s*[:=]?\s*\S+","[redacted]");
            value=Regex.Replace(value,@"[\p{C}\s]+"," ").Trim();
            return value.Substring(0,Math.Min(220,value.Length));
        }
        static object Get(object obj,string name){
            var d=obj as Map;object value;
            return d!=null&&d.TryGetValue(name,out value)?value:null;
        }
        static string S(object obj,string name){var v=Get(obj,name);return v is string||v is int||v is long?v.ToString():"";}
        internal static string Content(object data){
            if(data is string)return (string)data;
            var parts=data as IList;
            if(parts==null)return S(data,"text");
            var sb=new StringBuilder();
            foreach(var part in parts){
                string type=S(part,"type");
                if(type!=""&&type!="text"&&type!="output_text")continue;
                if(Get(part,"thought") is bool&&(bool)Get(part,"thought"))continue;
                string t=part as string??S(part,"text");
                if(t=="")t=S(Get(part,"text"),"value");
                if(t=="")t=S(part,"content");
                sb.Append(t);
            }
            return sb.ToString();
        }
        sealed class Report {
            public int Status;
            public string Code="",Type="",Detail="",Finish="",Id="",Usage="";
            public bool Reason,Filter;
            public string Describe(string key){
                return "http="+Status+" code="+Safe(Code,key)+" type="+Safe(Type,key)+" finish="+Safe(Finish,key)+
                    " reasoning="+Reason+" tokens="+Safe(Usage,key)+" request="+Identifier(Id,key)+" error="+Safe(Detail,key);
            }
        }
        static PictureFault Rejected(Report r){
            string hint=(r.Code+" "+r.Type+" "+r.Detail).ToLowerInvariant();
            string prefix="HTTP "+r.Status+" · ";
            if(Regex.IsMatch(hint,"insufficient_quota|balance|billing|credits|余额|额度")||r.Status==402)
                return new PictureFault("quota",prefix+"余额或额度不足，请检查服务商账户。");
            if(r.Filter||Regex.IsMatch(hint,"content_filter|content_policy|safety|moderation|内容安全"))
                return new PictureFault("filter",prefix+"服务方过滤了这次请求。未重试。");
            if(r.Status==429||hint.Contains("rate_limit"))return new PictureFault("rate",prefix+"请求频率受限，请稍后再试。");
            if(r.Status==401||r.Status==403)return new PictureFault("auth",prefix+"密钥无效或模型权限不足。");
            if(r.Status==413||Regex.IsMatch(hint,"too large|too big|image size|payload size|context_length"))
                return new PictureFault("size",prefix+"图片或上下文超限，试试框选局部。");
            if(r.Status==404)return new PictureFault("model",prefix+"找不到接口或模型，请核对地址与模型 ID。");
            if(r.Status==408||r.Status==504)return new PictureFault("gateway_timeout",prefix+"上游处理超时，未重复提交。");
            if(r.Status>=500)return new PictureFault("upstream",prefix+"模型服务暂时不可用。");
            if(Regex.IsMatch(hint,"image|vision|multimodal|图片|视觉"))
                return new PictureFault("format",prefix+"模型拒绝了图片输入，请检查模型和图像格式。");
            return new PictureFault("request",prefix+"服务未接受请求，请查看「看图诊断日志」。");
        }
        static string ReadChunk(object root,Report r){
            var err=Get(root,"error");
            if(err!=null||r.Status>=300){
                object e=err as Map??root;
                r.Code=S(e,"code");r.Type=S(e,"type");r.Detail=err as string??S(e,"message");
                if(r.Code=="")r.Code=S(root,"code");
                if(r.Detail=="")r.Detail=S(root,"message");
                if(r.Id=="")r.Id=S(e,"request_id");
                if(r.Detail=="")r.Detail=S(e,"detail");
                if(r.Id=="")r.Id=S(root,"request_id");
                throw Rejected(r);
            }
            // Some OpenAI-compatible gateways wrap a successful completion in data.
            if(Get(root,"choices")==null&&Get(Get(root,"data"),"choices")!=null)root=Get(root,"data");
            var usage=Get(root,"usage");
            if(usage!=null){
                r.Usage=S(usage,"completion_tokens");
                string n=S(Get(usage,"completion_tokens_details"),"reasoning_tokens");
                if(n!=""&&n!="0"){r.Reason=true;r.Usage+="/reasoning:"+n;}
            }
            var choices=Get(root,"choices") as IList;
            if(choices==null||choices.Count==0){
                if(Get(root,"code")!=null&&S(root,"message")!=""){
                    r.Code=S(root,"code");r.Detail=S(root,"message");throw Rejected(r);
                }
                string alt=S(root,"output_text");
                return alt!=""?alt:Content(Get(root,"content"));
            }
            object choice=choices[0],message=Get(choice,"message")??Get(choice,"delta");
            string finish=S(choice,"finish_reason");
            if(finish!="")r.Finish=finish;
            if(finish=="content_filter"||finish=="safety"||S(message,"refusal")!=""){r.Filter=true;throw Rejected(r);}
            if(Get(message,"reasoning_content")!=null||Get(message,"reasoning")!=null||Get(message,"thinking")!=null)r.Reason=true;
            var blocks=Get(message,"content") as IList;
            if(blocks!=null)foreach(var part in blocks){
                string kind=S(part,"type");
                if(kind=="refusal"){r.Filter=true;throw Rejected(r);}
                if(kind=="thinking"||kind=="reasoning")r.Reason=true;
            }
            string result=Content(Get(message,"content"));
            if(String.IsNullOrWhiteSpace(result))result=message as string??S(message,"text");
            if(String.IsNullOrWhiteSpace(result))result=S(choice,"text");
            return result;
        }
        static string Parse(string raw,Report r){
            var json=new JavaScriptSerializer{MaxJsonLength=4194304};
            var answer=new StringBuilder();
            try{
                raw=raw.TrimStart('\uFEFF',' ','\r','\n','\t');
                if(raw.StartsWith("data:")||raw.StartsWith("event:")||raw.StartsWith(":")){
                    foreach(string line in raw.Split('\n')){
                        if(!line.StartsWith("data:"))continue;
                        string chunk=line.Substring(5).Trim();
                        if(chunk==""||chunk=="[DONE]")continue;
                        answer.Append(ReadChunk(json.DeserializeObject(chunk),r));
                    }
                }else if(raw.Length!=0)answer.Append(ReadChunk(json.DeserializeObject(raw),r));
            }catch(PictureFault){throw;}
            catch{
                if(r.Status>=300)throw Rejected(r);
                throw new PictureFault("json","接口返回的不是完整 JSON，请检查网关和接口路径。");
            }
            if(r.Status>=300)throw Rejected(r);
            string text=answer.ToString().Trim();
            if(text.IndexOf("<think>",StringComparison.OrdinalIgnoreCase)>=0){
                r.Reason=true;
                text=Regex.Replace(text,@"(?is)<think>.*?(</think>|$)","").Trim();
            }
            if(r.Finish=="length"||r.Finish=="max_tokens")
                throw new PictureFault("length","输出额度用完了，回复被截断。试试提高 token 上限或关闭模型的深度思考。");
            if(text!="")return text;
            if(r.Reason)throw new PictureFault("reason_only","模型只返回了思考过程，没有最终答案。试试非思考模型或提高输出上限。");
            if(r.Finish=="tool_calls")throw new PictureFault("tool","模型尝试调用工具，没有文字回复。");
            throw new PictureFault("empty",raw.Length==0?"接口返回空响应，请稍后再试。":"收到响应，但未找到可显示的正文。请查看看图诊断日志。");
        }
        static string RequestId(HttpResponseMessage response){
            foreach(string name in new[]{"x-request-id","request-id","x-trace-id","cf-ray"}){
                IEnumerable<string> values;
                if(response.Headers.TryGetValues(name,out values))foreach(string v in values)return v;
            }
            return "";
        }
        static int Delay(HttpResponseMessage response,PictureFault fault){
            if(!((response.StatusCode==(HttpStatusCode)429&&fault.Kind=="rate")||
                (response.StatusCode==HttpStatusCode.ServiceUnavailable&&fault.Kind=="upstream")))return -1;
            var retry=response.Headers.RetryAfter;
            if(retry==null)return 1500;
            double ms=retry.Delta.HasValue?retry.Delta.Value.TotalMilliseconds:
                retry.Date.HasValue?(retry.Date.Value-DateTimeOffset.UtcNow).TotalMilliseconds:1500;
            return ms>8000?-1:(int)Math.Max(300,ms);
        }
        public static async Task<string> Send(ApiConfig c,byte[] data,CancellationToken token,HttpMessageHandler mock){
            c.Validate();
            var endpoint=ApiConfig.CompletionUri(c.Endpoint);
            string body=Vision.Body(c,data);
            using(var client=new HttpClient(mock??new HttpClientHandler{AllowAutoRedirect=false,UseProxy=!endpoint.IsLoopback}){
                Timeout=TimeSpan.FromSeconds(150),MaxResponseContentBufferSize=4194304}){
                for(int attempt=1;;attempt++){
                    var r=new Report();var watch=Stopwatch.StartNew();string outcome="unknown";
                    int delay=-1;
                    try{
                        token.ThrowIfCancellationRequested();
                        using(var req=new HttpRequestMessage(HttpMethod.Post,endpoint)){
                            if(!String.IsNullOrWhiteSpace(c.Key))req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",c.Key.Trim());
                            req.Content=new StringContent(body,Encoding.UTF8,"application/json");
                            using(var response=await client.SendAsync(req,token).ConfigureAwait(false)){
                                r.Status=(int)response.StatusCode;r.Id=RequestId(response);
                                var raw=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                                try{string answer=Parse(raw,r);outcome="ok";return answer;}
                                catch(PictureFault e){
                                    outcome=e.Kind;
                                    if(attempt==1)delay=Delay(response,e);
                                    if(delay<0)throw;
                                    outcome+=" retry_ms="+delay;
                                }
                            }
                        }
                    }catch(OperationCanceledException){
                        if(token.IsCancellationRequested){outcome="cancelled";throw;}
                        outcome="timeout";throw new PictureFault(outcome,"等待模型超过 150 秒。未自动重发，避免重复计费。");
                    }catch(HttpRequestException ex){
                        token.ThrowIfCancellationRequested();
                        var web=ex.InnerException as WebException;
                        outcome=web==null?"network":web.Status.ToString();
                        throw new PictureFault(outcome,"网络连接中断或网关响应异常，未重发。请检查网络和代理。");
                    }catch(PictureFault){throw;}
                    catch(Exception ex){
                        outcome=ex.GetType().Name;
                        throw new PictureFault(outcome,"处理接口返回时出错，请查看看图诊断日志。");
                    }finally{
                        if(mock==null)Log("vision attempt="+attempt+" jpeg="+data.Length+" body="+Encoding.UTF8.GetByteCount(body)+" ms="+watch.ElapsedMilliseconds+
                            " result="+outcome+" "+r.Describe(c.Key.Trim()));
                    }
                    await Task.Delay(delay,token).ConfigureAwait(false);
                }
            }
        }
        sealed class RetryMock:HttpMessageHandler {
            public int Count;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
                var result=++Count==1?new HttpResponseMessage((HttpStatusCode)429){Content=new StringContent("{\"error\":{\"code\":\"rate_limit_exceeded\"}}")}:
                    new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}")};
                result.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.Zero);
                return Task.FromResult(result);
            }
        }
        static void Expect(string raw,int status,string kind){
            try{Parse(raw,new Report{Status=status});}
            catch(PictureFault e){if(e.Kind==kind)return;throw;}
            throw new Exception("Expected "+kind);
        }
        public static void Test(){
            if(Parse("{\"choices\":[{\"message\":{\"reasoning_content\":\"hidden\",\"content\":[{\"type\":\"text\",\"text\":\"OK\"}]}}]}",new Report{Status=200})!="OK")throw new Exception("parts");
            if(Parse("data: {\"choices\":[{\"delta\":{\"content\":\"OK\"}}]}\n\ndata: [DONE]",new Report{Status=200})!="OK")throw new Exception("SSE");
            Expect("{\"choices\":[{\"message\":{\"reasoning_content\":\"private\"},\"finish_reason\":\"length\"}]}",200,"length");
            Expect("{\"choices\":[{\"message\":{\"content\":\"<think>hidden</think>\"}}]}",200,"reason_only");
            Expect("{\"choices\":[{\"finish_reason\":\"content_filter\"}]}",200,"filter");
            Expect("{\"error\":{\"code\":\"insufficient_quota\"}}",429,"quota");
            Expect("{\"error\":{\"message\":\"unsupported image\"}}",200,"format");
            Expect("not json",502,"upstream");Expect("",413,"size");Expect("{}",200,"empty");
            if(Safe("Bearer abc-private secret-value","secret-value").Contains("secret-value")||Safe("data:image/jpeg;base64,TEST","").Contains("TEST"))throw new Exception("Log sanitation");
            var diag=new Report{Status=429,Id="req-0000-abcd"};
            try{Parse("{\"error\":{\"code\":\"rate_limit_exceeded\",\"message\":\"retry later Bearer test-private\"}}",diag);}catch(PictureFault){}
            string entry=diag.Describe("test-private");
            if(!entry.Contains("http=429")||!entry.Contains("rate_limit_exceeded")||!entry.Contains("retry later")||entry.Contains("test-private"))throw new Exception("Error logging");
            using(var limit=new HttpResponseMessage((HttpStatusCode)429)){
                limit.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
                if(Delay(limit,new PictureFault("rate",""))!=-1)throw new Exception("RetryAfter");
            }
            var m=new RetryMock();
            if(Send(new ApiConfig{Model="test",Key="dummy"},new byte[]{1},CancellationToken.None,m).GetAwaiter().GetResult()!="OK"||m.Count!=2)throw new Exception("Retry");
        }
    }
}

