using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MultiBridge {
    partial class Chain {
        internal static string[] PickScheduledFiles(){
            using(var f=new OpenFileDialog{
                Title="iBridge Photos • súbory pred spustením postupu",
                Filter="Fotky a videá|*.jpg;*.jpeg;*.png;*.heic;*.mov;*.mp4;*.m4v",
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
        async Task ExecuteScheduled(Plan p,Attachments batch=null){
            if(p.ScheduledFiles!=null&&p.ScheduledFiles.Length>0){
                int done=0;
                try{
                    ResetFailure();Validate(p);CheckMovieDevice(p);
                    if(p.Steps.Any(s=>s.Op==commands[7])&&!Calibrated)
                        throw new IOException("Najprv nastav ikonu Reels v dolnej lište Instagramu.");
                    int id=phone.id;
                    var token=stop.Token;
                    var files=await Task.Run(()=>CheckScheduledFiles(p.ScheduledFiles));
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
                        var sentHash=await Task.Run(()=>{
                            token.ThrowIfCancellationRequested();
                            return Upload(id,path,(bytes,total)=>token.ThrowIfCancellationRequested());
                        },token);
                        if(batch!=null){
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
                    if(done>0||e is UncertainUploadException)p.Armed=false;
                    ScheduleRevision++;
                    progress.Text=p.State;
                    if(plans.Contains(p))Persist();
                    if(e is OperationCanceledException)throw;
                    throw new IOException(p.State,e);
                }
            }
            await Execute(p);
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
