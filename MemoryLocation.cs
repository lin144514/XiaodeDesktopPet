using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Xiaode {
    // The locator remains in LocalAppData; only encrypted memory and legacy chat archives move.
    static class MemoryLocation {
        const string MarkerName=".xiaode-memory-root";
        const string MarkerText="XIAODE-MEMORY-1";
        static readonly object Gate=new object();
        static string cached;
        public static string DefaultRoot{get{return Path.GetDirectoryName(ApiConfig.DataDir);}}
        static string Pointer{get{return Path.Combine(ApiConfig.DataDir,"memory-location.txt");}}
        public static string Root {
            get{
                if(Program.Demo)return DefaultRoot;
                lock(Gate){
                    if(cached!=null)return cached;
                    try{string saved=File.ReadAllText(Pointer,Encoding.UTF8).Trim();return cached=Normalize(saved);}
                    catch(FileNotFoundException){return cached=Path.GetFullPath(DefaultRoot);}
                    catch(DirectoryNotFoundException){return cached=Path.GetFullPath(DefaultRoot);}
                }
            }
        }
        static string Normalize(string path){
            if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||path.StartsWith(@"\\"))throw new IOException("请选择 Windows 本地磁盘上的专用文件夹。");
            string full=Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
            string drive=Path.GetPathRoot(full);
            if(String.IsNullOrEmpty(drive)||full.Length<=drive.TrimEnd('\\').Length||full[1]!=':')throw new IOException("请选择磁盘下的专用文件夹，而不是整个盘符。");
            return full;
        }
        static bool Same(string a,string b){return String.Equals(a.TrimEnd('\\'),b.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}
        static bool Inside(string child,string parent){return child.StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
        static void CheckLinks(string path){
            var current=new DirectoryInfo(path);
            while(current!=null){
                if(current.Exists&&(current.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("该路径包含目录链接，请选择普通本地文件夹。");
                current=current.Parent;
            }
        }
        static void CheckFile(string path){
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("存档含文件链接，无法安全迁移。");
        }
        public static void CheckRoot(string root){
            root=Normalize(root);CheckLinks(root);
            if(!Same(root,DefaultRoot)){
                string marker=Path.Combine(root,MarkerName);
                if(!Directory.Exists(root)||!File.Exists(marker)||File.ReadAllText(marker)!=MarkerText)
                    throw new IOException("自定义记忆目录暂不可用。请重新连接磁盘或在设置中切换目录。");
            }
        }
        sealed class Record {
            public string Relative,Path,Hash,Id,Kind;
        }
        static readonly Regex ProfileId=new Regex("^[0-9A-Fa-f]{24}$",RegexOptions.CultureInvariant);
        static bool SnapshotName(string name){return Regex.IsMatch(name,@"^(latest|day-\d{8}|hour-\d{8}-\d{2}|before-\d{8}-\d{6}-\d{7})\.xdm$",RegexOptions.IgnoreCase);}
        static string Hash(string path){CheckFile(path);using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(f));}
        static List<Record> Scan(string root,bool hash){
            CheckLinks(root);
            var files=new List<Record>();
            Action<string,string,string,string> add=(path,relative,id,kind)=>{
                CheckFile(path);if(files.Count>=20000)throw new IOException("存档文件过多，请先用加密备份包分批迁移。");
                files.Add(new Record{Path=path,Relative=relative,Id=id,Kind=kind,Hash=hash?Hash(path):null});
            };
            foreach(var container in new[]{"Memory","MemoryBackups"}){
                string folder=Path.Combine(root,container);
                if(!Directory.Exists(folder))continue;CheckLinks(folder);
                foreach(var sub in Directory.GetDirectories(folder)){
                    string id=Path.GetFileName(sub);if(!ProfileId.IsMatch(id))continue;CheckLinks(sub);
                    if(container=="Memory"){
                        var file=Path.Combine(sub,"book.xdm");
                        if(File.Exists(file))add(file,Path.Combine(container,id,"book.xdm"),id,"main");
                    }else{
                        foreach(var file in Directory.GetFiles(sub)){
                            string name=Path.GetFileName(file);
                            bool snap=SnapshotName(name);
                            if(!snap&&!Regex.IsMatch(name,@"^damaged-[A-Fa-f0-9]+\.bin$"))continue;
                            add(file,Path.Combine(container,id,name),id,snap?"snapshot":"damaged");
                        }
                    }
                }
            }
            string legacy=Path.Combine(root,"V2");
            if(Directory.Exists(legacy)){
                CheckLinks(legacy);
                foreach(var file in Directory.GetFiles(legacy,"history-*.json")){
                    string name=Path.GetFileName(file);
                    var m=Regex.Match(name,@"^history-([0-9A-Fa-f]{24})\.json$");if(m.Success)add(file,Path.Combine("V2",name),m.Groups[1].Value,"legacy");
                }
            }
            return files;
        }
        public static string ResolveSelection(string path){
            string root=Normalize(path);string name=Path.GetFileName(root);
            // Allow selecting a recognized archive folder or its endpoint subfolder.
            if(ProfileId.IsMatch(name)&&File.Exists(Path.Combine(root,"book.xdm"))&&String.Equals(Path.GetFileName(Path.GetDirectoryName(root)),"Memory",StringComparison.OrdinalIgnoreCase))
                return Normalize(Path.GetDirectoryName(Path.GetDirectoryName(root)));
            if((String.Equals(name,"Memory",StringComparison.OrdinalIgnoreCase)||String.Equals(name,"MemoryBackups",StringComparison.OrdinalIgnoreCase))&&
                Directory.Exists(root)&&Directory.GetDirectories(root).Any(x=>ProfileId.IsMatch(Path.GetFileName(x))))
                return Normalize(Path.GetDirectoryName(root));
            return root;
        }
        internal static string[] ProfileIds(string root){return Scan(root,false).Select(x=>x.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}
        public static bool HasArchives(string root){return Scan(Normalize(root),false).Count>0;}
        static void VerifyProfiles(List<Record> files){
            foreach(var group in files.GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase)){
                var main=group.FirstOrDefault(x=>x.Kind=="main");
                var old=group.FirstOrDefault(x=>x.Kind=="legacy");
                var snapshots=group.Where(x=>x.Kind=="snapshot").OrderByDescending(x=>File.GetLastWriteTimeUtc(x.Path)).ToList();
                bool valid=false;
                if(main!=null){try{MemoryStore.VerifyStored(main.Path,main.Id,false);valid=true;}catch(FutureMemory){throw;}catch{}}
                if(!valid)foreach(var snap in snapshots){try{MemoryStore.VerifyStored(snap.Path,snap.Id,false);valid=true;break;}catch(FutureMemory){throw;}catch{}}
                if(!valid&&main==null&&snapshots.Count==0&&old!=null){MemoryStore.VerifyStored(old.Path,old.Id,true);valid=true;}
                if(!valid)throw new IOException("至少一组存档无法解密或验证。原文件未覆盖；请先用同一 Windows 用户或加密 .xdmem 恢复。");
            }
        }
        static void Probe(string folder){
            CheckLinks(folder);Directory.CreateDirectory(folder);CheckLinks(folder);
            string a=Path.Combine(folder,".xiaode-check-"+Guid.NewGuid().ToString("N"));
            string b=a+"-next";
            try{
                File.WriteAllText(a,"1");File.WriteAllText(b,"2");File.Replace(b,a,null);
                if(File.ReadAllText(a)!="2")throw new IOException("目录不支持安全写入。");
            }finally{if(File.Exists(a))File.Delete(a);if(File.Exists(b))File.Delete(b);}
        }
        static void AtomicText(string path,string value){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string t=Path.Combine(Path.GetDirectoryName(path),".xiaode-locator-"+Guid.NewGuid().ToString("N"));
            try{
                using(var f=new FileStream(t,FileMode.CreateNew,FileAccess.Write,FileShare.None)){byte[] raw=Encoding.UTF8.GetBytes(value);f.Write(raw,0,raw.Length);f.Flush(true);}
                if(File.Exists(path))File.Replace(t,path,null);else File.Move(t,path);
            }finally{if(File.Exists(t))File.Delete(t);}
        }
        // Prepare data without changing the locator. Every existing source remains intact.
        internal static int Prepare(string source,string target,bool copy){
            source=Normalize(source);target=Normalize(target);
            if(Same(source,target))return 0;
            if(Inside(source,target)||Inside(target,source))throw new IOException("请选择与旧目录不互相包含的独立文件夹。");
            // A dedicated project folder is required, not a program or unrelated system folder.
            if(Inside(target,AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))||Same(target,AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')))throw new IOException("请选择程序目录之外的文件夹。");
            CheckLinks(target);Probe(target);
            var marker=Path.Combine(target,MarkerName);
            if(File.Exists(marker)&&File.ReadAllText(marker)!=MarkerText)throw new IOException("目标目录标识不匹配，请换一个专用文件夹。");
            var existing=Scan(target,true);
            if(existing.Count>0)VerifyProfiles(existing);
            if(!copy){
                if(existing.Count==0)throw new IOException("目标未发现可用的旧存档。请选择复制迁移，或使用记忆本导入 .xdmem 备份。");
                if(!File.Exists(marker))AtomicText(marker,MarkerText);
                return existing.Count;
            }
            CheckRoot(source);
            var src=Scan(source,true);VerifyProfiles(src);
            var lookup=existing.ToDictionary(x=>x.Relative,StringComparer.OrdinalIgnoreCase);
            foreach(var item in src){
                Record e;if(lookup.TryGetValue(item.Relative,out e)&&e.Hash!=item.Hash)throw new IOException("目标存在不同版本的同名存档。未覆盖任何文件。可以直接加载旧存档，或选择空文件夹进行迁移。");
                string destination=Path.Combine(target,item.Relative);
                if(Directory.Exists(destination))throw new IOException("目标有同名目录，无法安全迁移。");
            }
            int copied=0;
            foreach(var item in src){
                string dest=Path.Combine(target,item.Relative);
                if(File.Exists(dest)){if(Hash(dest)!=item.Hash)throw new IOException("目标文件发生变化，停止迁移。");continue;}
                string dir=Path.GetDirectoryName(dest);CheckLinks(dir);Directory.CreateDirectory(dir);CheckLinks(dir);
                string partial=Path.Combine(dir,".xd-"+Guid.NewGuid().ToString("N").Substring(0,12)+".tmp");
                try{
                    File.Copy(item.Path,partial,false);
                    if(Hash(partial)!=item.Hash||Hash(item.Path)!=item.Hash)throw new IOException("复制校验失败，原存档保留。");
                    File.Move(partial,dest);if(Hash(dest)!=item.Hash)throw new IOException("目标校验失败，旧目录仍保留。");
                    copied++;
                }finally{if(File.Exists(partial))File.Delete(partial);}
            }
            var final=Scan(target,true);VerifyProfiles(final);
            foreach(var item in src)if(!final.Any(x=>String.Equals(x.Relative,item.Relative,StringComparison.OrdinalIgnoreCase)&&x.Hash==item.Hash))throw new IOException("迁移验证不完整，未切换目录。");
            if(!File.Exists(marker))AtomicText(marker,MarkerText);
            return copied;
        }
        public static int Switch(string target,bool copy){
            if(Program.Demo)throw new InvalidOperationException();
            lock(Gate){
                string source=Root;target=Normalize(target);if(Same(source,target))return 0;
                if(target.Length>145)throw new IOException("目标目录路径过长，请选择较短的专用路径，以便兼容 Windows 存档快照文件名。");
                int count=Prepare(source,target,copy);
                CheckRoot(target);
                AtomicText(Pointer,target);
                cached=target;return count;
            }
        }
        public static void Test(){
            string root=Path.Combine(Path.GetTempPath(),"Xiaode-location-test-"+Guid.NewGuid().ToString("N").Substring(0,8));
            string a=Path.Combine(root,"source"),b=Path.Combine(root,"destination"),c=Path.Combine(root,"conflict");
            try{
                Directory.CreateDirectory(a);AtomicText(Path.Combine(a,MarkerName),MarkerText);
                var store=new MemoryStore(a,"https://demo.invalid/v1");store.Load();var data=store.Data.Copy();data.Log.Add(new ChatMessage("user","synthetic test"));data.Notes.Add(new Fact("synthetic note",true));store.Commit(data,false);
                var other=new MemoryStore(a,"https://second.invalid/v1");other.Load();other.Commit(MemoryData.Fresh(),false);
                Directory.CreateDirectory(Path.Combine(a,"V2"));File.WriteAllText(Path.Combine(a,"V2","api.json"),"must not move");
                var legacy=new MemoryStore(a,"https://legacy.invalid/v1");
                File.WriteAllText(legacy.Legacy,"[{\"role\":\"user\",\"content\":\"legacy sample\"}]",new UTF8Encoding(true));
                string sourceHash=Hash(store.Main);
                if(Prepare(a,b,true)<2||!File.Exists(store.Main)||Hash(store.Main)!=sourceHash||File.Exists(Path.Combine(b,"V2","api.json")))throw new Exception("copy safety");
                var check=new MemoryStore(b,"https://demo.invalid/v1");check.Load();if(check.Blocked||check.Data.Log.Count!=1||check.Data.Notes.Count!=1)throw new Exception("verify copied memory");
                if(Prepare(a,b,true)!=0||Prepare(a,b,false)<1)throw new Exception("repeat/existing");
                if(!Same(ResolveSelection(Path.Combine(b,"Memory")),b)||!Same(ResolveSelection(check.Folder),b))throw new Exception("existing archive folder detection");
                var loadedLegacy=new MemoryStore(b,"https://legacy.invalid/v1");loadedLegacy.Load();if(loadedLegacy.Blocked||loadedLegacy.Data.Log.Count!=1)throw new Exception("legacy archive copy");
                string pointerFixture=Path.Combine(root,"locator-test");AtomicText(pointerFixture,a);AtomicText(pointerFixture,b);
                if(File.ReadAllText(pointerFixture)!=b)throw new Exception("atomic locator");

                Directory.CreateDirectory(c);AtomicText(Path.Combine(c,MarkerName),MarkerText);
                var conflicting=new MemoryStore(c,"https://demo.invalid/v1");conflicting.Load();conflicting.Commit(MemoryData.Fresh(),false);
                string conflictHash=Hash(conflicting.Main);bool rejected=false;try{Prepare(a,c,true);}catch(IOException){rejected=true;}
                if(!rejected||Hash(conflicting.Main)!=conflictHash||Hash(store.Main)!=sourceHash)throw new Exception("conflict overwrite");
                if(Prepare(a,c,false)<1)throw new Exception("load existing");
                rejected=false;try{CheckRoot(Path.Combine(root,"missing"));}catch(IOException){rejected=true;}if(!rejected)throw new Exception("offline root");
            }finally{
                if(Directory.Exists(root)&&Path.GetDirectoryName(Path.GetFullPath(root)).TrimEnd('\\')==Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\')&&Path.GetFileName(root).StartsWith("Xiaode-location-test-"))Directory.Delete(root,true);
            }
        }
    }
}



