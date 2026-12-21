using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Wall {
        // The group belongs to the user. Taking a temporary input lock must
        // not reset peer offsets, delays or a manual change of selection.
        internal bool sharedInstagramBusy;
        ScrollPositions BeginInstagramInput(Tile only){
            if(only!=null){only.P.ClearScroll();only.P.Release();return null;}
            sharedInstagramBusy=true;
            m.CancelTouches();
            return m.scrollPositions;
        }
        void EndInstagramInput(ScrollPositions session,bool separate){
            if(session!=null){
                sharedInstagramBusy=false;
                if(m.group.Checked&&m.scrollPositions==session)m.awaitingReels=separate;
            }
            if(!closing)UpdateInstagramTools();
        }
        async void InstagramAction(Tile only,int action){
            var hub=m.Studio();
            var targets=InstagramTargets(only);
            if(action<0||action>4)return;
            if(targets==null){
                Say("Skontroluj výber, dostupnosť a zvislú orientáciu iPhonov.");return;
            }
            var session=BeginInstagramInput(only);
            bool separate=true;
            try{
                var pending=Task.WhenAll(targets.Select(async t=>{
                    string id=t.D.Identity;
                    try{
                        await hub.EditorFor(id).InstagramQuick(action);return true;
                    }catch(OperationCanceledException){hub.StepStatus(id,action==4?"Doritos • zastavené":"Instagram • zastavené");}
                    catch(Exception e){hub.StepStatus(id,e.Message);Say(t.D.Name+" • "+e.Message);}
                    return false;
                }));
                UpdateInstagramTools();
                var results=await pending;
                // Keep Story media selection local, even on a matched group.
                separate=action==3||results.Any(v=>!v);
            }catch(Exception e){Say(e.Message);}
            finally{EndInstagramInput(session,separate);}
        }
    }
    partial class Chain {
        // Icon sizes and distance from the bottom scale with screen width in portrait.
        static double WhiteFraction(Bitmap b,double x,double y,double radius){
            int n=0,k=0,r=(int)(b.Width*radius);
            for(int i=-r;i<=r;i+=2)for(int j=-r;j<=r;j+=2){
                var c=b.GetPixel((int)(x*b.Width)+i,(int)(y*b.Height)+j);
                n++;if(c.R>174&&c.G>174&&c.B>174)k++;
            }
            return k/(double)n;
        }
        internal static bool ReelsBar(Bitmap b){
            if(!IgFrame(b))return false;
            double y=BarY(b);
            for(int i=0;i<4;i++){
                double f=WhiteFraction(b,.1+i*.2,y,.032);
                if(f<.065||f>.86||(i==1?f<=.36:f>.40))return false;
            }
            return true;
        }
        internal static PointF? IgTarget(Bitmap b,string want){
            if(!IgFrame(b)||b.Width<320)return null;
            if(want=="media"||want=="next")return PickerTarget(b,want=="next");
            double y=BarY(b);
            if(want=="menu"||want=="story"){
                var words=Reader.Scan(b).Lines.SelectMany(l=>l.Words).Select(t=>new{
                    s=PromptKey(t.Text),x=(t.BoundingRect.X+t.BoundingRect.Width*.5)/b.Width,
                    y=(t.BoundingRect.Y+t.BoundingRect.Height*.5)/b.Height}).ToArray();
                // Exclude menu icons from OCR. The Slovak accent in Vytvoriť can look like f.
                var title=words.Where(t=>(t.s=="create"||t.s=="vytvorit"||t.s=="vytvorif")&&Math.Abs(t.x-.5)<.1&&t.y>.16&&t.y<.72).ToArray();
                if(title.Length!=1)return null;
                int left=(int)(b.Width*.108),top=(int)((title[0].y+.023)*b.Height);
                var rect=new Rectangle(left,top,(int)(b.Width*.31),Math.Min(b.Height-top,(int)(b.Width*.7)));
                using(var labels=b.Clone(rect,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using(var enlarged=new Bitmap(labels,300,300*rect.Height/rect.Width)){
                    var extra=Reader.Scan(enlarged).Lines.SelectMany(l=>l.Words).Select(t=>new{
                        s=PromptKey(t.Text),x=(left+(t.BoundingRect.X+t.BoundingRect.Width*.5)*rect.Width/enlarged.Width)/b.Width,
                        y=(top+(t.BoundingRect.Y+t.BoundingRect.Height*.5)*rect.Height/enlarged.Height)/b.Height}).ToArray();
                    words=words.Concat(extra.Where(e=>!words.Any(w=>w.s==e.s&&Math.Abs(w.y-e.y)<.022))).ToArray();
                }
                var reel=words.Where(t=>t.s=="reel"&&t.x<.34&&t.y>.27&&t.y<.8).ToArray();
                if(reel.Length==1&&title[0].y<reel[0].y&&reel[0].y-title[0].y<.09
                    &&words.Any(t=>(t.s=="post"||t.s=="story"||t.s=="prispevok"||t.s=="pribeh")&&t.x<.35&&t.y>reel[0].y))
                    {
                    if(want=="menu")return new PointF((float)reel[0].x,(float)reel[0].y);
                    var stories=words.Where(t=>(t.s=="story"||t.s=="pribeh")&&t.x<.35&&t.y>reel[0].y&&t.y<.92).ToArray();
                    if(stories.Length==1)return new PointF((float)stories[0].x,(float)stories[0].y);
                }
                return null;
            }
            var fills=Enumerable.Range(0,5).Select(i=>WhiteFraction(b,.1+i*.2,y,.032)).ToArray();
            if(fills.Take(4).Any(f=>f<.07||f>.86)||fills[2]>.42||fills[3]>.42)return null;
            if(want=="watch"||want=="profile"){
                int idx=want=="watch"?1:4;
                return fills[idx]>.36&&(idx==1||fills[0]<.36&&fills[1]<.36)?PointF.Empty:new PointF(idx==1?.3f:.9f,(float)y);
            }
            if(want=="watching")return fills[1]>.36?(PointF?)PointF.Empty:null;
            if(want!="plus"&&want!="own")return null;
            var s=PromptKey(Reader.Scan(b).Text);
            if(!s.Contains("editprofile")&&!s.Contains("shareprofile")&&!s.Contains("yourdashboard")&&!s.Contains("upravitprofil")&&!s.Contains("zdielatprofil"))return null;
            if(want=="own")return PointF.Empty;
            // Home-button phones have a 20 pt status bar above the 44 pt toolbar.
            double py=(b.Height>2*b.Width?.185:42.0/(b.Width==414||b.Width==828||b.Width==1242?414:375))*b.Width/b.Height;
            if(WhiteFraction(b,.071,py,.008)>=.32&&WhiteFraction(b,.071,py,.03)>=.085)
                return new PointF(.071f,(float)py);
            return FindPlus(b);
        }
        // Match a bright cross with dark corners in the leading toolbar slot.
        internal static PointF? FindPlus(Bitmap b){
            int w=b.Width,step=Math.Max(1,w/500),arm=Math.Max(4,w/60);
            Func<int,int,bool> white=(x,y)=>{var c=b.GetPixel(x,y);return c.R>140&&c.G>140&&c.B>140;};
            for(int y=(int)(w*.083);y<w*.212;y+=step)
            for(int x=(int)(w*.035);x<w*.095;x+=step){
                if(!white(x,y))continue;
                int score=0;
                for(int d=-arm;d<=arm;d++){
                    if(white(x+d,y))score++;
                    if(white(x,y+d))score++;
                }
                if(score<.88*(4*arm+2))continue;
                if(white(x-arm,y-arm)||white(x+arm,y-arm)||white(x-arm,y+arm)||white(x+arm,y+arm))continue;
                return new PointF((float)x/w,(float)y/b.Height);
            }
            return null;
        }
        async Task<PointF> IgFind(string state,string error){
            for(int i=0;i<4;i++){
                Check();
                using(var b=await Fresh(phone)){
                    Check();
                    string reason=null;
                    var pt=await Task.Run(()=>IgFrame(b)&&(state=="media"||state=="next")
                        ?PickerTarget(b,state=="next",out reason):IgTarget(b,state));
                    if(!String.IsNullOrEmpty(reason))error=reason;
                    Check();
                    if(pt.HasValue)return pt.Value;
                }
                await Delay(250);
            }
            throw new IOException(error);
        }
        async Task IgStep(string state,string message,string fail){
            Note(message);await Identity();
            var pt=await IgFind(state,fail);
            if(!pt.IsEmpty)await IgTap(state,pt);
        }
        internal Task InstagramQuick(int action){
            if(!IgModel(meta.Model)||action<0||action>4||hub.running||hub.sending||Busy)
                throw new IOException("Tento príkaz nie je na iPhone dostupný.");
            return Work(async()=>{
                ResetFailure();
                if(action==4){
                    await Identity();
                    Note("Otváram Doritos Legacy…");
                    var page=await ReadPage();
                    if(!page.Doritos){
                        await Open("doritos");
                        for(int attempt=0;attempt<4;attempt++){
                            page=await ReadPage();
                            if(page.Doritos)break;
                            await Delay(400);
                        }
                    }
                    if(!page.Doritos||page.Has("Switch Container"))throw new IOException("Skontroluj otvorenú obrazovku Doritos Legacy.");
                    Note("Doritos Legacy • otvorené");
                    return;
                }
                await NavigateInstagram(action);
            });
        }
        readonly Random postPace=new Random(Guid.NewGuid().GetHashCode());
        async Task NavigateInstagram(int action){
                if(action>=2)await Delay(postPace.Next(450,1101));
                await ContinueInstagram();
                if(action==0)await RestoreReelsTab();
                await IgStep(action==0?"watch":"profile",action==0?"Otváram Reels":"Otváram profil","Otvor Instagram so spodnou lištou.");
                if(action<2){
                    await IgFind(action==0?"watching":"own","Over obrazovku Instagramu.");
                    Note(action==0?"Reels • pripravené":"Profil • pripravený");return;
                }
                await Delay(postPace.Next(1050,1801));
                await IgStep("plus","Otváram ponuku Create","Nevidím vlastný profil a tlačidlo +.");
                await Delay(postPace.Next(900,1601));
                if(action==3){
                    await IgStep("story","Vyberám Story","V ponuke Create nevidím Story alebo Príbeh.");
                    await Delay(950);
                    Note("Story • médium vyber ručne");return;
                }
                await IgStep("menu","Vyberám Reel","Chýba položka Reel v ponuke Create.");
                await Delay(postPace.Next(1300,2201));
                await IgStep("media","Vyberám najnovšie médium","Skontroluj album Recents a prístup k fotkám.");
                await Delay(postPace.Next(1000,1701));
                await IgStep("next","Overujem prvé Next","Skontroluj výber alebo editor. Ďalej neklikám.");
                Note("Prvé Next stlačené • pokračuj ručne");
        }
    }
}


