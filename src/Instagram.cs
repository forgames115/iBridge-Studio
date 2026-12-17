using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Wall {
        async void InstagramAction(Tile only,int action){
            var hub=m.Studio();
            if(hub.Busy||checking||loading||closing||m.group.Checked!=(only==null))return;
            bool shared=only==null;
            var targets=tiles.Values.Where(t=>shared?t.Selected.IsChecked==true&&!t.Pos.Hidden:t==only).ToArray();
            if(action<0||action>2||shared&&action==2)return;
            if(targets.Length<(shared?2:1)||targets.Any(t=>!IgModel(t.D.Model)||t.P==null||!t.P.ready||
                t.P.IsDisposed||t.P.id!=t.D.Id||!OnScreen(t.P)||t.P.navigating||t.P.h<=t.P.w||
                shared&&!m.list.CheckedItems.Contains(t.D.Id))||
                shared&&targets.Length!=m.list.CheckedItems.Count){
                Say("Skontroluj výber, spojenie a zvislú orientáciu iPhonov.");return;
            }
            try{
                m.CancelTouches();
                m.group.Checked=false;
                var results=await Task.WhenAll(targets.Select(async t=>{
                    string id=t.D.Identity;
                    try{
                        await hub.EditorFor(id).InstagramQuick(action);return true;
                    }catch(OperationCanceledException){hub.StepStatus(id,"Instagram • zastavené");}
                    catch(Exception e){hub.StepStatus(id,e.Message);Say(t.D.Name+" • "+e.Message);}
                    return false;
                }));
                if(shared&&!closing&&results.All(v=>v)&&!hub.Busy&&targets.Length==m.list.CheckedItems.Count&&
                    targets.All(t=>t.Selected.IsChecked==true&&t.P.ready&&OnScreen(t.P)&&m.list.CheckedItems.Contains(t.D.Id)))
                    m.group.Checked=true;
            }catch(Exception e){Say(e.Message);}
            finally{if(!closing)UpdateInstagramTools();}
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
            if(want=="menu"){
                var words=Reader.Scan(b).Lines.SelectMany(l=>l.Words).Select(t=>new{
                    s=Norm(t.Text),x=(t.BoundingRect.X+t.BoundingRect.Width*.5)/b.Width,
                    y=(t.BoundingRect.Y+t.BoundingRect.Height*.5)/b.Height}).ToArray();
                var reel=words.Where(t=>t.s=="reel"&&t.x<.34&&t.y>.27&&t.y<.8).ToArray();
                if(reel.Length==1&&words.Any(t=>t.s=="create"&&Math.Abs(t.x-.5)<.1&&t.y<reel[0].y&&reel[0].y-t.y<.09)
                    &&words.Any(t=>(t.s=="post"||t.s=="story")&&t.x<.35&&t.y>reel[0].y))
                    return new PointF((float)reel[0].x,(float)reel[0].y);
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
            var s=Norm(Reader.Scan(b).Text);
            if(!s.Contains("editprofile")&&!s.Contains("shareprofile")&&!s.Contains("yourdashboard"))return null;
            if(want=="own")return PointF.Empty;
            double py=.185*b.Width/b.Height;
            if(WhiteFraction(b,.071,py,.008)<.32||WhiteFraction(b,.071,py,.03)<.085)return null;
            return new PointF(.071f,(float)py);
        }
        async Task<PointF> IgFind(string state,string error){
            for(int i=0;i<4;i++){
                Check();
                using(var b=await Fresh(phone)){
                    Check();
                    var pt=await Task.Run(()=>IgTarget(b,state));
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
            if(!IgModel(meta.Model)||action<0||action>2||action==2&&meta.Model!="iPhone13,3"||hub.running||hub.sending||Busy)
                throw new IOException("Tento príkaz nie je na iPhone dostupný.");
            return Work(async()=>{
                ResetFailure();
                await ContinueInstagram();
                if(action==0)await RestoreReelsTab();
                await IgStep(action==0?"watch":"profile",action==0?"Otváram Reels":"Otváram profil","Otvor Instagram so spodnou lištou.");
                if(action<2){
                    await IgFind(action==0?"watching":"own","Over obrazovku Instagramu.");
                    Note(action==0?"Reels • pripravené":"Profil • pripravený");return;
                }
                await IgStep("plus","Otváram ponuku Create","Nevidím vlastný profil a tlačidlo +.");
                await IgStep("menu","Vyberám Reel","Chýba položka Reel v ponuke Create.");
                await IgStep("media","Vyberám najnovšie médium","Skontroluj album Recents a prístup k fotkám.");
                await IgStep("next","Overujem prvé Next","Skontroluj výber alebo editor. Ďalej neklikám.");
                Note("Prvé Next stlačené • pokračuj ručne");
            });
        }
    }
}
