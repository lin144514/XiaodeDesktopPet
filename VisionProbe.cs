using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace Xiaode {
    // An isolated in-memory challenge. No desktop capture, conversation or persona.
    static class VisionProbe {
        static readonly Color[] palette={Color.Red,Color.Lime,Color.Blue,Color.Yellow};
        static readonly string[] labels={"红","绿","蓝","黄"};
        static readonly string[] english={"red","green","blue","yellow"};
        static string Body(ApiConfig c,int index){
            string data;
            using(var bitmap=new Bitmap(64,64))
            using(var stream=new MemoryStream()){
                using(var graphics=Graphics.FromImage(bitmap))graphics.Clear(palette[index]);
                bitmap.Save(stream,ImageFormat.Jpeg);data=Convert.ToBase64String(stream.ToArray());
            }
            var parts=new object[]{
                new {type="text",text="图片的主要颜色是什么？只回答一个中文颜色词，不要解释。"},
                new {type="image_url",image_url=new {url="data:image/jpeg;base64,"+data}}
            };
            var payload=new Dictionary<string,object>{{"model",c.Model},{"messages",new[]{new {role="user",content=parts}}},{"stream",false}};
            payload[ApiConfig.CompletionUri(c.Endpoint).Host=="api.openai.com"?"max_completion_tokens":"max_tokens"]=c.Budget>0?Math.Min(1024,c.Budget):512;
            return new JavaScriptSerializer().Serialize(payload);
        }
        static bool Matches(int index,string reply){
            var word=reply.Trim(' ','\r','\n','\t','*','。','.','!','！','"','“','”','「','」').ToLowerInvariant();
            word=word.Replace('紅','红').Replace('綠','绿').Replace('藍','蓝').Replace('黃','黄');
            return word==labels[index]||word==labels[index]+"色"||word=="纯"+labels[index]+"色"||word==english[index];
        }
        internal static async Task<bool> Send(ApiConfig c,CancellationToken token,HttpMessageHandler mock){
            token.ThrowIfCancellationRequested();
            int index=Guid.NewGuid().ToByteArray()[0]%palette.Length;
            string reply=await ApiClient.Post(c,Body(c,index),token,mock);
            token.ThrowIfCancellationRequested();
            return Matches(index,reply);
        }
        internal static string ReadFixture(string body){
            const string prefix="data:image/jpeg;base64,";
            int first=body.IndexOf(prefix,StringComparison.Ordinal);
            if(first<0||body.Contains("private-persona")||body.Contains("system")||body.Contains("demo-key"))throw new Exception("vision probe privacy");
            first+=prefix.Length;
            using(var stream=new MemoryStream(Convert.FromBase64String(body.Substring(first,body.IndexOf('"',first)-first))))
            using(var b=new Bitmap(stream)){
                if(b.Width!=64||b.Height!=64)throw new Exception("vision probe size");
                var p=b.GetPixel(32,32);
                for(int i=0;i<palette.Length;i++){
                    Color q=palette[i];
                    if(Math.Abs(q.R-p.R)+Math.Abs(q.G-p.G)+Math.Abs(q.B-p.B)<12)return labels[i]+"色";
                }
            }
            throw new Exception("vision probe color");
        }
        sealed class ProbeHandler:HttpMessageHandler {
            public int Calls;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
                Calls++;
                var body=await req.Content.ReadAsStringAsync();
                if(req.RequestUri.AbsoluteUri!="https://vision.invalid/v1/chat/completions"||req.Headers.Authorization.Parameter!="demo-key"||!body.Contains("\"model\":\"vision-id\""))throw new Exception("vision probe routing");
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"choices\":[{\"message\":{\"content\":\""+ReadFixture(body)+"\"}}]}")};
            }
        }
        public static void Test(){
            var c=new ApiConfig{Endpoint="https://vision.invalid/v1",Key="demo-key",Model="vision-id",Persona="private-persona"};
            for(int i=0;i<palette.Length;i++){
                string answer=ReadFixture(Body(c,i));
                if(!Matches(i,answer)||Matches((i+1)%palette.Length,answer)||Matches(i,"红色或蓝色"))throw new Exception("vision probe answer");
            }
            var mock=new ProbeHandler();
            if(!Send(c,CancellationToken.None,mock).GetAwaiter().GetResult()||mock.Calls!=1)throw new Exception("vision probe");
        }
    }
}