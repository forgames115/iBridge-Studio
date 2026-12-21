using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;

partial class MultiBridge {
    internal bool softMouse=true;

    partial class Chain {
        // A quick read from the displayed frame. Avoid cloning and OCR on mouse down.
        internal static bool InstagramMouseBar(Bitmap b){
            if(!IgFrame(b)||b.Width<180)return false;
            double y=BarY(b);
            int active=0;
            for(int i=0;i<5;i++){
                double f=WhiteFraction(b,.1+i*.2,y,.032);
                if(i==4&&f<.065)return active==1;
                if(f<.065||f>.86)return false;
                if(f>.36)active++;
                if(i==4)continue;
                Color gap=b.GetPixel((i+1)*b.Width/5,(int)(b.Height*y));
                if(Math.Max(gap.R,Math.Max(gap.G,gap.B))>85)return false;
            }
            return active==1;
        }
    }

    partial class Phone {
        readonly Random mouseTiming=new Random(Guid.NewGuid().GetHashCode());
        sealed class SoftPress {
            internal PointF Center,Down;
            internal bool Pending=true;
            internal bool Take(){
                if(!Pending)return false;
                Pending=false;return true;
            }
            internal PointF Motion(PointF p){
                // Fade the initial offset over the first 12 logical points of movement.
                double dx=p.X-Center.X,dy=(p.Y-Center.Y)*2.164;
                float mix=(float)Math.Max(0,1-Math.Sqrt(dx*dx+dy*dy)*390/12);
                return new PointF(p.X+(Down.X-Center.X)*mix,p.Y+(Down.Y-Center.Y)*mix);
            }
        }
        static bool MouseContent(PointF p){
            return p.X>.025f&&p.X<.975f&&p.Y>.055f&&p.Y<.958f;
        }
        bool PrepareMousePress(DragSession s,PointF p){
            Metadata d;
            if(!host.softMouse||s.Button!=1||s.Peers.Length!=1||host.group.Checked||
                !MouseContent(p)||!host.known.TryGetValue(id,out d)||!IgModel(d.Model)||
                !Chain.InstagramMouseBar(box.Image as Bitmap))return false;
            int radius=p.Y>.91f&&p.Y<.95f?3:2;
            s.Press=new SoftPress{Center=p,Down=scrollVariation.Sample("mouse",p,radius,new Size(w,h))};
            return true;
        }
        // UI thread only. Never let a timer send an old down after cancellation,
        // reattachment, stream changes or a double click. No sleeps on drag.
        async void StartMousePress(DragSession s){
            await Task.Delay(mouseTiming.Next(7,16));
            if(held!=s||s.Origin!=this)return;
            if(closed||!ready||navigating||box.IsDisposed||!box.Capture){Release();return;}
            FlushMousePress(s);
        }
        void FlushMousePress(DragSession s){
            if(held==s&&s.Origin==this&&s.Press!=null&&s.Press.Take())
                BroadcastTouch(s.Press.Down);
        }
        void MouseTouchUp(Point where){
            if(held!=null&&held.Origin==this&&(held.Buffer||held.Button==1&&held.Peers.Length>1&&held.Bounds.Contains(where)))MoveTouch(where);
            MouseTouchUp();
        }
        void MouseTouchUp(){
            var s=held;
            if(s==null)return;
            if(!closed&&ready&&!navigating)FlushMousePress(s);
            if(held==s)Finish60(s);
        }
        internal static void MouseTouchTests(Action<bool> check){
            var v=new TouchVariation(32);var size=new Size(1172,2536);
            var positions=new HashSet<Point>();
            var p=new PointF(.9f,.93f);
            check(MouseContent(p)&&!MouseContent(new PointF(.5f,.99f)));
            for(int i=0;i<50;i++){
                var press=new SoftPress{Center=p,Down=v.Sample("mouse",p,3,size)};
                check(press.Take()&&!press.Take());
                check(positions.Add(NativePoint(press.Down,size,null,null)));
                check(press.Motion(p)==press.Down);
                var drag=new PointF(.9f,.83f);
                check(press.Motion(drag)==drag);
            }
            using(var b=new Bitmap(390,844))
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.Black);
                check(!Chain.InstagramMouseBar(b));
                for(int i=0;i<5;i++)g.FillRectangle(Brushes.White,i*78+29,781,20,6);
                g.FillRectangle(Brushes.White,340,774,22,20);
                check(Chain.InstagramMouseBar(b));
                g.FillRectangle(Brushes.White,106,774,22,20);
                check(!Chain.InstagramMouseBar(b));
            }
        }
    }
}
