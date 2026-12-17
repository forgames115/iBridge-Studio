using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class MultiBridge {
    partial class Chain {
        // Kept only in memory. A retry is a new, unscheduled one-step plan,
        // never the original plan, its media queue or a continuation.
        internal sealed class FailedAction {
            internal readonly string Source,Error;
            internal readonly int Number;
            readonly Step step;
            internal FailedAction(Plan p,int index,Exception e){
                Source=p.Name;Number=index+1;Error=e.Message;
                var s=p.Steps[index];
                step=new Step{Op=s.Op,Target=s.Target,Seconds=s.Seconds};
            }
            internal Plan Snapshot(){
                var result=new Plan{Name=Source,Due=DateTime.Now.AddMinutes(10).Ticks};
                result.Steps.Add(new Step{Op=step.Op,Target=step.Target,Seconds=step.Seconds});
                return result;
            }
            public override string ToString(){return Source+"   ·   "+Number+". "+step;}
        }
        internal FailedAction Failure{get;private set;}
        void ResetFailure(){Failure=null;}
        static FailedAction Retryable(Plan p,int index,Exception e){
            if(e is OperationCanceledException||p==null||p.Steps==null||index<0||index>=p.Steps.Count)return null;
            var step=p.Steps[index];if(step==null)return null;
            int op=Array.IndexOf(commands,step.Op);
            if(op<0||op==5||op==6||op==9)return null;
            return new FailedAction(p,index,e);
        }
        void RememberFailure(Plan p,int index,Exception e){
            Failure=Retryable(p,index,e);
            if(Failure!=null)hub.StepStatus(identity,"Chyba pri kroku "+Failure.Number+"   ·   "+e.Message);
        }
        static bool RecoveryTests(){
            var plan=new Plan{Name="Fixture",Armed=true,Daily=true};
            plan.Steps.Add(new Step{Op=commands[0]});
            plan.Steps.Add(new Step{Op=commands[1],Target="Container 8"});
            plan.Steps.Add(new Step{Op=commands[4]});
            plan.Steps.Add(new Step{Op=commands[6]});
            var fail=new IOException("Missing screen");
            var snapshot=Retryable(plan,1,fail);
            plan.Steps[1].Target="Container 80";
            if(snapshot==null||snapshot.Number!=2)return false;
            var retry=snapshot.Snapshot();
            if(retry.Armed||retry.Daily||retry.Steps.Count!=1||retry.Steps[0].Target!="Container 8")return false;
            if(Retryable(plan,-1,fail)!=null||Retryable(plan,3,fail)!=null||Retryable(plan,2,new OperationCanceledException())!=null)return false;
            var dialog=new Page{dialog="Switch Container Switch to \"Work-3\"? Apps: Instagram All listed apps Cancel Switch"};
            if(!Confirm(dialog,"Work-3")||Confirm(dialog,"Work 3")||Confirm(dialog,"work-3")||Confirm(dialog,"Work"))return false;
            dialog.dialog="Switch Container Switch to Container 80? Apps: Instagram All listed apps Cancel Switch";
            if(Confirm(dialog,"Container 8"))return false;
            dialog.dialog="Switch Container Switch to Container 8? Apps: Notes All listed apps Cancel Switch";
            if(Confirm(dialog,"Container 8"))return false;
            if(HomePage(new Page{all=Norm("App Library Doritos Legacy")}))return false;
            if(!HomePage(new Page{all=Norm("Doritos Legacy Instagram")}))return false;
            if(!NeedsLogin(new Page{all=Norm("Log in to Instagram")}))return false;
            return true;
        }
    }
    partial class StudioWindow {
        Chain RetryCandidate(string identity){
            if(quit||IsDisposed||String.IsNullOrEmpty(identity)||running||sending||InUse(identity))return null;
            Chain c;Metadata connected;
            if(!panels.TryGetValue(identity,out c)||c.IsDisposed||c.Failure==null)return null;
            if(!owner.known.TryGetValue(c.meta.Id,out connected)||connected.Identity!=identity)return null;
            return owner.phones.Any(p=>p.id==connected.Id&&p.ready&&!p.IsDisposed&&!p.navigating)?c:null;
        }
        internal bool CanRetry(string identity){return RetryCandidate(identity)!=null;}
        internal string RetryDescription(string identity){
            var c=RetryCandidate(identity);
            return c==null?"":c.Failure.ToString();
        }
        internal async void RetryStep(string identity){
            var c=RetryCandidate(identity);
            if(c==null){Say("Skontroluj pripojenie a dostupnosť telefónu.");return;}
            var failed=c.Failure;int id=c.meta.Id;
            string message=c.meta.Name+"   /   USB "+id+"\n"+failed+"\n\n"+failed.Error+
                "\n\nSkontroluj obraz a prípadnú otvorenú výzvu. Ak sa krok už vykonal, zvoľ Nie."+
                "\n\nZopakovať iba tento krok a potom odovzdať ovládanie?";
            if(MessageBox.Show(message,"Zopakovať krok",MessageBoxButtons.YesNo,MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(c!=RetryCandidate(identity)||id!=c.meta.Id||c.Failure!=failed){
                Say("Stav zariadenia sa zmenil. Skontroluj postup.");return;
            }
            try{
                owner.CancelTouches();owner.group.Checked=false;
                StepStatus(identity,"Opakujem iba krok "+failed.Number+"…");
                await c.RunPlan(failed.Snapshot());
                SetResult(cards[identity],"Krok dokončený   ·   pokračuj ručne");
            }catch(OperationCanceledException){if(!quit)SetResult(cards[identity],"Zastavené   ·   pokračuj ručne");}
             catch(Exception e){if(!quit)SetResult(cards[identity],"Chyba   ·   "+e.Message);}
        }
    }
}
