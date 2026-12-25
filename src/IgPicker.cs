using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;

partial class MultiBridge {
    partial class Chain {
        static bool NextLabel(string key){return key=="next"||key=="dalej"||key=="balej"||key=="oalej";}
        internal static PointF? PickerTarget(Bitmap b,bool next){
            string reason;return PickerTarget(b,next,out reason);
        }

        // All dimensions come from the current frame. The Recents bar can
        // move when the Edits promo or the templates shortcut is dismissed.
        internal static PointF? PickerTarget(Bitmap b,bool next,out string reason){
            RectangleF ignored;return PickerTarget(b,next,out reason,out ignored);
        }
        internal static PointF? PickerTarget(Bitmap b,bool next,out string reason,out RectangleF region,bool requireVideo=false){
            region=RectangleF.Empty;
            reason="Skontroluj výber médií pre nový Reel.";
            if(b==null||b.Width<320||b.Height<b.Width*1.6)return null;
            int w=b.Width,h=b.Height;
            var words=Reader.Scan(b).Lines.SelectMany(l=>l.Words).Select(t=>new {
                key=PromptKey(t.Text),x=(t.BoundingRect.X+t.BoundingRect.Width*.5)/w,
                y=(t.BoundingRect.Y+t.BoundingRect.Height*.5)/h
            }).ToArray();
            // On busy grids Windows OCR can return no lines for the full frame.
            if(h<2*w||words.Length==0||!words.Any(t=>t.x<.25&&t.y>.13&&(t.key=="recents"||t.key=="recent"||t.key=="nedavne"||t.key=="posledne"))){
                foreach(var area in new[]{new Rectangle(0,0,w,(int)(h*.26)),new Rectangle(0,(int)(h*.86),w,(int)(h*.14))}){
                    using(var band=b.Clone(area,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                        var more=Reader.Scan(band).Lines.SelectMany(l=>l.Words).Select(t=>new {
                            key=PromptKey(t.Text),x=(t.BoundingRect.X+t.BoundingRect.Width*.5)/w,
                            y=(area.Y+t.BoundingRect.Y+t.BoundingRect.Height*.5)/h
                        }).ToArray();
                        words=words.Concat(more.Where(e=>!words.Any(t=>t.key==e.key&&Math.Abs(t.y-e.y)<.02))).ToArray();
                    }
                }
            }
            var middle=String.Concat(words.Where(t=>t.x>.1&&t.x<.9&&t.y>.32&&t.y<.72).Select(t=>t.key));
            if(middle.Contains("continueediting")||middle.Contains("startnewvideo")||middle.Contains("pokracovatvuprav")||middle.Contains("zacatnovevideo")){
                reason="Instagram ponúka rozpracovaný Reel. Vyber možnosť ručne.";return null;
            }
            var header=String.Concat(words.Where(t=>t.x>.27&&t.x<.73&&t.y>(h>2*w?.055:.035)&&t.y<.14).Select(t=>t.key));
            if(!header.Contains("newreel")&&!header.Contains("novyreel")&&!header.Contains("novgreel")){
                reason="Nevidím nadpis New reel.";return null;
            }
            var bars=words.Where(t=>t.x<.25&&t.y>.13&&t.y<.65&&
                (t.key=="recents"||t.key=="recent"||t.key=="nedavne"||t.key=="posledne")).ToArray();
            if(bars.Length==0){reason="Nevidím album Recents. Skontroluj povolenie prístupu k fotkám.";return null;}
            var bar=bars.OrderBy(t=>t.y).First();
            double yBar=bar.y*h;
            // The camera is a neutral dark tile, at the left of the first row.
            // Find its flat background then check the brighter camera glyph.
            int top=-1,bg=0;
            for(int y=(int)(yBar+.025*w);y<yBar+.125*w&&y<h;++y){
                var c=b.GetPixel(w/6,y);
                if(c.R<16||c.R>70||Math.Abs(c.R-c.B)>10||Math.Abs(c.G-c.B)>10)continue;
                int near=0;
                for(int j=1;j<=9;j++){
                    var px=b.GetPixel(w*j/30,y);
                    if(Math.Abs(px.R-c.R)<7&&Math.Abs(px.G-c.G)<7&&Math.Abs(px.B-c.B)<7)near++;
                }
                if(near>=8){top=y;bg=b.GetPixel(w/6,y+w/50).R;break;}
            }
            reason="Neviem potvrdiť polohu fotoaparátu v prvom riadku.";
            if(top<0||top+.32*w>h*.87)return null;
            int flat=0,all=0,glyph=0;
            for(int i=1;i<=29;i++)for(int j=1;j<=28;j++){
                double x=i*.011,y=j*.013;
                var c=b.GetPixel((int)(w*x),top+(int)(w*y));
                if(x>.11&&x<.219&&y>.115&&y<.354){
                    if(c.R>bg+22&&Math.Abs(c.R-c.B)<16&&Math.Abs(c.G-c.B)<16)glyph++;
                }else{
                    all++;if(Math.Abs(c.R-bg)<10&&Math.Abs(c.G-bg)<10&&Math.Abs(c.B-bg)<10)flat++;
                }
            }
            if(flat<all*.91||glyph<5||glyph>115)return null;
            bool cancel=words.Any(t=>Math.Abs(t.y*h-yBar)<.046*w&&t.x>.66&&(t.key=="cancel"||t.key=="zrusit"||t.key=="zrtßit"||t.key=="zrusif"||t.key=="zruoit"||t.key=="zruoif"));
            double bottom=h>2*w?.964:.99;
            bool hasNext=words.Any(t=>t.x>.76&&t.y>.84&&t.y<bottom&&NextLabel(t.key));
            if(!next){
                // Multi-select may be on by default even though no media is selected.
                var footer=String.Concat(words.Where(t=>t.x>.26&&t.x<.74&&t.y>.89).Select(t=>t.key));
                bool emptyFooter=footer.Contains("reel")||footer.Contains("filmovepasy");
                if(hasNext||!emptyFooter&&cancel){
                    reason="Výber už prebieha. Skontroluj médiá ručne.";return null;
                }
                // First media tile, not the camera or the next tile. Find the
                // camera row's bottom edge on the current screen before
                // extending the touch vertically. Keep away from selection badge.
                int lastFlat=top+(int)(w*.32),miss=0;
                for(int yy=lastFlat;yy<Math.Min(h*.85,top+w*.76);yy+=Math.Max(1,w/260)){
                    int same=0;
                    foreach(double xx in new[]{.035,.075,.105,.23,.26,.29}){
                        var c=b.GetPixel((int)(w*xx),yy);
                        if(Math.Abs(c.R-bg)<12&&Math.Abs(c.G-bg)<12&&Math.Abs(c.B-bg)<12)same++;
                    }
                    if(same>=5){lastFlat=yy;miss=0;}else if(++miss>=3)break;
                }
                if(requireVideo){
                    // Duration belongs to the newest media cell, not a neighbour.
                    // Fail closed whenever it cannot be identified as a video.
                    var tileBounds=new Rectangle((int)(w*.34),top,(int)(w*.33),Math.Max(1,lastFlat-top));
                    using(var tile=b.Clone(tileBounds,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using(var enlarged=new Bitmap(tile,900,Math.Max(1,(int)(900.0*tile.Height/tile.Width)))){
                        string raw=Reader.Scan(enlarged).Text;
                        if(!System.Text.RegularExpressions.Regex.IsMatch(raw,@"(?<!\d)\d{1,2}:\d{2}(?!\d)")){
                            reason="Reel: v prvej polozke sa nepotvrdila dlzka videa. Fotku nevyberam.";return null;
                        }
                    }
                }
                region=RectangleF.FromLTRB(.38f,(float)((top+w*.065)/h),.625f,(float)((lastFlat-w*.045)/h));
                reason="";return new PointF(.50f,(float)((top+w*.18)/h));
            }
            // Only the first picker Next. Reject Share, the editor, an
            // unrelated selected cell, or an unconfirmed selection.
            reason="Skontroluj označenie najnovšieho média v Recents.";
            if(!cancel||words.Any(t=>t.x>.72&&t.y>.83&&(t.key=="share"||t.key=="zdielat")))return null;
            int white=0;
            for(int x=-5;x<=5;x++)for(int y=-5;y<=5;y++){
                var c=b.GetPixel((int)(w*(.619+x*.004)),top+(int)(w*(.046+y*.004)));
                if(c.R>216&&c.G>216&&c.B>216)white++;
            }
            if(white<75)return null;
            var targets=words.Where(t=>t.x>.76&&t.y>.84&&t.y<bottom&&NextLabel(t.key)).ToArray();
            reason="Neviem overiť modré tlačidlo Next.";
            if(targets.Length>1&&targets.Any(t=>Math.Abs(t.y-targets[0].y)>.03))return null;
            var hit=targets.FirstOrDefault();
            if(hit==null){
                // High DPI OCR may miss small lettering on a blue button.
                double start=h>2*w?.84:.88;
                var crop=new Rectangle((int)(w*.77),(int)(h*start),(int)(w*.22),(int)(h*(bottom-start)));
                using(var cut=b.Clone(crop,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                foreach(int scale in new[]{180,125,160,230})
                using(var scaled=new Bitmap(cut,scale,(int)(scale*(double)cut.Height/cut.Width))){
                    var retry=Reader.Scan(scaled).Lines.SelectMany(l=>l.Words)
                        .Where(t=>NextLabel(PromptKey(t.Text))).ToArray();
                    if(retry.Length!=1)continue;
                    var r=retry[0].BoundingRect;
                    hit=new {key="next",x=(crop.X+(r.X+r.Width*.5)*crop.Width/scaled.Width)/w,
                                y=(crop.Y+(r.Y+r.Height*.5)*crop.Height/scaled.Height)/h};break;
                }
            }
            if(hit==null)return null;
            int blue=0;
            for(int x=-8;x<=8;x++)for(int y=-4;y<=4;y++){
                var c=b.GetPixel((int)Math.Min(w-1,w*(hit.x+x*.006)),(int)(h*hit.y+y*.007*w));
                if(c.B>168&&c.B>c.R+60&&c.B>c.G+45)blue++;
            }
            if(blue<72)return null;
            var point=new PointF((float)hit.x,(float)hit.y);
            var bounds=FindBlueBounds(b);
            region=bounds.HasValue&&bounds.Value.Contains(point)?PostTapRegions.Inset(bounds.Value,.18f,.24f):
                PostTapRegions.Around(point,.023f,(float)(.018*w/h));
            reason="";return point;
        }
    }
}



