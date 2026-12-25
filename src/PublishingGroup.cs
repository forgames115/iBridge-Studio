using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Chain {
        internal static string PublishingContainer(Plan p){
            if(p==null||p.Steps==null)return null;
            var containers=p.Steps.Where(s=>s.Op==commands[1]).ToArray();
            return containers.Length==1&&!String.IsNullOrWhiteSpace(containers[0].Target)?containers[0].Target:null;
        }
        internal static bool IsPublishingVariant(Plan p){
            if(PublishingContainer(p)==null||p.Steps.Count<2)return false;
            // Deliberately only navigation/preparation and own content publication,
            // not automated viewing or engagement steps.
            var allowed=new[]{commands[0],commands[1],commands[2],commands[3],commands[4],commands[10],commands[11],commands[14]};
            if(p.Steps.Any(s=>!allowed.Contains(s.Op)))return false;
            var reels=p.Steps.Where(s=>s.Op==commands[10]).ToArray();
            var stories=p.Steps.Where(s=>s.Op==commands[11]).ToArray();
            if(reels.Length+stories.Length==0||reels.Length>1||stories.Length>1)return false;
            if(reels.Any(s=>!s.PublishReel))return false;
            int container=p.Steps.FindIndex(s=>s.Op==commands[1]);
            return p.Steps[container].Condition==0&&p.Steps.Where((s,i)=>i<container).All(s=>s.Op!=commands[10]&&s.Op!=commands[11]);
        }
        internal static bool HasPublishingGroup(Plan p){return p!=null&&p.VariantPlanIds!=null&&p.VariantPlanIds.Length>0;}
        internal Plan[] PublishingChoices(Plan p){
            string container=PublishingContainer(p);
            if(container==null)return new Plan[0];
            return LibraryPlans().Where(x=>IsPublishingVariant(x)&&String.Equals(PublishingContainer(x),container,StringComparison.OrdinalIgnoreCase)).OrderBy(x=>x.Name).ToArray();
        }
        Plan[] ResolvePublishingGroup(Plan owner){
            var ids=owner.VariantPlanIds??new string[0];
            if(ids.Length<2||ids.Length>24||ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ids.Length)
                throw new IOException("Skupina: vyber 2 az 24 roznych publikačných postupov.");
            string container=PublishingContainer(owner);
            if(container==null)throw new IOException("Skupina: zakladny postup musi mat jeden overitelny kontajner.");
            var variants=ids.Select(id=>plans.FirstOrDefault(x=>x.Id==id)).ToArray();
            if(variants.Any(x=>x==null||!IsPublishingVariant(x)||!String.Equals(PublishingContainer(x),container,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Skupina: postup chyba alebo nie je publikacny variant rovnakeho kontajnera.");
            foreach(var v in variants){
                Validate(v);ValidateStorySources(v);CheckMovieDevice(v);
                if(v.Steps.Where(s=>s.Op==commands[11]).Any(s=>String.IsNullOrWhiteSpace(ExpectedStoryLink(v,s))))throw new IOException("Skupina: nastav Story odkaz pre kontajner alebo postup "+v.Name+".");
                if(!SourcePoolAvailable(v))throw new IOException("Skupina: dopln priecinky v Zdrojoch pre "+v.Name+".");
            }
            return variants;
        }
        static Plan PickPublishingVariant(Plan[] variants,Random random){
            if(variants==null||variants.Length==0||variants.Any(x=>!IsPublishingVariant(x)))throw new IOException("Neplatna publikacna skupina.");
            return variants[random.Next(variants.Length)];
        }
        double EstimatePublishingGroup(Plan owner){
            return ResolvePublishingGroup(owner).Select(v=>{
                var copy=CopyPlan(v);copy.VariantMaxSeconds=0;copy.VariantPlanIds=new string[0];copy.PrefixPool=true;
                return EstimatedSeconds(copy);
            }).Max();
        }
        bool ArmedGroupReferences(string planId){
            return plans.Any(p=>p.Armed&&HasPublishingGroup(p)&&p.VariantPlanIds.Contains(planId,StringComparer.OrdinalIgnoreCase));
        }
        async Task ExecutePublishingGroup(Plan owner){
            var variants=ResolvePublishingGroup(owner);
            Plan selected;lock(scheduling)selected=PickPublishingVariant(variants,scheduling);
            var run=CopyPlan(selected);
            run.VariantPlanIds=new string[0];run.VariantMaxSeconds=0;run.Armed=false;run.Daily=false;run.PrefixPool=true;run.ScheduledFiles=new string[0];
            owner.LastVariantName=run.Name;owner.ScheduledMediaResult="Vybrany variant: "+run.Name;ScheduleRevision++;
            if(plans.Contains(owner))Persist();
            Note(owner.ScheduledMediaResult);
            var source=PlanSource(run.Name);
            PoolTicket[] tickets=ReservePool(source,RequiredSourceRoles(run),f=>hub.HasOtherUse(f));
            if(tickets==null){
                owner.State="Preskoceny start: chyba medium pre "+run.Name;owner.ScheduledMediaResult=owner.State;
                AuditSkipped(run,owner.State);ScheduleRevision++;if(plans.Contains(owner))Persist();Note(owner.State);return;
            }
            try{
                owner.ConsumeScheduledFiles=true;
                await Execute(run,async(index,step)=>{
                    string role=step.Op==commands[10]?"Reel":step.Op==commands[11]?"Story":null;
                    if(role==null)return;
                    var ticket=tickets.Single(t=>t.Role==role);
                    await TransferMixedMedia(owner,ticket.Path,null,ticket);
                });
                owner.State=run.State;ScheduleRevision++;if(plans.Contains(owner))Persist();
            }catch{
                owner.Armed=false;owner.State=run.State;ScheduleRevision++;if(plans.Contains(owner))Persist();throw;
            }finally{
                ReleasePool(tickets);activeStoryFile="";
                if(activeStoryPhoto!=null){activeStoryPhoto.Dispose();activeStoryPhoto=null;}
            }
        }
        static void PublishingGroupTests(){
            var a=new Plan{Id="A",Name="Group A",Steps={new Step{Op=commands[1],Target="Container 8"},new Step{Op=commands[14]},new Step{Op=commands[10],PublishReel=true}}};
            var b=new Plan{Id="B",Name="Group B",Steps={new Step{Op=commands[1],Target="Container 8"},new Step{Op=commands[11],StoryLinkFile="test.txt"}}};
            if(!IsPublishingVariant(a)||!IsPublishingVariant(b))throw new Exception("Eligible publish group");
            var invalid=CopyPlan(a);invalid.Steps.Add(new Step{Op=commands[9],Movie=new MovieOptions()});
            if(IsPublishingVariant(invalid))throw new Exception("Engagement step accepted");
            invalid=CopyPlan(a);invalid.Steps.Add(new Step{Op=commands[1],Target="Other"});
            if(IsPublishingVariant(invalid))throw new Exception("Multiple containers accepted");
            a.VariantPlanIds=new[]{"A","B"};a.VariantMaxSeconds=120;
            var clone=CopyPlan(a);if(clone.VariantPlanIds.Length!=2||clone.VariantMaxSeconds!=120||ReferenceEquals(clone.VariantPlanIds,a.VariantPlanIds))throw new Exception("Group persistence");
            var rng=new Random(31);var choices=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<30;i++)choices.Add(PickPublishingVariant(new[]{a,b},rng).Id);
            if(choices.Count!=2)throw new Exception("Group choice");
        }
    }
}
