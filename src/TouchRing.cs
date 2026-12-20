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
        readonly Random visualRandom=new Random(Guid.NewGuid().GetHashCode());
        float visualScale=1,visualAlpha=1;
        int fadeMs=230;
        static float VisualFactor(Random random,bool enabled,int low,int high){
            if(!enabled)return 1f;
            low=Math.Max(0,Math.Min(30,low));high=Math.Max(low,Math.Min(30,high));
            int percent=random.Next(low,high+1);
            return 1f+(random.Next(2)==0?-percent:percent)*.01f;
        }
        void PickVisual(){
            var cfg=host.touchProfile;
            visualScale=VisualFactor(visualRandom,cfg.VaryVisuals,cfg.VisualLow,cfg.VisualHigh);
            visualAlpha=VisualFactor(visualRandom,cfg.VaryVisuals,cfg.VisualLow,cfg.VisualHigh);
            fadeMs=(int)Math.Round(230*VisualFactor(visualRandom,cfg.VaryVisuals,cfg.VisualLow,cfg.VisualHigh));
        }
        Rectangle ringLast;
        void InstallRing(){
            box.Paint+=PaintRing;
            box.Disposed+=(s,e)=>ringFade.Dispose();
            box.VisibleChanged+=(s,e)=>{if(!box.Visible&&!box.IsDisposed){ringVisible=false;ringFade.Stop();}};
            ringFade.Tick+=(s,e)=>{
                if(trace60.Count>1&&!box.IsDisposed)box.Invalidate(ImageArea());
                if(!ready||!host.showTouchRing||closed||!box.Visible||RingAge()>=fadeMs){
                    ringFade.Stop();ringVisible=false;trace60.Clear();box.Invalidate();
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
            if(!ringPressed)PickVisual();
            Trace60(ringPosition,down,area);
            ringPressed=down;ringVisible=true;
            if(!down)ringRelease=Environment.TickCount;
            if(!ringLast.IsEmpty)box.Invalidate(ringLast);
            var p=RingPixel(area,ringPosition);
            int pad=(int)(RingRadius(area)*2.8)+6;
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
            float fade=Math.Max(0,Math.Min(1,RingAge()/(float)fadeMs));
            if(host.touchProfile.VaryVisuals)fade=fade*fade*(3-2*fade);
            var position=RingPixel(area,ringPosition);
            float r=RingRadius(area)*visualScale*(.6f+Math.Min(100,Math.Max(0,host.touchProfile.Pressure))*.008f)*(1+.45f*fade);
            var circle=new RectangleF(position.X-r,position.Y-r,r*2,r*2);
            var g=e.Graphics;var state=g.Save();
            try{
                g.SetClip(area,CombineMode.Intersect);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if(trace60.Count>1&&host.touchProfile.Trail){
                    using(var pen=new Pen(Color.FromArgb((int)(186*visualAlpha*(1-fade)),160,140,255),3)){
                        pen.LineJoin=LineJoin.Round;g.DrawLines(pen,trace60.ConvertAll(x=>RingPixel(area,x)).ToArray());
                    }
                }
                using(var halo=new Pen(Color.FromArgb((int)(158*(1-fade)),8,10,26),4))
                using(var edge=new Pen(Color.FromArgb((int)(245*(1-fade)),255,255,255),2))
                using(var fill=new SolidBrush(Color.FromArgb((int)(91*visualAlpha*(1-fade)),135,109,255))){
                    g.FillEllipse(fill,circle);
                    g.DrawEllipse(halo,circle);g.DrawEllipse(edge,circle);
                }
            }finally{g.Restore(state);}
        }
        static void RingTests(Action<bool> check){
            var random=new Random(21);
            check(VisualFactor(random,false,3,8)==1f);
            for(int i=0;i<500;i++){
                float amount=Math.Abs(VisualFactor(random,true,3,8)-1);
                check(amount>=.0299f&&amount<=.0801f);
                check(VisualFactor(random,true,0,0)==1f);
            }
            var area=new Rectangle(13,17,321,617);
            check(RingPixel(area,PointF.Empty)==new Point(13,17));
            check(RingPixel(area,new PointF(.5f,.5f))==new Point(173,325));
            check(RingPixel(area,new PointF(1,1))==new Point(area.Right-1,area.Bottom-1));
        }
    }
}