using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Chain {
        internal bool ReelsConfirmed {get; private set;}
        // A signature is 25 x 25 luminance samples, spaced in units of display width.
        // Old signatures remain usable if only the VNC frame resolution changes.
        sealed class Rail {
            public int W,H,Start;
            public byte[] Gray;
            internal Rail(Bitmap b){
                W=b.Width;H=b.Height;Start=(int)(H*.79);
                var rect=new Rectangle(0,Start,W,H-Start);
                Gray=new byte[W*rect.Height];
                var bits=b.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try{
                    var line=new byte[W*4];
                    for(int i=0;i<rect.Height;i++){
                        Marshal.Copy(IntPtr.Add(bits.Scan0,i*bits.Stride),line,0,line.Length);
                        for(int j=0;j<W;j++)Gray[i*W+j]=(byte)((line[4*j]+line[4*j+1]+line[4*j+2])/3);
                    }
                }finally{b.UnlockBits(bits);}
            }
        }
        sealed class Mark {
            public float X,Y;
            public double Score;
            public bool Ambiguous;
            public bool Good{ get{return Score>=.78&&!Ambiguous;} }
        }
        static bool Usable(ReelsIcon icon){
            if(icon==null||icon.W<1||icon.H<=icon.W||!(icon.X>=.04f&&icon.X<=.96f&&icon.Y>=.84f&&icon.Y<=.995f)||icon.Pattern==null||icon.Pattern.Length!=625)return false;
            if(icon.Pattern.Any(v=>v<0||v>255))return false;
            double m=icon.Pattern.Average();
            return icon.Pattern.Sum(z=>(z-m)*(z-m))>=625*400;
        }
        // Correlation ignores brightness and polarity. Sample a coarse subset first,
        // then evaluate the whole patch. Distinct near-equal hits are unsafe to tap.
        static double Similarity(int[] pattern,byte[] pixels,int[] cols,int[] rows,int stride){
            double x=0,y=0,xx=0,yy=0,xy=0;int n=0;
            for(int j=0;j<25;j+=stride){
                int row=rows[j];
                for(int i=0;i<25;i+=stride){
                    int a=pattern[j*25+i],b=pixels[row+cols[i]];
                    x+=a;y+=b;xx+=a*a;yy+=b*b;xy+=a*b;n++;
                }
            }
            double vx=xx-x*x/n,vy=yy-y*y/n;
            if(vx<n*160||vy<n*160)return 0;
            return Math.Abs(xy-x*y/n)/Math.Sqrt(vx*vy);
        }
        static Mark Locate(ReelsIcon icon,Rail rail){
            var best=new Mark();
            if(!Usable(icon)||rail.W>=rail.H)return best;
            var hits=new List<Mark>();
            int[] cols=new int[25],rows=new int[25];
            // Start the grid at the calibration point. Restrict search to the tab bar.
            float unit=.0035f*rail.W;
            foreach(float scale in new[]{1f,.88f,1.12f}){
                for(int j=-16;j<=16;j++){
                    float y=icon.Y*rail.H+j*unit;
                    if(y<.84*rail.H||y>.9949*rail.H)continue;
                    for(int v=0;v<25;v++)
                        rows[v]=rail.W*(Math.Max(rail.Start,Math.Min(rail.H-1,(int)(y+(v-12)*unit*scale)))-rail.Start);
                    for(int i=-263;i<=263;i++){
                        float x=icon.X*rail.W+i*unit;
                        if(x<.04*rail.W||x>.96*rail.W)continue;
                        for(int u=0;u<25;u++)
                            cols[u]=Math.Max(0,Math.Min(rail.W-1,(int)(x+(u-12)*unit*scale)));
                        if(Similarity(icon.Pattern,rail.Gray,cols,rows,3)<.52)continue;
                        double score=Similarity(icon.Pattern,rail.Gray,cols,rows,1);
                        if(score<.69)continue;
                        var mark=new Mark{X=x/rail.W,Y=y/rail.H,Score=score};
                        hits.Add(mark);if(score>best.Score)best=mark;
                    }
                }
            }
            best.Ambiguous=hits.Any(h=>h.Score>=best.Score-.085&&(Math.Abs(h.X-best.X)>.045||Math.Abs(h.Y-best.Y)>.026));
            return best;
        }
        ReelsIcon LoadIcon(){
            try{
                var icon=json.Deserialize<ReelsIcon>(File.ReadAllText(IconFile));
                return Usable(icon)?icon:null;
            }catch{return null;}
        }
        internal bool HasReelsIcon(Bitmap image){
            var icon=LoadIcon();
            if(icon==null||image==null||image.Width>=image.Height)return false;
            var rail=new Rail(image);
            return Locate(icon,rail).Good||Locate(icon.Active,rail).Good;
        }
        enum ReelState { Unknown,Inactive,Active,Ambiguous,Blocked }
        sealed class Evidence {public ReelState Kind;public Mark Mark;}
        static ReelState Decide(Mark idle,Mark selected,bool heading,bool blocked){
            if(blocked)return ReelState.Blocked;
            if(idle.Ambiguous||selected.Ambiguous)return ReelState.Ambiguous;
            // A navigation title without the inactive icon is useful for older profiles.
            // If a heading is visible but the inactive icon also matches, don't tap.
            if(selected.Good&&selected.Score>idle.Score+.07)return ReelState.Active;
            if(heading&&!idle.Good)return ReelState.Active;
            if(heading||selected.Good)return ReelState.Ambiguous;
            return idle.Good?ReelState.Inactive:ReelState.Unknown;
        }
        internal static bool ReelsTests(){
            Action<bool,string> expect=(ok,label)=>{if(!ok)throw new InvalidOperationException("Reels: "+label);};
            using(var src=new Bitmap(400,800))
            using(var g=Graphics.FromImage(src))
            using(var dst=new Bitmap(800,1600))
            using(var h=Graphics.FromImage(dst)){
                g.Clear(Color.Black);g.DrawRectangle(new Pen(Color.White,3),189,725,22,22);
                g.FillRectangle(Brushes.White,197,733,6,6);
                var idle=new ReelsIcon{X=.5f,Y=.92f,W=400,H=800,Pattern=Pattern(src,.5f,.92f)};
                var hit=Locate(idle,new Rail(src));
                expect(hit.Good,"inactive");
                h.Clear(Color.Black);h.DrawImage(src,new Rectangle(28,0,800,1600));
                var scaled=Locate(idle,new Rail(dst));
                expect(scaled.Good&&Math.Abs(scaled.X-.535)<.01,"scale and translation");
                g.DrawRectangle(new Pen(Color.White,3),301,725,22,22);
                g.FillRectangle(Brushes.White,309,733,6,6);
                expect(Locate(idle,new Rail(src)).Ambiguous,"ambiguous");
                g.Clear(Color.Black);
                expect(!Locate(idle,new Rail(src)).Good,"blank");
                g.FillRectangle(Brushes.White,189,725,22,22);g.FillRectangle(Brushes.Black,197,733,6,6);
                var selected=new ReelsIcon{X=.5f,Y=.92f,W=400,H=800,Pattern=Pattern(src,.5f,.92f)};
                var rail=new Rail(src);var off=Locate(idle,rail);var on=Locate(selected,rail);
                expect(Decide(off,on,false,false)==ReelState.Active,"active signature");
                expect(Decide(hit,new Mark(),false,false)==ReelState.Inactive,"idle only");
                expect(Decide(hit,new Mark(),false,true)==ReelState.Blocked,"login");
                expect(Decide(hit,hit,false,false)==ReelState.Ambiguous,"ambiguous state");
                expect(Decide(new Mark(),new Mark(),false,false)==ReelState.Unknown,"negative");
            }
            return true;
        }
        static Evidence Observe(ReelsIcon icon,Bitmap image){
            var rail=new Rail(image);
            var idle=Locate(icon,rail);var selected=Locate(icon.Active,rail);
            bool heading=false,blocked=false;
            try{
                using(var top=image.Clone(new Rectangle(0,0,image.Width,(int)(.22*image.Height)),PixelFormat.Format32bppArgb)){
                    var words=Reader.Scan(top);
                    string key=Norm(words.Text);
                    blocked=key.Contains("login")||key.Contains("prihlásiť")||key.Contains("signup")||key.Contains("applibrary")||key.Contains("doritoslegacy");
                    heading=words.Lines.SelectMany(l=>l.Words).Any(w=>Norm(w.Text)=="reels"&&
                        w.BoundingRect.X<.65*image.Width&&w.BoundingRect.Y>.015*image.Height&&
                        w.BoundingRect.Y<.139*image.Height&&w.BoundingRect.Height>.034*image.Width);
                    // A standalone OCR label is insufficient evidence, require a second
                    // navigation heading or a matching calibrated active icon.
                    heading=heading&&(key.Contains("following")||key.Contains("sledujem")||key.Contains("foryou")||key.Contains("preteba")||key.Contains("friends")||key.Contains("priatelia"));
                }
            }catch{ /* No OCR available. Only calibrated imagery can confirm the active tab. */ }
            return new Evidence{Kind=Decide(idle,selected,heading,blocked),Mark=idle};
        }
        async Task<Evidence> InspectReels(ReelsIcon icon){
            Check();
            using(var b=await Fresh(phone)){
                Check();
                var result=await Task.Run(()=>Observe(icon,b));
                Check();return result;
            }
        }
        async Task Calibrate(){
            ReelsConfirmed=false;
            await Identity();await Delay(420);
            using(var image=await Fresh(phone))
            using(var f=new Form{Text=meta.Name+"   /   Kalibrácia Reels",StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,BackColor=Color.FromArgb(21,24,37),ForeColor=Color.White,Font=new Font("Segoe UI",10)}){
                int y=(int)(image.Height*.82);
                var prev=LoadIcon();
                using(var strip=image.Clone(new Rectangle(0,y,image.Width,image.Height-y),PixelFormat.Format32bppArgb)){
                    int width=Math.Min(700,Screen.PrimaryScreen.WorkingArea.Width-44);
                    int height=Math.Max(1,strip.Height*width/strip.Width);
                    f.ClientSize=new Size(width,height+104);
                    var msg=new Label{Left=12,Top=7,Width=width-24,Height=48,Text="Na domovskej karte Instagramu klikni na stred ikony Reels.\nPotom môžeš kalibráciu zopakovať priamo v Reels a označiť aktívnu ikonu."};
                    var active=new CheckBox{Left=12,Top=55,Width=width-24,Height=34,Enabled=prev!=null,Text="Som už v Reels a ukladám vzhľad aktívnej ikony"};
                    var pic=new PictureBox{Left=0,Top=104,Width=width,Height=height,Image=strip,SizeMode=PictureBoxSizeMode.StretchImage,Cursor=Cursors.Cross};
                    f.Controls.AddRange(new Control[]{msg,active,pic});
                    ReelsIcon chosen=null;
                    pic.MouseClick+=(s,e)=>{
                        if(e.Button!=MouseButtons.Left)return;
                        float x=(float)e.X/pic.Width,v=(y+(float)e.Y*strip.Height/pic.Height)/image.Height;
                        var a=new ReelsIcon{X=x,Y=v,W=image.Width,H=image.Height,Pattern=Pattern(image,x,v)};
                        var rail=new Rail(image);
                        if(!Usable(a)||!Locate(a,rail).Good){MessageBox.Show(f,"Vyber jednoznačnú ikonu Reels v dolnej lište.");return;}
                        if(active.Checked){
                            if(prev==null||Math.Abs(prev.X-x)>.065||Math.Abs(prev.Y-v)>.045||Locate(prev,rail).Score>.90){
                                MessageBox.Show(f,"Aktívnu ikonu nemožno odlíšiť od pôvodnej. Skontroluj kartu a výber ikony.");return;
                            }
                            prev.Active=a;chosen=prev;
                        }else chosen=a;
                        f.DialogResult=DialogResult.OK;
                    };
                    if(f.ShowDialog(hub)!=DialogResult.OK)return;
                    Check();var path=IconFile+".tmp";File.WriteAllText(path,json.Serialize(chosen));
                    if(File.Exists(IconFile))File.Replace(path,IconFile,null);else File.Move(path,IconFile);
                    Note(chosen.Active==null?"Ikona uložená. Na spoľahlivejšie overenie ulož aj aktívnu ikonu v Reels.":"Obe ikony Reels uložené pre "+meta.Name+".");
                }
            }
        }
        async Task Reels(){
            ReelsConfirmed=false;
            await Identity();
            var icon=LoadIcon();
            if(icon==null)throw new IOException("Otvor domovskú kartu Instagramu a nastav ikonu Reels.");
            bool sent=false;Mark previous=null;
            int activeFrames=0;
            for(int i=0;i<9;i++){
                await Delay(320);
                var e=await InspectReels(icon);
                if(e.Kind==ReelState.Blocked)throw new IOException("Skontroluj Instagram a prihlásenie. Prevezmi ovládanie ručne.");
                activeFrames=e.Kind==ReelState.Active?activeFrames+1:0;
                if(activeFrames>=2){ReelsConfirmed=true;Note("Reels overené. Posúvaj ručne.");return;}
                if(sent)continue;
                if(e.Kind!=ReelState.Inactive){previous=null;continue;}
                if(previous!=null&&Math.Abs(previous.X-e.Mark.X)<.012&&Math.Abs(previous.Y-e.Mark.Y)<.012){
                    if(i>=7)break;
                    await Identity();
                    sent=true;await IgTap("watch",new PointF(e.Mark.X,e.Mark.Y));
                    Note("Overujem otvorenie Reels…");
                }
                previous=e.Mark;
            }
            if(sent)throw new IOException("Cieľ sa nepodarilo overiť. Ďalší dotyk neodošlem. Skontroluj Reels ručne a nastav aktívnu ikonu.");
            throw new IOException("Nejednoznačná ikona Reels. Prevezmi ovládanie ručne alebo zopakuj kalibráciu oboch stavov.");
        }
    }
}
