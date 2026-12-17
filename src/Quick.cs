using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MultiBridge {
    partial class StudioWindow {
        const string PlanPrefix="Postup • ", ProfilePrefix="Profil • ";
        const string InstagramAction="Doritos → Instagram", ReelsAction="Doritos → Instagram → Reels";
        readonly Dictionary<string,string> latest=new Dictionary<string,string>();
        readonly HashSet<string> transferring=new HashSet<string>();
        readonly HashSet<string> skipAfterTransfer=new HashSet<string>();

        static bool CanLaunch(Profile p){
            return p.Action==InstagramAction||p.Action==ReelsAction||
                (p.Action!=null&&p.Action.StartsWith(PlanPrefix,StringComparison.Ordinal));
        }
        internal string[] QuickNames(string identity){
            Card v;
            if(String.IsNullOrEmpty(identity)||!cards.TryGetValue(identity,out v))return new string[0];
            // Media-only profiles have no persistent file selection.
            return v.C.SavedNames.Select(n=>PlanPrefix+n)
                .Concat(v.Profiles.Where(p=>CanLaunch(p)&&String.IsNullOrEmpty(p.PlanId)).Select(p=>ProfilePrefix+p.Name)).ToArray();
        }
        Chain.Plan QuickPlan(Card v,string name){
            if(String.IsNullOrWhiteSpace(name))throw new IOException("Vyber uložený postup.");
            // Resolve directly from storage so a launch never modifies an editor draft.
            if(name.StartsWith(PlanPrefix,StringComparison.Ordinal))
                return v.C.NamedPlan(name.Substring(PlanPrefix.Length));
            var profile=v.Profiles.SingleOrDefault(p=>ProfilePrefix+p.Name==name&&CanLaunch(p));
            if(profile==null)throw new IOException("Profil už neexistuje. Vyber iný postup.");
            if(!String.IsNullOrEmpty(profile.PlanId)){
                var linked=QuickNameById(v.Id,profile.PlanId);
                if(linked==null)throw new IOException("Prepojený postup už neexistuje.");
                return v.C.NamedPlan(linked.Substring(PlanPrefix.Length));
            }
            if(profile.Action.StartsWith(PlanPrefix,StringComparison.Ordinal))
                return v.C.NamedPlan(profile.Action.Substring(PlanPrefix.Length));
            if(!v.C.Containers.Contains(profile.Container))
                throw new IOException("Obnov zoznam kontajnerov v editore.");
            return v.C.MakePlan(profile.Container,profile.Action==ReelsAction);
        }
        internal bool InUse(string identity){
            Chain c;
            return !String.IsNullOrEmpty(identity)&&(
                (panels.TryGetValue(identity,out c)&&c.Busy)||
                transferring.Contains(identity)||(sending&&MediaCount(identity)>0));
        }
        internal void StepStatus(string identity,string text){
            if(!quit&&!String.IsNullOrEmpty(identity))latest[identity]=text;
        }
        internal string QuickStatus(string identity){
            if(String.IsNullOrEmpty(identity))return "";
            Chain c;
            if(panels.TryGetValue(identity,out c)&&c.Manual)return "Ručná pauza";
            if(skipAfterTransfer.Contains(identity))return "Po prenose zastavím postup";
            if(transferring.Contains(identity)||sending&&MediaCount(identity)>0)return "Prenášam súbory…";
            string value;
            return latest.TryGetValue(identity,out value)?value:"";
        }
        internal void QuickStop(string identity){
            Chain c;
            if(String.IsNullOrEmpty(identity)||!panels.TryGetValue(identity,out c))return;
            if(transferring.Contains(identity))skipAfterTransfer.Add(identity);
            if(c.Busy){StepStatus(identity,"Zastavujem…");c.Cancel();}
        }
        internal void OpenEditor(string identity){
            if(quit||IsDisposed)return;
            ShowPanel();
            Chain c;
            if(String.IsNullOrEmpty(identity)||!panels.TryGetValue(identity,out c)){
                Say("Obnov zoznam iPhonov cez USB.");return;
            }
            var page=c.Parent as TabPage;
            if(page!=null&&tabs.TabPages.Contains(page))tabs.SelectedTab=page;
        }
        Dictionary<Card,Chain.Plan> PrepareSelection(Dictionary<string,string> selection){
            if(Busy||quit||IsDisposed)throw new IOException("Počkaj na dokončenie úlohy.");
            grid.EndEdit();
            var jobs=new Dictionary<Card,Chain.Plan>();
            foreach(var pair in selection){
                Card v;
                if(!cards.TryGetValue(pair.Key,out v)||!Active().Contains(v))throw new IOException("Obnov zoznam zariadení.");
                if(grid.Columns.Contains(v.Id)&&Rows.Any(r=>IsUncertain(r.Cells[v.Id])))
                    throw new IOException(v.C.meta.Name+" • Over výsledok prenosu vo Fotkách a odober príslušný riadok.");
                var plan=QuickPlan(v,pair.Value);v.C.CheckMovieDevice(plan);
                if(plan.Steps.Any(s=>s.Op==v.C.Commands[7])&&!v.C.Calibrated)
                    throw new IOException(v.C.meta.Name+" • Najprv nastav ikonu Reels v editore.");
                jobs.Add(v,plan);
            }
            if(jobs.Count==0)throw new IOException("Vyber aspoň jeden iPhone.");
            return jobs;
        }
        internal async void RunWithFiles(Dictionary<string,string> selection){
            try{
                var jobs=PrepareSelection(selection);
                string desc=String.Join("\n\n",jobs.Select(j=>j.Key.C.meta.Name+"   /   USB "+j.Key.C.meta.Id+
                    "    •    Súbory  "+MediaCount(j.Key.Id)+"\n"+j.Value.Name+"    •    "+String.Join(" → ",j.Value.Steps)));
                LockBoard(true);
                try{
                    if(System.Windows.MessageBox.Show(owner.wall,desc,"Prenos a spustenie vybraných postupov",
                        System.Windows.MessageBoxButton.OKCancel,System.Windows.MessageBoxImage.Question,
                        System.Windows.MessageBoxResult.Cancel)!=System.Windows.MessageBoxResult.OK)return;
                    owner.CancelTouches();owner.group.Checked=false;
                    var ds=await Probe();
                    if(quit||cancelMedia)return;
                    if(jobs.Keys.Any(v=>!ds.Any(d=>d.Identity==v.Id&&d.Id==v.C.meta.Id)))throw new IOException("Pripojenie sa zmenilo. Obnov USB.");
                    await Task.WhenAll(jobs.Select(j=>WorkOn(j.Key,j.Value)));
                    Say("Prenos a postupy skončili. Skontroluj stav pod každým telefónom.");
                }finally{if(!quit)LockBoard(false);}
            }catch(Exception e){if(!quit)Say(e.Message);}
        }
        internal void TestSelection(Dictionary<string,string> selection){
            if(testingRoot==null||muxPort==27015)throw new Exception("Test mode only");
            var jobs=PrepareSelection(selection);
            if(jobs.Count!=3||jobs.Any(j=>j.Value.Name!="Parallel "+j.Key.C.meta.Id))throw new Exception("Incorrect plans for media transfer");
        }
        internal void QuickRun(Dictionary<string,string> selection){
            if(quit||IsDisposed)return;
            if(selection==null||selection.Count==0){Say("Označ iPhone a vyber postup.");return;}
            foreach(var pair in selection.ToArray())RunOne(pair.Key,pair.Value);
        }
        // RunPlan acquires this phone's stop token before its first await.
        async void RunOne(string identity,string name){
            Card v;
            if(!cards.TryGetValue(identity,out v)){
                StepStatus(identity,"Obnov zoznam iPhonov.");return;
            }
            if(InUse(identity)){Say(v.C.meta.Name+" • Prebieha iná úloha.");return;}
            try{
                if(running||sending)throw new IOException("Počkaj na dokončenie prenosu alebo skupinovej úlohy.");
                var meta=v.C.meta;
                Metadata live;
                if(!owner.known.TryGetValue(meta.Id,out live)||live.Identity!=identity)
                    throw new IOException("Telefón sa zmenil. Obnov USB.");
                var plan=QuickPlan(v,name);
                var phone=owner.phones.FirstOrDefault(x=>x.id==meta.Id&&x.ready&&!x.IsDisposed);
                if(phone==null)throw new IOException("Najprv pripoj živý obraz.");
                if(phone.navigating||phone.w>=phone.h)throw new IOException("Počkaj na dokončenie gesta a otoč iPhone na výšku.");
                StepStatus(identity,"Overujem pripojenie…");
                await v.C.RunPlan(plan,PendingFiles(identity));
                SetResult(v,v.C.ReelsConfirmed&&plan.Steps.Last().Op=="Otvoriť Reels"?"Reels overené • ručné ovládanie":"Hotovo · ručné ovládanie");
            }catch(OperationCanceledException){SetResult(v,"Zastavené · ručné ovládanie");}
            catch(Exception e){SetResult(v,"Chyba · "+e.Message);}
        }
        void SetResult(Card v,string text){
            if(quit||IsDisposed)return;
            StepStatus(v.Id,text);
            v.State.Text=text;
            Say(v.C.meta.Name+" • "+text);
        }
    }
}
