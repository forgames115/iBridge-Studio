using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using W=System.Windows.Controls;
using System.Web.Script.Serialization;

partial class MultiBridge {
    public sealed class AuditEntry {
        public string Id="",Time="",Device="",Container="",Plan="",Step="",Mode="",Media="",Caption="",Link="",Result="",Detail="";
    }
    static readonly object AuditLock=new object();
    static string AuditPath {get{return Path.Combine(V5Root,"history.jsonl");}}
    static void AppendAudit(AuditEntry e){
        lock(AuditLock){
            Directory.CreateDirectory(V5Root);
            File.AppendAllText(AuditPath,new JavaScriptSerializer().Serialize(e)+Environment.NewLine,new System.Text.UTF8Encoding(false));
        }
    }
    static AuditEntry[] ReadAudit(){
        lock(AuditLock){
            if(!File.Exists(AuditPath))return new AuditEntry[0];
            var latest=new Dictionary<string,AuditEntry>();
            var js=new JavaScriptSerializer();
            foreach(string line in File.ReadLines(AuditPath,System.Text.Encoding.UTF8)){
                if(String.IsNullOrWhiteSpace(line))continue;
                try{var e=js.Deserialize<AuditEntry>(line);if(e!=null&&!String.IsNullOrWhiteSpace(e.Id))latest[e.Id]=e;}
                catch(ArgumentException){}catch(InvalidOperationException){}
            }
            return latest.Values.OrderByDescending(e=>e.Time,StringComparer.Ordinal).ToArray();
        }
    }
    partial class Chain {
        bool dryRun,scheduledAudit;
        AuditEntry activePost;
        string runAttachmentSummary="",auditContainer="";
        AuditEntry NewAudit(string plan,string step){
            return new AuditEntry{Id=Guid.NewGuid().ToString("N"),Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),Device=meta.Name,
                Container=String.IsNullOrWhiteSpace(auditContainer)?"Neovereny":auditContainer,Plan=plan,Step=step,Mode=dryRun?"Test":scheduledAudit?"Planovac":"Rucne",Result="Rozpracovane"};
        }
        void BeginPost(string plan,string step){
            activePost=NewAudit(plan,step);
            activePost.Media=runAttachmentSummary;
            AppendAudit(activePost);
        }
        void AuditMedia(string path){
            if(activePost==null)return;activePost.Media=Path.GetFileName(path);AppendAudit(activePost);
        }
        void AuditCaption(string caption){
            if(activePost==null||caption==null)return;activePost.Caption=caption;AppendAudit(activePost);
        }
        void AuditLink(string link){
            if(activePost==null||link==null)return;activePost.Link=link;AppendAudit(activePost);
        }
        static void RequireLivePublish(bool isDryRun){if(isDryRun)throw new IOException("Test: zverejnenie je zakazane.");}
        void AuditOutcome(string result,string detail=""){
            if(activePost==null)return;activePost.Result=result;activePost.Detail=detail;AppendAudit(activePost);
        }
        void FinishPost(Exception error=null){
            if(activePost==null)return;
            try{
                if(error!=null){
                    bool sent=activePost.Result=="Odosielanie"||activePost.Result=="Odoslane - neoverene";
                    AuditOutcome(sent?"Neoverene":error is OperationCanceledException?"Zastavene":"Chyba",error.Message);
                }else if(activePost.Result=="Rozpracovane")
                    AuditOutcome(dryRun?"Test - pripravene":"Pripravene - nezverejnene");
            }catch(Exception e){Note("Historia sa nepodarila ulozit: "+e.Message);}
            finally{activePost=null;}
        }
        void AuditSkipped(Plan p,string detail){
            var e=NewAudit(p.Name,"Start");e.Result="Preskocene";e.Detail=detail;AppendAudit(e);
        }
        internal Task RunDryPlan(Plan p){
            if(p==null)throw new IOException("Chyba postup.");
            var snapshot=CopyPlan(p);snapshot.Armed=false;snapshot.Daily=false;
            return Work(async()=>{
                dryRun=true;PoolTicket[] tickets=null;
                try{
                    int post=snapshot.Steps.FindIndex(s=>s.Op==commands[10]||s.Op==commands[11]);
                    if(post>=0&&post+1<snapshot.Steps.Count)snapshot.Steps=snapshot.Steps.Take(post+1).ToList();
                    string role=post<0?null:snapshot.Steps[post].Op==commands[10]?"Reel":"Story";
                    string path=null;
                    var rule=PlanSource(snapshot.Name);
                    if(role!=null&&rule!=null&&(UsesSourcePool(snapshot)||(snapshot.ScheduledFiles??new string[0]).Length==0)&&!String.IsNullOrWhiteSpace(role=="Reel"?rule.ReelFolder:rule.StoryFolder)){
                        tickets=ReservePool(rule,new[]{role},f=>hub.HasOtherUse(f));
                        if(tickets==null)throw new IOException("Test: chyba volne medium v Zdrojoch.");
                        path=tickets[0].Path;
                    }else if(role!=null){
                        path=(snapshot.ScheduledFiles??new string[0]).FirstOrDefault(f=>MediaRole(f)==role&&File.Exists(f));
                    }
                    if(path!=null){
                        string testPath=path;var ticket=tickets==null?null:tickets[0];
                        await Execute(snapshot,async(index,step)=>{if(index==post)await TransferMixedMedia(snapshot,testPath,null,ticket,true);});
                    }else await Execute(snapshot);
                }finally{
                    ReleasePool(tickets);activeStoryFile="";
                    if(activeStoryPhoto!=null){activeStoryPhoto.Dispose();activeStoryPhoto=null;}
                    dryRun=false;
                }
            });
        }
        internal string[] Preflight(Plan p,bool phoneReady){
            var issues=new List<string>();
            if(!phoneReady)issues.Add("iPhone nie je pripojeny alebo pripraveny.");
            try{Validate(p);ValidateStorySources(p);CheckMovieDevice(p);}catch(Exception e){issues.Add(e.Message);}
            try{
                if(HasPublishingGroup(p)){
                    var variants=ResolvePublishingGroup(p);
                    lock(SourceLock){
                        var ledger=ReadPoolLedger();
                        foreach(var variant in variants){
                            var source=PlanSource(variant.Name);
                            foreach(string role in RequiredSourceRoles(variant)){
                                string dir=role=="Reel"?source.ReelFolder:source.StoryFolder;
                                if(PoolCandidate(dir,role,ledger,f=>hub.HasOtherUse(f))==null)
                                    issues.Add("Variant "+variant.Name+": chyba volne "+role+" medium.");
                            }
                        }
                    }
                }else if(UsesSourcePool(p)){
                    ValidateSourcePool(p);
                    var source=PlanSource(p.Name);
                    lock(SourceLock){
                        var ledger=ReadPoolLedger();
                        foreach(string role in RequiredSourceRoles(p)){
                            string dir=role=="Reel"?source.ReelFolder:source.StoryFolder;
                            if(PoolCandidate(dir,role,ledger,f=>hub.HasOtherUse(f))==null)issues.Add("Zdroje "+source.Prefix+": chyba volne "+role+" medium.");
                        }
                    }
                }else if(p.UseSlotMedia&&HasMixedMedia(p)&&!CompleteMixedPair(MediaForRun(p,p.ScheduledFiles??new string[0]))){
                    // Before a slot is claimed, validate each nominal slot independently.
                    if(p.ClaimedMinute>=0||p.MediaAssignments.Length==0||!p.MediaAssignments.GroupBy(a=>a.Minute).All(g=>CompleteMixedPair(g.Select(a=>a.Path).ToArray())))issues.Add("Skontroluj pary video/fotka v planovaci.");
                }
            }catch(Exception e){issues.Add(e.Message);}
            if(p.Steps.Any(s=>s.Op==commands[7])&&!Calibrated)issues.Add("Chyba nastavenie ikony Reels.");
            if(!String.IsNullOrWhiteSpace(p.ScheduledInFlight))issues.Add("Neovereny predosly import.");
            return issues.Distinct().ToArray();
        }
        static void AuditTests(){
            var serializer=new JavaScriptSerializer();
            var e=new AuditEntry{Id="1",Media="test.mp4",Caption="Test \u0161",Result="Test - bez publikovania"};
            var copy=serializer.Deserialize<AuditEntry>(serializer.Serialize(e));
            if(copy.Caption!=e.Caption||copy.Media!=e.Media||copy.Result!=e.Result)throw new Exception("History record");
            RequireLivePublish(false);try{RequireLivePublish(true);throw new Exception("Test publish allowed");}catch(IOException){}
        }
    }
    partial class Wall {
        void OpenHistory(){
            var win=new Window{Owner=this,Title="iBridge Studio - Historia",Width=Math.Min(1100,SystemParameters.WorkArea.Width),Height=Math.Min(780,SystemParameters.WorkArea.Height),
                Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("50,Auto,*,42","*");root.Margin=new Thickness(20,12,20,12);win.Content=root;
            At(root,T("Historia publikovania a testov",22,white,true));
            var search=LibraryView.Field(200);search.ToolTip="Vyhladaj postup, zariadenie, subor alebo caption";
            var status=T("",12,muted);
            var toolbar=GridOf("40","*,Auto");At(toolbar,search);
            var body=new W.StackPanel();At(root,new W.ScrollViewer{Content=body,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto},2);At(root,status,3);
            Action redraw=()=>{
                body.Children.Clear();var all=ReadAudit();
                string key=search.Text.Trim();
                var matches=all.Where(e=>key.Length==0||String.Join(" ",new[]{e.Device,e.Container,e.Plan,e.Step,e.Mode,e.Media,e.Caption,e.Link,e.Result,e.Detail}).IndexOf(key,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                foreach(var e in matches.Take(500)){
                    var head=GridOf("Auto","*,Auto");
                    var title=T(e.Time+"  |  "+e.Device+"  |  "+e.Plan+"  |  "+e.Step,13,white,true);title.TextWrapping=TextWrapping.Wrap;At(head,title);
                    At(head,T(e.Result,12,e.Result.Contains("potvrdene")||e.Result.Contains("bez publikovania")?green:orange),0,1);
                    var card=new W.StackPanel();card.Children.Add(head);
                    var meta=T(e.Mode+" | "+e.Container+" | "+(String.IsNullOrEmpty(e.Media)?"Medium neoverene":e.Media),12,muted);meta.TextWrapping=TextWrapping.Wrap;card.Children.Add(meta);
                    foreach(var line in new[]{e.Caption.Length>0?"Caption: "+e.Caption:"",e.Link.Length>0?"Odkaz: "+e.Link:"",e.Detail}.Where(x=>!String.IsNullOrWhiteSpace(x))){
                        var detail=T(line,12,white);detail.TextWrapping=TextWrapping.Wrap;card.Children.Add(detail);
                    }
                    var box=Box(card,Ink("#1C2031"),8,8);box.Margin=new Thickness(0,0,0,7);body.Children.Add(box);
                }
                status.Text="Vysledky: "+matches.Length+" | Zobrazenych: "+Math.Min(matches.Length,500);
            };
            At(toolbar,Btn("Obnovit",()=>redraw(),"Ghost"),0,1);At(root,toolbar,1);
            search.TextChanged+=(a,b)=>redraw();redraw();win.ShowDialog();
        }
    }
}
