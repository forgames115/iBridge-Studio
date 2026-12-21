using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using W=System.Windows.Controls;

partial class MultiBridge {
    // Only the dashboard's single-use attachments enter this path.
    static class DesktopRecycle {
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),
         System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation {
            void Advise(IntPtr listener,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage(IntPtr message);
            void SetProgressDialog(IntPtr dialog);
            void SetProperties(IntPtr properties);
            void SetOwnerWindow(IntPtr hwnd);
            void ApplyPropertiesToItem(IntPtr item);
            void ApplyPropertiesToItems(IntPtr items);
            void RenameItem(IntPtr item,IntPtr name,IntPtr sink);
            void RenameItems(IntPtr items,IntPtr name);
            void MoveItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void MoveItems(IntPtr items,IntPtr folder);
            void CopyItem(IntPtr item,IntPtr folder,IntPtr name,IntPtr sink);
            void CopyItems(IntPtr items,IntPtr folder);
            void DeleteItem(IntPtr item,IntPtr sink);
            void DeleteItems(IntPtr items);
            void NewItem(IntPtr folder,uint flags,IntPtr name,IntPtr template,IntPtr sink);
            void PerformOperations();
            void GetAnyOperationsAborted(out bool aborted);
        }
        [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,out IntPtr item);

        internal static bool MatchesUpload(string path,byte[] expected){
            if(expected==null||expected.Length!=32||!File.Exists(path))return false;
            using(var stream=File.OpenRead(path))
            using(var sha=System.Security.Cryptography.SHA256.Create())return expected.SequenceEqual(sha.ComputeHash(stream));
        }
        internal static bool SafePath(string path){
            if(path.Length>=260||path.Length<4||path[1]!=':'||path.IndexOf(':',2)>=0||
               new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return false;
            if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.ReadOnly))!=0)return false;
            for(var d=Directory.GetParent(path);d!=null;d=d.Parent)
                if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }
        // Run on the STA dispatcher. Ask Shell to recycle and retain its permanent-delete warning.
        internal static bool Move(string path){
            if(!SafePath(path))return false;
            var iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            IntPtr item=IntPtr.Zero;
            try{
                SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                const uint recycle=0x80000,undo=0x40,warn=0x4000,silent=4,confirmRecycle=0x10,onlyItem=0x2000,noRecursion=0x1000;
                op.SetOperationFlags(recycle|undo|warn|silent|confirmRecycle|onlyItem|noRecursion);
                op.DeleteItem(item,IntPtr.Zero);op.PerformOperations();
                bool aborted;op.GetAnyOperationsAborted(out aborted);
                return !aborted&&!File.Exists(path);
            }finally{
                if(item!=IntPtr.Zero)System.Runtime.InteropServices.Marshal.Release(item);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(op);
            }
        }
    }
    sealed class Attachments {
        internal readonly List<string> Files=new List<string>();
        internal string Uncertain;
        internal string Result="",Warning="";
        internal void Add(string[] paths){
            Result=Warning="";
            foreach(var path in Chain.CheckScheduledFiles(paths))
                if(!Files.Contains(path,StringComparer.OrdinalIgnoreCase))Files.Add(path);
        }
        internal void Remove(string path){
            Files.Remove(path);
            if(Uncertain==path)Uncertain=null;
        }
        internal string[] Snapshot(){
            if(Uncertain!=null)throw new IOException("Over vo Fotkách súbor "+Path.GetFileName(Uncertain)+" a odober ho zo zoznamu pred ďalším spustením.");
            return Files.ToArray();
        }
    }
    partial class StudioWindow {
        readonly Dictionary<string,Attachments> attachments=new Dictionary<string,Attachments>();
        internal bool HasOtherUse(string path){
            var cmp=StringComparer.OrdinalIgnoreCase;
            return attachments.Values.Any(b=>b.Files.Contains(path,cmp))||
                Rows.Any(r=>cmp.Equals(r.Tag as string,path))||
                panels.Values.Any(c=>c.LibraryPlans().Any(p=>p.Armed&&p.ScheduledFiles.Contains(path,cmp)));
        }
        internal async System.Threading.Tasks.Task RecycleConfirmed(Attachments batch,string path,byte[] hash){
            batch.Remove(path);
            try{
                if(HasOtherUse(path)){batch.Result="Ponechané v PC · ďalšie použitie";return;}
                var info=new FileInfo(path);
                long stamp=info.LastWriteTimeUtc.Ticks,size=info.Length;
                if(!DesktopRecycle.SafePath(path)||!await System.Threading.Tasks.Task.Run(()=>DesktopRecycle.MatchesUpload(path,hash)))
                    throw new IOException("Súbor sa zmenil alebo disk nepodporuje presun.");
                info.Refresh();
                if(quit||IsDisposed||HasOtherUse(path)||!info.Exists||info.Length!=size||info.LastWriteTimeUtc.Ticks!=stamp||!DesktopRecycle.Move(path))
                    throw new IOException("Presun do Koša sa nepotvrdil.");
                batch.Result="V Koši · "+Path.GetFileName(path);
            }catch(Exception e){
                batch.Warning="Skontroluj PC · "+Path.GetFileName(path)+" · "+e.Message;
            }
        }
        internal Attachments PendingFiles(string key){
            Attachments batch;
            if(!attachments.TryGetValue(key,out batch))attachments[key]=batch=new Attachments();
            return batch;
        }
    }
    partial class Wall {
        void FileRow(Tile t,W.Grid card){
            var row=GridOf("*","Auto,*,Auto");At(card,row,3);
            var hub=m.Studio();var key=t.D.Identity;
            var batch=hub.PendingFiles(key);
            t.AddFiles=Btn("+ Pridať súbor",()=>{
                if(hub.InUse(key))return;
                var selected=Chain.PickScheduledFiles();
                if(selected==null||hub.InUse(key))return;
                batch.Add(selected);Update();
            },"Ghost","Vyber jednu alebo viac fotiek či videí. Prenesú sa pred postupom iba na "+t.D.Name+". Po potvrdení sa originál presunie do Koša v PC.");
            t.FileList=Btn("",()=>{
                if(hub.InUse(key)||batch.Files.Count==0)return;
                var menu=new W.ContextMenu{PlacementTarget=t.FileList,Placement=System.Windows.Controls.Primitives.PlacementMode.Top,
                    Background=night,Foreground=white,MaxHeight=350,MaxWidth=500};
                menu.Items.Add(new W.MenuItem{Header="Odobrať z prenosu  ·  "+t.D.Name,IsEnabled=false});
                foreach(var path in batch.Files.ToArray()){
                    string file=path;
                    var item=new W.MenuItem{Header=T("×   "+(batch.Uncertain==path?"Over vo Fotkách · ":"")+Path.GetFileName(path),13,white),ToolTip=path};
                    item.Click+=(o,e)=>{if(!hub.InUse(key)){batch.Remove(file);Update();}};
                    menu.Items.Add(item);
                }
                menu.IsOpen=true;
            },"Ghost");
            t.ClearFiles=Btn("×",()=>{
                if(hub.InUse(key))return;
                batch.Files.Clear();batch.Uncertain=null;batch.Result=batch.Warning="";Update();
            },"Ghost","Odobrať všetky prílohy z tohto iPhonu bez zmazania súborov v PC");
            foreach(var b in new[]{t.AddFiles,t.FileList,t.ClearFiles}){
                b.Padding=new Thickness(7,3,7,3);b.Height=29;b.MinWidth=0;b.FontSize=12;
            }
            t.FileList.HorizontalAlignment=HorizontalAlignment.Stretch;
            t.FileList.Margin=new Thickness(4,0,4,0);
            t.AddFiles.Foreground=purple;
            At(row,t.AddFiles);At(row,t.FileList,0,1);At(row,t.ClearFiles,0,2);
        }
        void UpdateFiles(Tile t,bool busy){
            var batch=m.Studio().PendingFiles(t.D.Identity);
            int count=batch.Files.Count;
            t.AddFiles.IsEnabled=t.ClearFiles.IsEnabled=!busy;
            t.FileList.IsEnabled=!busy&&count>0;
            W.ToolTipService.SetShowOnDisabled(t.FileList,true);
            t.ClearFiles.Visibility=count==0?Visibility.Collapsed:Visibility.Visible;
            t.FileList.Foreground=batch.Uncertain!=null||batch.Warning!=""?orange:count>0||batch.Result!=""?green:muted;
            t.FileList.Content=count==0?(batch.Warning!=""?"Over PC":batch.Result==""?"Bez príloh":batch.Result.StartsWith("V Koši")?"V Koši":"Ponechané v PC"):batch.Uncertain!=null?"Overiť  ▾":"Do Koša · "+count+"  ▾";
            t.FileList.ToolTip=String.Join("\n",new[]{batch.Warning,batch.Result,count==0?"":"Po potvrdení všetkými cieľmi presunúť do Koša v PC"}.Where(x=>x!="").Concat(batch.Files));
        }
    }
}
