using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Xiaode {
    // This vault is separate from all portable conversations and memory backups.
    sealed class Profiles {
        public int Version=1;
        public string Active;
        public List<ApiConfig> Items=new List<ApiConfig>();
        static string PathName{get{return Path.Combine(ApiConfig.DataDir,"model-presets-v39.dat");}}
        static readonly byte[] entropy=Encoding.UTF8.GetBytes("Xiaode-profiles-v1");
        static byte[] Encode(Profiles vault){
            return ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(vault)),entropy,DataProtectionScope.CurrentUser);
        }
        static Profiles Decode(byte[] data){
            string s=Encoding.UTF8.GetString(ProtectedData.Unprotect(data,entropy,DataProtectionScope.CurrentUser));
            var v=new JavaScriptSerializer().Deserialize<Profiles>(s);
            if(v==null||v.Version!=1||v.Items==null||!v.Items.Any(c=>c.Name==v.Active))throw new InvalidDataException();
            return v;
        }
        internal static Profiles Read(){
            if(!Program.Demo&&File.Exists(PathName))return Decode(File.ReadAllBytes(PathName));
            var original=Program.Demo?new ApiConfig():ApiConfig.Legacy();
            return new Profiles{Active=original.Name,Items=new List<ApiConfig>{original}};
        }
        public static ApiConfig Load(){
            try{var v=Read();return v.Items.First(c=>c.Name==v.Active);}
            catch{return new ApiConfig{Unreadable=true};}
        }
        public static void Save(ApiConfig c){
            if(Program.Demo||c.Unreadable)throw new InvalidOperationException();
            var v=Read();int i=v.Items.FindIndex(x=>x.Name==c.Name);
            if(i<0)v.Items.Add(c);else v.Items[i]=c;
            v.Active=c.Name;foreach(var item in v.Items)item.SaveHistory=c.SaveHistory;
            var bytes=Encode(v);Decode(bytes);
            Directory.CreateDirectory(ApiConfig.DataDir);
            var tmp=PathName+".tmp-"+Guid.NewGuid().ToString("N");
            try{
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes,0,bytes.Length);f.Flush(true);}
                if(File.Exists(PathName))File.Replace(tmp,PathName,PathName+".prev");else File.Move(tmp,PathName);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        static ApiConfig SelectVision(Profiles v){
            return ResolveVision(v.Items.First(x=>x.Name==v.Active),v.Items);
        }
        internal static ApiConfig ResolveVision(ApiConfig chat,IEnumerable<ApiConfig> items){
            var image=String.IsNullOrWhiteSpace(chat.VisionName)||chat.Name==chat.VisionName?chat:items.First(x=>x.Name==chat.VisionName);
            return new ApiConfig{Model=String.IsNullOrWhiteSpace(chat.VisionModel)?image.Model:chat.VisionModel,Key=image.Key,Endpoint=image.Endpoint,Budget=image.Budget,Persona=chat.Persona};
        }
        public static ApiConfig Vision(){
            try{return SelectVision(Read());}catch{return new ApiConfig{Unreadable=true};}
        }
        public static void Test(){
            var a=new ApiConfig{Name="主",Key="demo-A",Model="chat",VisionName="图",Persona="demo"};
            var b=new ApiConfig{Name="图",Key="demo-B",Model="vision",Endpoint="https://vision.invalid/v1"};
            var data=Decode(Encode(new Profiles{Active=a.Name,Items=new List<ApiConfig>{a,b}}));
            var c=SelectVision(data);
            if(c.Key!=b.Key||c.Model!=b.Model||c.Persona!=a.Persona||data.Items[0].Key!=a.Key)throw new Exception("vision preset");
            a.VisionModel="image-override";var draft=ResolveVision(a,data.Items);
            if(draft.Key!=b.Key||draft.Endpoint!=b.Endpoint||draft.Model!=a.VisionModel)throw new Exception("vision override");
            a.VisionName=a.Name;a.Key="new-draft";
            if(ResolveVision(a,data.Items).Key!=a.Key)throw new Exception("vision edited draft");
            data.Items[0].VisionName="";if(SelectVision(data).Key!=data.Items[0].Key)throw new Exception("vision default");
        }
    }
}
