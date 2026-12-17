using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.IO;
using System.Linq;
using System.Collections.Generic;
partial class MultiBridge {
    internal static bool IgModel(string model){
        return model=="iPhone13,3"||model=="iPhone10,1"||model=="iPhone10,4"||model=="iPhone10,2"||model=="iPhone10,5";
    }
    bool InterruptCinema(Phone p){return wall!=null&&wall.InterruptPlayback(p);}
    partial class Wall {
        readonly Dictionary<Phone,Chain> cinemaRuns=new Dictionary<Phone,Chain>();
        bool CinemaRunning{get{return cinemaRuns.Count>0;}}
        string CinemaStatus{get;set;}
        void StopCinema(){foreach(var c in cinemaRuns.Values.ToArray())c.Cancel();}
        internal bool InterruptPlayback(Phone p){
            Chain c;if(!cinemaRuns.TryGetValue(p,out c))return false;
            c.Cancel();return true;
        }
        async void StartCinema(Tile t,int minutes,int minSecs,int maxSecs,int burstPercent,int minVideoPercent){
            var hub=m.Studio();
            if(CinemaRunning||hub.Busy||closing||loading||checking||m.group.Checked!=(t==null))return;
            var targets=tiles.Values.Where(x=>t==null?x.Selected.IsChecked==true&&!x.Pos.Hidden:x==t).ToArray();
            if(targets.Length==0||targets.Any(x=>!IgModel(x.D.Model)||x.P==null||!x.P.ready||x.P.id!=x.D.Id||!OnScreen(x.P)||x.P.navigating||x.P.w>=x.P.h||
               t==null&&!m.list.CheckedItems.Contains(x.D.Id))||t==null&&targets.Length!=m.list.CheckedItems.Count){
                CinemaStatus="Skontroluj označené telefóny.";return;
            }
            try{
                m.CancelTouches();
                m.group.Checked=false;
                CinemaStatus="Overujem Reels…";
                int explore=layout.CinemaExplore,longer=layout.CinemaLonger;
                await Task.WhenAll(targets.Select(async tile=>{
                    var p=tile.P;string key=tile.D.Identity;
                    string result;
                    try{
                        var chain=hub.EditorFor(key);
                        cinemaRuns.Add(p,chain);
                        await chain.PlayCinema(minutes*60,minSecs,maxSecs,burstPercent,minVideoPercent,
                            ()=>!closing&&tile.P==p&&OnScreen(p)&&!m.group.Checked&&
                                (tile.Float!=null||WindowState!=System.Windows.WindowState.Minimized),
                            text=>{CinemaStatus=tile.D.Name+" · "+text;hub.StepStatus(key,text);},explore,longer);
                        result="Čas uplynul • pokračuj ručne";
                    }catch(OperationCanceledException){result="Sledovanie zastavené";}
                    catch(Exception e){result=e.Message;}
                    finally{cinemaRuns.Remove(p);}
                    if(!closing){CinemaStatus=result;hub.StepStatus(key,result);}
                }));
            }catch(Exception e){CinemaStatus=e.Message;}
            finally{if(!closing)UpdateInstagramTools();}
        }
    }

