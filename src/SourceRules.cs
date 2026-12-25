using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using W=System.Windows.Controls;
using F=System.Windows.Forms;
using System.Web.Script.Serialization;

partial class MultiBridge {
    public sealed class SourceRule {
        public string Prefix="",CaptionFile="",ReelFolder="",StoryFolder="";
    }
    public sealed class PoolTicket {
        public string Path="",Role="",State="";
        public long Length,Stamp;
    }
    static readonly object SourceLock=new object();
    static readonly HashSet<string> PoolReserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static string SourcePath {get{return Path.Combine(V5Root,"sources.json");}}
    static string PoolLedgerPath {get{return Path.Combine(V5Root,"source-imports.json");}}
    static SourceRule[] DefaultSources(){
        return new[]{"Ita Goth","Sk Goth","Eng Goth","Milf Sk","Milf Ita","Milf Eng"}.Select(p=>new SourceRule{Prefix=p}).ToArray();
    }
    static T ReadSourceJson<T>(string path,T fallback){
        if(!File.Exists(path))return fallback;
        var value=new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path,System.Text.Encoding.UTF8));
        if(value==null)throw new IOException("Zdroje: neplatny subor nastaveni.");
        return value;
    }
    static void WriteSourceJson<T>(string path,T value){
        Directory.CreateDirectory(V5Root);
        string temp=path+".new";File.WriteAllText(temp,new JavaScriptSerializer().Serialize(value),new System.Text.UTF8Encoding(false));
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    }
    static SourceRule[] ReadSources(){
        lock(SourceLock){
            return NormalizeSources(ReadSourceJson(SourcePath,DefaultSources()),false);
        }
    }
    static SourceRule[] NormalizeSources(SourceRule[] items,bool verify){
        if(items==null||items.Length>100||items.Any(r=>r==null))throw new IOException("Zdroje: najviac 100 pravidiel.");
        var copy=items.Select(r=>new SourceRule{Prefix=(r.Prefix??"").Trim(),CaptionFile=(r.CaptionFile??"").Trim(),ReelFolder=(r.ReelFolder??"").Trim(),StoryFolder=(r.StoryFolder??"").Trim()}).ToArray();
        if(copy.Any(r=>String.IsNullOrWhiteSpace(r.Prefix)||r.Prefix.Length>90||r.Prefix.Any(Char.IsControl))||copy.Select(r=>r.Prefix).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=copy.Length)
            throw new IOException("Zdroje: zadavaj jedinecne neprazdne prefixy.");
        if(verify)foreach(var r in copy){
            if(r.CaptionFile.Length>0)Chain.ReadReelCaptions(r.CaptionFile);
            foreach(string path in new[]{r.ReelFolder,r.StoryFolder}.Where(x=>x.Length>0)){
                if(!Path.IsPathRooted(path)||!Directory.Exists(path))throw new IOException("Zdroje: priecinok neexistuje: "+path);
            }
            if(r.CaptionFile.Length>0)r.CaptionFile=Path.GetFullPath(r.CaptionFile);
            if(r.ReelFolder.Length>0)r.ReelFolder=Path.GetFullPath(r.ReelFolder);
            if(r.StoryFolder.Length>0)r.StoryFolder=Path.GetFullPath(r.StoryFolder);
        }
        return copy;
    }
    static void SaveSources(SourceRule[] rules){
        var copy=NormalizeSources(rules,true);
        lock(SourceLock)WriteSourceJson(SourcePath,copy);
    }
    static SourceRule MatchSource(string name,SourceRule[] rules){
        name=(name??"").TrimStart();
        return rules.Where(r=>name.StartsWith(r.Prefix,StringComparison.OrdinalIgnoreCase)&&
            (name.Length==r.Prefix.Length||!Char.IsLetter(name[r.Prefix.Length])))
            .OrderByDescending(r=>r.Prefix.Length).FirstOrDefault();
    }
    internal static SourceRule PlanSource(string name){return MatchSource(name,ReadSources());}
    static bool TicketStillMatches(PoolTicket t){
        try{var info=new FileInfo(t.Path);return info.Exists&&info.Length==t.Length&&info.LastWriteTimeUtc.Ticks==t.Stamp&&
            (info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))==0;}catch{return false;}
    }
    static bool SameTicket(PoolTicket a,PoolTicket b){return String.Equals(a.Path,b.Path,StringComparison.OrdinalIgnoreCase)&&a.Length==b.Length&&a.Stamp==b.Stamp;}
    static PoolTicket[] ReadPoolLedger(){return ReadSourceJson(PoolLedgerPath,new PoolTicket[0]);}
    static PoolTicket[] PoolCandidates(string folder,string role,PoolTicket[] ledger,Func<string,bool> externallyUsed){
        if(String.IsNullOrWhiteSpace(folder)||!Directory.Exists(folder))return new PoolTicket[0];
        string root=Path.GetFullPath(folder);
        var candidates=new List<PoolTicket>();
        foreach(string raw in Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly)){
            if(Chain.MediaRole(raw)!=role)continue;
            string path=Path.GetFullPath(raw);
            if(PoolReserved.Contains(path)||externallyUsed(path))continue;
            try{
                var info=new FileInfo(path);
                if(!info.Exists||info.Length<1||info.Length>int.MaxValue||(info.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                var t=new PoolTicket{Path=path,Role=role,Length=info.Length,Stamp=info.LastWriteTimeUtc.Ticks};
                if(ledger.Any(x=>x!=null&&SameTicket(x,t)))continue;
                using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)){}
                candidates.Add(t);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return candidates.OrderBy(t=>t.Stamp).ThenBy(t=>t.Path,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static PoolTicket PoolCandidate(string folder,string role,PoolTicket[] ledger,Func<string,bool> externallyUsed){
        return PoolCandidates(folder,role,ledger,externallyUsed).FirstOrDefault();
    }
    public sealed class StockRow {
        public string Prefix="",CaptionError="",ReelError="",StoryError="";
        public int Captions=-1,Reels=-1,Stories=-1;
        public bool Low{get{return Captions>=0&&Captions<=2||Reels>=0&&Reels<=2||Stories>=0&&Stories<=2||CaptionError.Length>0||ReelError.Length>0||StoryError.Length>0;}}
    }
    static StockRow[] StockSnapshot(Func<string,bool> otherUse){
        lock(SourceLock){
            var ledger=ReadPoolLedger();
            return ReadSources().Select(r=>{
                var row=new StockRow{Prefix=r.Prefix};
                if(r.CaptionFile.Length>0)try{row.Captions=Chain.ReadReelCaptions(r.CaptionFile).Length;}catch(Exception ex){row.CaptionError=ex.Message;}
                if(r.ReelFolder.Length>0)try{if(!Directory.Exists(r.ReelFolder))throw new IOException("Priecinok chyba.");row.Reels=PoolCandidates(r.ReelFolder,"Reel",ledger,otherUse).Length;}catch(Exception ex){row.ReelError=ex.Message;}
                if(r.StoryFolder.Length>0)try{if(!Directory.Exists(r.StoryFolder))throw new IOException("Priecinok chyba.");row.Stories=PoolCandidates(r.StoryFolder,"Story",ledger,otherUse).Length;}catch(Exception ex){row.StoryError=ex.Message;}
                return row;
            }).ToArray();
        }
    }
    static PoolTicket[] ReservePool(SourceRule rule,string[] roles,Func<string,bool> externallyUsed){
        lock(SourceLock){
            var ledger=ReadPoolLedger();var chosen=new List<PoolTicket>();
            foreach(string role in roles){
                var ticket=PoolCandidate(role=="Reel"?rule.ReelFolder:rule.StoryFolder,role,ledger,externallyUsed);
                if(ticket==null)return null;chosen.Add(ticket);
            }
            foreach(var t in chosen)PoolReserved.Add(t.Path);
            return chosen.ToArray();
        }
    }
    static void ReleasePool(PoolTicket[] items){
        if(items==null)return;
        lock(SourceLock)foreach(var t in items)PoolReserved.Remove(t.Path);
    }
    static void RecordPool(PoolTicket ticket,string state){
        lock(SourceLock){
            var list=ReadPoolLedger().Where(x=>x!=null&&!SameTicket(x,ticket)).ToList();
            list.Add(new PoolTicket{Path=ticket.Path,Role=ticket.Role,State=state,Length=ticket.Length,Stamp=ticket.Stamp});
            WriteSourceJson(PoolLedgerPath,list.ToArray());
        }
    }
    partial class Chain {
        internal static string CaptionSource(string planName,Step s){
            var rule=PlanSource(planName);
            return rule!=null&&!String.IsNullOrWhiteSpace(rule.CaptionFile)?rule.CaptionFile:(s.ReelCaptionFile??"");
        }
        static string[] RequiredSourceRoles(Plan p){
            var roles=new List<string>();
            if(p.Steps.Any(s=>s.Op==commands[10]))roles.Add("Reel");
            if(p.Steps.Any(s=>s.Op==commands[11]))roles.Add("Story");
            return roles.ToArray();
        }
        internal static bool SourcePoolAvailable(Plan p){
            var rule=PlanSource(p.Name);var roles=RequiredSourceRoles(p);
            return rule!=null&&roles.Length>0&&roles.All(r=>!String.IsNullOrWhiteSpace(r=="Reel"?rule.ReelFolder:rule.StoryFolder));
        }
        internal static bool UsesSourcePool(Plan p){
            return p.PrefixPool.HasValue?p.PrefixPool.Value:
                !p.UseSlotMedia&&!p.ConsumeScheduledFiles&&(p.ScheduledFiles??new string[0]).Length==0&&SourcePoolAvailable(p);
        }
        static void ValidateSourcePool(Plan p){
            if(!UsesSourcePool(p))return;
            if(!SourcePoolAvailable(p))throw new IOException("Zdroje: pravidlo nema vsetky priecinky pre tento postup.");
            if(p.Steps.Count(s=>s.Op==commands[10])>1||p.Steps.Count(s=>s.Op==commands[11])>1)throw new IOException("Zdroje: jeden Reel a jedna Story na spustenie.");
        }
        async Task ExecuteSourcePool(Plan p){
            Validate(p);ValidateSourcePool(p);
            var rule=PlanSource(p.Name);
            PoolTicket[] tickets=ReservePool(rule,RequiredSourceRoles(p),path=>hub.HasOtherUse(path));
            if(tickets==null){
                p.State="Preskoceny start: chyba volne medium v Zdrojoch";p.ScheduledMediaResult=p.State;ScheduleRevision++;Note(p.State);AuditSkipped(p,p.State);if(plans.Contains(p))Persist();return;
            }
            try{
                p.PrefixPool=true;p.ConsumeScheduledFiles=true;
                if(plans.Contains(p))Persist();
                await Execute(p,async(index,step)=>{
                    string role=step.Op==commands[10]?"Reel":step.Op==commands[11]?"Story":null;
                    if(role==null)return;
                    var ticket=tickets.Single(t=>t.Role==role);
                    await TransferMixedMedia(p,ticket.Path,null,ticket);
                });
            }catch{
                p.Armed=false;ScheduleRevision++;if(plans.Contains(p))Persist();throw;
            }finally{
                ReleasePool(tickets);activeStoryFile="";
                if(activeStoryPhoto!=null){activeStoryPhoto.Dispose();activeStoryPhoto=null;}
            }
        }
        static void SourceRulesTests(){
            var rules=new[]{new SourceRule{Prefix="Goth"},new SourceRule{Prefix="Goth ITA"},new SourceRule{Prefix="Milf Sk"}};
            if(MatchSource("goth ita Container 1",rules)!=rules[1]||MatchSource("Gothic",rules)!=null||MatchSource("MILF SK - story",rules)!=rules[2])
                throw new Exception("Prefix source match");
            try{NormalizeSources(new[]{new SourceRule{Prefix="X"},new SourceRule{Prefix="x"}},false);throw new Exception("Duplicate source rule");}catch(IOException){}
            string dir=Path.Combine(Path.GetTempPath(),"iBridge-source-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var old=Path.Combine(dir,"old.mp4");var next=Path.Combine(dir,"next.mp4");var image=Path.Combine(dir,"story.png");
            try{
                foreach(var f in new[]{old,next,image})File.WriteAllBytes(f,new byte[]{1,2,3});
                File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddMinutes(-3));File.SetLastWriteTimeUtc(next,DateTime.UtcNow.AddMinutes(-1));
                var first=PoolCandidate(dir,"Reel",new PoolTicket[0],x=>false);
                if(first==null||first.Path!=old||!TicketStillMatches(first)||PoolCandidate(dir,"Story",new PoolTicket[0],x=>false).Path!=image)
                    throw new Exception("Source role queue");
                if(PoolCandidate(dir,"Reel",new[]{first},x=>false).Path!=next)throw new Exception("Source receipt reuse");
                PoolReserved.Add(old);
                try{if(PoolCandidate(dir,"Reel",new PoolTicket[0],x=>false).Path!=next)throw new Exception("Source reservation");}finally{PoolReserved.Remove(old);}
                if(PoolCandidate(dir,"Reel",new[]{first},x=>x==next)!=null)throw new Exception("Explicit media reference not respected");
                var serialize=new JavaScriptSerializer();
                var rule=new SourceRule{Prefix="test",CaptionFile=old,ReelFolder=dir,StoryFolder=dir};
                var restored=serialize.Deserialize<SourceRule[]>(serialize.Serialize(new[]{rule}));
                if(restored[0].Prefix!="test"||restored[0].ReelFolder!=dir)throw new Exception("Rule persistence");
                var plan=new Plan{PrefixPool=true};
                if(CopyPlan(plan).PrefixPool!=true)throw new Exception("Source opt-in persistence");
            }finally{File.Delete(old);File.Delete(next);File.Delete(image);Directory.Delete(dir);}
        }
    }
    partial class Wall {
        void OpenStock(){
            var win=new Window{Owner=this,Title="iBridge Studio - Zasoby",Width=Math.Min(850,SystemParameters.WorkArea.Width),Height=Math.Min(650,SystemParameters.WorkArea.Height),
                Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("50,Auto,*,45","*");root.Margin=new Thickness(20,12,20,12);win.Content=root;
            At(root,T("Prehlad dostupnych zasob",23,white,true));
            var summary=T("",13,orange);summary.TextWrapping=TextWrapping.Wrap;At(root,summary,1);
            var body=new W.StackPanel();At(root,new W.ScrollViewer{Content=body,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto},2);
            Action redraw=()=>{
                body.Children.Clear();var stock=StockSnapshot(f=>m.Studio().HasOtherUse(f));
                summary.Text=stock.Count(r=>r.Low)==0?"Ziadne nizke zasoby.":"Pozor: "+stock.Count(r=>r.Low)+" pravidiel ma najviac 2 polozky alebo chybu zdroja.";
                foreach(var r in stock){
                    var card=GridOf("Auto,Auto","1.2*,*,*,*");
                    At(card,T(r.Prefix,14,purple,true));
                    Func<int,string,string,W.TextBlock> count=(n,label,err)=>{
                        var t=T(label+": "+(err.Length>0?"chyba":n<0?"nenastavene":n.ToString()),13,err.Length>0||n>=0&&n<=2?orange:white);
                        t.ToolTip=err.Length>0?err:null;return t;
                    };
                    At(card,count(r.Captions,"TXT",r.CaptionError),0,1);At(card,count(r.Reels,"Reel",r.ReelError),0,2);At(card,count(r.Stories,"Story",r.StoryError),0,3);
                    var box=Box(card,Ink("#1C2031"),8,10);box.Margin=new Thickness(0,0,0,8);body.Children.Add(box);
                }
            };
            var foot=Row(Btn("Obnovit",()=>redraw(),"Primary"),Btn("Zavriet",()=>win.Close(),"Ghost"));At(root,foot,3);
            // Refresh counts without opening or reading the actual media bytes.
            var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
            timer.Tick+=(a,b)=>{try{redraw();}catch(Exception e){summary.Text=e.Message;}};
            win.Closed+=(a,b)=>timer.Stop();redraw();timer.Start();win.ShowDialog();
        }
        void OpenSourceRules(){
            if(m.Studio().Busy){Say("Najprv dokonci postup.");return;}
            var rows=ReadSources().ToList();
            var win=new Window{Owner=this,Title="iBridge Studio - Zdroje TXT a medii",Width=Math.Min(1020,SystemParameters.WorkArea.Width*.92),Height=Math.Min(790,SystemParameters.WorkArea.Height*.94),
                Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("Auto,*,64","*");win.Content=root;
            var header=new W.StackPanel{Margin=new Thickness(22,16,22,10)};
            header.Children.Add(Row(T("Zdroje pod\u013ea n\u00e1zvu postupu",23,white,true),Btn("Zasoby",OpenStock,"Ghost"),Btn("Story odkazy",OpenContainerStoryLinks,"Ghost")));
            var help=T("Vypl\u0148 prefix a vlastn\u00e9 zdroje. Najdlh\u0161ia zhoda od za\u010diatku n\u00e1zvu m\u00e1 prednos\u0165. Pl\u00e1nova\u010d vyber\u00e1 najstar\u0161ie vo\u013en\u00e9 m\u00e9di\u00e1; po potvrdenom importe ich presunie do Ko\u0161a.",12,muted);
            help.TextWrapping=TextWrapping.Wrap;header.Children.Add(help);At(root,header);
            var list=new W.StackPanel{Margin=new Thickness(22,0,22,10)};
            At(root,new W.ScrollViewer{Content=list,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto},1);
            var status=T("",12,orange);status.TextWrapping=TextWrapping.Wrap;
            Action draw=null;
            draw=()=>{
                list.Children.Clear();
                foreach(var r in rows.ToArray()){
                    var card=new W.StackPanel{Margin=new Thickness(6)};
                    var top=GridOf("Auto","Auto,*,Auto");
                    At(top,T("Prefix",12,purple,true));
                    var prefix=LibraryView.Field(90);prefix.Text=r.Prefix;prefix.Margin=new Thickness(12,0,10,0);
                    prefix.TextChanged+=(a,b)=>r.Prefix=prefix.Text;At(top,prefix,0,1);
                    At(top,Btn("Odstr\u00e1ni\u0165",()=>{rows.Remove(r);draw();},"Ghost"),0,2);card.Children.Add(top);
                    Action<string,string,Action<string>,bool> field=(label,value,assign,isFile)=>{
                        card.Children.Add(T(label,11,muted));
                        var lineRow=GridOf("Auto","*,Auto");
                        var box=LibraryView.Field(1024);box.Text=value??"";box.TextChanged+=(a,b)=>assign(box.Text);At(lineRow,box);
                        At(lineRow,Btn("Vybra\u0165",()=>{
                            if(isFile){
                                var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Text (*.txt)|*.txt",CheckFileExists=true};
                                if(dlg.ShowDialog(win)==true)box.Text=dlg.FileName;
                            }else using(var dlg=new F.FolderBrowserDialog{Description=label,ShowNewFolderButton=false}){
                                if(dlg.ShowDialog()==F.DialogResult.OK)box.Text=dlg.SelectedPath;
                            }
                        },"Ghost"),0,1);card.Children.Add(lineRow);
                    };
                    field("Caption TXT",r.CaptionFile,v=>r.CaptionFile=v,true);
                    field("Reel vide\u00e1 - prie\u010dinok",r.ReelFolder,v=>r.ReelFolder=v,false);
                    field("Story fotky - prie\u010dinok",r.StoryFolder,v=>r.StoryFolder=v,false);
                    var border=Box(card,Ink("#1C2031"),8,6);border.Margin=new Thickness(0,0,0,10);list.Children.Add(border);
                }
            };
            draw();
            var footer=GridOf("Auto,Auto","*,Auto");
            At(footer,status);
            At(footer,Row(Btn("+ Pravidlo",()=>{if(rows.Count<100){rows.Add(new SourceRule());draw();}}),Btn("Zavrie\u0165",()=>win.Close(),"Ghost"),
                Btn("Ulo\u017ei\u0165 zdroje",()=>{try{SaveSources(rows.ToArray());Say("Zdroje ulozene");win.Close();}catch(Exception e){status.Text=e.Message;}},"Primary")),0,1);
            footer.Margin=new Thickness(22,7,22,7);At(root,footer,2);
            win.ShowDialog();
        }
    }
}
