using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;

partial class MultiBridge {
    // All samples are generated on the UI thread, once per gesture, never per frame.
    sealed class TouchVariation {
        readonly Random rng;
        readonly Dictionary<string,Queue<Point>> history=new Dictionary<string,Queue<Point>>();
        public TouchVariation(int seed){rng=new Random(seed);}
        public int Hold(){return 65+rng.Next(32)+rng.Next(32);}
        public PointF Offset(string key,int radius,int width){
            Queue<Point> recent;
            if(!history.TryGetValue(key,out recent))history[key]=recent=new Queue<Point>();
            int r=Math.Max(6,(int)Math.Round(width*radius/390.0));
            Point p;
            do{
                p=new Point(rng.Next(r+1)-rng.Next(r+1),rng.Next(r+1)-rng.Next(r+1));
            }while(p.IsEmpty||p.X*p.X+p.Y*p.Y>r*r||recent.Contains(p));
            recent.Enqueue(p);
            if(recent.Count>50)recent.Dequeue();
            return new PointF(p.X,p.Y);
        }
        public PointF Sample(string key,PointF center,int radius,Size size){
            var d=Offset(key,radius,size.Width);
            var p=NativePoint(center,size,null,null);
            int x=p.X+(int)d.X,y=p.Y+(int)d.Y;
            if(x<0||y<0||x>=size.Width||y>=size.Height)return center;
            return new PointF(x/(float)(size.Width-1),y/(float)(size.Height-1));
        }
    }
    // Select a touch strictly within a verified control's inset hit region.
    // Quantized coordinates remain inside the region on every supported size.
    sealed class PostTapRegions {
        readonly Random rng;
        readonly Dictionary<string,Point> previous=new Dictionary<string,Point>();
        internal PostTapRegions(int seed){rng=new Random(seed);}
        internal static RectangleF Around(PointF p,float dx,float dy){
            return RectangleF.FromLTRB(Math.Max(.008f,p.X-dx),Math.Max(.008f,p.Y-dy),Math.Min(.992f,p.X+dx),Math.Min(.992f,p.Y+dy));
        }
        internal static RectangleF Inset(RectangleF r,float x,float y){
            return RectangleF.FromLTRB(r.Left+r.Width*x,r.Top+r.Height*y,r.Right-r.Width*x,r.Bottom-r.Height*y);
        }
        internal PointF Pick(string key,RectangleF bounds,PointF fallback,Size size){
            if(bounds.Width<=0||bounds.Height<=0||size.Width<2||size.Height<2)return fallback;
            int left=Math.Max(0,(int)Math.Ceiling(bounds.Left*(size.Width-1))),right=Math.Min(size.Width-1,(int)Math.Floor(bounds.Right*(size.Width-1)));
            int top=Math.Max(0,(int)Math.Ceiling(bounds.Top*(size.Height-1))),bottom=Math.Min(size.Height-1,(int)Math.Floor(bounds.Bottom*(size.Height-1)));
            if(right<left||bottom<top)return fallback;
            Point last,at;
            bool exists=previous.TryGetValue(key,out last);
            do{at=new Point(rng.Next(left,right+1),rng.Next(top,bottom+1));}
            while(exists&&at==last&&(left!=right||top!=bottom));
            previous[key]=at;
            return new PointF(at.X/(float)(size.Width-1),at.Y/(float)(size.Height-1));
        }
        internal static void Tests(){
            var sampler=new PostTapRegions(38);
            var zones=new[]{new RectangleF(.12f,.54f,.75f,.025f),new RectangleF(.38f,.28f,.24f,.20f),
                new RectangleF(.82f,.89f,.12f,.032f),Around(new PointF(.94f,.077f),.012f,.007f),
                Around(new PointF(.5f,.69f),.013f,.007f)};
            foreach(var size in new[]{new Size(752,1338),new Size(1244,2212),new Size(1172,2536)})
                foreach(var zone in zones){
                    var last=PointF.Empty;
                    for(int i=0;i<200;i++){
                        var at=sampler.Pick("test",zone,new PointF(zone.X+zone.Width*.5f,zone.Y+zone.Height*.5f),size);
                        if(at.X<zone.Left||at.X>zone.Right||at.Y<zone.Top||at.Y>zone.Bottom||at==last)throw new Exception("Post Reel touch boundary");
                        last=at;
                    }
                }
        }
    }
    // Keep input pacing within bounded UI-settling budgets. Each run gets
    // fresh choices, and readiness checks/cancellation still govern progress.
    sealed class PostTiming {
        Random random;
        readonly Dictionary<string,int> previous=new Dictionary<string,int>();
        internal PostTiming(int seed){random=new Random(seed);}
        internal void Begin(int seed){random=new Random(seed);}
        int Pick(string key,int low,int high){
            int last,value;
            bool exists=previous.TryGetValue(key,out last);
            do{value=random.Next(low,high+1);}while(exists&&value==last&&low<high);
            previous[key]=value;return value;
        }
        internal int Transition(int low,int high){return Pick("transition",low,high);}
        internal int Hold(string key,int nominal){
            return Pick(key+"-hold",Math.Max(45,nominal-22),nominal+43);
        }
        internal int Settle(string key,int nominal){
            if(nominal<=200)return Pick(key+"-settle",90,260);
            if(nominal>=1200)return Pick(key+"-settle",950,1800);
            return Pick(key+"-settle",650,1500);
        }
        internal static void Tests(){
            var timing=new PostTiming(321);
            int lastHold=0,lastGap=0,lastTransition=0;
            for(int i=0;i<1000;i++){
                if(i%100==0)timing.Begin(321+i);
                int h=timing.Hold("keyboard",65),g=timing.Settle("keyboard",110),t=timing.Transition(1000,2200);
                if(h<45||h>108||g<90||g>260||t<1000||t>2200||h==lastHold||g==lastGap||t==lastTransition)
                    throw new Exception("Post Reel timing");
                lastHold=h;lastGap=g;lastTransition=t;
                h=timing.Hold("button",82);g=timing.Settle("button",810);
                if(h<60||h>125||g<650||g>1500)throw new Exception("Post Reel button timing");
            }
        }
    }
    partial class Chain {
        readonly PostTiming reelTiming=new PostTiming(Guid.NewGuid().GetHashCode());
        readonly PostTapRegions reelRegions=new PostTapRegions(Guid.NewGuid().GetHashCode());
        PointF PostPick(string key,PointF center,RectangleF area){
            return reelRegions.Pick(key,area,center,new Size(phone.w,phone.h));
        }
        async Task PostPacedTap(string key,PointF target,int settleMs=810,int holdMs=82){
            await Tap(target.X,target.Y,settleMs:reelTiming.Settle(key,settleMs),holdMs:reelTiming.Hold(key,holdMs));
        }
        async Task PostRegionTap(string key,PointF center,RectangleF area,int settleMs=810,int holdMs=82){
            var chosen=PostPick(key,center,area);
            await PostPacedTap(key,chosen,settleMs,holdMs);
        }
        readonly TouchVariation igVariation=new TouchVariation(Guid.NewGuid().GetHashCode());
        async Task IgTap(string key,PointF center){
            if(meta.Model!="iPhone13,3"){await Tap(center.X,center.Y);return;}
            int radius=key=="profile"||key=="watch"?5:key=="media"?7:3;
            var target=igVariation.Sample(key,center,radius,new Size(phone.w,phone.h));
            await Tap(target.X,target.Y,holdMs:igVariation.Hold());
        }
    }
    partial class Phone {
        readonly TouchVariation scrollVariation=new TouchVariation(Guid.NewGuid().GetHashCode());
        bool ReelsSurface(PointF p){
            Metadata d;
            if(p.X<.08||p.X>.82||p.Y<.15||p.Y>.84||!host.known.TryGetValue(id,out d)||d.Model!="iPhone13,3")return false;
            var b=box.Image as Bitmap;
            return b!=null&&Chain.ReelsBar(b);
        }
        static byte[] ReelWheel(TouchVariation variation,int count,PointF center,Size size){
            var data=new byte[Math.Abs(count)*12];
            for(int i=0;i<data.Length;i+=12){
                var q=variation.Sample("wheel",center,8,size);
                var at=NativePoint(q,size,null,null);
                WritePointer(data,i,count>0?8:16,at);
                WritePointer(data,i+6,0,at);
            }
            return data;
        }
        static PointF Bend(PointF p,PointF origin,PointF bend){
            if(bend.IsEmpty)return p;
            double distance=Math.Abs(p.Y-origin.Y);
            if(distance<.015||distance<Math.Abs(p.X-origin.X)*1.5)return p;
            double t=Math.Min(1,(distance-.015)/.32);
            double f=t*t*(3-2*t);
            return new PointF((float)Math.Max(0,Math.Min(1,p.X+bend.X*f)),(float)Math.Max(0,Math.Min(1,p.Y+bend.Y*f)));
        }
        internal static void VariationTests(Action<bool> check){
            var v=new TouchVariation(12);var size=new Size(1172,2536);
            var center=new PointF(.9f,.93f);var c=NativePoint(center,size,null,null);
            foreach(int radius in new[]{3,5,7}){
                var seen=new HashSet<Point>();
                for(int i=0;i<50;i++){
                    var p=NativePoint(v.Sample("test"+radius,center,radius,size),size,null,null);
                    int x=p.X-c.X,y=p.Y-c.Y;
                    check(seen.Add(p)&&x*x+y*y<=9*radius*radius);
                    int ms=v.Hold();check(ms>=65&&ms<=127);
                }
            }
            var wheel=ReelWheel(v,-50,new PointF(.5f,.5f),size);
            var positions=new HashSet<Point>();
            for(int i=0;i<wheel.Length;i+=12){
                check(wheel[i+1]==16&&wheel[i+7]==0&&U(wheel,i+2)==U(wheel,i+8)&&U(wheel,i+4)==U(wheel,i+10));
                check(positions.Add(new Point(U(wheel,i+2),U(wheel,i+4))));
            }
            check(positions.Count==50&&ReelWheel(v,1,center,size)[1]==8);
            var start=new PointF(.5f,.65f);var shift=new PointF(.01f,.003f);
            check(Bend(start,start,shift)==start&&Bend(new PointF(.5f,.3f),start,shift).X>.5f);
        }
    }
}
