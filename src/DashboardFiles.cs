using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using W=System.Windows.Controls;

partial class MultiBridge {
    sealed class Attachments {
        internal readonly List<string> Files=new List<string>();
        internal string Uncertain;
        internal void Add(string[] paths){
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
            },"Ghost","Vyber jednu alebo viac fotiek či videí. Prenesú sa pred postupom iba na "+t.D.Name+".");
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
                batch.Files.Clear();batch.Uncertain=null;Update();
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
            t.ClearFiles.Visibility=count==0?Visibility.Collapsed:Visibility.Visible;
            t.FileList.Foreground=batch.Uncertain!=null?orange:count>0?green:muted;
            t.FileList.Content=count==0?"Bez príloh":batch.Uncertain!=null?"Overiť  ▾":"Prílohy  "+count+"  ▾";
            t.FileList.ToolTip=count==0?"Prenos pred postupom":String.Join("\n",batch.Files.Select(Path.GetFileName));
        }
    }
}