    sealed class ReelPace {
        readonly Random random;
        int left;
        bool normal;
        internal ReelPace(int seed){random=new Random(seed);}
        internal int FastIndex{get;private set;}
        internal double Next(int low,int high,int chance){
            if(!normal&&left==0&&random.Next(100)<chance)left=4;
            if(left>0){
                FastIndex=5-left;left--;normal=left==0;
                return .85+.46*random.NextDouble();
            }
            normal=false;FastIndex=0;
            return low+(high-low)*random.NextDouble();
        }
        internal static bool Ready(double elapsed,double target,double? progress,int percent){
            return elapsed>=target&&(!progress.HasValue||progress.Value*100>=percent);
        }
        internal static void Tests(){
            var p=new ReelPace(42);
            for(int i=0;i<100;i++){
                double d=p.Next(6,18,100);
                if(p.FastIndex!=(i%5+1)%5||(p.FastIndex==0?(d<6||d>18):(d<.85||d>1.31)))throw new Exception("Reels series");
            }
            if(p.Next(5,5,0)!=5||Ready(4,5,null,20)||Ready(5,5,.1,20)||!Ready(5,5,.2,20)||!Ready(5,5,null,20))throw new Exception("Reels timing");
        }
    }
    partial class Chain {
        async Task SlideReel(Random rng){
            float x=.41f+.16f*(float)rng.NextDouble(), y=.69f+.055f*(float)rng.NextDouble();
            float dx=.05f*((float)rng.NextDouble()-.5f),dy=.36f+.06f*(float)rng.NextDouble();
            int ms=rng.Next(185,251);
            float lastX=x,lastY=y;
            var timer=Stopwatch.StartNew();
            Check();
            try{
                for(int i=0;i<=12;i++){
                    if(i>0)await Delay(Math.Max(1,i*ms/12-(int)timer.ElapsedMilliseconds));
                    float t=i/12f,u=t*t*(2-t);
                    lastX=x+dx*u;lastY=y-dy*u;
                    phone.Touch(1,lastX,lastY);
                }
            }finally{if(phone.ready)phone.Touch(0,lastX,lastY);}
        }
        Func<bool> exploreExpired;
        internal Task PlayCinema(int seconds,int low,int high,int chance,int percent,Func<bool> visible,Action<string> report,int explore=0,int longer=0){
            if(Busy||hub.sending||hub.running)throw new IOException("Prebieha iná akcia.");
            return Work(()=>WatchCore(seconds,low,high,chance,percent,visible,report,explore,longer));
        }
        internal Task WatchSaved(int minutes,int low,int high,int burst,int percent,int explore,int longer){
            return WatchCore(checked(minutes*60),low,high,burst,percent,()=>!host.IsDisposed,
                msg=>{hub.StepStatus(identity,msg);if(!IsDisposed)progress.Text=msg;},explore,longer);
        }
        async Task WatchCore(int seconds,int low,int high,int chance,int percent,Func<bool> visible,Action<string> report,int explore,int longer){
                if(!IgModel(meta.Model)||seconds<1||seconds>10800||low<1||high<low||high>180||
                   new[]{chance,percent,explore,longer}.Any(x=>x<0||x>100))throw new IOException("Skontroluj nastavenia Reels.");
                await ContinueInstagram();
                ResetFailure();
                await Identity();
                if(!visible())throw new OperationCanceledException();
                await RestoreReelsTab();
                var enter=await IgFind("watch","Otvor Instagram so spodnou lištou.");
                if(!visible())throw new OperationCanceledException();
                if(!enter.IsEmpty)await IgTap("watch",enter);
                await IgFind("watching","Otvor verejné Reels a skús znova.");
                var clock=Stopwatch.StartNew();
                var rng=new Random(Guid.NewGuid().GetHashCode());
                var pace=new ReelPace(rng.Next());
                int count=0;bool exploring=false;
                double lastCheck=0;
                while(clock.Elapsed.TotalSeconds<seconds){
                    double began=clock.Elapsed.TotalSeconds;
                    double target=pace.Next(low,high,chance);
                    bool fast=pace.FastIndex>0;
                    bool extended=!fast&&longer>0&&rng.Next(100)<longer;
                    if(extended)target=Math.Min(360,target*2);
                    var line=new ReelTimeline();
                    double? progress=null;double seenAt=-10;
                    int missing=0;count++;
                    while(true){
                        if(!visible())throw new OperationCanceledException();
                        Check();
                        double now=clock.Elapsed.TotalSeconds;
                        if(now>=seconds)return;
                        if(now-lastCheck>20){await Identity();lastCheck=clock.Elapsed.TotalSeconds;}
                        using(var frame=await Fresh(phone)){
                            Check();
                            if(!visible())throw new OperationCanceledException();
                            now=clock.Elapsed.TotalSeconds;
                            if(now>=seconds)return;
                            if(!(ReelsBar(frame)&&InstagramMouseBar(frame))&&!(exploring&&await Task.Run(()=>ExploreVideo(frame)))){
                                Check();if(++missing>=3)throw new IOException("Nevidím kartu Reels • zastavené");
                                await Delay(160);continue;
                            }
                            missing=0;Check();if(!visible())throw new OperationCanceledException();
                            if(!fast&&percent>0){
                                var position=line.Read(frame,now-began);
                                if(position.HasValue){progress=position;seenAt=now;}
                                else if(now-seenAt>1.3)progress=null;
                            }
                        }
                        int remain=(int)Math.Ceiling(seconds-now);
                        string detail=fast?"Preskok "+pace.FastIndex+"/4":progress.HasValue?
                            Math.Floor(progress.Value*100)+" % videa":"čas "+target.ToString("0.#")+" s";
                        if(extended)detail="2× "+detail;
                        if(exploring)detail="Lupa · "+detail;
                        report(String.Format("{0}:{1:00}  •  Reel {2}  •  {3}",remain/60,remain%60,count,detail));
                        if(ReelPace.Ready(now-began,target,progress,fast?0:percent))break;
                        double wait=target-(now-began);
                        await Delay(wait>0?Math.Min(450,Math.Max(25,(int)(wait*1000))):400);
                    }
                    if(clock.Elapsed.TotalSeconds+.32>=seconds){
                        await Delay(Math.Max(1,(int)Math.Ceiling((seconds-clock.Elapsed.TotalSeconds)*1000)));return;
                    }
                    if(!fast&&!exploring&&explore>0&&clock.Elapsed.TotalSeconds+7<seconds&&rng.Next(100)<explore){
                        report("Lupa · hľadám video");
                        exploreExpired=()=>clock.Elapsed.TotalSeconds>=seconds||!visible();
                        try{exploring=await ExploreReel();}finally{exploreExpired=null;}
                        if(clock.Elapsed.TotalSeconds>=seconds)return;
                        if(!exploring)throw new IOException("Na Lupe neviem potvrdiť video. Skontroluj obrazovku.");
                        continue;
                    }
                    await SlideReel(rng);
                    await Delay(310);
                }
        }
    }
}
