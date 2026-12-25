using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Web.Script.Serialization;

namespace Xiaode {
    sealed class HotKeys:IDisposable {
        public sealed class Binding {
            public bool On;
            public int Mod,Vk;
            public override string ToString(){
                return ((Mod&2)!=0?"Ctrl + ":"")+((Mod&1)!=0?"Alt + ":"")+((Mod&4)!=0?"Shift + ":"")+KeyInterop.KeyFromVirtualKey(Vk);
            }
            public bool Valid(){return (Mod==3||Mod==5||Mod==6||Mod==7)&&((Vk>=65&&Vk<=90)||(Vk>=48&&Vk<=57)||(Vk>=112&&Vk<=122));}
        }
        [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr h,int id,int flags,int key);
        [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
        const int First=0x3710;
        readonly HwndSource source;readonly IntPtr hwnd;
        readonly Action<int> invoke;
        static string FileName{get{return Path.Combine(ApiConfig.DataDir,"hotkeys.json");}}
        public Binding[] Keys={new Binding{Mod=3,Vk=68},new Binding{Mod=3,Vk=83}};
        public string Notice="";
        public HotKeys(Window owner,Action<int> callback){
            invoke=callback;hwnd=new WindowInteropHelper(owner).Handle;
            source=HwndSource.FromHwnd(hwnd);source.AddHook(OnMessage);
            if(!File.Exists(FileName))return;
            try{
                var all=new JavaScriptSerializer().Deserialize<Binding[]>(File.ReadAllText(FileName));
                if(all.Length!=2||!all[0].Valid()||!all[1].Valid())throw new InvalidDataException();
                Keys=all;
                for(int i=0;i<2;i++)if(Keys[i].On&&!Register(i,Keys[i])){Keys[i].On=false;Notice="快捷键被占用，请重新选键。";}
            }catch{Notice="快捷键配置无法读取，请重新设置。";}
        }
        bool Register(int i,Binding b){return RegisterHotKey(hwnd,First+i,b.Mod|0x4000,b.Vk);}
        public bool Set(int i,Binding next){
            var old=Keys[i];var other=Keys[1-i];
            if(!next.Valid()){Notice="请使用两个或三个修饰键加字母、数字或 F1–F11。";return false;}
            if(next.On&&other.On&&next.Mod==other.Mod&&next.Vk==other.Vk){Notice="两项操作不能使用同一快捷键。";return false;}
            if(old.On)UnregisterHotKey(hwnd,First+i);
            if(next.On&&!Register(i,next)){
                if(old.On)old.On=Register(i,old);
                Notice="组合键已被占用或系统保留，请换一组。";return false;
            }
            Keys[i]=next;
            try{
                Directory.CreateDirectory(ApiConfig.DataDir);string temp=FileName+"."+Guid.NewGuid().ToString("N");
                File.WriteAllText(temp,new JavaScriptSerializer().Serialize(Keys));
                if(File.Exists(FileName))File.Replace(temp,FileName,null);else File.Move(temp,FileName);
                Notice=next.On?"已启用 "+next:"已关闭";return true;
            }catch{
                if(next.On)UnregisterHotKey(hwnd,First+i);
                Keys[i]=old;if(old.On)old.On=Register(i,old);Notice="无法保存快捷键设置。";return false;
            }
        }
        IntPtr OnMessage(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){
            if(message==0x312){
                int i=w.ToInt32()-First;
                if(i>=0&&i<2&&Keys[i].On){handled=true;source.Dispatcher.BeginInvoke(new Action(()=>invoke(i)));}
            }
            return IntPtr.Zero;
        }
        public void Dispose(){for(int i=0;i<2;i++)if(Keys[i].On)UnregisterHotKey(hwnd,First+i);source.RemoveHook(OnMessage);}
        public static void Test(){
            if(!new Binding{Mod=3,Vk=68}.Valid()||new Binding{Mod=0,Vk=68}.Valid()||new Binding{Mod=3,Vk=123}.Valid())throw new Exception("shortcut validation");
        }
    }
    sealed partial class PetWindow {
        HotKeys hotkeys;
        void HandleHotKey(int i){
            if(!IsEnabled||hub!=null||exiting||pressed)return;
            if(i==0){if(photo==null)OpenChat();}
            else if(!chatBusy&&photo==null)LookPicture();
        }
    }
}
