using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Collections.Generic;

partial class MultiBridge {
    partial class Chain {
        // Only a visible, five-tab navigation rail and a recognised search header.
        static bool ExploreHeader(Bitmap b){
            if(!IgFrame(b)||b.Width<320)return false;
            double y=BarY(b);
            for(int i=0;i<4;i++){
                double f=WhiteFraction(b,.1+.2*i,y,.032);
                if(f<.055||f>.78)return false;
            }
            using(var top=b.Clone(new Rectangle(0,0,(int)(b.Width*.8),(int)(b.Height*.135)),System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                return Reader.Scan(top).Lines.SelectMany(l=>l.Words).Any(w=>{
                    string s=Norm(w.Text);
                    var box=w.BoundingRect;
                    return (s=="search"||s=="hľadať"||s=="vyhľadať")&&box.X<b.Width*.25&&box.Y>b.Height*.025;
                });
            }
        }
        // Require a compact white icon beside the view count, not a duration or subtitle.
        static bool ViewGlyph(Bitmap b,double x,double y){
            double f=WhiteFraction(b,x,y,.016);
            if(f<.055||f>.77)return false;
            int lit=0;
            for(int i=-3;i<=3;i++){
                var c=b.GetPixel((int)(b.Width*(x+i*.003)),(int)(y*b.Height));
                if(Math.Min(c.R,Math.Min(c.G,c.B))>165)lit++;
            }
            return lit>0;
        }
        internal static PointF? ExploreGrid(Bitmap b,bool confirmed=false){
            if(!IgFrame(b)||b.Width<320)return null;
            if(b.Width<900){
                using(var larger=new Bitmap(b,1128,(int)Math.Round(1128.0*b.Height/b.Width)))return ExploreGrid(larger,confirmed);
            }
            if(!confirmed&&!ExploreHeader(b))return null;
            if(confirmed){

                var nav=BarY(b);
                for(int i=0;i<4;i++)if(WhiteFraction(b,.1+i*.2,nav,.032)<.05)return null;
                if(ReelsBar(b))return null;
            }
            var options=new List<PointF>();
            double w=b.Width,h=b.Height;
            for(int k=0;k<3;k++){
                var rect=new Rectangle(k*b.Width/3,(int)(h*.21),b.Width/3,(int)(h*.675));
                using(var col=b.Clone(rect,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                    foreach(var word in Reader.Scan(col).Lines.SelectMany(l=>l.Words)){
                        if(!Regex.IsMatch(word.Text,@"^[0-9]+([.,][0-9]+)?[KkMm]$"))continue;
                        var r=word.BoundingRect;
                        if(r.X/w<.031||r.X/w>.095||r.Height/w>.05)continue;
                        double y=(rect.Y+r.Y+r.Height*.5)/h;
                        if(y<.19+.35*w/h||y>.875)continue;
                        if(!ViewGlyph(b,(k/3.0)+.034,y))continue;
                        options.Add(new PointF((float)((k+.5)/3),(float)(y-.18*w/h)));
                    }
                }
            }
            if(options.Count==0)return null;
            return options.OrderBy(p=>Math.Abs(p.Y-.48)+Math.Abs(p.X-.5)*.24).First();
        }
        static bool ExploreTop(Bitmap b){
            if(!IgFrame(b)||b.Width<320)return false;
            double cy=(b.Height>2*b.Width?.184:.120)*b.Width/b.Height;
            double a=WhiteFraction(b,.078,cy,.032);
            if(a<.045||a>.9)return false;
            // A back chevron paired with the vertical action rail.
            int match=0;
            for(int i=-6;i<=6;i++){
                int x=(int)((.064+.0035*Math.Abs(i))*b.Width),y=(int)(cy*b.Height+.0035*i*b.Width);
                for(int d=-3;d<=3;d++){
                    var px=b.GetPixel(x+d,y);
                    if(Math.Min(px.R,Math.Min(px.G,px.B))>165){match++;break;}
                }
            }
            return match>=8;
        }
        // Check a repeated vertical stack of action glyphs at phone-width spacing.
        // Never send a touch to that stack.
        internal static bool ExploreVideo(Bitmap b){
            if(!IgFrame(b)||b.Width<320)return false;
            if(ReelsBar(b)&&InstagramMouseBar(b))return true;
            double unit=(double)b.Width/b.Height;
            bool controls=ExploreTop(b);
            if(controls){
                if(ExploreGrid(b,true).HasValue)return false;
                double shift=b.Height>2*b.Width?.164:.192;
                for(double y=.33;y<.64;y+=.007){
                    int n=0;
                    for(int i=0;i<4;i++){
                        double f=WhiteFraction(b,.919,y+i*shift*unit,.032);
                        if(f>.065&&f<.98)n++;
                    }
                    if(n>=3)return true;
                }
            }
            for(double y=.40;y<.67;y+=.009){
                int hits=0;
                for(int i=0;i<4;i++){
                    double cy=y+.164*i*unit;
                    if(cy>.855)break;
                    double f=WhiteFraction(b,.919,cy,.032);
                    if(f>.105&&f<.53&&WhiteFraction(b,.919,cy+.046*unit,.010)<.10)hits++;
                }
                if(hits>=3){
                    double bar=BarY(b);
                    bool rail=WhiteFraction(b,.7,bar,.032)>.08&&WhiteFraction(b,.5,bar,.032)>.075&&WhiteFraction(b,.1,bar,.032)>.065;
                    double top=(b.Height/(double)b.Width>2?.184:.11)*unit;
                    bool back=WhiteFraction(b,.061,top,.033)>.055;
                    if(!rail&&(!back||!controls))continue;
                    // Search results still contain the magnifier and dense, bright thumbnails.
                    // Exclude the grid even if thumbnails happen to resemble action buttons.
                    if(rail&&(ExploreHeader(b)||ExploreGrid(b,true).HasValue))return false;
                    return true;
                }
            }
            return false;
        }
        async Task RestoreReelsTab(){
            using(var initial=await Fresh(phone)){
                Check();
                if(ReelsBar(initial))return;
                if(InstagramMouseBar(initial)&&!await Task.Run(()=>ExploreGrid(initial,true).HasValue))return;
                if(!await Task.Run(()=>ExploreGrid(initial,true).HasValue)&&ExploreTop(initial)&&await Task.Run(()=>ExploreVideo(initial))){
                    await Identity();
                    using(var same=await Fresh(phone)){
                        if(!ExploreTop(same)||!await Task.Run(()=>ExploreVideo(same)))return;
                        await Tap(.078f,(float)((same.Height>2*same.Width?.184:.120)*same.Width/same.Height));
                    }
                }
            }
            using(var grid=await Fresh(phone)){
                if(await Task.Run(()=>ExploreGrid(grid,true).HasValue||ExploreHeader(grid))){
                    Check();await Tap(.3f,(float)BarY(grid));
                }
            }
        }
        internal async Task<bool> ExploreReel(){
            await Identity();
            double y;
            using(var b=await Fresh(phone)){
                Check();
                if(!ReelsBar(b)||!InstagramMouseBar(b))return false;
                y=BarY(b);
            }
            if(exploreExpired!=null&&exploreExpired())return false;
            await Tap(.7f,(float)y);
            bool grid=false;
            for(int i=0;i<3&&!grid;i++){
                using(var b=await Fresh(phone))grid=await Task.Run(()=>ExploreHeader(b)||ExploreGrid(b,true).HasValue);
                Check();if(!grid)await Delay(330);
            }
            if(!grid||exploreExpired!=null&&exploreExpired())return false;
            await Drag(.49f,.65f,.49f,.46f);
            await Delay(400);
            PointF? previous=null;
            for(int i=0;i<6;i++){
                PointF? pt;
                using(var b=await Fresh(phone))pt=await Task.Run(()=>ExploreGrid(b,true));
                Check();
                if(exploreExpired!=null&&exploreExpired())return false;
                if(pt.HasValue&&previous.HasValue&&Math.Abs(previous.Value.X-pt.Value.X)<.01&&Math.Abs(previous.Value.Y-pt.Value.Y)<.012){
                    await Tap(pt.Value.X,pt.Value.Y);
                    int valid=0;
                    for(int j=0;j<5;j++){
                        using(var b=await Fresh(phone))valid=await Task.Run(()=>ExploreVideo(b))?valid+1:0;
                        Check();
                        if(valid>=2)return true;
                        await Delay(250);
                    }
                    return false;
                }
                previous=pt;
                await Delay(220);
            }
            return false;
        }
        internal static void ExploreTests(){
            using(var b=new Bitmap(390,844)){
                if(ExploreGrid(b).HasValue||ExploreVideo(b))throw new Exception("Empty Explore frame");
            }
        }
    }
}
