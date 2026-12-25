using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Chain {
        internal static bool IgFrame(Bitmap b){
            if(b==null||b.Width<180)return false;
            double aspect=(double)b.Height/b.Width;
            return Math.Abs(aspect-2.164)<.035||Math.Abs(aspect-16.0/9)<.035;
        }
        // 12 Pro has a 34pt home indicator inset. Home-button models have none.
        internal static double BarY(Bitmap b){
            return 1-((double)b.Height/b.Width>2?.153:24.5/390.0)*b.Width/b.Height;
        }
        static bool BlueContinue(Color c){
            return c.B>145&&c.G>55&&c.R<76&&c.B-c.G>50&&c.G-c.R>25;
        }
        // Windows OCR may omit Slovak diacritics (or split the last letter).
        static string PromptKey(string text){
            return Norm(text.Normalize(System.Text.NormalizationForm.FormD));
        }
        // A non-Slovak Windows OCR model sometimes reads the accented c as d/e
        // and z as i. Only tolerate those substitutions inside these fixed labels.
        static bool ContinueButton(string s){
            return s=="continue"||Regex.IsMatch(s,@"^pokra[cdeo]ova[tf]$");
        }
        static bool PromptLabels(string button,string below,string footer){
            if(button=="continue")return below.Contains("useanotherprofile")&&footer.Contains("createnewaccount");
            return ContinueButton(button)&&Regex.IsMatch(below,@"pou[zi]i[tf]in[yg]?profil")&&
                Regex.IsMatch(footer,@"vytvori[tf]nov[yg][ui][cdeo]et");
        }
        internal static PointF? ContinueTarget(Bitmap b){
            if(!IgFrame(b)||b.Width<320)return null;
            int w=b.Width,h=b.Height;
            if(w<720){
                using(var scaled=new Bitmap(b,960,(int)Math.Round(960.0*h/w)))return ContinueTarget(scaled);
            }
            // Avoid OCR during normal tab transitions or when a dialog is unrelated.
            int row=-1;
            for(int y=(int)(.39*h);y<.83*h;y+=Math.Max(1,w/90)){
                if(BlueContinue(b.GetPixel(w/6,y))&&BlueContinue(b.GetPixel(5*w/6,y))){row=y;break;}
            }
            if(row<0)return null;
            var words=Reader.Scan(b).Lines.SelectMany(l=>l.Words).Select(t=>new{
                key=PromptKey(t.Text),x=(t.BoundingRect.X+t.BoundingRect.Width*.5)/w,
                y=(t.BoundingRect.Y+t.BoundingRect.Height*.5)/h
            }).ToArray();
            var hit=words.Where(t=>ContinueButton(t.key)&&Math.Abs(t.x-.5)<.055&&t.y>.39&&t.y<.83).ToArray();
            if(hit.Length>1)return null;
            var center=hit.FirstOrDefault();
            if(center==null){
                // Small text on a saturated button may be dropped by full-frame OCR.
                // Inspect only the center strip; still require both secondary labels.
                int a=row,z=row;
                while(a>0&&BlueContinue(b.GetPixel(w/6,a-1)))a--;
                while(z+1<h&&BlueContinue(b.GetPixel(w/6,z+1)))z++;
                if(z-a<.065*w||z-a>.175*w)return null;
                using(var part=b.Clone(new Rectangle((int)(w*.27),a,(int)(w*.46),z-a+1),System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using(var scaled=new Bitmap(part,450,450*part.Height/part.Width)){
                    string label=PromptKey(Reader.Scan(scaled).Text);
                    if(!ContinueButton(label))return null;
                    center=new {key=label,x=.5,y=(a+z)*.5/h};
                }
            }
            string below=String.Concat(words.Where(t=>t.x>.18&&t.x<.82&&t.y>center.y+.016&&t.y<center.y+.115).Select(t=>t.key));
            string footer=String.Concat(words.Where(t=>t.x>.18&&t.x<.82&&t.y>center.y+.12&&t.y<.98).Select(t=>t.key));
            if(!PromptLabels(center.key,below,footer))return null;
            int cy=(int)(center.y*h),top=cy,bottom=cy;
            while(top>0&&BlueContinue(b.GetPixel(w/6,top-1)))top--;
            while(bottom+1<h&&BlueContinue(b.GetPixel(w/6,bottom+1)))bottom++;
            if(bottom-top<.065*w||bottom-top>.175*w||Math.Abs((bottom+top)*.5-cy)>.02*w)return null;
            for(int i=1;i<=9;i++){
                if(i==4||i==5||i==6)continue;
                if(!BlueContinue(b.GetPixel(w*i/10,cy)))return null;
            }
            return new PointF(.5f,(top+bottom)*.5f/h);
        }
        internal async Task ContinueInstagram(bool varyReel=false){
            if(!IgModel(meta.Model))return;
            Check();
            for(int i=0;i<3;i++){
                using(var b=await Fresh(phone)){
                    Check();
                    if(InstagramMouseBar(b))return;
                    var first=await Task.Run(()=>ContinueTarget(b));
                    Check();
                    if(first.HasValue){
                        await Identity();
                        using(var fresh=await Fresh(phone)){
                            var second=await Task.Run(()=>ContinueTarget(fresh));
                            Check();
                            if(!second.HasValue||Math.Abs(first.Value.Y-second.Value.Y)>.005)
                                throw new IOException("Obrazovka Instagramu sa zmenila. Skontroluj profil.");
                            Note("Instagram • Pokračovať");
                            if(varyReel)await PostRegionTap("continue",second.Value,PostTapRegions.Around(second.Value,.28f,.019f*fresh.Width/fresh.Height),1250);
                            else await Tap(.5f,second.Value.Y,1,1250);
                            for(int j=0;j<20;j++){
                                Check();
                                using(var current=await Fresh(phone)){
                                    if(InstagramMouseBar(current))return;
                                }
                                await Delay(500);
                            }
                            throw new IOException("Instagram sa po potvrdení nenačítal. Skontroluj pripojenie a prihlásenie v telefóne.");
                        }
                    }
                }
                if(i<2)await Delay(260);
            }
        }
        internal static void Instagram56Tests(){
            if(!PromptLabels(PromptKey("Pokračovať"),PromptKey("Použiť iný profil"),PromptKey("Vytvoriť nový účet"))||
                !PromptLabels("pokracovat","pouzitinyprofil","vytvoritnovyucet")||
                !PromptLabels("pokraoovaf","pouiifinprofil","vytvorifnovguoet")||
                !PromptLabels("continue","useanotherprofile","createnewaccount")||
                PromptLabels("pokracovat","pouzitinyprofil","")||
                PromptLabels("pokracovat","useanotherprofile","createnewaccount"))
                throw new Exception("Instagram continuation labels");
            foreach(var size in new[]{new Size(752,1338),new Size(1244,2212),new Size(1172,2536)}){
                using(var b=new Bitmap(size.Width,size.Height)){
                    if(!IgFrame(b)||ContinueTarget(b).HasValue)throw new Exception("IG aspect");
                    int y=(int)(b.Height*BarY(b)),r=(int)(b.Width*.032);
                    using(var g=Graphics.FromImage(b)){
                        g.Clear(Color.Black);
                        for(int i=0;i<5;i++){
                            int x=(int)(b.Width*(.1+.2*i));
                            g.FillEllipse(Brushes.White,x-r,y-r,2*r,2*r);
                            if(i!=1)g.FillEllipse(Brushes.Black,x-r+4,y-r+4,2*r-8,2*r-8);
                        }
                    }
                    var target=IgTarget(b,"profile");
                    if(!ReelsBar(b)||!target.HasValue||Math.Abs(target.Value.X-.9)>.001||
                        Math.Abs(target.Value.Y*b.Height-y)>1)throw new Exception("IG bottom tabs");
                    var home=IgTarget(b,"feed");
                    if(!home.HasValue||Math.Abs(home.Value.X-.1f)>.001||IgTarget(b,"feeding").HasValue)throw new Exception("Feed navigation");
                    using(var g=Graphics.FromImage(b)){
                        g.Clear(Color.Black);
                        for(int i=0;i<5;i++){
                            int x=(int)(b.Width*(.1+.2*i));
                            g.FillEllipse(Brushes.White,x-r,y-r,2*r,2*r);
                            if(i!=0)g.FillEllipse(Brushes.Black,x-r+4,y-r+4,2*r-8,2*r-8);
                        }
                    }
                    if(!IgTarget(b,"feeding").HasValue||IgTarget(b,"watching").HasValue||!IgTarget(b,"feed").Value.IsEmpty)throw new Exception("Home verification");
                }
            }
        }
    }
}

