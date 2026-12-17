using System;
using System.Drawing;

partial class MultiBridge {
    // One instance per clip. Caller validates the Reels tab before sampling.
    // The marker is optional. No duration is inferred from frame rate or content.
    internal sealed class ReelTimeline {
        int row, width, height, samples;
        double first, last, start, time;

        static int Neutral(Bitmap b,int x,int y){
            Color c=b.GetPixel(x,y);
            if(Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))>22)return -1;
            return (c.R+c.G+c.B)/3;
        }

        // A single, narrow, near-neutral track anchored at the left edge.
        static int Marker(Bitmap b,int y){
            int w=b.Width, margin=Math.Max(2,w/140), left=Neutral(b,margin,y);
            if(left<155)return -1;
            int right=Neutral(b,w-margin-1,y);
            if(right<0||left-right<75||right>145)return -1;
            int x=margin;
            for(;x<w-margin;x++){
                int level=Neutral(b,x,y);
                if(level<0||Math.Abs(level-left)>30)break;
            }
            if(x<margin+2||x>w-margin-3)return -1;
            for(int j=x+Math.Max(2,w/300);j<w-margin;j+=Math.Max(1,w/180)){
                int level=Neutral(b,j,y);
                if(level<0||Math.Abs(level-right)>25)return -1;
            }
            int pad=Math.Max(3,w/100);
            int above=0;
            for(int i=1;i<=8;i++){
                int px=margin+(x-margin)*i/9;
                int below=Neutral(b,px,y+pad);
                if(below<0||below>64)return -1;
                if(Neutral(b,px,y-pad)<left-32)above++;
            }
            return above>=6?x:-1;
        }

        double? Reset(){samples=0;return null;}

        internal double? Read(Bitmap frame,double secondsSinceStart){
            double t=secondsSinceStart;
            if(frame==null||frame.Width<180||!Chain.IgFrame(frame)||
               t<0||Double.IsNaN(t)||Double.IsInfinity(t))return Reset();
            int w=frame.Width,h=frame.Height, candidate=-1, at=-1;
            double bar=h>2*w?.219:.13;
            for(int y=h-(int)((bar+.014)*w);y<=h-(int)((bar-.015)*w);y++){
                int x=Marker(frame,y);
                if(x<0)continue;
                if(candidate>=0){
                    if(Math.Abs(candidate-x)>Math.Max(2,w/250)||y-at>Math.Max(2,w/120))return Reset();
                }else{candidate=x;at=y;}
            }
            if(candidate<0)return Reset();
            double pos=candidate/(double)w;
            if(samples==0){
                if(pos>.20)return null;
                width=w;height=h;row=at;first=last=pos;start=time=t;samples=1;
                return null;
            }
            if(width!=w||height!=h||Math.Abs(at-row)>1||t<=time||t-time>3||pos<last)return Reset();
            if(pos==last)return null;
            double dt=t-time,step=pos-last,tolerance=2.5/w;
            if(step>.45*dt+tolerance)return Reset();
            if(samples>=2){
                double expected=dt*(last-first)/(time-start);
                if(Math.Abs(step-expected)>expected*.50+tolerance)return Reset();
            }
            last=pos;time=t;samples++;
            if(samples<3||t-start<.45||pos-first<3.0/w)return null;
            return pos;
        }

        internal static void Tests(){
            foreach(int w in new[]{240,390,960,1172}){
                int h=(int)Math.Round(w*2.164),y=h-(int)(w*.217);
                using(var b=new Bitmap(w,h)){
                    Action<double,int> paint=(fraction,thickness)=>{
                        using(var g=Graphics.FromImage(b)){
                            g.Clear(Color.Black);
                            g.FillRectangle(Brushes.DimGray,0,y,w,thickness);
                            g.FillRectangle(Brushes.White,0,y,(int)(w*fraction),thickness);
                        }
                    };
                    var line=new ReelTimeline();
                    Action<bool> check=ok=>{if(!ok)throw new Exception("Reel timeline "+w);};
                    paint(.04,1);check(!line.Read(b,.5).HasValue);
                    paint(.08,1);check(!line.Read(b,1).HasValue);
                    paint(.12,1);check(Math.Abs((line.Read(b,1.5)??-1)-.12)<.005);
                    check(!line.Read(b,2).HasValue);
                    paint(.01,1);check(!line.Read(b,2.5).HasValue);
                    paint(.06,1);check(!line.Read(b,3).HasValue);
                    paint(.09,1);check(!line.Read(b,3.5).HasValue);
                    paint(.42,1);check(!line.Read(b,4).HasValue);
                    for(int i=1;i<=5;i++){
                        paint(.03*i,w/35);check(!line.Read(b,4+i*.5).HasValue);
                    }
                    check(!line.Read(null,8).HasValue);
                }
            }
        }
    }
}
