using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

partial class MultiBridge {
    partial class Chain {
        internal string[] Commands{get{return CanWatch?(string[])commands.Clone():commands.Take(9).ToArray();}}
        static string NewId(){return Guid.NewGuid().ToString("N");}
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static Plan CopyPlan(Plan p){
            if(p==null||p.Steps==null||p.Steps.Any(s=>s==null))throw new IOException("Chýbajú kroky postupu.");
            return new Plan{Id=p.Id,Name=p.Name,State=p.State,ScheduledFiles=(p.ScheduledFiles??new string[0]).ToArray(),ConsumeScheduledFiles=p.ConsumeScheduledFiles,UseSlotMedia=p.UseSlotMedia,PrefixPool=p.PrefixPool,VariantPlanIds=(p.VariantPlanIds??new string[0]).ToArray(),VariantMaxSeconds=p.VariantMaxSeconds,LastVariantName=p.LastVariantName,ClaimedMinute=p.ClaimedMinute,MediaAssignments=CopyAssignments(p.MediaAssignments),ScheduledInFlight=p.ScheduledInFlight,ScheduledMediaResult=p.ScheduledMediaResult,Due=p.Due,Chime=p.Chime,BaseDue=p.BaseDue,RandomMinutes=p.RandomMinutes,Armed=p.Armed,Daily=p.Daily,
                ScheduleSlots=(p.ScheduleSlots??new ScheduleSlot[0]).Select(s=>new ScheduleSlot{Anchor=s.Anchor,Due=s.Due}).ToArray(),
                Steps=p.Steps.Select(s=>s.CloneStep()).ToList()};
        }
        bool NormalizeIds(){
            bool changed=false;
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in plans){
                if(String.IsNullOrWhiteSpace(p.Name)||!labels.Add(p.Name.Trim()))
                    throw new IOException("Nejednoznačné názvy uložených postupov.");
                if(String.IsNullOrWhiteSpace(p.Id)||!ids.Add(p.Id)){
                    p.Id=NewId();ids.Add(p.Id);changed=true;
                }
            }
            return changed;
        }
        void CheckLibrary(){
            if(fault||plans==null)throw new IOException("Knižnica postupov sa nedá načítať. Skontroluj chains.json.");
            if(IsDisposed||Disposing)throw new IOException("Okno zariadenia už nie je dostupné.");
        }
        internal Plan[] LibraryPlans(){CheckLibrary();return plans.Select(CopyPlan).ToArray();}
        internal string LookupId(string name){
            if(fault||plans==null)return null;
            var p=plans.FirstOrDefault(x=>Same(x.Name,name));return p==null?null:p.Id;
        }
        internal string LookupName(string id){
            if(fault||plans==null||String.IsNullOrEmpty(id))return null;
            var p=plans.FirstOrDefault(x=>x.Id==id);return p==null?null:p.Name;
        }
        internal Plan SaveLibrary(Plan draft,string originalName,bool saveAs){
            CheckLibrary();
            if(Busy||executing||hub.InUse(identity))throw new IOException("Najprv dokonči alebo zastav postup.");
            var next=CopyPlan(draft);next.Name=(next.Name??"").Trim();
            Validate(next);ValidateStorySources(next);CheckMovieDevice(next);
            var previous=saveAs?null:plans.FirstOrDefault(x=>Same(x.Name,originalName));
            if(!saveAs&&(previous==null||!String.IsNullOrEmpty(next.Id)&&previous.Id!=next.Id))
                throw new IOException("Pôvodný postup bol zmenený. Vyber ho znova.");
            if(plans.Any(x=>x!=previous&&Same(x.Name,next.Name)))throw new IOException("Tento názov už existuje. Zadaj iný názov.");
            if(previous!=null&&ArmedGroupReferences(previous.Id))throw new IOException("Vypni naplanovanu skupinu pred upravou jej variantu.");
            if(previous!=null&&previous.Armed&&next.Steps.Any(s=>IsManualReview(s)&&s.Op!=commands[11]))throw new IOException("Pred pridaním ručného prezerania vypni plánovanie tohto postupu.");
            next.Armed=previous!=null&&previous.Armed;next.Daily=previous!=null&&previous.Daily;
            next.ScheduledFiles=previous==null?new string[0]:(previous.ScheduledFiles??new string[0]).ToArray();
            next.ConsumeScheduledFiles=previous!=null&&previous.ConsumeScheduledFiles;
            next.UseSlotMedia=previous!=null&&previous.UseSlotMedia;
            next.PrefixPool=previous==null?(bool?)null:previous.PrefixPool;
            next.VariantPlanIds=previous==null?new string[0]:(previous.VariantPlanIds??new string[0]).ToArray();next.VariantMaxSeconds=previous==null?0:previous.VariantMaxSeconds;next.LastVariantName=previous==null?"":previous.LastVariantName;
            next.MediaAssignments=previous==null?new ScheduledMediaAssignment[0]:CopyAssignments(previous.MediaAssignments);
            next.ClaimedMinute=-1;
            next.ScheduledInFlight=previous==null?"":previous.ScheduledInFlight;next.ScheduledMediaResult=previous==null?"":previous.ScheduledMediaResult;
            next.ScheduleSlots=previous==null?new ScheduleSlot[0]:(previous.ScheduleSlots??new ScheduleSlot[0]).Select(s=>new ScheduleSlot{Anchor=s.Anchor,Due=s.Due}).ToArray();
            next.BaseDue=previous==null?0:previous.BaseDue;next.RandomMinutes=previous==null?0:previous.RandomMinutes;next.Chime=previous!=null&&previous.Chime;
            next.Due=previous==null?DateTime.Now.AddMinutes(10).Ticks:previous.Due;
            next.State="Uložené";
            CommitPlan(next,previous);
            return CopyPlan(next);
        }
        void CommitPlan(Plan next,Plan previous){
            var before=plans;
            next.Id=previous==null?NewId():previous.Id;
            plans=new List<Plan>(before);
            if(previous==null)plans.Add(next);else plans[plans.IndexOf(previous)]=next;
            try{Persist();}catch{plans=before;throw;}
            RefreshPlans(next);Edit(next);
            hub.LibraryChanged(identity,next.Id,next.Name);
        }
        internal void DeleteLibrary(string name){
            CheckLibrary();
            if(Busy||executing||hub.InUse(identity))throw new IOException("Najprv dokonči alebo zastav postup.");
            var before=plans;
            var removed=before.FirstOrDefault(x=>Same(x.Name,name));
            if(removed==null)throw new IOException("Postup už neexistuje.");
            if(ArmedGroupReferences(removed.Id))throw new IOException("Vypni naplanovanu skupinu pred odstrananim jej variantu.");
            plans=before.Where(x=>x!=removed).ToList();
            try{Persist();}catch{plans=before;throw;}
            var first=plans.FirstOrDefault();RefreshPlans(first);
            if(first==null)NewPlan();else Edit(first);
            hub.LibraryChanged(identity,removed.Id,null);
        }
        internal void ImportTemplate(Plan next,string key){
            CheckLibrary();
            if(LookupName(key)!=null)return;
            string label=next.Name;int i=1;
            while(LookupId(next.Name)!=null)next.Name=label+" (profil "+i+++")";
            next.Id=key;next.Armed=next.Daily=false;next.ScheduleSlots=new ScheduleSlot[0];Validate(next);CheckMovieDevice(next);
            plans.Add(next);
            try{Persist();}catch{plans.Remove(next);throw;}
            RefreshPlans(saved.SelectedItem as Plan);
        }
    }

    partial class StudioWindow {
        internal Chain EditorFor(string identity){
            Chain c;
            if(String.IsNullOrEmpty(identity)||!panels.TryGetValue(identity,out c)||c.IsDisposed)
                throw new IOException("Obnov zoznam iPhonov a vyber zariadenie.");
            return c;
        }
        internal string QuickNameById(string identity,string planId){
            Chain c;
            if(String.IsNullOrEmpty(identity)||!panels.TryGetValue(identity,out c))return null;
            var name=c.LookupName(planId);return name==null?null:PlanPrefix+name;
        }
        internal string QuickId(string identity,string name){
            Card v;
            if(String.IsNullOrEmpty(name)||String.IsNullOrEmpty(identity)||!cards.TryGetValue(identity,out v))return null;
            if(name.StartsWith(PlanPrefix,StringComparison.Ordinal))return v.C.LookupId(name.Substring(PlanPrefix.Length));
            var p=v.Profiles.FirstOrDefault(x=>ProfilePrefix+x.Name==name);
            return p==null?null:p.PlanId;
        }
        static void PersistLinks(Card v){
            string tmp=v.FilePath+".links.tmp";
            File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(v.Profiles));
            if(File.Exists(v.FilePath))File.Replace(tmp,v.FilePath,v.FilePath+".bak");else File.Move(tmp,v.FilePath);
        }
        void ImportProfiles(Card v){
            if(v.broken||v.Profiles.Count==0)return;
            // Keep the old profiles usable. Save the link only AFTER the plan has
            // reached disk. A deterministic key also survives a crash between writes.
            bool changed=false;
            try{
                foreach(var p in v.Profiles.Where(CanLaunch)){
                    if(!String.IsNullOrEmpty(p.PlanId)){
                        if(p.Action.StartsWith(PlanPrefix,StringComparison.Ordinal)){
                            var resolved=v.C.LookupName(p.PlanId);
                            string action=PlanPrefix+(resolved??"[odstránené]");
                            if(action!=p.Action){p.Action=action;changed=true;}
                        }
                        continue;
                    }
                    if(p.Action.StartsWith(PlanPrefix,StringComparison.Ordinal)){
                        p.PlanId=v.C.LookupId(p.Action.Substring(PlanPrefix.Length));
                        if(p.PlanId!=null)changed=true;
                        continue;
                    }
                    if(String.IsNullOrWhiteSpace(p.Container))continue;
                    var template=v.C.MakePlan(p.Container,p.Action==ReelsAction);
                    template.Name=p.Name.Trim();
                    string key;
                    using(var sha=SHA256.Create()){
                        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new[]{v.Id,p.Name,p.Action,p.Container}));
                        key=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                    }
                    v.C.ImportTemplate(template,key);
                    p.PlanId=key;changed=true;
                }
                if(changed){
                    PersistLinks(v);Fill(v);
                    if(v.Account.SelectedItem is Profile)Apply(v,(Profile)v.Account.SelectedItem);
                }
            }catch(Exception e){v.State.Text="Import profilov zlyhal. "+e.Message;}
        }
        internal void LibraryChanged(string identity,string id,string name){
            Card v;if(!cards.TryGetValue(identity,out v)||v.broken)return;
            bool changed=false;
            foreach(var p in v.Profiles.Where(x=>x.PlanId==id)){
                p.Action=PlanPrefix+(name??"[odstránené]");changed=true;
            }
            if(changed){
                try{PersistLinks(v);}catch(IOException e){v.State.Text="Profil sa nedá aktualizovať. "+e.Message;}
            }
            Fill(v);
            var profile=v.Account.SelectedItem as Profile;
            if(profile!=null&&profile.PlanId==id)Apply(v,profile);
        }

        internal void LibraryTests(){
            if(testingRoot==null||muxPort==27015)throw new Exception("Test je povolený iba v simulátore.");
            Action<bool> check=ok=>{if(!ok)throw new Exception("Library regression");};
            var used=new HashSet<string>();
            foreach(var v in Active()){
                var c=EditorFor(v.Id);
                var originals=c.LibraryPlans();int count=originals.Length;
                var draft=c.MakePlan("Container 8",true);
                check(draft.Steps.Count==5&&draft.Steps[2].Op=="Domov"&&draft.Steps[4].Op=="Otvoriť Reels");
                draft.Armed=draft.Daily=true;
                string prefix="QA-"+Guid.NewGuid().ToString("N").Substring(0,6);
                for(int n=0;n<5;n++){
                    draft.Name=prefix+n;draft.Steps[1].Target="Container "+(n+1);
                    draft=c.SaveLibrary(draft,null,true);
                    check(used.Add(draft.Id)&&!draft.Armed&&!draft.Daily);
                }
                var last=draft.Id;draft.Name=prefix+"-edit";draft=c.SaveLibrary(draft,prefix+4,false);
                check(last==draft.Id&&QuickNameById(v.Id,last)==PlanPrefix+draft.Name&&QuickId(v.Id,PlanPrefix+draft.Name)==last);
                draft.Steps[1].Target="modified";check(c.NamedPlan(prefix+"-edit").Steps[1].Target=="Container 5");
                try{c.SaveLibrary(draft,null,true);check(false);}catch(IOException){}
                var nextDay=DateTime.Today.AddDays(1).AddHours(9).AddMinutes(30);
                var scheduled=c.ScheduleFor(last,nextDay,30,true,true,true);
                using(var reopened=new Chain(this,owner,v.C.meta)){
                    var copy=reopened.LibraryPlans();
                    check(copy.Length==count+5&&copy.Last().Id==last);
                    check(copy.Last().Armed&&copy.Last().Chime&&copy.Last().Due==scheduled.Due&&copy.Last().BaseDue==nextDay.Ticks&&copy.Last().RandomMinutes==30);
                    for(int n=0;n<5;n++)check(copy[count+n].Steps[1].Target=="Container "+(n+1));
                    reopened.Shutdown();
                }
                check(!c.ScheduleFor(last,nextDay,0,false,false,false).Armed);
                for(int n=0;n<4;n++)c.DeleteLibrary(prefix+n);
                c.DeleteLibrary(prefix+"-edit");
                check(c.LibraryPlans().Length==count&&QuickNameById(v.Id,last)==null);
            }
            check(used.Count==15);
        }
    }
}
