using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MultiBridge {
    partial class Chain {
        internal static string[] PickScheduledFiles(string role=null){
            using(var f=new OpenFileDialog{
                Title="iBridge Photos • súbory pred spustením postupu",
                Filter=role=="Reel"?"Reel video|*.mov;*.mp4;*.m4v":role=="Story"?"Story fotografia|*.jpg;*.jpeg;*.png;*.heic":"Fotky a videá|*.jpg;*.jpeg;*.png;*.heic;*.mov;*.mp4;*.m4v",
                Multiselect=true,CheckFileExists=true,RestoreDirectory=true
            })return f.ShowDialog()==DialogResult.OK?CheckScheduledFiles(f.FileNames):null;
        }

        // Snapshot the attachment list separately from the interactive media table.
        internal static string[] CheckScheduledFiles(string[] files){
            var paths=(files??new string[0]).Select(path=>{
                if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path))
                    throw new IOException("Chýba úplná cesta k súboru v počítači.");
                return Path.GetFullPath(path);
            }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach(var path in paths){
                var info=new FileInfo(path);
                if(!new[]{".jpg",".jpeg",".png",".heic",".mov",".mp4",".m4v"}.Contains(info.Extension,StringComparer.OrdinalIgnoreCase))
                    throw new IOException("Nepodporovaný súbor: "+info.Name);
                if(!info.Exists||info.Length<1||info.Length>int.MaxValue)
                    throw new IOException("Skontroluj súbor alebo veľkosť (do 2 GB): "+info.Name);
                using(File.OpenRead(path)){}
            }
            return paths;
        }

        // A successful Upload means an explicit SHA-256 acknowledgement from Photos.
        // Never retry automatically after an uncertain delivery.
        static async Task ScheduledBatch(string[] files,Func<Task> verify,Func<Task> prepare,
                Func<string,int,Task> deliver,Action<int> confirmed){
            if(files.Length==0)return;
            await verify();
            await prepare();
            for(int i=0;i<files.Length;i++){
                await verify();
                await deliver(files[i],i);
                confirmed(i+1);
            }
            await verify();
        }
        internal static string MediaRole(string path){
            var ext=Path.GetExtension(path??"").ToLowerInvariant();
            return new[]{".mov",".mp4",".m4v"}.Contains(ext)?"Reel":
                new[]{".jpg",".jpeg",".png",".heic"}.Contains(ext)?"Story":"";
        }
        internal static bool HasMixedMedia(Plan p){return p.Steps.Any(s=>s.Op==commands[10])&&p.Steps.Any(s=>s.Op==commands[11]);}
        internal static bool CompleteMixedPair(string[] files){
            return files!=null&&files.Length==2&&files.Count(f=>MediaRole(f)=="Reel")==1&&files.Count(f=>MediaRole(f)=="Story")==1;
        }
        internal static void CheckMixedAssignments(Plan p,DateTime[] times){
            if(!HasMixedMedia(p))return;
            if(p.Steps.Count(s=>s.Op==commands[10])!=1||p.Steps.Count(s=>s.Op==commands[11])!=1)
                throw new IOException("Kombinovany postup musi mat jeden Post Reel a jeden Post Story.");
            if(!p.UseSlotMedia||times.Any(t=>!CompleteMixedPair(p.MediaAssignments.Where(a=>a.Minute==MinuteOf(t)).Select(a=>a.Path).ToArray())))
                throw new IOException("Pre kazdy cas prirad jedno Reel video a jednu Story fotku.");
        }
        static string MediaForStep(string[] pair,Step step){
            string role=step.Op==commands[10]?"Reel":step.Op==commands[11]?"Story":null;
            return role==null?null:pair.Single(f=>MediaRole(f)==role);
        }
        string activeStoryFile="";
        System.Drawing.Bitmap activeStoryPhoto;
        async Task TransferMixedMedia(Plan p,string path,Attachments batch,PoolTicket ticket=null,bool testOnly=false){
            // Preserve a small in-memory reference before the confirmed import consumes the PC file.
            if(MediaRole(path)=="Story"){
                activeStoryFile=Path.GetFileName(path);
                if(activeStoryPhoto!=null){activeStoryPhoto.Dispose();activeStoryPhoto=null;}
                try{using(var original=new System.Drawing.Bitmap(path)){double scale=Math.Min(1,380d/Math.Max(original.Width,original.Height));activeStoryPhoto=new System.Drawing.Bitmap(original,Math.Max(1,(int)(original.Width*scale)),Math.Max(1,(int)(original.Height*scale)));}}
                catch(ArgumentException){}catch(System.IO.IOException){}
            }
            AuditMedia(path);
            bool consume=!testOnly&&batch==null&&p.ConsumeScheduledFiles;
            int id=phone.id;var token=stop.Token;
            Func<Task> verified=async()=>{
                await Identity();if(phone.id!=id||meta.Id!=id||meta.Identity!=identity)throw new IOException("Zmena USB. Obnov spojenie.");
            };
            await verified();CheckScheduledFiles(new[]{path});
            if(ticket!=null&&!TicketStillMatches(ticket))throw new IOException("Zdrojovy subor sa zmenil.");
            Note(MediaRole(path)+": otvorim iBridge Photos a prenesiem "+Path.GetFileName(path));
            await host.ReadyPhotos(id,token);
            await verified();
            if(consume){
                p.ScheduledInFlight=path;p.ScheduledMediaResult="Import: "+MediaRole(path)+" "+Path.GetFileName(path);
                if(!plans.Contains(p))throw new IOException("Plan nie je ulozeny.");
                Persist();
            }
            if(ticket!=null){if(!TicketStillMatches(ticket))throw new IOException("Zdrojovy subor sa zmenil.");if(!testOnly)RecordPool(ticket,"inflight");}
            var hash=await Task.Run(()=>Upload(id,path,(bytes,total)=>token.ThrowIfCancellationRequested()),token);
            if(ticket!=null&&!testOnly)RecordPool(ticket,"imported");
            if(consume){
                ConsumeConfirmedFile(p,path);ScheduleRevision++;Persist();
                await verified();token.ThrowIfCancellationRequested();
                var receipt=new Attachments();await hub.RecycleConfirmed(receipt,path,hash);
                p.ScheduledMediaResult=String.IsNullOrEmpty(receipt.Warning)?receipt.Result:receipt.Warning;ScheduleRevision++;Persist();
            }else if(batch!=null&&!testOnly){
                try{await verified();token.ThrowIfCancellationRequested();}
                catch{batch.Remove(path);batch.Warning="Potvrdeny import, ponechane v PC: "+Path.GetFileName(path);throw;}
                await hub.RecycleConfirmed(batch,path,hash);
            }
            await verified();Note(MediaRole(path)+": import potvrdeny");
            // Photos import leaves its app in front; reopen the same active Instagram container.
            await Instagram();await verified();
        }
        async Task ExecuteMixedMedia(Plan p,string[] pair,Attachments batch){
            if(!CompleteMixedPair(pair)||p.Steps.Count(s=>s.Op==commands[10])!=1||p.Steps.Count(s=>s.Op==commands[11])!=1)
                throw new IOException("Kombinovany postup vyzaduje jedno video a jednu fotku.");
            CheckScheduledFiles(pair);
            string inFlight="";
            try{
                await Execute(p,async(stepIndex,step)=>{
                    string file=MediaForStep(pair,step);
                    if(file==null)return;
                    inFlight=file;
                    await TransferMixedMedia(p,file,batch);
                    inFlight="";
                });
            }catch(Exception e){
                if(batch!=null&&e is UncertainUploadException&&!String.IsNullOrEmpty(inFlight))batch.Uncertain=inFlight;
                if(batch==null){p.Armed=false;ScheduleRevision++;if(plans.Contains(p))Persist();}
                throw;
            }finally{
                activeStoryFile="";if(activeStoryPhoto!=null){activeStoryPhoto.Dispose();activeStoryPhoto=null;}
            }
        }
        internal static bool HasAutoPost(Plan p){return p.Steps.Any(s=>s.Op==commands[10]&&s.PublishReel);}
        static string[] MediaForRun(Plan p,string[] files){
            var chosen=p.UseSlotMedia?files.Where(f=>(p.MediaAssignments??new ScheduledMediaAssignment[0]).Any(a=>a!=null&&a.Minute==p.ClaimedMinute&&String.Equals(a.Path,f,StringComparison.OrdinalIgnoreCase))).ToArray():files;
            return p.ConsumeScheduledFiles&&HasAutoPost(p)&&!HasMixedMedia(p)?chosen.Take(1).ToArray():chosen;
        }
        static void ConsumeConfirmedFile(Plan p,string path){
            p.ScheduledFiles=(p.ScheduledFiles??new string[0]).Where(f=>!String.Equals(f,path,StringComparison.OrdinalIgnoreCase)).ToArray();
            p.MediaAssignments=(p.MediaAssignments??new ScheduledMediaAssignment[0]).Where(a=>a!=null&&!String.Equals(a.Path,path,StringComparison.OrdinalIgnoreCase)).ToArray();
            p.ScheduledInFlight="";
            p.ScheduledMediaResult="Import potvrdený • "+Path.GetFileName(path);
        }
        async Task ExecuteScheduled(Plan p,Attachments batch=null){
            bool consume=batch==null&&p.ConsumeScheduledFiles;
            bool bySlot=batch==null&&p.UseSlotMedia;
            if(bySlot&&(p.ClaimedMinute<0||p.ClaimedMinute>=1440))throw new IOException("Čas prenosu médií nebol overený.");
            var chosen=consume||bySlot?MediaForRun(p,p.ScheduledFiles??new string[0]):p.ScheduledFiles??new string[0];
            if(consume&&!String.IsNullOrEmpty(p.ScheduledInFlight)){
                p.Armed=false;p.State="Prerušené • doplň médiá alebo over import";ScheduleRevision++;
                if(plans.Contains(p))Persist();
                throw new IOException(p.State);
            }
            if(batch==null&&HasPublishingGroup(p)){await ExecutePublishingGroup(p);return;}
            if(batch==null&&UsesSourcePool(p)){await ExecuteSourcePool(p);return;}
            if(HasMixedMedia(p)){
                if(batch==null&&(!bySlot||!CompleteMixedPair(chosen))){
                    if((p.ScheduledFiles??new string[0]).Length==0)p.Armed=false;
                    p.State="Preskoceny start: chyba Reel video alebo Story fotka";
                    p.ScheduledMediaResult=p.State;ScheduleRevision++;Note(p.State);AuditSkipped(p,p.State);if(plans.Contains(p))Persist();return;
                }
                await ExecuteMixedMedia(p,chosen,batch);return;
            }
            if((consume||bySlot)&&HasAutoPost(p)&&chosen.Length==0){
                // An empty slot must never post an older clip, and must not
                // prevent a distinct later slot from importing its own file.
                if(!bySlot||(p.ScheduledFiles??new string[0]).Length==0)p.Armed=false;
                p.State=bySlot?"Preskočené • chýba médium na "+MinuteLabel(p.ClaimedMinute):"Prerušené • doplň médiá";
                p.ScheduledMediaResult=p.State;ScheduleRevision++;Note(p.State);AuditSkipped(p,p.State);
                if(plans.Contains(p))Persist();return;
            }
            if(chosen.Length>0){
                int done=0;
                try{
                    ResetFailure();Validate(p);CheckMovieDevice(p);
                    if(p.Steps.Any(s=>s.Op==commands[7])&&!Calibrated)
                        throw new IOException("Najprv nastav ikonu Reels v dolnej lište Instagramu.");
                    int id=phone.id;
                    var token=stop.Token;
                    var files=await Task.Run(()=>CheckScheduledFiles(chosen));
                    Func<Task> verified=async()=>{
                        await Identity();
                        if(phone.id!=id||meta.Id!=id||meta.Identity!=identity)
                            throw new IOException("Zmena USB. Obnov spojenie.");
                    };
                    await ScheduledBatch(files,verified,async()=>{
                        Note("Otváram iBridge Photos…");
                        await host.ReadyPhotos(id,token);
                    },async(path,index)=>{
                        Note("Prenos "+(index+1)+" / "+files.Length+" • "+Path.GetFileName(path));
                        if(consume){
                            p.ScheduledInFlight=path;p.ScheduledMediaResult="Import prebieha • "+Path.GetFileName(path);
                            if(plans.Contains(p))Persist();else throw new IOException("Naplánovaný postup nie je uložený.");
                        }
                        var sentHash=await Task.Run(()=>{
                            token.ThrowIfCancellationRequested();
                            return Upload(id,path,(bytes,total)=>token.ThrowIfCancellationRequested());
                        },token);
                        if(consume){
                            // The verified acknowledgement consumes only this exact attachment.
                            done=index+1;
                            ConsumeConfirmedFile(p,path);ScheduleRevision++;
                            // Commit first, so a failed recycle or restart cannot re-upload.
                            Persist();
                            await verified();token.ThrowIfCancellationRequested();
                            var receipt=new Attachments();
                            await hub.RecycleConfirmed(receipt,path,sentHash);
                            p.ScheduledMediaResult=String.IsNullOrEmpty(receipt.Warning)?receipt.Result:receipt.Warning;
                            Note(p.ScheduledMediaResult);ScheduleRevision++;Persist();
                        }else if(batch!=null){
                            done=index+1;
                            try{await verified();token.ThrowIfCancellationRequested();}
                            catch{batch.Remove(path);batch.Warning="Potvrdené, ponechané v PC · "+Path.GetFileName(path);throw;}
                            await hub.RecycleConfirmed(batch,path,sentHash);
                        }
                    },count=>done=count);
                    Check();
                }catch(Exception e){
                    p.State="Prenos zastavený • potvrdené "+done+" • "+e.Message;
                    if(batch!=null){
                        if(e is UncertainUploadException&&done<p.ScheduledFiles.Length)batch.Uncertain=p.ScheduledFiles[done];
                        if(e is OperationCanceledException)throw;
                        throw new IOException(p.State,e);
                    }
                    // Do not let a daily job repeat an uncertain or partly delivered batch.
                    if(consume||done>0||e is UncertainUploadException)p.Armed=false;
                    ScheduleRevision++;
                    progress.Text=p.State;
                    if(consume)p.ScheduledMediaResult=p.State;
                    if(plans.Contains(p))Persist();
                    if(e is OperationCanceledException)throw;
                    throw new IOException(p.State,e);
                }
            }
            runAttachmentSummary=String.Join(", ",chosen.Select(Path.GetFileName));
            try{await Execute(p);}finally{runAttachmentSummary="";}
        }

        internal static void ScheduledMediaTests(){
            string dir=Path.Combine(Path.GetTempPath(),"iBridgeMediaTest-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var path=Path.Combine(dir,"clip.mp4");
            try{
                File.WriteAllBytes(path,new byte[]{1,2,3});
                var paths=CheckScheduledFiles(new[]{path,path});
                if(paths.Length!=1||paths[0]!=path)throw new Exception("Duplicate media");
                try{CheckScheduledFiles(new[]{path,path+".jpg"});throw new Exception("Missing media");}catch(IOException){}
                var p=new Plan{ScheduledFiles=paths};
                var copy=CopyPlan(p);
                if(copy.ScheduledFiles.Length!=1||copy.ScheduledFiles[0]!=path||ReferenceEquals(copy.ScheduledFiles,paths))
                    throw new Exception("Schedule attachment persistence");
                var other=Path.Combine(dir,"second.png");
                File.WriteAllBytes(other,new byte[]{3,4});
                try{
                    var batch=new Attachments();var separate=new Attachments();
                    batch.Add(new[]{path,path,other});separate.Add(new[]{other});
                    var list=batch.Snapshot();
                    if(list.Length!=2||separate.Snapshot().Length!=1)throw new Exception("Attachment isolation");
                    batch.Remove(list[0]);batch.Uncertain=other;
                    try{batch.Snapshot();throw new Exception("Unconfirmed batch retried");}catch(IOException){}
                    batch.Remove(other);
                    if(batch.Snapshot().Length!=0||separate.Snapshot().Length!=1||list.Length!=2)throw new Exception("Attachment consumption");
                }finally{File.Delete(other);}
                var queue=new Plan{ConsumeScheduledFiles=true,ScheduledFiles=new[]{path,other},Steps={new Step{Op=commands[10],PublishReel=true}}};
                if(MediaForRun(queue,queue.ScheduledFiles).Length!=1)throw new Exception("One media per scheduled Reel");
                queue.ScheduledInFlight=path;ConsumeConfirmedFile(queue,path);
                if(queue.ScheduledFiles.Length!=1||queue.ScheduledFiles[0]!=other||queue.ScheduledInFlight!="")throw new Exception("Confirmed scheduled file not consumed");
                var queueCopy=CopyPlan(queue);
                if(!queueCopy.ConsumeScheduledFiles||queueCopy.ScheduledFiles[0]!=other)throw new Exception("Queue not persisted");
                queue.Steps.Clear();queue.ScheduledFiles=new[]{path,other};
                if(MediaForRun(queue,queue.ScheduledFiles).Length!=2)throw new Exception("Non-post batch changed");
                // Two named slots cannot upload or consume each other's media,
                // even though they are one saved plan and one PC file list.
                var assigned=new Plan{UseSlotMedia=true,ConsumeScheduledFiles=true,ClaimedMinute=600,ScheduledFiles=new[]{path,other},
                    MediaAssignments=new[]{new ScheduledMediaAssignment{Path=path,Minute=600},new ScheduledMediaAssignment{Path=other,Minute=840}},
                    Steps={new Step{Op=commands[10],PublishReel=true}}};
                if(!MediaForRun(assigned,assigned.ScheduledFiles).SequenceEqual(new[]{path}))throw new Exception("10:00 assignment");
                ConsumeConfirmedFile(assigned,path);assigned.ClaimedMinute=840;
                var persisted=CopyPlan(new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Plan>(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(assigned)));
                if(!persisted.UseSlotMedia||persisted.MediaAssignments.Length!=1||!MediaForRun(persisted,persisted.ScheduledFiles).SequenceEqual(new[]{other}))throw new Exception("14:00 assignment");
                persisted.ClaimedMinute=600;
                if(MediaForRun(persisted,persisted.ScheduledFiles).Length!=0)throw new Exception("Consumed slot replay");
                var mixed=new Plan{UseSlotMedia=true,ConsumeScheduledFiles=true,ClaimedMinute=600,ScheduledFiles=new[]{path,other},
                    MediaAssignments=new[]{new ScheduledMediaAssignment{Path=path,Minute=600},new ScheduledMediaAssignment{Path=other,Minute=600}},
                    Steps={new Step{Op=commands[10],PublishReel=true},new Step{Op=commands[11]}}};
                CheckMixedAssignments(mixed,new[]{new DateTime(2026,12,25,10,0,0)});
                var pair=MediaForRun(mixed,mixed.ScheduledFiles);
                if(!CompleteMixedPair(pair)||MediaForStep(pair,mixed.Steps[0])!=path||MediaForStep(pair,mixed.Steps[1])!=other)
                    throw new Exception("Mixed media roles");
                if(CompleteMixedPair(new[]{path,path})||CompleteMixedPair(new[]{other})||MediaRole(path)!="Reel"||MediaRole(other)!="Story")throw new Exception("Mixed role validation");
                mixed.MediaAssignments[1].Minute=840;
                try{CheckMixedAssignments(mixed,new[]{new DateTime(2026,12,25,10,0,0)});throw new Exception("Missing Story allowed");}catch(IOException){}
                byte[] expected;
                using(var sha=System.Security.Cryptography.SHA256.Create())expected=sha.ComputeHash(File.ReadAllBytes(path));
                if(!DesktopRecycle.MatchesUpload(path,expected))throw new Exception("Confirmed content not matched");
                File.WriteAllBytes(path,new byte[]{3,2,1});
                if(DesktopRecycle.MatchesUpload(path,expected)||DesktopRecycle.MatchesUpload(path,null))throw new Exception("Replaced content accepted");
                int verified=0,prepared=0,delivered=0,confirmed=0;
                Func<Task> verify=()=>{verified++;return Task.FromResult(true);};
                Func<Task> prepare=()=>{prepared++;return Task.FromResult(true);};
                Func<string,int,Task> send=(file,index)=>{delivered++;return Task.FromResult(true);};
                ScheduledBatch(paths,verify,prepare,send,n=>confirmed=n).GetAwaiter().GetResult();
                if(verified!=3||prepared!=1||delivered!=1||confirmed!=1)throw new Exception("Scheduled ACK");
                try{
                    ScheduledBatch(paths,verify,prepare,(file,index)=>{throw new UncertainUploadException();},n=>confirmed++).GetAwaiter().GetResult();
                    throw new Exception("Uncertain ACK accepted");
                }catch(UncertainUploadException){}
                try{
                    ScheduledBatch(paths,()=>{throw new IOException();},prepare,send,n=>confirmed++).GetAwaiter().GetResult();
                    throw new Exception("USB mismatch accepted");
                }catch(IOException){}
                if(prepared!=2||delivered!=1||confirmed!=1)throw new Exception("Scheduled failure isolation");
            }finally{
                File.Delete(path);Directory.Delete(dir);
            }
        }
    }
}
