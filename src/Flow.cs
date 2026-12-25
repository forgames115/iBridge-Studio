using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Chain {
        internal string[] Containers { get { return catalog.ToArray(); } }
        internal string[] SavedNames {
            get {
                if(fault || plans==null)return new string[0];
                return plans.Select(p=>p.Name).Where(s=>!String.IsNullOrWhiteSpace(s)).ToArray();
            }
        }
        internal bool Calibrated {
            get {
                try {
                    if(!File.Exists(IconFile))return false;
                    var icon=json.Deserialize<ReelsIcon>(File.ReadAllText(IconFile));
                    return icon!=null && icon.W>0 && icon.H>0 && icon.X>=.04 && icon.X<=.96 &&
                        icon.Y>=.84 && icon.Y<=.995 && icon.Pattern!=null && icon.Pattern.Length==625;
                }catch{return false;}
            }
        }
        internal Plan MakePlan(string container,bool reels){
            if(String.IsNullOrWhiteSpace(container))throw new IOException(meta.Name+" • Vyber kontajner.");
            var p=new Plan{Name=container+(reels?" · Reels":" · Instagram"),Due=DateTime.Now.AddMinutes(10).Ticks};
            p.Steps.Add(new Step{Op=commands[0]});
            p.Steps.Add(new Step{Op=commands[1],Target=container.Trim()});
            p.Steps.Add(new Step{Op=commands[4]});
            p.Steps.Add(new Step{Op=commands[2]});
            if(reels)p.Steps.Add(new Step{Op=commands[7]});
            return p;
        }
        internal Plan NamedPlan(string name){
            var original=fault?null:plans.FirstOrDefault(p=>String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
            if(original==null)throw new IOException(meta.Name+" • Uložený postup sa nenašiel.");
            var copy=json.Deserialize<Plan>(json.Serialize(original));
            copy.Armed=false;copy.Daily=false;
            Validate(copy);
            return copy;
        }
        internal Task ReloadContainers(){return Work(Sync);}
        internal Task CalibrateIcon(){return Work(Calibrate);}
        internal Task RunPlan(Plan p,Attachments batch=null){
            if(!Busy)ResetFailure();
            if(p==null)throw new IOException("Chýba postup.");
            Validate(p);ValidateStorySources(p);
            CheckMovieDevice(p);if(p.Steps.Any(s=>s.Op==commands[7])&&!Calibrated)
                throw new IOException(meta.Name+" • Nastav ikonu Reels v dolnej lište Instagramu.");
            var snapshot=CopyPlan(p);
            if(batch!=null){
                // Dashboard picks are independent of recurring schedule attachments.
                snapshot.ScheduledFiles=batch.Snapshot();
                if(snapshot.ScheduledFiles.Length>0)return Work(()=>ExecuteScheduled(snapshot,batch));
            }
            return Work(()=>Execute(snapshot));
        }
        async Task Work(Func<Task> action){
            if(IsDisposed||Disposing)throw new OperationCanceledException();
            if(hub.sending)throw new IOException("Prebieha prenos médií.");
            if(stop!=null)throw new IOException("Prebieha postup. Zastavíš ho cez Esc.");
            stop=new CancellationTokenSource();
            run.Enabled=connect.Enabled=refresh.Enabled=false;
            try {
                await Connect();
                await action();
                stop.Token.ThrowIfCancellationRequested();
            }finally{
                if(phone!=null)phone.highDetail=false;
                stop.Dispose();stop=null;
                if(!IsDisposed)run.Enabled=connect.Enabled=refresh.Enabled=true;
            }
        }
    }
}
