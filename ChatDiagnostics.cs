using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Collections;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Xiaode {
    // Shared by chat and the connection check. Never include request headers or the full body in diagnostics.
    static class ChatDiagnostics {
        static object Get(object root,string key){
            var map=root as Map;object v;
            return map!=null&&map.TryGetValue(key,out v)?v:null;
        }
        static string Value(object root,string key){
            var v=Get(root,key);return v is string||v is int||v is long?v.ToString():"";
        }
        static string Explain(int http,string detail){
            string s=detail.ToLowerInvariant();
            if(http==401||s.Contains("invalid_api_key")||s.Contains("incorrect api key"))return "认证失败，请检查 API Key 是否有效、是否属于当前接口。";
            if(http==402||s.Contains("insufficient_quota")||s.Contains("insufficient balance")||s.Contains("余额不足"))return "服务额度不足，请检查余额或计费状态。";
            if(http==403)return "服务拒绝访问，请检查模型权限、地区或访问限制。";
            if(s.Contains("model_not_found")||s.Contains("unknown model")||s.Contains("model")&&(s.Contains("not found")||s.Contains("does not exist")))return "找不到模型，请核对模型 ID 及访问权限。";
            if(http==404)return "接口路径或模型不存在，请核对 Base URL 的版本路径和模型 ID。";
            if(http==408||http==504)return "上游服务响应超时，请稍后再试。";
            if(http==429)return "请求过于频繁或达到限额，请检查额度并稍后再试。";
            if(http==413)return "服务拒绝了过大的请求。";
            if(http>=500)return "服务端或网关异常，请稍后再试。";
            if(http>=300&&http<400)return "接口要求重定向。为保护密钥，请直接填写最终地址。";
            if(http==400||http==422)return "请求参数不兼容，请核对模型 ID 和 Chat Completions 支持情况。";
            return "接口返回错误，请核对服务配置。";
        }
        static InvalidOperationException Failure(int http,string detail){
            return new InvalidOperationException("API 请求失败：HTTP "+http+"  ·  "+detail);
        }
        public static string Parse(string raw,int status,string key){
            object root=null;
            if(!String.IsNullOrWhiteSpace(raw)){
                try{root=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=32}.DeserializeObject(raw);}
                catch(ArgumentException){}catch(InvalidOperationException){}
            }
            var error=Get(root,"error");
            if(status<200||status>=300||error!=null&&!(error is bool&&!(bool)error)||
                Get(root,"choices")==null&&Get(root,"code")!=null&&Value(root,"message")!=""){
                var source=error as Map??root;
                string code=Value(source,"code");if(code=="")code=Value(source,"type");
                string detail=error as string??Value(source,"message");
                if(detail=="")detail=Value(source,"detail");
                if(detail=="")detail=Value(root,"message");
                if(detail==""&&root==null&&raw!=null&&raw.Length<=400&&!raw.Contains("<")&&!raw.Contains("{"))detail=raw;
                string reason=Explain(status,code+" "+detail);
                var summary=VisionApi.Safe((code+" "+detail).Trim(),key);
                if(summary!="-"&&summary!="[omitted]")reason+="\n服务摘要  ·  "+summary;
                throw Failure(status,reason);
            }
            if(root==null)throw Failure(status,String.IsNullOrWhiteSpace(raw)?"服务返回空内容。请检查接口路径。":"响应不是有效的 JSON，请确认填写的是 API 地址而非网页地址。");
            if(Get(root,"choices")==null&&Get(Get(root,"data"),"choices")!=null)root=Get(root,"data");
            var list=Get(root,"choices") as IList;
            if(list==null||list.Count==0)throw Failure(status,"缺少有效的 choices，请确认接口支持 Chat Completions。");
            var choice=list[0];var message=Get(choice,"message");string finish=Value(choice,"finish_reason");
            if(finish=="content_filter"||Value(message,"refusal")!="")throw Failure(status,"模型拒绝回复或触发内容过滤。");
            if(message==null)throw Failure(status,"缺少 message 字段，请检查接口兼容性。");
            string text=VisionApi.Content(Get(message,"content"));
            if(!String.IsNullOrWhiteSpace(text))return text;
            if(finish=="length")throw Failure(status,"输出达到上限，未生成正文。请增加回复 token 上限或关闭深度思考。");
            if(Get(message,"reasoning_content")!=null||Get(message,"reasoning")!=null)throw Failure(status,"仅收到思考内容，请关闭深度思考或提高 token 上限。");
            throw Failure(status,"模型没有返回有效文字，请检查模型是否支持文字对话。");
        }
        public static string Network(Exception e){
            for(Exception x=e;x!=null;x=x.InnerException){
                var web=x as WebException;
                if(web!=null)switch(web.Status){
                    case WebExceptionStatus.NameResolutionFailure:case WebExceptionStatus.ProxyNameResolutionFailure:return "域名解析失败，请检查接口域名、DNS 和代理。";
                    case WebExceptionStatus.TrustFailure:case WebExceptionStatus.SecureChannelFailure:return "TLS 连接失败，请检查服务证书、系统时间和代理。";
                    case WebExceptionStatus.Timeout:return "连接超时，请检查网络或模型服务。";
                    case WebExceptionStatus.ConnectFailure:return "无法连接服务，请检查主机、端口或本地模型是否启动。";
                    case WebExceptionStatus.ConnectionClosed:case WebExceptionStatus.ReceiveFailure:return "服务器提前断开连接，请检查代理或网关。";
                }
                if(x is System.Security.Authentication.AuthenticationException)return "TLS 握手失败，请检查服务证书。";
                var socket=x as System.Net.Sockets.SocketException;
                if(socket!=null)return "网络连接失败  ·  "+socket.SocketErrorCode+"。请检查域名、端口和代理。";
            }
            return "连接失败  ·  "+e.GetType().Name+"。请检查网络、代理及接口地址。";
        }
        static void Expect(int status,string body,string reason){
            try{Parse(body,status,"private-test");}catch(InvalidOperationException e){
                if(e.Message.Contains("HTTP "+status)&&e.Message.Contains(reason)&&!e.Message.Contains("private-test"))return;
            }
            throw new Exception("Connection diagnostic "+status);
        }
        public static void Test(){
            Expect(401,"{\"error\":{\"code\":\"invalid_api_key\",\"message\":\"bad private-test\"}}","认证失败");
            Expect(404,"{\"error\":{\"code\":\"model_not_found\"}}","模型 ID");
            Expect(200,"{\"error\":{\"message\":\"insufficient_quota\"}}","额度");
            Expect(429,"","限额");Expect(503,"<html>private-test</html>","服务端");
            Expect(200,"<html>login</html>","JSON");Expect(200,"{}","choices");
            Expect(200,"{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"content\":null}}]}","上限");
            Expect(200,"{\"choices\":[{\"message\":{\"reasoning_content\":\"private-test\"}}]}","思考");
            if(Parse("{\"choices\":[{\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"OK\"}]}}]}",200,"")!="OK")throw new Exception("parts");
            if(!Network(new WebException("",WebExceptionStatus.NameResolutionFailure)).Contains("DNS"))throw new Exception("dns");
        }
    }
}
