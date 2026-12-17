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
    partial class Chain {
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
