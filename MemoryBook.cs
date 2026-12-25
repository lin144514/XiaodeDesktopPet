using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Xiaode {
    sealed class MemoryBook:UserControl {
        MemoryStore store;
        readonly Window host;
        readonly ChatWindow chat;
        readonly Action<bool> block;
        readonly StackPanel options=Row();
        public bool Writing{get{return writing;}}
        void Lock(bool value){
            writing=value;block(value);options.IsEnabled=page.IsEnabled=!value;
            foreach(var b in tabs)b.IsEnabled=!value;
        }
        void Reload(){
            if(chat==null)return;
            Temporary=!chat.Saving;store=chat.CurrentStore();AllowMove=chat.SafeToMove&&!Temporary;
        }
        readonly DockPanel page=new DockPanel();
        readonly TextBlock note=Ui.Text("",12,Ui.Gold);
        readonly TextBlock counts=Ui.Text("",12,Ui.Muted);
        readonly Button[] tabs=new Button[3];
        readonly DockPanel shell=new DockPanel{Margin=new Thickness(0,0,3,0)};
        int screen;
        bool writing;
        static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
        static void DockIt(DockPanel p,UIElement el,Dock dock=Dock.Top){DockPanel.SetDock(el,dock);p.Children.Add(el);}
        static ScrollViewer Scroll(UIElement child){return new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};}
        static Border Tile(UIElement child){
            return new Border{CornerRadius=new CornerRadius(12),Background=Ui.Panel,Padding=new Thickness(14,9,14,9),Margin=new Thickness(0,3,5,5),Child=child};
        }
        static TextBox Query(string hint){
            var box=Ui.Edit("");box.ToolTip=hint;box.Margin=new Thickness(0,5,4,8);box.TextWrapping=TextWrapping.NoWrap;
            return box;
        }
        public MemoryBook(Window owner,ChatWindow session,MemoryStore demo,int start,Action<bool> busy){
            host=owner;chat=session;block=busy;store=demo;AllowMove=true;CurrentOnly=start==1;
            Reload();
            HorizontalContentAlignment=HorizontalAlignment.Stretch;VerticalContentAlignment=VerticalAlignment.Stretch;
            Content=shell;DockIt(shell,counts);DockIt(shell,options);
            var nav=Row();nav.Margin=new Thickness(-3,1,0,9);
            for(int i=0;i<3;i++){
                int at=i;var b=Ui.Button(new[]{"长期记忆","对话存档","备份与恢复"}[i],()=>ShowPage(at));
                b.Width=119;tabs[i]=b;nav.Children.Add(b);
            }
            DockIt(shell,nav);DockIt(shell,note,Dock.Bottom);shell.Children.Add(page);
            ShowPage(Temporary?1:store.Blocked?2:start);
        }
        internal void ShowPage(int at){
            screen=at;page.Children.Clear();Options();
            for(int i=0;i<3;i++){tabs[i].Background=at==i?Ui.Accent:Ui.Panel;tabs[i].Foreground=at==i?Ui.Bg:Ui.Fore;tabs[i].IsEnabled=!store.Blocked||i==2;}
            counts.Text=store.Data.Notes.Count+" 条记忆     ·     "+store.Data.Log.Count+" 条对话消息     ·     Windows 本机加密";
            note.Text=store.Warning!=""?store.Warning:at==2?"换机或重装系统前，请导出到其他磁盘并妥善保管口令。":"新话题只归档对话，长期记忆继续保留。";
            if(at==0)Notes();else if(at==1)Archive();else Backup();
        }
        bool Confirm(string text){
            return MessageBox.Show(host,text,"请确认  ·  小德的记忆本",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        bool Save(MemoryData data,bool protect=false,bool restore=false){
            try{
                if(Program.Demo)return false;
                store.Commit(data,protect,restore);
                if(chat!=null)chat.SyncMemory(false,restore);
                ShowPage(screen);return true;
            }catch{note.Text="操作未完成，原记录已保留。请检查目录权限、磁盘空间或版本。";return false;}
        }
        void Options(){
            var row=options;row.Children.Clear();
            var saving=new CheckBox{Content="本机保存",IsChecked=!Temporary,Foreground=Ui.Fore,Margin=new Thickness(3,8,16,10),IsEnabled=AllowMove||Temporary};
            saving.Click+=(s,e)=>{
                if(chat==null){saving.IsChecked=!Temporary;return;}
                if(!Confirm(Temporary?"开启本机加密保存并重新加载记忆？这次临时会话不会自动写入，切换后将离开当前临时话题。":"切换到临时会话？已保存的记忆和话题会保留，后续聊天不保存、不引用记忆。")){
                    saving.IsChecked=!Temporary;return;
                }
                try{chat.SetSaving(Temporary);Reload();CurrentOnly=false;ShowPage(Temporary?1:store.Blocked?2:0);}
                catch{saving.IsChecked=!Temporary;note.Text="未能切换保存方式，请检查本机权限或未保存内容。";}
            };
            row.Children.Add(saving);
            var learn=new CheckBox{Content="自动提炼",IsChecked=store.Data.Learn,Foreground=Ui.Fore,Margin=new Thickness(3,8,16,5),ToolTip="本机规则和回复中的隐藏标签共同提炼，不另行调用模型。"};
            var recall=new CheckBox{Content="聊天与关怀时参考",IsChecked=store.Data.Recall,Foreground=Ui.Fore,Margin=new Thickness(0,8,10,5),ToolTip="聊天会把少量相关记忆发送给当前模型。关怀与本机观察只使用有限的饮食偏好。"};
            learn.Click+=(s,e)=>{var d=store.Data.Copy();d.Learn=learn.IsChecked==true;if(!Save(d))learn.IsChecked=store.Data.Learn;};
            recall.Click+=(s,e)=>{var d=store.Data.Copy();d.Recall=recall.IsChecked==true;if(!Save(d))recall.IsChecked=store.Data.Recall;};
            learn.IsEnabled=recall.IsEnabled=!Temporary&&!store.Blocked;
            row.Children.Add(learn);row.Children.Add(recall);
        }
        void Notes(){
            var search=new DockPanel();
            DockIt(search,Ui.Button("＋  写一条",()=>Edit(null),true),Dock.Right);
            DockIt(search,Ui.Text("搜索   ",13,Ui.Muted),Dock.Left);
            var box=Query("搜索记忆或分类");search.Children.Add(box);DockIt(page,search);
            var footer=new DockPanel();var clear=Ui.Button("清空长期记忆",()=>{
                if(!Confirm("清空全局的全部长期记忆？聊天记录和旧备份会保留。")||
                   !Confirm("再次确认清空？将先创建恢复快照，失败则不执行。"))return;
                var d=store.Data.Copy();d.Notes.Clear();Save(d,true);
            });clear.Foreground=Ui.Ink("#F1AFAF");clear.IsEnabled=store.Data.Notes.Count>0;
            DockIt(footer,clear,Dock.Right);footer.Children.Add(Ui.Text("聊天时最多参考 5 条，关闭参考即可暂停。",12,Ui.Muted));
            DockIt(page,footer,Dock.Bottom);
            var feed=new StackPanel();var list=Scroll(feed);page.Children.Add(list);
            int limit=30;
            Action render=null;render=()=>{
                feed.Children.Clear();
                var matches=store.Data.Notes.Where(f=>(f.Kind+f.Text).IndexOf(box.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).OrderByDescending(f=>f.When).ToList();
                foreach(var entry in matches.Take(limit)){
                    var f=entry;var card=new DockPanel();
                    var edit=Ui.Button("修改",()=>Edit(f));edit.Foreground=Ui.Accent;edit.VerticalAlignment=VerticalAlignment.Center;
                    DockIt(card,edit,Dock.Right);
                    var copy=new StackPanel();copy.Children.Add(Ui.Text(f.Kind+"    ·    "+(f.Manual?"手写":"聊天提炼")+"    ·    "+Date(f.When),12,Ui.Gold));
                    copy.Children.Add(Ui.Text(f.Text,15));card.Children.Add(copy);feed.Children.Add(Tile(card));
                }
                if(matches.Count==0)feed.Children.Add(Tile(Ui.Text(box.Text==""?"还没有写下什么。你可以点「写一条」，也可以在聊天框输入 /记住 我喜欢喝茶。":"没有找到相关记忆。",14,Ui.Muted)));
                if(matches.Count>limit)feed.Children.Add(Ui.Button("查看更多",()=>{limit+=30;render();}));
            };box.TextChanged+=(s,e)=>{limit=30;render();list.ScrollToTop();};render();
        }
        static string Date(long ticks){return new DateTime(ticks,DateTimeKind.Utc).ToLocalTime().ToString("yyyy.MM.dd  HH:mm");}
        void Edit(Fact original){
            var w=new Window{Owner=host,Topmost=host.Topmost,ResizeMode=ResizeMode.NoResize};Ui.Init(w,original==null?"写一条记忆":"修正记忆",445,282);
            w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var stack=new StackPanel{Margin=new Thickness(18)};w.Content=stack;
            stack.Children.Add(Ui.Text("写下希望小德记得的事   ·   最多 160 字",13,Ui.Gold));
            var text=Ui.Edit(original==null?"":original.Text,true);text.MaxLength=160;text.Height=95;stack.Children.Add(text);
            var tip=Ui.Text("请勿填写密码、密钥或敏感信息。",12,Ui.Muted);stack.Children.Add(tip);
            var buttons=Row();
            if(original!=null){
                var remove=Ui.Button("删除这条",()=>{
                    if(!Confirm("删除选中的这条记忆？删除前会先备份。"))return;
                    var d=store.Data.Copy();d.Notes.Remove(original);if(Save(d,true))w.Close();else tip.Text=note.Text;
                });remove.Foreground=Ui.Ink("#F1AFAF");buttons.Children.Add(remove);
            }
            buttons.Children.Add(Ui.Button("取消",()=>w.Close()));
            buttons.Children.Add(Ui.Button("写入记忆本",()=>{
                string value=text.Text.Trim();if(value.Length==0||Fact.Sensitive(value)){tip.Text="请检查内容，有空白或疑似敏感信息。";return;}
                var d=store.Data.Copy();
                if(d.Notes.Any(f=>f!=original&&f.Text==value)){tip.Text="这件事已记下。";return;}
                if(original!=null){if(!Confirm("将替换原来的记忆。确认修改并备份旧内容？"))return;d.Notes.Remove(original);}
                d.Notes.Add(new Fact(value,true));if(Save(d,original!=null))w.Close();else tip.Text=note.Text;
            },true));stack.Children.Add(buttons);w.Loaded+=(s,e)=>text.Focus();w.ShowDialog();
        }
        public bool CurrentOnly,Temporary;
        void Archive(){
            if(Temporary){
                tabs[0].IsEnabled=tabs[2].IsEnabled=false;
                counts.Text="临时对话   ·   未写入磁盘";
                note.Text="此处仅查看临时会话，不会启用本机保存。";
            }
            var topic=new CheckBox{IsChecked=CurrentOnly,Content="只看当前话题",Foreground=Ui.Fore,Margin=new Thickness(3,5,0,10),Visibility=Temporary?Visibility.Collapsed:Visibility.Visible};
            DockIt(page,topic);
            var search=new DockPanel();DockIt(search,Ui.Text("搜索   ",13,Ui.Muted),Dock.Left);
            var box=Query("搜索对话内容");search.Children.Add(box);DockIt(page,search);
            var feed=new StackPanel();var scroll=Scroll(feed);page.Children.Add(scroll);
            int limit=30;Action draw=null;draw=()=>{
                feed.Children.Clear();int count=0;
                for(int i=store.Data.Log.Count-1;i>=(topic.IsChecked==true?store.Data.Start:0);i--){
                    var m=store.Data.Log[i];if(m.content.IndexOf(box.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
                    if(++count>limit){feed.Children.Add(Ui.Button("更早的消息",()=>{limit+=30;draw();}));break;}
                    var card=new StackPanel();card.Children.Add(Ui.Text((m.role=="user"?"你":"小德")+"     ·     "+(i>=store.Data.Start?"当前话题":"已归档"),12,m.role=="user"?Ui.Accent:Ui.Gold));
                    var content=Ui.Edit(m.content,true);content.IsReadOnly=true;content.BorderThickness=new Thickness(0);content.MaxHeight=158;content.Padding=new Thickness(0);
                    card.Children.Add(content);feed.Children.Add(Tile(card));
                }
                if(count==0)feed.Children.Add(Ui.Text("还没有匹配的对话。",14,Ui.Muted));
            };topic.Click+=(s,e)=>{limit=30;draw();scroll.ScrollToTop();};box.TextChanged+=(s,e)=>{limit=30;draw();scroll.ScrollToTop();};draw();
        }
        void Folder(string path){
            try{if(!Program.Demo)MemoryLocation.CheckRoot(MemoryLocation.Root);Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
            catch{note.Text="无法打开目录，请检查权限。";}
        }
            async void ChangeMemoryFolder(bool useDefault=false){
                if(Program.Demo||writing||!AllowMove)return;
                try{
                    string currentDir=MemoryLocation.Root;
                    string target=MemoryLocation.DefaultRoot;
                    if(!useDefault){
                        using(var dlg=new System.Windows.Forms.FolderBrowserDialog{Description="请选择专用的小德记忆根目录（程序将识别或创建 Memory / MemoryBackups）",ShowNewFolderButton=true,SelectedPath=Directory.Exists(currentDir)?currentDir:Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)}){
                            if(dlg.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                            target=MemoryLocation.ResolveSelection(dlg.SelectedPath);
                        }
                    }
                    if(String.Equals(Path.GetFullPath(target).TrimEnd('\\'),Path.GetFullPath(currentDir).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return;
                    bool existing=MemoryLocation.HasArchives(target);bool copy=true;
                    if(existing){
                        var result=MessageBox.Show(host,"目标目录已发现旧存档。\n目标："+target+"\n\n是：复制当前存档，若有不同版本同名文件则停止，不覆盖。\n否：直接载入目标旧存档，原目录保持不变。\n取消：不做任何变更。","存档迁移与加载",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
                        if(result==MessageBoxResult.Cancel)return;copy=result==MessageBoxResult.Yes;
                    }else if(MessageBox.Show(host,"把记忆、存档及快照复制到新目录？\n目标："+target+"\n原目录不删除。校验通过后才切换，不会复制 API Key、便签或提醒。","迁移记忆",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    Lock(true);note.Text="正在验证并迁移存档，请稍候…";
                    int count=await System.Threading.Tasks.Task.Run(()=>MemoryLocation.Switch(target,copy));
                    chat.SyncMemory(true,false);Reload();string state=store.Blocked?store.Warning:"已载入全局存档。";
                    MessageBox.Show(host,(copy?"成功复制 "+count+" 个文件。":"已加载目标目录。")+"\n旧目录保持不变。"+state,"小德",MessageBoxButton.OK,MessageBoxImage.Information);
                }catch(Exception e){MessageBox.Show(host,"未完成目录切换。原存档未被覆盖。\n"+(e is IOException||e is UnauthorizedAccessException||e is ArgumentException?e.Message:"请检查源/目标存档格式及磁盘权限。"),"记忆目录",MessageBoxButton.OK,MessageBoxImage.Warning);}
                finally{Lock(false);ShowPage(2);}
            }
        bool AllowMove;
        void Backup(){
            if(chat!=null&&chat.MissingStore){
                DockIt(page,Ui.Button("重新读取目录",()=>{chat.SyncMemory(true,false);Reload();ShowPage(store.Blocked?2:0);}));
                return;
            }
            var panel=new StackPanel();page.Children.Add(Scroll(panel));
            var location=Row();
            var change=Ui.Button("更改目录",()=>ChangeMemoryFolder());var reset=Ui.Button("恢复默认位置",()=>ChangeMemoryFolder(true));
            change.IsEnabled=reset.IsEnabled=AllowMove;location.Children.Add(change);location.Children.Add(reset);
            panel.Children.Add(location);
            string locationText;try{locationText=Program.Demo?"示例目录":MemoryLocation.Root;}catch{locationText="目录暂不可读";}
            var pathLabel=Ui.Text(locationText,12,Ui.Muted);pathLabel.TextTrimming=TextTrimming.CharacterEllipsis;pathLabel.TextWrapping=TextWrapping.NoWrap;pathLabel.ToolTip=locationText;panel.Children.Add(pathLabel);
            var controls=new WrapPanel();
            controls.Children.Add(Ui.Button("数据目录",()=>Folder(store.Folder)));
            controls.Children.Add(Ui.Button("快照目录",()=>Folder(store.Backups)));
            var export=Ui.Button("导出加密包",()=>Transfer(true),true);export.IsEnabled=!store.Blocked;
            var import=Ui.Button("从备份导入",()=>Transfer(false));import.IsEnabled=!store.Newer&&AllowMove;
            controls.Children.Add(export);controls.Children.Add(import);panel.Children.Add(controls);
            panel.Children.Add(Ui.Text("加密包包含全部话题和记忆，不含密钥或截图。",13,Ui.Muted));
            panel.Children.Add(Ui.Text("本机快照    ·    恢复前自动备份当前内容",15,Ui.Gold));
            var feed=new StackPanel();panel.Children.Add(feed);
            if(Program.Demo){feed.Children.Add(Tile(Ui.Text("最近保存   ·   示例快照")));return;}
            try{
                var paths=store.Snapshots();
                foreach(var path in paths){
                    string file=path,name=Path.GetFileName(path);
                    var line=new DockPanel();
                    var restore=Ui.Button("恢复",()=>{try{Restore(store.ReadSnapshot(file));}catch{note.Text="这份快照无法验证，请选择另一份。";}});
                    restore.IsEnabled=!store.Newer&&AllowMove;restore.Foreground=Ui.Accent;DockIt(line,restore,Dock.Right);
                    var label=Ui.Text((name.StartsWith("latest")?"最近保存":name.StartsWith("hour-")?"按小时":name.StartsWith("day-")?"按天":"变更前")+"      "+File.GetLastWriteTime(file).ToString("yyyy.MM.dd   HH:mm:ss"),14);
                    label.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(label);feed.Children.Add(Tile(line));
                }
                if(paths.Length==0)feed.Children.Add(Tile(Ui.Text("首次保存后会在这里留下快照。",14,Ui.Muted)));
            }catch{note.Text="无法读取快照目录。";}
        }
        void Restore(MemoryData data){
            if(!Confirm("这份备份含 "+data.Notes.Count+" 条记忆和 "+data.Log.Count+" 条消息。恢复会替换全局的全部话题和记忆，相关上下文可能发给所选模型。确认继续？")||
               !Confirm("请再次确认恢复。将先备份现有文件，无法备份时停止。"))return;
            if(Save(data,true,true)&&store.Warning=="")note.Text="已恢复。关闭设置后即可接着聊。";
        }
        string Password(bool export){
            var w=new Window{Owner=host,Topmost=host.Topmost,ResizeMode=ResizeMode.NoResize};
            Ui.Init(w,export?"设置导出口令":"解锁备份",440,export?272:225);w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var stack=new StackPanel{Margin=new Thickness(19)};w.Content=stack;
            var info=Ui.Text(export?"口令至少 8 位，请输入两次。丢失后无法找回。":"请输入导出时设置的口令。",13,Ui.Gold);stack.Children.Add(info);
            var a=new PasswordBox{Padding=new Thickness(8),Margin=new Thickness(2),MaxLength=256};
            var b=new PasswordBox{Padding=new Thickness(8),Margin=new Thickness(2),MaxLength=256};
            stack.Children.Add(a);if(export)stack.Children.Add(b);
            var buttons=Row();buttons.Margin=new Thickness(0,10,0,0);
            buttons.Children.Add(Ui.Button("取消",()=>w.Close()));
            var confirm=Ui.Button(export?"加密导出":"检查备份",()=>{
                if(a.Password.Length<8||String.IsNullOrWhiteSpace(a.Password)||export&&a.Password!=b.Password){info.Text="口令不足 8 位或两次输入不一致。";return;}
                w.DialogResult=true;
            },true);confirm.IsDefault=true;buttons.Children.Add(confirm);stack.Children.Add(buttons);
            w.Loaded+=(s,e)=>a.Focus();return w.ShowDialog()==true?a.Password:null;
        }
        async void Transfer(bool export){
            if(writing||Program.Demo)return;
            try{
                FileDialog dlg=export?(FileDialog)new SaveFileDialog{FileName="小德记忆-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),OverwritePrompt=true}:new OpenFileDialog{CheckFileExists=true};
                dlg.Filter="小德加密记忆包|*.xdmem";dlg.DefaultExt=".xdmem";
                if(dlg.ShowDialog(host)!=true)return;
                string path=Path.GetFullPath(dlg.FileName);
                if(export&&(File.Exists(path)||path.StartsWith(AppDomain.CurrentDomain.BaseDirectory,StringComparison.OrdinalIgnoreCase))){
                    note.Text="请选择程序目录以外的新文件名，避免覆盖已有备份。";return;
                }
                var pass=Password(export);if(pass==null)return;
                Lock(true);
                note.Text=export?"正在加密备份…":"正在验证口令与内容…";
                string result;
                try{
                    if(export){var data=store.Data.Copy();await Task.Run(()=>MemoryStore.Export(path,data,pass));result="已导出加密备份。请把它和口令分开保管。";}
                    else{var data=await Task.Run(()=>MemoryStore.Import(path,pass));note.Text="备份验证通过，未恢复。";Restore(data);result=note.Text;}
                }finally{Lock(false);ShowPage(2);}
                note.Text=result;
            }catch{note.Text=export?"导出失败，请换用新的文件名或检查磁盘。":"口令错误、文件不完整或版本不兼容。当前内容未替换。";}
        }
    }
}
