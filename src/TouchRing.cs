using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class MultiBridge {
    internal bool showTouchRing=true;
    partial class Phone {
        // Painted only on the preview, never in the RFB bitmap or OCR snapshots.
        readonly Timer ringFade=new Timer{Interval=24};
        PointF ringPosition;
        bool ringVisible,ringPressed,suppressReplayRing;
        int ringRelease;
        Rectangle ringLast;
        void InstallRing(){
            box.Paint+=PaintRing;
            box.Disposed+=(s,e)=>ringFade.Dispose();
            box.VisibleChanged+=(s,e)=>{if(!box.Visible&&!box.IsDisposed){ringVisible=false;ringFade.Stop();}};
            ringFade.Tick+=(s,e)=>{
                if(!ready||!host.showTouchRing||closed||!box.Visible||RingAge()>=230){
                    ringFade.Stop();ringVisible=false;
                }
                if(!box.IsDisposed&&!ringLast.IsEmpty)box.Invalidate(ringLast);
            };
        }
        int RingAge(){return ringPressed?0:unchecked(Environment.TickCount-ringRelease);}
        void ShowRingPacket(byte[] packet){
            if(suppressReplayRing||packet.Length<6||packet[0]!=5||packet.Length%6!=0||!host.showTouchRing||
                !ready||w<2||h<2||!box.IsHandleCreated||box.IsDisposed||box.InvokeRequired||!box.Visible)return;
            var at=packet.Length-6;
            int mask=packet[at+1];
            if(mask!=0&&mask!=1)return;
            if(mask==0&&packet.Length==6&&!ringVisible)return;
            ShowRing(new Point(U(packet,at+2),U(packet,at+4)),mask!=0);
        }
        void ShowRing(Point point,bool down){
            if(!host.showTouchRing||!ready||!box.Visible||box.IsDisposed||w<2||h<2)return;
            var area=ImageArea();
            if(area.Width<2||area.Height<2)return;
            ringPosition=new PointF(point.X/(float)(w-1),point.Y/(float)(h-1));
            ringPressed=down;ringVisible=true;
            if(!down)ringRelease=Environment.TickCount;
            if(!ringLast.IsEmpty)box.Invalidate(ringLast);
            var p=RingPixel(area,ringPosition);
            int pad=(int)(RingRadius(area)*1.6)+6;
            ringLast=new Rectangle(p.X-pad,p.Y-pad,pad*2+1,pad*2+1);
            box.Invalidate(ringLast);
            if(down){if(ringFade.Enabled)ringFade.Stop();}else ringFade.Start();
        }
        static Point RingPixel(Rectangle area,PointF ratio){
            return new Point(area.Left+(int)Math.Round((area.Width-1)*ratio.X),
                area.Top+(int)Math.Round((area.Height-1)*ratio.Y));
        }
        static float RingRadius(Rectangle area){
            return Math.Max(9,Math.Min(23,Math.Min(area.Width,area.Height)*.037f));
        }
        void PaintRing(object sender,PaintEventArgs e){
            if(!ringVisible||!host.showTouchRing||closed||!ready)return;
            var area=ImageArea();
            if(area.Width<2||area.Height<2)return;
            float fade=Math.Max(0,Math.Min(1,RingAge()/230f));
            var position=RingPixel(area,ringPosition);
            float r=RingRadius(area)*(1+.45f*fade);
            var circle=new RectangleF(position.X-r,position.Y-r,r*2,r*2);
            var g=e.Graphics;var state=g.Save();
            try{
                g.SetClip(area,CombineMode.Intersect);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var halo=new Pen(Color.FromArgb((int)(158*(1-fade)),8,10,26),4))
                using(var edge=new Pen(Color.FromArgb((int)(245*(1-fade)),255,255,255),2))
                using(var fill=new SolidBrush(Color.FromArgb((int)(91*(1-fade)),135,109,255))){
                    g.FillEllipse(fill,circle);
                    g.DrawEllipse(halo,circle);g.DrawEllipse(edge,circle);
                }
            }finally{g.Restore(state);}
        }
        static void RingTests(Action<bool> check){
            var area=new Rectangle(13,17,321,617);
            check(RingPixel(area,PointF.Empty)==new Point(13,17));
            check(RingPixel(area,new PointF(.5f,.5f))==new Point(173,325));
            check(RingPixel(area,new PointF(1,1))==new Point(area.Right-1,area.Bottom-1));
        }
    }
}
