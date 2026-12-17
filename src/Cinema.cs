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
        bool Playing(Tile t){
            return t==null?sharedInstagramBusy&&cinemaRuns.Count>0:t.P!=null&&cinemaRuns.ContainsKey(t.P);
        }
        void StopCinema(Tile tile){
            if(tile!=null){InterruptPlayback(tile.P);return;}
            foreach(var p in cinemaRuns.Keys.Where(p=>m.list.CheckedItems.Contains(p.id)).ToArray())InterruptPlayback(p);
        }
        internal bool InterruptPlayback(Phone p){
            Chain c;if(!cinemaRuns.TryGetValue(p,out c))return false;
            c.Cancel();return true;
        }
        async Task PlayOnTile(Tile tile,Chain.MovieOptions options){
            var hub=m.Studio();
            var p=tile.P;string key=tile.D.Identity;
            string result;
            try{
                var chain=hub.EditorFor(key);
                cinemaRuns.Add(p,chain);
                tile.PlayingSettings=options;
                try{
                    hub.StepStatus(key,tile.CinemaStatus="Overujem Reels…");
                    await chain.PlayCinema(options.Minutes*60,options.Low,options.High,options.Burst,options.Percent,
                        ()=>!closing&&tile.P==p&&ActiveTile(tile)&&(sharedInstagramBusy||!m.group.Checked||!m.list.CheckedItems.Contains(p.id)),
                        text=>{tile.CinemaStatus=text;hub.StepStatus(key,text);},options.Explore,options.Longer,options.DoubleTap);
                    result="Čas uplynul • pokračuj ručne";
                }finally{
                    cinemaRuns.Remove(p);tile.PlayingSettings=null;
                }
            }catch(OperationCanceledException){result="Sledovanie zastavené";}
            catch(Exception e){result=e.Message;}
            if(!closing){tile.CinemaStatus=result;hub.StepStatus(key,result);UpdateInstagramTools();}
        }
        async void StartCinema(Tile t,int minutes,int minSecs,int maxSecs,int burstPercent,int minVideoPercent){
            var targets=InstagramTargets(t);
            if(targets==null){Say("Skontroluj označené telefóny.");return;}
            var settings=new Chain.MovieOptions{
                Minutes=minutes,Low=minSecs,High=maxSecs,Burst=burstPercent,Percent=minVideoPercent,
                Explore=layout.CinemaExplore,Longer=layout.CinemaLonger,
                DoubleTap=t==null?layout.CinemaTap:t.Pos.CinemaTap
            };
            var session=BeginInstagramInput(t);
            try{
                var pending=Task.WhenAll(targets.Select(tile=>PlayOnTile(tile,settings.Copy())));
                UpdateInstagramTools();
                await pending;
            }catch(Exception e){if(!closing)Say(e.Message);}
            finally{EndInstagramInput(session,true);}
        }
    }

    sealed class DoubleTapTimer {
        readonly DoubleTapOptions options;
        readonly Random random;
        internal double Due{get;private set;}
        PointF last;
        internal DoubleTapTimer(DoubleTapOptions settings,int seed){
            options=(settings??new DoubleTapOptions()).Copy();
            if(options.Error()!="")throw new IOException(options.Error());
            random=new Random(seed);
            Due=options.Enabled?Interval():double.PositiveInfinity;
        }
        double Interval(){return options.Low+(options.High-options.Low)*random.NextDouble();}
        internal PointF? Poll(double now){
            if(now<Due)return null;
            Due=now+Interval();
            if(random.Next(100)>=options.Chance)return null;
            PointF pt;
            do{
                pt=new PointF((float)(.41+.16*random.NextDouble()),(float)(.415+.17*random.NextDouble()));
            }while(Math.Abs(pt.X-last.X)<.025&&Math.Abs(pt.Y-last.Y)<.025);
            last=pt;return pt;
        }
        internal static void Tests(){
            if(new DoubleTapTimer(null,7).Poll(10000).HasValue)throw new Exception("Double tap default");
            var opt=new DoubleTapOptions{Enabled=true};
            var a=new DoubleTapTimer(opt,7);var b=new DoubleTapTimer(opt,12);
            if(a.Due==b.Due)throw new Exception("Independent timers");
            PointF last=PointF.Empty;
            for(int i=0;i<1000;i++){
                double due=a.Due;
                if(a.Poll(due-.001).HasValue)throw new Exception("Early double tap");
                var pt=a.Poll(due).Value;
                if(pt.X<.409||pt.X>.571||pt.Y<.414||pt.Y>.586||pt==last||a.Due-due<10||a.Due-due>30)
                    throw new Exception("Double tap range");
                last=pt;
            }
            opt.Chance=0;opt.Low=opt.High=5;
            var none=new DoubleTapTimer(opt,45);
            if(none.Poll(5)!=null||none.Due!=10)throw new Exception("Double tap chance");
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
        internal Task PlayCinema(int seconds,int low,int high,int chance,int percent,Func<bool> visible,Action<string> report,int explore=0,int longer=0,DoubleTapOptions taps=null){
            if(Busy||hub.sending||hub.running)throw new IOException("Prebieha iná akcia.");
            return Work(()=>WatchCore(seconds,low,high,chance,percent,visible,report,explore,longer,taps));
        }
        internal Task WatchSaved(int minutes,int low,int high,int burst,int percent,int explore,int longer,DoubleTapOptions taps){
            return WatchCore(checked(minutes*60),low,high,burst,percent,()=>!host.IsDisposed,
                msg=>{hub.StepStatus(identity,msg);if(!IsDisposed)progress.Text=msg;},explore,longer,taps);
        }
        async Task WatchCore(int seconds,int low,int high,int chance,int percent,Func<bool> visible,Action<string> report,int explore,int longer,DoubleTapOptions taps){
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
                var timer=new DoubleTapTimer(taps,Guid.NewGuid().GetHashCode());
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
                            // Only act on a fresh, verified reel. Never double tap in the middle of a swipe.
                            if(now>=timer.Due&&now+.55<seconds&&now-began>.32&&(!exploring||await Task.Run(()=>ExploreVideo(frame)))){
                                var point=timer.Poll(now);
                                if(point.HasValue){
                                    Check();
                                    if(!visible()||phone.h<=phone.w)throw new OperationCanceledException();
                                    var pt=point.Value;
                                    report("Double tap • Reel "+count);
                                    await Tap(pt.X,pt.Y,1,100,60);
                                    if(!visible()||phone.h<=phone.w)throw new OperationCanceledException();
                                    await Tap(pt.X,pt.Y,1,220,60);
                                    continue;
                                }
                            }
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
                        double wait=Math.Min(target-(now-began),timer.Due>now?timer.Due-now:double.PositiveInfinity);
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
