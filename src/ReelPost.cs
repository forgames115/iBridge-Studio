using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text;
using System.Web.Script.Serialization;

partial class MultiBridge {
    partial class Chain {
        static readonly Random captionRandom=new Random();
        internal static string[] ReadReelCaptions(string path) {
            if(String.IsNullOrWhiteSpace(path)||!String.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
                throw new IOException("Post Reel: vyber existujúci TXT s captionmi.");
            if(new FileInfo(path).Length>1024*1024)throw new IOException("Post Reel: TXT najviac 1 MB.");
            var captions=File.ReadAllLines(path,new UTF8Encoding(false,true)).Select(s=>s.Trim()).Where(s=>s.Length>0).Distinct().ToArray();
            if(captions.Length==0)throw new IOException("Post Reel: TXT nemá žiadne captiony.");
            foreach(var s in captions)if(s.Length>2200||s.Any(Char.IsControl)||PromptKey(s).Length==0)
                throw new IOException("Post Reel: každý caption musí mať 1 až 2200 znakov a čitateľný text.");
            return captions;
        }
        static string PickReelCaption(string path) {
            var a=ReadReelCaptions(path);
            lock(captionRandom)return a[captionRandom.Next(a.Length)];
        }
        // User-directed caption preparation only; no phone touches or publication.
        internal const string DefaultEmojiList="\U0001F60D \u2764\uFE0F \U0001F970 \U0001F525 \U0001F618 \U0001FAF6";
        static int RuneAt(string s,int i,out int n){
            n=1;if(i<0||i>=s.Length)return -1;
            if(Char.IsHighSurrogate(s[i])&&i+1<s.Length&&Char.IsLowSurrogate(s[i+1])){n=2;return Char.ConvertToUtf32(s[i],s[i+1]);}
            return s[i];
        }
        static bool EmojiBase(int cp){
            return (cp>=0x1F300&&cp<=0x1FAFF)||(cp>=0x2600&&cp<=0x27BF)||
                cp==0x231A||cp==0x231B||cp==0x23F0||cp==0x23F3||cp==0x2B50||cp==0x2B55;
        }
        static int EmojiEnd(string s,int i){
            int n,cp=RuneAt(s,i,out n),j=i+n;
            if(cp<0)return i;
            if(cp=='#'||cp=='*'||cp>='0'&&cp<='9'){
                if(j<s.Length&&s[j]=='\uFE0F')j++;
                return j<s.Length&&s[j]=='\u20E3'?j+1:i;
            }
            if(cp>=0x1F1E6&&cp<=0x1F1FF){
                int k,next=RuneAt(s,j,out k);return next>=0x1F1E6&&next<=0x1F1FF?j+k:i;
            }
            if(!EmojiBase(cp))return i;
            while(j<s.Length){
                int k,next=RuneAt(s,j,out k);
                if(next==0xFE0F||next==0xFE0E||next>=0x1F3FB&&next<=0x1F3FF||next>=0xE0020&&next<=0xE007F){j+=k;continue;}
                if(next==0x200D){
                    int m,b=RuneAt(s,j+k,out m);
                    if(EmojiBase(b)){j+=k+m;continue;}
                }
                break;
            }
            return j;
        }
        internal static string[] PreviewEmojiPool(string list){
            var choices=new List<string>();
            string s=list??"";
            for(int i=0;i<s.Length;){
                if(Char.IsWhiteSpace(s[i])){i++;continue;}
                int end=EmojiEnd(s,i);
                if(end<=i)throw new IOException("Zoznam musi obsahovat iba emoji oddelene medzerou.");
                choices.Add(s.Substring(i,end-i));i=end;
            }
            if(choices.Count==0)throw new IOException("Pridaj aspon jedno emoji do zoznamu.");
            return choices.Distinct().ToArray();
        }
        internal static string PrepareCaptionEmoji(string input,string list,bool enabled,Random rng){
            if(!enabled)return input;
            var choices=PreviewEmojiPool(list);
            var result=new StringBuilder();
            for(int i=0;i<input.Length;){
                int end=EmojiEnd(input,i);
                if(end>i){result.Append(choices[rng.Next(choices.Length)]);i=end;}
                else{int n;RuneAt(input,i,out n);result.Append(input,i,n);i+=n;}
            }
            if(result.Length>2200)throw new IOException("Caption je prilis dlhy.");
            return result.ToString();
        }
        internal static string PreviewCaption(Step step,string planName=null){
            var captions=ReadReelCaptions(String.IsNullOrWhiteSpace(planName)?step.ReelCaptionFile:CaptionSource(planName,step));
            lock(captionRandom)return PrepareCaptionEmoji(captions[captionRandom.Next(captions.Length)],step.PreviewEmojiList,step.PreviewRandomEmoji,captionRandom);
        }
        static void EmojiPreviewTests(){
            var pool="\U0001F525 \u2764\uFE0F";
            var input="abc #1 \U0001F469\u200D\U0001F4BB \U0001F1F8\U0001F1F0 \U0001F44D\U0001F3FB 2\uFE0F\u20E3";
            var output=PrepareCaptionEmoji(input,"\U0001F525",true,new Random(1));
            if(output!="abc #1 \U0001F525 \U0001F525 \U0001F525 \U0001F525"||PrepareCaptionEmoji(input,pool,false,new Random(1))!=input||
                PrepareCaptionEmoji("be zmeny 123",pool,true,new Random(1))!="be zmeny 123"||PreviewEmojiPool(pool).Length!=2)
                throw new Exception("Emoji preview");
            try{PreviewEmojiPool("abc");throw new Exception("Invalid emoji pool accepted");}catch(IOException){}
        }
        static string[] ReadStoryLines(string file){
            if(String.IsNullOrWhiteSpace(file)||!String.Equals(Path.GetExtension(file),".txt",StringComparison.OrdinalIgnoreCase)||!File.Exists(file))
                throw new IOException("Story: vyber existujuci TXT subor.");
            if(new FileInfo(file).Length>1024*1024)throw new IOException("Story: TXT najviac 1 MB.");
            var lines=File.ReadAllLines(file,new UTF8Encoding(false,true)).Select(x=>x.Trim()).Where(x=>x.Length>0).Distinct().ToArray();
            if(lines.Length==0||lines.Any(x=>x.Length>512||x.Any(Char.IsControl)))throw new IOException("Story: prazdny alebo neplatny riadok TXT.");
            return lines;
        }
        internal static string NormalizeStoryLink(string input){
            string value=(input??"").Trim();
            if(value.Length==0||value.Any(Char.IsWhiteSpace))throw new IOException("Story: neplatny odkaz.");
            if(!value.Contains("://"))value="https://"+value;
            Uri uri;
            if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.Scheme!="https"||!String.IsNullOrEmpty(uri.UserInfo)||
                uri.HostNameType!=UriHostNameType.Dns||!uri.Host.Contains(".")||uri.Host.EndsWith(".")||!uri.IsDefaultPort)
                throw new IOException("Story: pouzi domeny alebo platne HTTPS odkazy bez prihlasovacich udajov.");
            return uri.AbsoluteUri;
        }
        internal static string[] ReadStoryLinks(string file){return ReadStoryLines(file).Select(NormalizeStoryLink).Distinct().ToArray();}
        internal static string PreviewStoryValue(string file){
            var entries=ReadStoryLinks(file);
            lock(captionRandom)return entries[captionRandom.Next(entries.Length)];
        }
        static bool EmptyStoryUrlForm(string raw){
            string key=PromptKey(raw);
            return (key.Contains("pridatodkaz")||key.Contains("addlink"))&&
                (key.Contains("internetovaadresa")||key.Contains("url")||key.Contains("webaddress"))&&
                key.Contains("httpsexamplecom");
        }
        sealed class StoryScene {
            public PostLabel[] Labels;
            public string Text;
            public bool Editor,StickerPanel,LinkForm,BlankUrl,ShareSheet;
            public PointF? Sticker,Link,Url,Done,Next,Share;
        }
        static PointF? StoryPoint(PostLabel[] labels,Func<PostLabel,bool> match){
            var hits=labels.Where(match).ToArray();
            if(hits.Length==0)return null;
            if(hits.Any(x=>Math.Abs(x.X-hits[0].X)>.07||Math.Abs(x.Y-hits[0].Y)>.025))return null;
            return new PointF(hits[0].X,hits[0].Y);
        }
        static bool StoryHas(PostLabel[] labels,string[] keys,float lo,float hi){
            return labels.Any(x=>x.Y>=lo&&x.Y<=hi&&keys.Any(k=>x.K.Contains(k)));
        }
        static StoryScene StoryLabels(PostLabel[] labels,string text){
            var scene=new StoryScene{Labels=labels,Text=text??""};
            bool your=StoryHas(labels,new[]{"vaspribeh","yourstory"},.42f,1);
            bool close=StoryHas(labels,new[]{"blizkipriatelia","closefriends"},.42f,1);
            scene.ShareSheet=your&&close&&StoryHas(labels,new[]{"sprava","message","vlastnyzoznam","customlist"},.42f,.90f);
            scene.Editor=your&&close&&!scene.ShareSheet&&StoryHas(labels,new[]{"vaspribeh","yourstory"},.84f,1);
            scene.LinkForm=StoryHas(labels,new[]{"pridatodkaz","addlink"},0,.17f)&&
                StoryHas(labels,new[]{"internetovaadresa","webaddress","url"},0,.34f);
            scene.BlankUrl=scene.LinkForm&&EmptyStoryUrlForm(scene.Text);
            scene.StickerPanel=!scene.LinkForm&&!scene.ShareSheet&&
                StoryHas(labels,new[]{"poloha","location","pridatvlastne","addyours"},.18f,.82f)&&
                StoryHas(labels,new[]{"anketa","poll","fotka","photo","hashtag"},.18f,.86f);
            if(scene.StickerPanel)scene.Link=StoryPoint(labels,x=>(x.K=="odkaz"||x.K=="link")&&x.Y>.20&&x.Y<.86);
            if(scene.LinkForm){
                if(scene.BlankUrl)scene.Url=StoryPoint(labels,x=>x.K=="httpsexamplecom"&&x.X<.80&&x.Y>.07&&x.Y<.25);
                scene.Done=StoryPoint(labels,x=>(x.K=="hotovo"||x.K=="done")&&x.X>.72&&x.Y<.15);
            }
            if(scene.ShareSheet)scene.Share=StoryPoint(labels,x=>(x.K=="zdielat"||x.K=="share")&&x.X>.20&&x.X<.80&&x.Y>.84);
            return scene;
        }
        static bool StoryBlueArrow(Bitmap b,PointF p){
            if(p.X<.81f||p.X>.97f||p.Y<.84f||p.Y>.98f)return false;
            int w=b.Width,h=b.Height,blue=0,white=0;
            for(int y=-8;y<=8;y++)for(int x=-8;x<=8;x++){
                int xx=(int)((p.X+x*.004)*w),yy=(int)(p.Y*h+y*.004*w);
                if(xx<0||yy<0||xx>=w||yy>=h)continue;
                Color c=b.GetPixel(xx,yy);if(c.B>150&&c.B-c.R>45&&c.B-c.G>30)blue++;
                if(c.R>195&&c.G>195&&c.B>195)white++;
            }
            return blue>100&&white>=3;
        }
        static PointF? StoryIconBelowText(Bitmap b,PointF aa){
            if(aa.X<.78f||aa.X>.98f||aa.Y<.025f||aa.Y>.15f)return null;
            // Relative to the visible text button, not absolute screen pixels.
            float y=aa.Y+.128f*b.Width/b.Height;
            if(y>.23f)return null;
            int centerX=(int)(aa.X*b.Width),centerY=(int)(y*b.Height),w=b.Width,h=b.Height;
            int white=0,dark=0,n=0;
            for(int j=-7;j<=7;j++)for(int i=-7;i<=7;i++){
                if(i*i+j*j>49)continue;
                int x=centerX+(int)(i*w*.004),yy=centerY+(int)(j*w*.004);
                if(x<0||yy<0||x>=w||yy>=h)return null;
                Color c=b.GetPixel(x,yy);n++;
                if(c.R>180&&c.G>180&&c.B>180)white++;
                if(c.R<125&&c.G<125&&c.B<125)dark++;
            }
            return n>90&&white>=5&&dark>=18?new PointF(aa.X,y):(PointF?)null;
        }
        static StoryScene ReadStoryScene(Bitmap b){
            if(!IgFrame(b)||b.Width<320)throw new IOException("Story: neocekavany rozmer obrazovky.");
            var words=new List<PostLabel>();var lines=new List<PostLabel>();
            ScanPostBand(b,new Rectangle(0,0,b.Width,(int)(b.Height*.30)),words,lines,true);
            ScanPostBand(b,new Rectangle(0,(int)(b.Height*.20),b.Width,(int)(b.Height*.62)),words,lines,true);
            ScanPostBand(b,new Rectangle(0,(int)(b.Height*.82),b.Width,(int)(b.Height*.18)),words,lines,true);
            var all=lines.Concat(words).ToArray();
            string raw=String.Join(" ",lines.OrderBy(x=>x.Y).ThenBy(x=>x.X).Select(x=>x.Raw));
            var scene=StoryLabels(all,raw);
            if(scene.Editor&&!scene.StickerPanel&&!scene.LinkForm){
                var aa=StoryPoint(all,x=>x.K=="aa"&&x.X>.78&&x.Y<.15);
                if(aa.HasValue)scene.Sticker=StoryIconBelowText(b,aa.Value);
                var your=all.FirstOrDefault(x=>x.K.Contains("vaspribeh")||x.K.Contains("yourstory"));
                if(your!=null&&your.Y>.84){
                    var next=new PointF(.92f,your.Y);
                    if(StoryBlueArrow(b,next))scene.Next=next;
                }
            }
            return scene;
        }
        async Task<StoryScene> GetStory(Func<StoryScene,bool> match,int tries=4){
            for(int i=0;i<tries;i++){
                Check();await Identity();
                using(var b=await Fresh(phone,stop.Token)){
                    var s=await Task.Run(()=>ReadStoryScene(b));Check();
                    if(match(s))return s;
                }
                await Delay(400);
            }
            return null;
        }
        static bool StoryUrlMatches(StoryScene s,string url){
            if(!s.LinkForm||s.BlankUrl)return false;
            // Exact visible text, not an accent-stripped or host-only approximation.
            return s.Labels.Any(l=>l.Y>.06&&l.Y<.27&&
                (String.Equals(l.Raw.Trim(),url,StringComparison.Ordinal)||String.Equals(l.Raw.Trim(),url.TrimEnd('/'),StringComparison.Ordinal)));
        }
        // A scheduled Story photo may be picked only when the current gallery
        // has a uniquely matching image thumbnail. Ambiguous copies are not selected.
        static double PhotoTileDistance(Bitmap reference,Bitmap screen,Rectangle tile){
            double aspect=tile.Width/(double)tile.Height,srcAspect=reference.Width/(double)reference.Height;
            double cropW=reference.Width,cropH=reference.Height;
            if(srcAspect>aspect)cropW=cropH*aspect;else cropH=cropW/aspect;
            double left=(reference.Width-cropW)/2,top=(reference.Height-cropH)/2,sum=0;
            int samples=0;
            // Ignore edges and possible small UI badges.
            for(int y=1;y<=7;y++)for(int x=1;x<=7;x++){
                double u=.13+.74*x/8,v=.13+.74*y/8;
                var a=reference.GetPixel(Math.Min(reference.Width-1,(int)(left+u*cropW)),Math.Min(reference.Height-1,(int)(top+v*cropH)));
                var b=screen.GetPixel(tile.X+(int)(tile.Width*u),tile.Y+(int)(tile.Height*v));
                sum+=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);samples+=3;
            }
            return sum/samples;
        }
        static PointF? StoryPhotoTarget(Bitmap screen,Bitmap photo){
            if(photo==null||!IgFrame(screen)||screen.Width<320)return null;
            int w=screen.Width,h=screen.Height;
            var words=new List<PostLabel>();var lines=new List<PostLabel>();
            ScanPostBand(screen,new Rectangle(0,0,w,(int)(h*.36)),words,lines,true);
            var all=words.Concat(lines).ToArray();
            if(!StoryHas(all,new[]{"addtostory","pridatdopribehu","pridatpribeh","novypribeh"},0,.19f))return null;
            var album=all.Where(l=>l.X<.48&&l.Y>.075&&l.Y<.34&&
                new[]{"recents","recent","nedavne","posledne","galeria","gallery"}.Contains(l.K)).OrderBy(l=>l.Y).FirstOrDefault();
            if(album==null)return null;
            var hits=new List<Tuple<double,Rectangle>>();
            int start=(int)(album.Y*h+.025*w),stopY=Math.Min(h-1,(int)(album.Y*h+1.35*w)),colW=w/3;
            for(int y=start;y<stopY;y+=Math.Max(2,w/65))
            foreach(double ratio in new[]{.95,1.08,1.22,1.45}){
                int height=(int)(colW*ratio);
                if(y+height>=h*.88)continue;
                for(int col=0;col<3;col++){
                    var rect=new Rectangle(col*colW+2,y,Math.Max(1,colW-4),height);
                    var score=PhotoTileDistance(photo,screen,rect);
                    hits.Add(Tuple.Create(score,rect));
                }
            }
            if(hits.Count==0)return null;
            var best=hits.OrderBy(x=>x.Item1).First();
            var alternative=hits.Where(x=>Math.Abs(x.Item2.X-best.Item2.X)>.15*w||
                Math.Abs(x.Item2.Y-best.Item2.Y)>.20*w).OrderBy(x=>x.Item1).FirstOrDefault();
            if(best.Item1>18||alternative!=null&&alternative.Item1-best.Item1<9)return null;
            var r=best.Item2;
            using(var cell=screen.Clone(r,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                if(System.Text.RegularExpressions.Regex.IsMatch(Reader.Scan(cell).Text,@"(?<!\d)\d{1,2}:\d{2}(?!\d)"))return null;
            }
            return new PointF((r.X+r.Width*.5f)/w,(r.Y+r.Height*.5f)/h);
        }
        async Task<bool> SelectScheduledStoryPhoto(){
            if(activeStoryPhoto==null)return false;
            for(int i=0;i<3;i++){
                Check();await Identity();
                using(var b=await Fresh(phone,stop.Token)){
                    var target=await Task.Run(()=>StoryPhotoTarget(b,activeStoryPhoto));Check();
                    if(target.HasValue){
                        await Identity();await Tap(target.Value.X,target.Value.Y);
                        return await GetStory(s=>s.Editor)!=null;
                    }
                }
                await Delay(400);
            }
            return false;
        }
        async Task PrepareStory(string linkFile){
            string link=String.IsNullOrWhiteSpace(linkFile)?null:StoryReferenceValue(linkFile);
            AuditLink(link);
            if(!dryRun&&link==null&&String.IsNullOrEmpty(activeStoryFile)){await NavigateInstagram(3);return;}
            var scene=String.IsNullOrEmpty(activeStoryFile)?await GetStory(s=>s.Editor||s.StickerPanel||s.LinkForm,1):null;
            if(scene==null){await NavigateInstagram(3);
                if(await SelectScheduledStoryPhoto())scene=await GetStory(s=>s.Editor);
            }
            // Unrecognized gallery layouts or duplicate thumbnails require human review.
            if(scene==null){
                await Gate(String.IsNullOrEmpty(activeStoryFile)?"Vyber medium pre Story a nechaj otvoreny editor.":"Vyber priradenu Story fotku: "+activeStoryFile+" a nechaj otvoreny editor.","Pokracovat");
                scene=await GetStory(s=>s.Editor||s.StickerPanel||s.LinkForm);
                if(scene==null)throw new IOException("Story: editor sa nepodarilo overit.");
            }
            if(link==null&&!dryRun){Note("Story: medium pripravene, zdielanie skontroluj rucne.");return;}
            if(link!=null){
            if(scene.Editor&&scene.Sticker.HasValue){
                await Identity();await Tap(scene.Sticker.Value.X,scene.Sticker.Value.Y);
                scene=await GetStory(s=>s.StickerPanel||s.LinkForm);
            }
            if(scene==null||!scene.StickerPanel&&!scene.LinkForm){
                await Gate("Otvor nalepky v editore Story.","Pokracovat");
                scene=await GetStory(s=>s.StickerPanel||s.LinkForm);
            }
            if(scene!=null&&scene.StickerPanel&&scene.Link.HasValue){
                await Identity();await Tap(scene.Link.Value.X,scene.Link.Value.Y);
                scene=await GetStory(s=>s.LinkForm);
            }
            if(scene==null||!scene.LinkForm){
                await Gate("Otvor nalepku Odkaz a prazdne pole URL.","Pokracovat");
                scene=await GetStory(s=>s.LinkForm);
            }
            if(scene==null||!scene.BlankUrl)throw new IOException("Story: prazdne pole odkazu sa nepodarilo overit. Nic som nezverejnil.");
            if(scene.Url.HasValue){
                await Identity();await Tap(scene.Url.Value.X,scene.Url.Value.Y);
            }else await Gate("Klikni do prazdneho pola URL.","Vlozit odkaz");
            scene=await GetStory(s=>s.BlankUrl);
            if(scene==null)throw new IOException("Story: pole odkazu sa zmenilo.");
            await Identity();phone.PasteText(link);await Delay(400);
            if(await GetStory(s=>s.BlankUrl)==null)throw new IOException("Story: obrazovka sa zmenila, odkaz vloz rucne.");
            phone.CmdV();await Delay(550);
            scene=await GetStory(s=>StoryUrlMatches(s,link)&&s.Done.HasValue);
            if(scene!=null){
                await Identity();await Tap(scene.Done.Value.X,scene.Done.Value.Y);
            }else await Gate("Skontroluj presny odkaz: "+link+"\nPotvrd Hotovo rucne.","Hotovo");
            scene=await GetStory(s=>s.Editor);
            if(scene==null)throw new IOException("Story: navrat do editora sa nepotvrdil.");
            }
            if(scene.Next.HasValue){
                await Identity();await Tap(scene.Next.Value.X,scene.Next.Value.Y);
                scene=await GetStory(s=>s.ShareSheet);
            }
            if(scene==null||!scene.ShareSheet){
                await Gate("Otvor modru sipku a skontroluj obrazovku Zdielat.","Pokracovat");
                scene=await GetStory(s=>s.ShareSheet);
            }
            if(scene==null)throw new IOException("Story: obrazovka Zdielat nebola overena.");
            if(dryRun){AuditOutcome("Test - bez publikovania","Story: dosiahnuta obrazovka Zdielat");Note("Test Story: bez publikovania");return;}
            // Publication is a separate, explicit human confirmation. The user
            // checks the audience, selected media and verifies no added music.
            await Gate("Skontroluj publikum a odkaz. Potvrd iba ak je Story bez pridanej hudby a chces ho zverejnit.","Zverejnit");
            scene=await GetStory(s=>s.ShareSheet&&s.Share.HasValue);
            if(scene==null)throw new IOException("Story: finalne tlacidlo Zdielat nebolo overene. Nic som nezverejnil.");
            await Identity();RequireLivePublish(dryRun);AuditOutcome("Odosielanie");await Tap(scene.Share.Value.X,scene.Share.Value.Y);
            AuditOutcome("Odoslane - neoverene","Over vysledok na iPhone.");
            Note("Story: klik na Zdielat odoslany raz; over vysledok na iPhone.");
        }
        static void StoryDraftTests(){
            if(NormalizeStoryLink("example.com")!="https://example.com/"||
                NormalizeStoryLink("https://example.com/test")!="https://example.com/test"||
                !EmptyStoryUrlForm("Pridat odkaz Internetova adresa https://example.com")||
                EmptyStoryUrlForm("Pridat odkaz Internetova adresa https://other.example"))throw new Exception("Story URL form");
            using(var photo=new Bitmap(60,90))using(var screen=new Bitmap(200,200)){
                using(var g=Graphics.FromImage(photo)){
                    g.Clear(Color.Navy);g.FillRectangle(Brushes.Coral,7,10,35,60);g.FillRectangle(Brushes.Lime,35,35,20,20);
                }
                using(var g=Graphics.FromImage(screen)){g.Clear(Color.White);g.DrawImage(photo,new Rectangle(20,30,60,90));}
                if(PhotoTileDistance(photo,screen,new Rectangle(20,30,60,90))>2||PhotoTileDistance(photo,screen,new Rectangle(120,30,60,90))<30)
                    throw new Exception("Story visual photo matching");
            }
            var editor=StoryLabels(new[]{new PostLabel("Vas pribeh",.2f,.93f),new PostLabel("Blizki priatelia",.53f,.93f)},"");
            var panel=StoryLabels(new[]{new PostLabel("Poloha",.2f,.35f),new PostLabel("Anketa",.8f,.55f),new PostLabel("Odkaz",.5f,.62f)},"");
            var form=StoryLabels(new[]{new PostLabel("Pridat odkaz",.5f,.06f),new PostLabel("Internetova adresa",.2f,.11f),new PostLabel("https://example.com",.2f,.14f),new PostLabel("Hotovo",.9f,.06f)},"Pridat odkaz Internetova adresa https://example.com");
            var share=StoryLabels(new[]{new PostLabel("Vas pribeh",.2f,.57f),new PostLabel("Blizki priatelia",.2f,.65f),new PostLabel("Sprava",.2f,.72f),new PostLabel("Zdielat",.5f,.92f)},"");
            if(!editor.Editor||editor.Share.HasValue||!panel.StickerPanel||!panel.Link.HasValue||!form.BlankUrl||!form.Url.HasValue||!share.ShareSheet||!share.Share.HasValue||share.Editor)
                throw new Exception("Story state targeting");
            foreach(string invalid in new[]{"http://example.com","javascript:alert(1)","https://name:pass@example.com","just text","https://127.0.0.1"}){
                try{NormalizeStoryLink(invalid);throw new Exception("Accepted invalid Story URL");}catch(IOException){}
            }
            var legacy=new JavaScriptSerializer().Deserialize<Step>("{\"Op\":\"Post story\",\"StoryLinkFile\":\"\",\"StorySongFile\":\"old.txt\"}");
            if(legacy.Op!="Post story"||!String.IsNullOrEmpty(legacy.StoryLinkFile)||IsManualReview(legacy))throw new Exception("Legacy Story song ignored");
            string file=Path.Combine(Path.GetTempPath(),"iBridge-story-"+Guid.NewGuid().ToString("N")+".txt");
            try{File.WriteAllLines(file,new[]{"example.com","https://example.org/path"});
                if(ReadStoryLinks(file).Length!=2||!ReadStoryLinks(file).Contains(PreviewStoryValue(file)))throw new Exception("Story TXT");
                var step=new Step{Op=commands[11],StoryLinkFile=file};
                var plan=new Plan{Name="Story",Steps={step}};var copy=CopyPlan(plan);Validate(copy);
                if(copy.Steps[0].StoryLinkFile!=file||!IsManualReview(copy.Steps[0]))throw new Exception("Story option persistence");
            }finally{File.Delete(file);}
        }
        sealed class PostLabel {
            internal string K,Raw;
            internal float X,Y;
            internal PostLabel(string key,float x,float y){Raw=key.Trim();K=PromptKey(key);X=x;Y=y;}
        }
        sealed class PostScene {
            internal PostLabel[] Words,Lines;
            internal PointF? Blue,CaptionArea;
            internal RectangleF? BlueBounds;
            internal float[] KeyboardRows;
            internal bool? VisualShift,VisualNumeric;
            internal bool Has(params string[] labels){return Lines.Any(l=>labels.Contains(l.K))||Words.Any(l=>labels.Contains(l.K));}
            internal bool Contains(params string[] labels){return Lines.Any(l=>labels.Any(s=>l.K.Contains(s)));}
            internal PointF? Unique(Func<PostLabel,bool> predicate) {
                var a=Words.Concat(Lines).Where(predicate).ToArray();
                if(a.Length==0)return null;
                if(a.Any(t=>Math.Abs(t.X-a[0].X)>.09||Math.Abs(t.Y-a[0].Y)>.035))return null;
                return new PointF(a[0].X,a[0].Y);
            }
            internal bool Blocked {
                get {return Contains("continueediting","startnewvideo","discardreel","discarddraft","allowpaste","tryagainlater","actionblocked","couldntshare","somethingwentwrong","pokracovatvuprav","zahodit","skusneskor");}
            }
            internal bool Picker {get{return Has("recents","recent","nedavne","posledne","selectmultiple");}}
            internal bool Final {
                get {
                    if(Blocked||Picker)return false;
                    bool header=Lines.Any(l=>l.Y<.16&&l.X>.22&&l.X<.78&&(l.K.Contains("newreel")||l.K.Contains("novyreel")||l.K.Contains("novyreei")||l.K.Contains("sharereel")||l.K.Contains("zdielatreel")||l.K=="share"));
                    int anchors=(Contains("tagpeople","oznacitludi","oznacitludi")?1:0)+(Contains("addlocation","pridatpolohu","pridatlokalitu","pridatmiesto")?1:0)+(Contains("editcover","upravitobal","upravitobalku","cover","upravititulnu","upravittitulnu","titulnufotku")?1:0)+(Contains("audience","publikum","alsoshareto","advancedsettings","dalsienastavenia","premenovataudio","pridatstitokai")?1:0)+(Contains("saveasdraft","ulozitkoncept")?1:0);
                    bool footer=Contains("ulozitkoncept","saveasdraft","ulozitakokoncept")&&Blue.HasValue;
                    bool chips=Contains("hashtagy","hashtags","anketa","poll","vyzva","prompt");
                    // Three separate visible areas anchor this composition screen,
                    // even if OCR misses the tiny caption or the header.
                    return header&&anchors>=2||footer&&anchors>=2&&chips||
                        CaptionArea.HasValue&&(header||anchors>=1||chips);
                }
            }
            internal bool CaptionEditor {
                get {return !Blocked&&!Picker&&Lines.Any(l=>l.Y<.15&&l.X>.24&&l.X<.76&&(l.K=="popis"||l.K=="caption"||l.K=="titulok"||l.K=="writeacaption"));}
            }
            internal PointF? Next {
                get {
                    if(Blocked||Picker||Final||CaptionEditor)return null;
                    int tools=(Has("audio","hudba","music","zvuk")?1:0)+(Has("text","aa")?1:0)+(Has("hlas","voice","voiceover")?1:0)+(Has("titulky","captions","subtitles")?1:0)+(Has("prekrytie","overlay","stickers","nalepky","effects","efekty")?1:0);
                    bool editor=Contains("editvideo","upravitvideo","editclip","upravitklip")||tools>=2||Contains("otvoritedits","otvorivedits","openinedits");
                    if(!editor)return null;
                    return Unique(l=>NextLabel(l.K)&&l.X>.62&&(l.Y<.18||l.Y>.77)&&l.Y<.98)??Blue;
                }
            }
            internal PointF? Caption {
                get {
                    if(!Final)return null;
                    var label=Unique(l=>(l.K=="writeacaption"||l.K=="addacaption"||l.K=="writecaption"||l.K=="addcaption"||l.K=="napisatpopis"||l.K=="pridatpopis"||l.K=="napistepopis"||l.K=="napispopis"||l.K=="napistepopisok"||l.K=="pridatpopisok"||l.K=="pridajtetitulok"||l.K=="pridattitulok"||l.K=="pridajtitulok"||l.K=="pridajtenadpis"||l.K=="napistetitulok"||l.K.Contains("pridajtetitulok")||l.K.Contains("writeacaption"))&&l.Y>.09&&l.Y<.60);
                    if(label.HasValue)return label;
                    if(CaptionArea.HasValue)return CaptionArea;
                    var chip=Unique(l=>(l.K=="hashtagy"||l.K=="hashtags")&&l.X<.4&&l.Y>.48&&l.Y<.76);
                    if(chip.HasValue)return new PointF(.16f,chip.Value.Y-.105f);
                    // The title and two independent composition anchors must
                    // already have confirmed the page; this lands in the blank
                    // caption box beneath the cover, never the Share button.
                    return new PointF(.16f,.49f);
                }
            }
            internal bool Focused {
                get {
                    if(Blocked||Picker)return false;
                    // iOS keyboard: require labels from two separate rows, not just an arbitrary editor.
                    bool keyboard=Words.Count(w=>w.Y>.5&&(w.K=="q"||w.K=="w"||w.K=="e"||w.K=="r"||w.K=="t"||w.K=="y"||w.K=="z"))>=3&&
                        Words.Count(w=>w.Y>.5&&(w.K=="a"||w.K=="s"||w.K=="d"||w.K=="f"||w.K=="g"||w.K=="h"))>=3;
                    keyboard|=Lines.Any(l=>l.Y>.5&&(l.K.Contains("qwert")||l.K.Contains("qwertz")))&&Lines.Any(l=>l.Y>.5&&l.K.Contains("asdf"));
                    keyboard|=Words.Any(w=>w.Y>.7&&(w.K=="space"||w.K=="medzera"))&&Words.Any(w=>w.Y>.7&&(w.K=="return"||w.K=="enter"||w.K=="hotovo"));
                    keyboard|=Words.Count(w=>w.Y>.57&&w.Raw.Length==1&&"1234567890".Contains(w.Raw))>=4&&Has("abc");
                    keyboard|=(Has("abc")||Has("123"))&&Words.Any(w=>w.Y>.76&&(w.K=="space"||w.K=="medzera"));
                    keyboard|=KeyboardRows!=null&&KeyboardRows.Length>=3;
                    return keyboard&&(CaptionEditor||Final||Contains("caption","popis","popisok")||Has("done","hotovo","ok"));
                }
            }
            internal PointF? Done {
                get {return Blocked||Picker||!CaptionEditor?null:Unique(l=>(l.K=="done"||l.K=="hotovo"||l.K=="ok")&&l.X>.65&&l.Y<.19)??(Focused?new PointF(.94f,.077f):(PointF?)null);}
            }
            internal bool CaptionVisible(string expected) {
                if(Blocked||Picker)return false;
                bool accented=expected.Any(c=>LatinBase(c)!=c&&Char.IsLetter(c));
                string want=accented?AccentTextKey(expected):PromptKey(expected);
                // Diacritics are verified instead of stripped. Existing
                // ASCII captions retain the normal OCR comparison.
                string field=String.Concat(Lines.Where(l=>CaptionEditor?l.Y>.09&&l.Y<.31:l.Y>.09&&l.Y<.64).OrderBy(l=>l.Y).ThenBy(l=>l.X).Select(l=>accented?AccentTextKey(l.Raw):l.K));
                return want.Length>0&&field.Contains(want);
            }
            internal PointF? FinalNext {
                get {
                    if(!Final||Focused||CaptionEditor)return null;
                    return Unique(l=>NextLabel(l.K)&&l.X>.54&&l.Y>.76&&l.Y<.98)??
                        (Contains("ulozitkoncept","saveasdraft")||CaptionArea.HasValue?(!Share.HasValue?Blue:null):null);
                }
            }
            internal PointF? Share {
                get {
                    if(!Final||Focused||CaptionEditor)return null;
                    return Unique(l=>(l.K=="share"||l.K=="zdielat"||l.K=="post"||l.K=="zverejnit")&&l.Y>.76&&l.Y<.98);
                }
            }
            internal bool Confirmed {
                get{return !Final&&!Picker&&!Blocked&&Lines.Any(l=>l.K=="yourreelhasbeenshared"||l.K=="yourreelwasshared"||l.K=="reelshared"||l.K=="reelzverejneny"||l.K=="vasreelbolzdielany"||l.K=="vasreelbolzverejneny"||l.K=="reelbolzverejneny"||l.K=="reelbolzdielany"||l.K=="vasreelboluspesnezverejneny");}
            }
        }
        static PostScene ReadPostScene(Bitmap b){
            if(!IgFrame(b)||b.Width<320)throw new IOException("Post Reel: neočakávaný rozmer obrazovky.");
            var words=new List<PostLabel>();var lines=new List<PostLabel>();
            ScanPostBand(b,new Rectangle(0,0,b.Width,b.Height),words,lines,false);
            var blueBounds=FindBlueBounds(b);
            PointF? blue=blueBounds.HasValue?new PointF(blueBounds.Value.Left+blueBounds.Value.Width*.5f,blueBounds.Value.Top+blueBounds.Value.Height*.5f):(PointF?)null;
            var keyboardRows=FindKeyboardRows(b)??KnownTallKeyboardRows(b)??KnownTallNumericRows(b);
            var scene=new PostScene{Words=words.ToArray(),Lines=lines.ToArray(),Blue=blue,BlueBounds=blueBounds,CaptionArea=FindCaptionArea(b,blue),KeyboardRows=keyboardRows,VisualShift=FindShiftState(b,keyboardRows),VisualNumeric=FindKeyboardMode(b,keyboardRows)};
            // Small gray Slovak labels can disappear in the full native frame.
            // OCR cropped bands separately at readable scale and map results
            // back to the original normalized iPhone screen.
            if(blue.HasValue||scene.CaptionEditor||scene.Focused||scene.KeyboardRows!=null){
                ScanPostBand(b,new Rectangle(0,0,b.Width,(int)(b.Height*.19)),words,lines,true);
                ScanPostBand(b,new Rectangle(0,(int)(b.Height*.40),b.Width,(int)(b.Height*.32)),words,lines,true);
                if(blue.HasValue)ScanPostBand(b,new Rectangle(0,(int)(b.Height*.60),b.Width,(int)(b.Height*.38)),words,lines,true);
                if(scene.CaptionEditor||scene.KeyboardRows!=null)ScanPostBand(b,new Rectangle(0,(int)(b.Height*.085),b.Width,(int)(b.Height*.24)),words,lines,true);
                if(scene.KeyboardRows!=null)ScanPostBand(b,new Rectangle(0,(int)(b.Height*.56),b.Width,(int)(b.Height*.39)),words,lines,true);
            }
            scene.Words=words.ToArray();scene.Lines=lines.ToArray();
            // The user-calibrated tall iPhone keyboard remains a valid grid
            // when OCR sees the caption editor and confirms real keyboard
            // labels, even if a single frame makes keycap segmentation fail.
            // Never reuse this grid on a final composer, or a different aspect.
            if(scene.KeyboardRows==null&&scene.CaptionEditor&&scene.Focused&&IgFrame(b)&&
                Math.Abs((double)b.Height/b.Width-2.164)<.045){
                scene.KeyboardRows=new[]{.688f,.751f,.815f};
                scene.VisualShift=FindShiftState(b,scene.KeyboardRows);
                scene.VisualNumeric=FindKeyboardMode(b,scene.KeyboardRows);
            }
            return scene;
        }
        static void ScanPostBand(Bitmap b,Rectangle area,List<PostLabel> words,List<PostLabel> lines,bool magnify){
            using(var crop=b.Clone(area,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var scaled=magnify?new Bitmap(crop,Math.Min(1600,Math.Max(900,crop.Width)),Math.Min(1200,Math.Max(1,(int)(crop.Height*(double)Math.Min(1600,Math.Max(900,crop.Width))/crop.Width)))):new Bitmap(crop)){
                var result=Reader.Scan(scaled);
                Func<double,float> x=v=>(float)((area.X+v*area.Width/scaled.Width)/b.Width);
                Func<double,float> y=v=>(float)((area.Y+v*area.Height/scaled.Height)/b.Height);
                Action<List<PostLabel>,PostLabel> add=(list,label)=>{
                    if(!list.Any(l=>l.K==label.K&&Math.Abs(l.Y-label.Y)<.012&&Math.Abs(l.X-label.X)<.035))list.Add(label);
                };
                foreach(var line in result.Lines){
                    if(line.Words.Count==0)continue;
                    foreach(var w in line.Words){var r=w.BoundingRect;add(words,new PostLabel(w.Text,x(r.X+r.Width*.5),y(r.Y+r.Height*.5)));}
                    var first=line.Words[0].BoundingRect;var last=line.Words[line.Words.Count-1].BoundingRect;
                    add(lines,new PostLabel(line.Text,x((first.X+last.X+last.Width)*.5),y(first.Y+first.Height*.5)));
                }
            }
        }
        // Slovak dark composer: left draft button aligned with the blue CTA,
        // three gray chips just below the blank caption field, centered cover.
        // This geometric cue locates the actual caption field without needing
        // OCR to read the tiny gray placeholder.
        static PointF? FindCaptionArea(Bitmap b,PointF? blue){
            if(!blue.HasValue||blue.Value.X<.62||blue.Value.Y<.84)return null;
            int w=b.Width,h=b.Height;
            Func<Color,bool> gray=c=>c.R>=24&&c.G>=27&&c.B>=29&&c.R<105&&c.G<105&&c.B<115&&Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<42;
            int draft=0;
            for(int i=0;i<20;i++)if(gray(b.GetPixel((int)(w*(.07+i*.019)),(int)(h*blue.Value.Y))))draft++;
            if(draft<10)return null;
            var hit=new List<float>();
            int step=Math.Max(1,w/260);
            for(int y=(int)(h*.49);y<h*.735;y+=step){
                var runs=new List<Tuple<int,int>>();
                int start=-1;
                for(int x=(int)(w*.035);x<w*.79;x+=step){
                    bool on=gray(b.GetPixel(x,y));
                    if(on&&start<0)start=x;
                    if(!on&&start>=0){if(x-start>w*.105&&x-start<w*.32)runs.Add(Tuple.Create(start,x));start=-1;}
                }
                if(runs.Count==3&&runs[0].Item1<w*.13&&runs[2].Item2>w*.55&&runs[2].Item2<w*.79)hit.Add(y/(float)h);
            }
            if(hit.Count<3)return null;
            var chipY=hit[hit.Count/2];
            if(chipY<.515f||chipY>.72f)return null;
            return new PointF(.17f,chipY-.11f);
        }
        // Native dark iOS keyboard: detect three rows of separate light-gray
        // keycaps. Read actual row positions, scaled to the current frame.
        static float[] FindKeyboardRows(Bitmap b){
            int w=b.Width,h=b.Height,step=Math.Max(1,w/260);
            Func<Color,bool> key=c=>Math.Min(c.R,Math.Min(c.G,c.B))>=65&&Math.Max(c.R,Math.Max(c.G,c.B))<=180&&
                Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<35;
            var ys=new List<int>();
            for(int y=(int)(h*.58);y<h*.91;y+=step){
                int start=-1,n=0;
                for(int x=(int)(w*.015);x<w*.985;x+=step){
                    bool on=key(b.GetPixel(x,y));
                    if(on&&start<0)start=x;
                    if(!on&&start>=0){if(x-start>w*.045&&x-start<w*.15)n++;start=-1;}
                }
                if(n>=7)ys.Add(y);
            }
            var groups=new List<List<int>>();
            foreach(int y in ys){
                if(groups.Count==0||y-groups.Last().Last()>step*5)groups.Add(new List<int>());
                groups.Last().Add(y);
            }
            var rows=groups.Where(g=>g.Count>=3&&g.Last()-g.First()<w*.15).Select(g=>(float)g.Average()/h).ToArray();
            if(rows.Length!=3||rows[1]-rows[0]<.035||rows[1]-rows[0]>.12||rows[2]-rows[1]<.035||rows[2]-rows[1]>.12)return null;
            return rows;
        }
        // The tall iPhone 12 Pro keyboard in the user's screen has key
        // centers at .688, .751, .815 and .879. Use this calibrated grid
        // only after confirming the three visible rows of physical keycaps.
        static float[] KnownTallKeyboardRows(Bitmap b){
            if(Math.Abs((double)b.Height/b.Width-2.164)>.045)return null;
            var rows=new[]{.688f,.751f,.815f};
            int[] n={10,9,7};float[] x={.05f,.10f,.20f};
            for(int r=0;r<3;r++){
                int pass=0;
                for(int i=0;i<n[r];i++){
                    float cx=x[r]+.1f*i;int gray=0;
                    foreach(float dx in new[]{-.027f,.027f})
                    foreach(float dy in new[]{-.012f,0f,.012f}){
                        var c=b.GetPixel((int)((cx+dx)*b.Width),(int)((rows[r]+dy)*b.Height));
                        if(Math.Min(c.R,Math.Min(c.G,c.B))>=65&&Math.Max(c.R,Math.Max(c.G,c.B))<=180&&
                           Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<35)gray++;
                    }
                    if(gray>=3)pass++;
                }
                if(pass<n[r]-2)return null;
            }
            return rows;
        }
        // iPhone numeric keyboard has two ten-key rows and five wide
        // punctuation keys in the third row. Validate the first two rows and
        // the wider third row before using the measured touch grid.
        static float[] KnownTallNumericRows(Bitmap b){
            if(Math.Abs((double)b.Height/b.Width-2.164)>.045)return null;
            var rows=new[]{.688f,.751f,.815f};
            Func<float,float,bool> cap=(cx,cy)=>{
                int gray=0;
                foreach(float dx in new[]{-.027f,.027f})
                foreach(float dy in new[]{-.012f,0f,.012f}){
                    var c=b.GetPixel((int)((cx+dx)*b.Width),(int)((cy+dy)*b.Height));
                    if(Math.Min(c.R,Math.Min(c.G,c.B))>=65&&Math.Max(c.R,Math.Max(c.G,c.B))<=180&&
                       Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<35)gray++;
                }
                return gray>=3;
            };
            for(int r=0;r<2;r++)if(Enumerable.Range(0,10).Count(i=>cap(.05f+i*.1f,rows[r]))<8)return null;
            if(Enumerable.Range(0,5).Count(i=>cap(.218f+i*.141f,rows[2]))<4)return null;
            return rows;
        }
        // Shift ON: a pale key with a dark arrow; Shift OFF: dark key
        // with a white arrow. Sample the key's sides, not its glyph.
        static bool? FindShiftState(Bitmap b,float[] rows){
            if(rows==null||rows.Length!=3)return null;
            float y=rows[2];int bright=0,gray=0,total=0;
            foreach(float x in new[]{.024f,.034f,.084f,.095f})
            foreach(float dy in new[]{-.015f,-.008f,0f,.008f,.015f}){
                if(y+dy>=1||y+dy<=0)continue;
                var c=b.GetPixel((int)(x*b.Width),(int)((y+dy)*b.Height));total++;
                int min=Math.Min(c.R,Math.Min(c.G,c.B)),max=Math.Max(c.R,Math.Max(c.G,c.B));
                if(min>=178&&max-min<=42)bright++;
                if(min>=48&&max<=169&&max-min<=40)gray++;
            }
            if(total<15)return null;
            if(bright>=total*.55)return true;
            if(gray>=total*.55&&bright<=total*.20)return false;
            return null;
        }
        // Numeric row 2 has ten keys centered on .05,.15,...; alphabetic
        // row 2 has nine centered on .10,.20,... . Compare actual keycaps.
        // On the Instagram keyboard the numeric return key also occupies the
        // space of the alpha keyboard's separate @ and # buttons.
        static bool? FindKeyboardMode(Bitmap b,float[] rows){
            if(rows==null||rows.Length!=3)return null;
            Func<float,float,double> fill=(x,y)=>{
                int hit=0,total=0;
                foreach(float dy in new[]{-.019f,-.013f,-.007f,.007f,.013f,.019f}){
                    float yy=y+dy;if(yy<0||yy>=1)continue;
                    var c=b.GetPixel((int)(x*b.Width),(int)(yy*b.Height));total++;
                    if(Math.Min(c.R,Math.Min(c.G,c.B))>=65&&Math.Max(c.R,Math.Max(c.G,c.B))<=180&&
                        Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<35)hit++;
                }
                return total==0?0:hit/(double)total;
            };
            var y2=rows[1];
            double numbers=Enumerable.Range(0,10).Average(i=>fill(.05f+.1f*i,y2));
            double letters=Enumerable.Range(0,9).Average(i=>fill(.10f+.1f*i,y2));
            if(numbers>.67&&numbers-letters>.28)return true;
            if(letters>.67&&letters-numbers>.28)return false;
            float bottom=rows[2]+(rows[2]-rows[0])*.5f;
            if(bottom>.84&&bottom<.94&&fill(.81f,bottom)>.65&&fill(.94f,bottom)>.65){
                double middle=fill(.875f,bottom);
                if(middle>.82)return true;
                if(middle<.18)return false;
            }
            return null;
        }
        // Find an actual blue button, not a guessed coordinate. Require a solid
        // lower-right region of the size and aspect used for Instagram Next.
        static PointF? FindBlueButton(Bitmap b){
            var bounds=FindBlueBounds(b);
            return bounds.HasValue?new PointF(bounds.Value.Left+bounds.Value.Width*.5f,bounds.Value.Top+bounds.Value.Height*.5f):(PointF?)null;
        }
        static RectangleF? FindBlueBounds(Bitmap b){
            int w=b.Width,h=b.Height;
            var runs=new List<Tuple<int,int,int>>();
            int stride=Math.Max(1,w/260);
            for(int y=(int)(h*.80);y<h*.975;y+=stride){
                int first=-1,last=-1;int count=0;
                for(int x=(int)(w*.49);x<w*.98;x+=stride){
                    var c=b.GetPixel(x,y);
                    if(c.B>150&&c.B-c.R>47&&c.B-c.G>40){if(first<0)first=x;last=x;count++;}
                }
                if(first>=0&&last-first>w*.10&&last-first<w*.49&&count*stride>(last-first)*.67)runs.Add(Tuple.Create(y,first,last));
            }
            if(runs.Count<Math.Max(3,w/100))return null;
            var groups=new List<List<Tuple<int,int,int>>>();
            foreach(var r in runs){
                if(groups.Count==0||r.Item1-groups.Last().Last().Item1>stride*2)groups.Add(new List<Tuple<int,int,int>>());
                groups.Last().Add(r);
            }
            var boxes=groups.Where(g=>g.Last().Item1-g.First().Item1>w*.045&&g.Last().Item1-g.First().Item1<w*.20).ToArray();
            if(boxes.Length!=1)return null;
            var mid=boxes[0][boxes[0].Count/2];
            return RectangleF.FromLTRB(mid.Item2/(float)w,boxes[0].First().Item1/(float)h,mid.Item3/(float)w,boxes[0].Last().Item1/(float)h);
        }
        // Every supported character is entered by a touch on an actual iOS key.
        // OCR supplies row locations; the standard QWERTY grid is used only
        // for a row whose labels were recognized.
        static PointF? KeyWord(PostScene s,Func<PostLabel,bool> match){
            return s.Unique(l=>l.Y>.55&&l.Y<.955&&match(l));
        }
        static float? RowY(PostScene s,string row){
            var words=s.Words.Where(l=>l.Y>.55&&l.Y<.92&&l.Raw.Length==1&&row.Contains(Char.ToLowerInvariant(l.Raw[0]))).ToArray();
            var group=words.Select(w=>words.Where(l=>Math.Abs(l.Y-w.Y)<.025).ToArray()).OrderByDescending(a=>a.Length).FirstOrDefault();
            if(group!=null&&group.Select(l=>l.K).Distinct().Count()>=3)return group.Average(l=>l.Y);
            var lines=s.Lines.Where(l=>l.Y>.55&&l.Y<.92&&l.K.Length>=4&&l.K.All(c=>row.Contains(c))&&l.K.Distinct().Count()>=4).ToArray();
            if(lines.Length==1)return lines[0].Y;
            return null;
        }
        static bool? UpperKeys(PostScene s){
            if(s.VisualShift.HasValue)return s.VisualShift;
            var letters=s.Words.Where(l=>l.Y>.55&&l.Y<.88&&l.Raw.Length==1&&Char.IsLetter(l.Raw[0])).ToArray();
            if(letters.Length<4)letters=s.Lines.Where(l=>l.Y>.55&&l.Y<.88&&l.Raw.Length>=4&&l.Raw.All(c=>Char.IsLetter(c)||Char.IsWhiteSpace(c))).SelectMany(l=>l.Raw.Where(Char.IsLetter).Select(c=>new PostLabel(c.ToString(),l.X,l.Y))).ToArray();
            if(letters.Length<4)return null;
            int up=letters.Count(l=>Char.IsUpper(l.Raw[0]));
            if(up*4>=letters.Length*3)return true;
            if((letters.Length-up)*4>=letters.Length*3)return false;
            return null;
        }
        static bool? KeyboardMode(PostScene s){
            // Physical layout takes precedence over noisy OCR and suggestions.
            if(s.VisualNumeric.HasValue)return s.VisualNumeric;
            var abc=KeyWord(s,l=>l.K=="abc"&&l.X<.18&&l.Y>.80);
            if(abc.HasValue)return true;
            var nums=KeyWord(s,l=>l.K=="123"&&l.X<.18&&l.Y>.80);
            if(nums.HasValue)return false;
            var rows=s.KeyboardRows;
            float top=rows!=null?rows[0]:.688f;
            var digits=s.Words.Where(l=>Math.Abs(l.Y-top)<.026&&l.Raw.Length==1&&Char.IsDigit(l.Raw[0])).Select(l=>l.Raw).Distinct().Count();
            if(digits>=5)return true;
            if(UpperKeys(s).HasValue&&s.Words.Count(l=>Math.Abs(l.Y-top)<.026&&l.Raw.Length==1&&Char.IsLetter(l.Raw[0]))>=4)return false;
            if(s.Lines.Any(l=>Math.Abs(l.Y-top)<.035&&(l.K.Contains("qwert")||l.K.Contains("qwertz"))))return false;
            return null;
        }
        static bool NumericKeys(PostScene s){return KeyboardMode(s)==true;}
        static float? BottomKeyY(PostScene s){
            var r=s.KeyboardRows;
            return r!=null?(float?)(r[2]+(r[2]-r[0])*.5f):null;
        }
        static PointF? LetterTarget(PostScene s,char ch){
            char lower=Char.ToLowerInvariant(ch);
            var direct=KeyWord(s,l=>l.Raw.Length==1&&Char.ToLowerInvariant(l.Raw[0])==lower);
            // The first row differentiates QWERTY from QWERTZ. The user-
            // verified keyboard is QWERTY; prefer actual calibrated positions
            // when keycaps are visible rather than unreliable single-letter OCR.
            var qwertz=s.Words.Any(l=>l.K=="z"&&l.Y>.55&&l.Y<.74&&l.X>.40&&l.X<.65)||s.Lines.Any(l=>l.K.Contains("qwertz")&&l.Y>.55);
            var rows=new[]{qwertz?"qwertzuiop":"qwertyuiop","asdfghjkl",qwertz?"yxcvbnm":"zxcvbnm"};
            for(int i=0;i<rows.Length;i++){
                int k=rows[i].IndexOf(lower);if(k<0)continue;
                float cx=(i==0?.05f:i==1?.10f:.20f)+k*.1f;
                if(s.KeyboardRows!=null){
                    float cy=s.KeyboardRows[i];
                    if(direct.HasValue&&Math.Abs(direct.Value.X-cx)<.055&&Math.Abs(direct.Value.Y-cy)<.025)return direct;
                    return new PointF(cx,cy);
                }
                if(direct.HasValue)return direct;
                var y=RowY(s,rows[i]);if(!y.HasValue)return null;
                return new PointF(cx,y.Value);
            }
            return null;
        }
        static PointF? SymbolTarget(PostScene s,char ch){
            var exact=KeyWord(s,l=>l.Raw==ch.ToString());
            if(exact.HasValue)return exact;
            if(ch==' '){
                exact=KeyWord(s,l=>l.K=="space"||l.K=="medzera");
                if(exact.HasValue)return exact;
                var bottom=BottomKeyY(s);return bottom.HasValue?new PointF(.50f,bottom.Value):(PointF?)null;
            }
            if(!NumericKeys(s)){
                var bottom=BottomKeyY(s);
                if(bottom.HasValue&&s.CaptionEditor){
                    // The Instagram caption keyboard has @ and # beside Space.
                    if(ch=='@')return new PointF(.81f,bottom.Value);
                    if(ch=='#')return new PointF(.94f,bottom.Value);
                }
                return null;
            }
            // The observed UK/QWERTY numeric screen uses the ten-key row:
            // - / : ; ( ) £ & @ " . OCR need not see single punctuation glyphs
            // when the numeric mode and physical rows have been verified.
            const string symbols="-/:;()£&@\"";
            int symbol=symbols.IndexOf(ch);
            if(symbol>=0){
                if(s.KeyboardRows!=null)return new PointF(.05f+.1f*symbol,s.KeyboardRows[1]);
                var keys=s.Words.Where(l=>l.Y>.55&&l.Y<.89&&l.Raw.Length==1&&symbols.Contains(l.Raw)).ToArray();
                var row=keys.Select(k=>keys.Where(l=>Math.Abs(l.Y-k.Y)<.025).ToArray()).OrderByDescending(r=>r.Length).FirstOrDefault();
                if(row!=null&&row.Length>=3)return new PointF(.05f+.1f*symbol,row.Average(l=>l.Y));
            }
            const string punctuation=".,?!'";
            int punct=punctuation.IndexOf(ch);
            if(punct>=0){
                if(s.KeyboardRows!=null)return new PointF(.218f+.141f*punct,s.KeyboardRows[2]);
                var keys=s.Words.Where(l=>l.Y>.62&&l.Y<.89&&l.Raw.Length==1&&punctuation.Contains(l.Raw)).ToArray();
                var row=keys.Select(k=>keys.Where(l=>Math.Abs(l.Y-k.Y)<.025).ToArray()).OrderByDescending(r=>r.Length).FirstOrDefault();
                if(row!=null&&row.Length>=2)return new PointF(.218f+.141f*punct,row.Average(l=>l.Y));
            }
            string digits="1234567890";
            int ix=digits.IndexOf(ch);
            if(ix>=0){var y=RowY(s,digits)??(s.KeyboardRows!=null?(float?)s.KeyboardRows[0]:null);if(y.HasValue)return new PointF(.05f+.1f*ix,y.Value);}
            return null;
        }
        async Task TapKeyboard(PointF target){
            await PostRegionTap("keyboard",target,PostTapRegions.Around(target,.012f,.010f*phone.w/phone.h),110,65);
        }
        RectangleF BlueTapArea(PostScene scene,PointF center){
            if(scene.BlueBounds.HasValue&&scene.BlueBounds.Value.Contains(center))
                return PostTapRegions.Inset(scene.BlueBounds.Value,.18f,.24f);
            return PostTapRegions.Around(center,.017f,.012f*phone.w/phone.h);
        }
        async Task<PostScene> SwitchKeyboardMode(PostScene current,bool toNumbers){
            // Never double-tap the toggle blindly. Check the actual keyboard
            // before each attempt and retry only if it is still the other mode.
            string error=toNumbers?"Post Reel: numerická klávesnica sa nepotvrdila.":"Post Reel: chýba písmenová klávesnica.";
            for(int attempt=0;attempt<2;attempt++){
                var mode=KeyboardMode(current);
                if(mode==toNumbers)return current;
                if(!mode.HasValue||!current.CaptionEditor||!current.Focused)throw new IOException(error);
                var bottom=BottomKeyY(current);
                PointF? toggle=bottom.HasValue?new PointF(.058f,bottom.Value):
                    KeyWord(current,l=>l.K==(toNumbers?"123":"abc")&&l.X<.18&&l.Y>.80);
                if(!toggle.HasValue)throw new IOException(error);
                // The verified lower-left modifier has a small hit target.
                // Keep the tap near its center rather than a recognition box edge.
                await PostRegionTap("keyboard-mode",toggle.Value,PostTapRegions.Around(toggle.Value,.004f,.003f),400,85);
                try{return await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s)==toNumbers,7,error);}
                catch(IOException){if(attempt==1)throw;}
                current=await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s).HasValue,5,error);
                if(KeyboardMode(current)==toNumbers)return current;
            }
            throw new IOException(error);
        }
        static char LatinBase(char ch){
            if(Char.IsSurrogate(ch))return ch;
            var decomposed=ch.ToString().Normalize(NormalizationForm.FormD);
            if(decomposed.Length>1&&decomposed.Skip(1).All(c=>System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.NonSpacingMark)){
                var c=decomposed[0];if(c>='a'&&c<='z'||c>='A'&&c<='Z')return c;
            }
            return ch;
        }
        static string AccentTextKey(string text){
            return new string(text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Where(Char.IsLetterOrDigit).ToArray());
        }
        static PointF? AccentChoice(IEnumerable<PostLabel> labels,PointF origin,char desired){
            string expected=desired.ToString().Normalize(NormalizationForm.FormC);
            var hits=labels.Where(l=>l.Raw.Normalize(NormalizationForm.FormC)==expected&&l.Y<origin.Y-.024f&&
                l.Y>origin.Y-.19f&&l.X>.015f&&l.X<.985f&&Math.Abs(l.X-origin.X)<.80f).ToArray();
            if(hits.Length==0)return null;
            if(hits.Any(l=>Math.Abs(l.X-hits[0].X)>.045f||Math.Abs(l.Y-hits[0].Y)>.028f))return null;
            return new PointF(hits[0].X,hits[0].Y);
        }
        static bool PopupChanged(Bitmap before,Bitmap after,PointF point){
            if(before.Width!=after.Width||before.Height!=after.Height)return false;
            int samples=0,changed=0;
            foreach(float dx in new[]{-.035f,-.020f,0f,.020f,.035f})
            foreach(float dy in new[]{-.024f,-.011f,0f,.011f,.024f}){
                int x=(int)((point.X+dx)*before.Width),y=(int)((point.Y+dy)*before.Height);
                if(x<0||y<0||x>=before.Width||y>=before.Height)continue;
                samples++;
                var a=before.GetPixel(x,y);var b=after.GetPixel(x,y);
                if(Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>75)changed++;
            }
            return samples>=12&&changed>=5;
        }
        static PointF? ReadAccentPopup(Bitmap before,Bitmap after,PointF origin,char desired){
            int h=after.Height,w=after.Width;
            int top=Math.Max(0,(int)((origin.Y-.19f)*h)),bottom=Math.Min(h,(int)((origin.Y-.018f)*h));
            if(bottom-top<15)return null;
            var region=new Rectangle(0,top,w,bottom-top);
            using(var crop=after.Clone(region,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var magnified=new Bitmap(crop,Math.Min(2400,crop.Width*2),Math.Max(1,(int)(crop.Height*(double)Math.Min(2400,crop.Width*2)/crop.Width)))){
                foreach(var language in new[]{"sk",null}){
                    var res=Reader.Scan(magnified,language);
                    var labels=new List<PostLabel>();
                    foreach(var line in res.Lines)foreach(var word in line.Words){
                        var r=word.BoundingRect;
                        labels.Add(new PostLabel(word.Text,(float)((r.X+r.Width*.5)*region.Width/magnified.Width/w),
                            (float)((top+(r.Y+r.Height*.5)*region.Height/magnified.Height)/h)));
                    }
                    var pt=AccentChoice(labels,origin,desired);
                    if(pt.HasValue&&PopupChanged(before,after,pt.Value))return pt;
                }
            }
            return ObservedSAccent(before,after,origin,desired);
        }
        static PointF? ObservedSAccent(Bitmap before,Bitmap after,PointF origin,char desired){
            // User provided the actual iPhone 12 Pro lowercase s menu:
            // six horizontally arranged options, selected blue s at left,
            // š at the rightmost slot. Do not extrapolate to other menus.
            if(desired!='š'||Math.Abs((double)after.Height/after.Width-2.164)>.045||
                origin.X<.15f||origin.X>.25f||origin.Y<.70f||origin.Y>.80f)return null;
            int w=after.Width,h=after.Height,step=Math.Max(1,w/260);
            Func<Color,bool> blue=c=>c.B>155&&c.B-c.R>47&&c.B-c.G>25;
            int minX=w,maxX=-1,minY=h,maxY=-1,n=0;
            for(int y=(int)((origin.Y-.115f)*h);y<(origin.Y-.022f)*h;y+=step)
            for(int x=(int)((origin.X-.09f)*w);x<(origin.X+.09f)*w;x+=step){
                if(x<0||y<0||x>=w||y>=h||!blue(after.GetPixel(x,y)))continue;
                n++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
            }
            if(n<15||maxX-minX<w*.045||maxX-minX>w*.13||maxY-minY<h*.02||maxY-minY>h*.073)return null;
            float cx=(minX+maxX)*.5f/w,cy=(minY+maxY)*.5f/h;
            if(Math.Abs(cx-origin.X)>.065f)return null;
            // Find the newly drawn gray popover edge across the strip above
            // the letters; the right edge must match the six-option menu.
            int right=-1;
            for(int x=(int)((cx+.35f)*w);x<Math.Min(w-1,(int)((cx+.70f)*w));x+=step){
                int hit=0;
                foreach(float dy in new[]{-.020f,-.015f,-.010f,.010f,.015f,.020f}){
                    int y=(int)((cy+dy)*h);if(y<0||y>=h)continue;
                    var a=before.GetPixel(x,y);var b=after.GetPixel(x,y);
                    int min=Math.Min(b.R,Math.Min(b.G,b.B)),max=Math.Max(b.R,Math.Max(b.G,b.B));
                    if(min>=53&&max<=185&&max-min<=38&&Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>42)hit++;
                }
                if(hit>=3)right=x;
            }
            if(right<0)return null;
            float edge=right/(float)w,span=edge-cx;
            if(span<.48f||span>.66f)return null;
            var target=new PointF(edge-span/11f,cy);
            return PopupChanged(before,after,target)?target:(PointF?)null;
        }
        async Task TapAccent(PointF baseKey,char desired){
            await Identity();
            using(var before=await Fresh(phone,stop.Token)){
                PointF release=baseKey;bool selected=false;
                Check();phone.Touch(1,baseKey.X,baseKey.Y);
                try{
                    // iOS accent menu opens by holding the letter, then
                    // sliding that same touch to the visible glyph.
                    await Delay(720);
                    for(int i=0;i<3;i++){
                        using(var popup=await Fresh(phone,stop.Token)){
                            var hit=await Task.Run(()=>ReadAccentPopup(before,popup,baseKey,desired));Check();
                            if(hit.HasValue){
                                release=hit.Value;phone.Touch(1,release.X,release.Y);await Delay(120);selected=true;break;
                            }
                        }
                        if(i<2)await Delay(220);
                    }
                }finally{if(phone.ready)phone.Touch(0,release.X,release.Y);}
                if(!selected)throw new IOException("Post Reel: znak „"+desired+"“ sa v ponuke diakritiky nepodarilo overiť. Skontroluj rozpracovaný popis; nič nepublikujem.");
            }
            await Delay(230);
        }
        async Task TypeCaptionTouches(string caption){
            foreach(char ch in caption){
                Check();
                var current=await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s).HasValue,8,"Post Reel: režim klávesnice už nie je overený.");
                PointF? key=null;
                char baseChar=LatinBase(ch);
                bool letter=(baseChar>='a'&&baseChar<='z')||(baseChar>='A'&&baseChar<='Z');
                bool accent=letter&&baseChar!=ch;
                if(accent){
                    var direct=KeyWord(current,l=>l.Raw.Normalize(NormalizationForm.FormC)==ch.ToString().Normalize(NormalizationForm.FormC));
                    if(direct.HasValue&&!NumericKeys(current)){await TapKeyboard(direct.Value);continue;}
                }
                if(letter){
                    if(NumericKeys(current))current=await SwitchKeyboardMode(current,false);
                    var upper=UpperKeys(current);
                    if(!upper.HasValue&&!KeyWord(current,l=>l.Raw==baseChar.ToString()).HasValue){
                        current=await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s)==false&&
                            (UpperKeys(s).HasValue||KeyWord(s,l=>l.Raw==baseChar.ToString()).HasValue),7,
                            "Post Reel: Shift alebo písmeno ešte nie je overené.");
                        upper=UpperKeys(current);
                    }
                    if(upper.HasValue){
                        if(upper.Value!=Char.IsUpper(baseChar)){
                            var y=current.KeyboardRows!=null?(float?)current.KeyboardRows[2]:RowY(current,"zxcvbnmy");
                            if(!y.HasValue)throw new IOException("Post Reel: neviem overiť Shift.");
                            await TapKeyboard(new PointF(.052f,y.Value));
                            current=await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s)==false&&UpperKeys(s)==Char.IsUpper(baseChar),7,"Post Reel: Shift sa nepotvrdil.");
                        }
                        key=LetterTarget(current,baseChar);
                    }else{
                        // Fallback only if OCR has the exact visible character.
                        key=KeyWord(current,l=>l.Raw==baseChar.ToString());
                        if(!key.HasValue)throw new IOException("Post Reel: neviem overiť Shift ani veľkosť písmen.");
                    }
                }else{
                    key=SymbolTarget(current,ch);
                    if(!key.HasValue&&!NumericKeys(current)&&ch!=' '){
                        current=await SwitchKeyboardMode(current,true);
                        key=SymbolTarget(current,ch);
                    }
                }
                if(!key.HasValue){
                    // No touch has been sent for this character. Read another
                    // frame and retry locating the target, not the character.
                    current=await WaitPost(s=>s.CaptionEditor&&s.Focused&&KeyboardMode(s).HasValue,7,"Post Reel: klávesnica už nie je otvorená.");
                    if(letter){
                        if(NumericKeys(current))current=await SwitchKeyboardMode(current,false);
                        var upper=UpperKeys(current);
                        if(upper.HasValue&&upper.Value==Char.IsUpper(baseChar))key=LetterTarget(current,baseChar);
                        else key=KeyWord(current,l=>l.Raw==baseChar.ToString());
                    }else key=SymbolTarget(current,ch);
                    if(!key.HasValue){
                        try{File.WriteAllText(Path.Combine(folder,"post-reel-diagnostic.txt"),DateTime.Now.ToString("s")+
                            " Unconfirmed key. Editor="+current.CaptionEditor+" Keyboard="+current.Focused+" Numeric="+KeyboardMode(current)+
                            " Shift="+current.VisualShift+" Rows="+(current.KeyboardRows==null?"unknown":String.Join(",",current.KeyboardRows)));}
                        catch(IOException){}catch(UnauthorizedAccessException){}
                        throw new IOException("Post Reel: kláves pre znak „"+ch+"“ sa nepotvrdil. Popis ostal otvorený, nič nepublikujem.");
                    }
                }
                if(accent)await TapAccent(key.Value,ch);else await TapKeyboard(key.Value);
            }
        }
        async Task<PostScene> WaitPost(Func<PostScene,bool> match,int seconds,string error){
            var timer=System.Diagnostics.Stopwatch.StartNew();
            PostScene last=null;
            do{
                Check();
                using(var b=await Fresh(phone,stop.Token)){
                    var s=await Task.Run(()=>ReadPostScene(b));Check();last=s;
                    if(s.Blocked)throw new IOException("Post Reel: Instagram zobrazuje výzvu alebo chybu. Skontroluj telefón ručne.");
                    if(match(s))return s;
                }
                await Delay(400);
            }while(timer.Elapsed.TotalSeconds<seconds);
            if(last!=null){
                // No captions, pictures or account contents are written to the
                // diagnostic; only detector flags and target coordinates.
                try{File.WriteAllText(Path.Combine(folder,"post-reel-diagnostic.txt"),DateTime.Now.ToString("s")+" "+error+
                    Environment.NewLine+"Final="+last.Final+" Caption="+last.Caption+" Blue="+last.Blue+" CaptionArea="+last.CaptionArea+
                    " Editor="+last.CaptionEditor+" Keyboard="+last.Focused+" Numeric="+KeyboardMode(last)+" VisualNumeric="+last.VisualNumeric+" Shift="+last.VisualShift+" Rows="+(last.KeyboardRows==null?"unknown":String.Join(",",last.KeyboardRows))+" Next="+last.Next+" Share="+last.Share+" FinalNext="+last.FinalNext);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            throw new IOException(error);
        }
        async Task CompleteReel(string caption,bool resumeFocused=false){
            Note("Post Reel: čakám na editor alebo caption");
            await Identity();
            var scene=await WaitPost(s=>s.Next.HasValue||s.Caption.HasValue||(resumeFocused&&s.CaptionEditor&&s.Focused),18,"Post Reel: ďalšie Next sa nepodarilo overiť.");
            if(scene.Next.HasValue){
                var pt=scene.Next.Value;await PostRegionTap("editor-next",pt,BlueTapArea(scene,pt));
                scene=await WaitPost(s=>s.Caption.HasValue,22,"Post Reel: obrazovka s captionom nebola overená.");
            }
            PostScene focused;
            if(resumeFocused&&scene.CaptionEditor&&scene.Focused)focused=scene;
            else{
                var box=scene.Caption.Value;
                var area=RectangleF.FromLTRB(.10f,Math.Max(.10f,box.Y-.012f),.69f,Math.Min(.72f,box.Y+.012f));
                await PostRegionTap("caption",box,area);
                focused=await WaitPost(s=>s.Focused,12,"Post Reel: klik na popis prebehol, klávesnica sa nepotvrdila.");
            }
            if(focused.CaptionEditor&&focused.Lines.Any(l=>l.Y>.09&&l.Y<.30&&l.K.Length>0&&
                !l.K.Contains("pridajtetitulok")&&!l.K.Contains("writeacaption")&&!l.K.Contains("napistepopis")&&!l.K.Contains("pridatpopis")&&!l.K.Contains("hashtag")&&!l.K.Contains("anketa")&&!l.K.Contains("vyzva")&&!l.K.Contains("poll")&&!l.K.Contains("prompt")))
                throw new IOException("Post Reel: popis už obsahuje text. Skontroluj rozpracovaný Reel, nič nepublikujem.");
            await Identity();
            Note("Post Reel: píšem caption");
            await TypeCaptionTouches(caption);
            scene=await WaitPost(s=>s.CaptionVisible(caption)&&(s.Done.HasValue||s.Share.HasValue||s.FinalNext.HasValue),15,
                "Post Reel: caption sa nepodarilo potvrdiť. Nebolo zverejnené.");
            if(scene.Done.HasValue&&scene.Focused){
                var done=scene.Done.Value;await PostRegionTap("caption-ok",done,PostTapRegions.Around(done,.014f,.012f*phone.w/phone.h));
                scene=await WaitPost(s=>s.Share.HasValue||s.FinalNext.HasValue,12,"Post Reel: tlačidlo Ďalej/Share nebolo overené. Nebolo zverejnené.");
            }else if(!scene.Share.HasValue&&!scene.FinalNext.HasValue) {
                throw new IOException("Post Reel: zatvor klávesnicu ručne. Nebolo zverejnené.");
            }
            await Identity();
            scene=await WaitPost(s=>(s.Share.HasValue||s.FinalNext.HasValue)&&s.CaptionVisible(caption),8,"Post Reel: popis alebo tlačidlo Ďalej sa nepotvrdilo; nič nezverejňujem.");
            if(dryRun){AuditOutcome("Test - bez publikovania","Caption a finalne tlacidlo overene");Note("Test Reel: bez publikovania");return;}
            bool nextStep=scene.FinalNext.HasValue;
            var share=nextStep?scene.FinalNext.Value:scene.Share.Value;
            Note("Post Reel: stláčam posledné "+(nextStep?"Ďalej":"Share")+" (jeden pokus)");
            // A final Next can publish directly or lead to a separate Share
            // screen. Never press the same action a second time.
            try{
                RequireLivePublish(dryRun);AuditOutcome("Odosielanie");await PostRegionTap("final-next-or-share",share,BlueTapArea(scene,share));
                if(nextStep){
                    var after=await WaitPost(s=>s.Confirmed||s.Share.HasValue&&!s.FinalNext.HasValue,55,"Post Reel: výsledok po Ďalej nie je potvrdený.");
                    if(!after.Confirmed){
                        var finish=after.Share.Value;
                        await Identity();
                        RequireLivePublish(dryRun);await PostRegionTap("final-share",finish,BlueTapArea(after,finish));
                        await WaitPost(s=>s.Confirmed,65,"Post Reel: výsledok nie je potvrdený.");
                    }
                }else await WaitPost(s=>s.Confirmed,65,"Post Reel: výsledok nie je potvrdený.");
                AuditOutcome("Zverejnenie potvrdene");Note("Post Reel: zverejnenie potvrdené");
            }catch(Exception e){
                throw new IOException("Post Reel: posledné Ďalej/Share bolo stlačené alebo sa začalo odosielať. Over výsledok na Instagrame, neopakujem.",e);
            }
        }
        static PostScene Fixture(params PostLabel[] labels){return new PostScene{Words=labels,Lines=labels};}
        static PostLabel Lp(string label,float x,float y){return new PostLabel(label,x,y);}
        static void ReelPostTests(){
            PostTapRegions.Tests();PostTiming.Tests();EmojiPreviewTests();
            if(LatinBase('ť')!='t'||LatinBase('á')!='a'||LatinBase('Č')!='C'||LatinBase('ž')!='z'||LatinBase('x')!='x'||LatinBase('-')!='-')throw new Exception("Accent base mapping");
            var choices=new[]{Lp("t",.42f,.64f),Lp("ť",.52f,.64f),Lp("ţ",.62f,.64f)};
            using(var before=new Bitmap(390,844))using(var after=new Bitmap(390,844)){
                using(var g=Graphics.FromImage(before))g.Clear(Color.FromArgb(30,34,36));
                using(var g=Graphics.FromImage(after)){
                    g.Clear(Color.FromArgb(30,34,36));
                    using(var body=new SolidBrush(Color.FromArgb(109,115,117)))g.FillRectangle(body,.11f*390,.65f*844,.69f*390,.075f*844);
                    using(var blue=new SolidBrush(Color.FromArgb(25,142,255)))g.FillRectangle(blue,.161f*390,.663f*844,.078f*390,.046f*844);
                }
                var fallback=ObservedSAccent(before,after,new PointF(.20f,.75f),'š');
                if(!fallback.HasValue||fallback.Value.X<.70f||fallback.Value.X>.79f||ObservedSAccent(before,after,new PointF(.20f,.75f),'ś').HasValue)throw new Exception("Observed s popover mapping");
            }
            var choice=AccentChoice(choices,new PointF(.45f,.69f),'ť');
            if(!choice.HasValue||Math.Abs(choice.Value.X-.52f)>.01||AccentChoice(choices,new PointF(.45f,.69f),'á').HasValue)throw new Exception("Accent selection identity");
            var accentScene=Fixture(Lp("Popis",.49f,.077f),Lp("prichystať",.20f,.14f));
            var plainScene=Fixture(Lp("Popis",.49f,.077f),Lp("prichystat",.20f,.14f));
            if(!accentScene.CaptionVisible("prichystať")||plainScene.CaptionVisible("prichystať"))throw new Exception("Accent verification");
            var next=Fixture(Lp("Edit video",.20f,.83f),Lp("Next",.85f,.88f));
            var final=Fixture(Lp("New reel",.5f,.07f),Lp("Edit cover",.22f,.19f),Lp("Write a caption",.55f,.26f),Lp("Tag people",.2f,.47f),Lp("Add location",.2f,.55f),Lp("Share",.52f,.9f));
            if(!next.Next.HasValue||next.Share.HasValue||!final.Caption.HasValue||!final.Share.HasValue||final.Next.HasValue)throw new Exception("Post Reel states");
            var slovakEditor=Fixture(Lp("Zvuk",.13f,.86f),Lp("Text",.31f,.86f),Lp("Hlas",.48f,.86f),Lp("Titulky",.67f,.86f),Lp("Prekrytie",.87f,.86f),Lp("Ďalej",.86f,.92f));
            var slovakCaption=Fixture(Lp("Nový reel",.5f,.08f),Lp("Upraviť titulnú",.5f,.40f),Lp("Pridajte titulok...",.15f,.49f),Lp("Označiť ľudí",.22f,.69f),Lp("Pridať lokalitu",.22f,.74f),Lp("Premenovať audio",.23f,.80f),Lp("Uložiť koncept",.22f,.92f),Lp("Ďalej",.73f,.92f));
            if(!slovakEditor.Next.HasValue||!slovakCaption.Final||!slovakCaption.Caption.HasValue||!slovakCaption.FinalNext.HasValue||slovakCaption.Next.HasValue)throw new Exception("Slovak screenshot sequence");
            var letters="qwertyuiop".Select((c,i)=>Lp(c.ToString(),.05f+i*.1f,.69f)).Concat("asdfghjkl".Select((c,i)=>Lp(c.ToString(),.10f+i*.1f,.75f))).Concat("zxcvbnm".Select((c,i)=>Lp(c.ToString(),.20f+i*.1f,.82f))).Concat(new[]{Lp("Popis",.49f,.077f),Lp("OK",.94f,.077f),Lp("GM nj",.045f,.134f),Lp("space",.48f,.88f),Lp("123",.045f,.88f),Lp("@",.8f,.88f),Lp("#",.94f,.88f)}).ToArray();
            var keyboard=Fixture(letters);
            if(!keyboard.CaptionEditor||!keyboard.Focused||!keyboard.Done.HasValue||!keyboard.CaptionVisible("GM nj")||UpperKeys(keyboard)!=false||!LetterTarget(keyboard,'g').HasValue||!SymbolTarget(keyboard,' ').HasValue||!SymbolTarget(keyboard,'#').HasValue)throw new Exception("Slovak keyboard taps");
            // Actual measured iPhone 12 Pro keyboard geometry, including
            // the white Shift key shown in the user's screenshot.
            using(var screen=new Bitmap(390,844)){
                using(var g=Graphics.FromImage(screen)){
                    g.Clear(Color.FromArgb(42,47,50));
                    using(var cap=new SolidBrush(Color.FromArgb(111,113,113))){
                        float[] ry={.688f,.751f,.815f};float[] xs={.05f,.10f,.20f};int[] counts={10,9,7};
                        for(int row=0;row<3;row++)for(int col=0;col<counts[row];col++)g.FillRectangle(cap,(xs[row]+col*.1f-.043f)*390,(ry[row]-.024f)*844,.086f*390,.048f*844);
                        g.FillRectangle(Brushes.White,.012f*390,(.815f-.024f)*844,.11f*390,.048f*844);
                    }
                }
                var detected=FindKeyboardRows(screen)??KnownTallKeyboardRows(screen);
                if(detected==null||FindShiftState(screen,detected)!=true||FindKeyboardMode(screen,detected)!=false)throw new Exception("Visual uppercase / letter keyboard");
                var visual=Fixture(Lp("Popis",.49f,.077f),Lp("OK",.94f,.077f));visual.KeyboardRows=detected;visual.VisualShift=true;
                var m=LetterTarget(visual,'M');if(!m.HasValue||Math.Abs(m.Value.X-.8f)>.012||Math.Abs(m.Value.Y-.815f)>.02||UpperKeys(visual)!=true)throw new Exception("No OCR QWERTY target");
                using(var g=Graphics.FromImage(screen))using(var low=new SolidBrush(Color.FromArgb(88,90,90)))g.FillRectangle(low,.012f*390,(.815f-.024f)*844,.11f*390,.048f*844);
                if(FindShiftState(screen,detected)!=false)throw new Exception("Visual lowercase Shift");
                visual.VisualShift=false;if(UpperKeys(visual)!=false||!SymbolTarget(visual,' ').HasValue)throw new Exception("Visual lowercase keyboard");
            }
            // Actual numeric keyboard report: the minus key isn't readable by OCR.
            // After numeric mode (ABC visible) and geometry are verified,
            // each symbol uses the key center from the observed layout.
            using(var screen=new Bitmap(390,844)){
                using(var g=Graphics.FromImage(screen)){
                    g.Clear(Color.FromArgb(42,47,50));
                    using(var cap=new SolidBrush(Color.FromArgb(110,113,113))){
                        for(int row=0;row<2;row++)for(int col=0;col<10;col++)g.FillRectangle(cap,(.05f+col*.1f-.043f)*390,((row==0?.688f:.751f)-.024f)*844,.086f*390,.048f*844);
                        for(int col=0;col<5;col++)g.FillRectangle(cap,(.218f+col*.141f-.063f)*390,(.815f-.024f)*844,.126f*390,.048f*844);
                    }
                }
                var detected=KnownTallNumericRows(screen);
                if(detected==null||FindKeyboardMode(screen,detected)!=true)throw new Exception("Numeric keyboard geometry and mode");
                var numeric=Fixture(Lp("Popis",.50f,.08f),Lp("OK",.94f,.08f),Lp("ABC",.06f,.879f));numeric.KeyboardRows=detected;numeric.VisualNumeric=true;
                var stale=Fixture(Lp("ABC",.06f,.879f),Lp("1",.05f,.688f));stale.VisualNumeric=false;
                if(KeyboardMode(stale)!=false)throw new Exception("Stale OCR must not override visually verified mode");
                var dash=SymbolTarget(numeric,'-');var comma=SymbolTarget(numeric,',');var number=SymbolTarget(numeric,'9');
                if(!NumericKeys(numeric)||!dash.HasValue||Math.Abs(dash.Value.X-.05f)>.01||Math.Abs(dash.Value.Y-.751f)>.01||
                    !comma.HasValue||Math.Abs(comma.Value.X-.359f)>.01||!number.HasValue||Math.Abs(number.Value.X-.85f)>.01)throw new Exception("Numeric symbol touches without OCR");
            }
            var ready=Fixture(slovakCaption.Lines.Where(l=>l.K!="pridajtetitulok").Concat(new[]{Lp("GM nj",.08f,.49f)}).ToArray());
            if(!ready.FinalNext.HasValue||!ready.CaptionVisible("GM nj")||ready.CaptionVisible("wrong"))throw new Exception("Caption and final blue next");
            // The reported live screen had no readable caption placeholder.
            // The same layout still yields the click target under the preview.
            var noPlaceholder=Fixture(Lp("Nový reel",.5f,.08f),Lp("Upraviť titulnú",.5f,.42f),Lp("Hashtagy",.16f,.615f),Lp("Anketa",.43f,.615f),Lp("Výzva",.65f,.615f),Lp("Označiť ľudí",.22f,.69f),Lp("Pridať lokalitu",.22f,.74f),Lp("Uložiť koncept",.22f,.92f),Lp("Zdieľať",.74f,.92f));
            noPlaceholder.Blue=new PointF(.74f,.92f);
            if(!noPlaceholder.Final||!noPlaceholder.Caption.HasValue||Math.Abs(noPlaceholder.Caption.Value.Y-.51f)>.035f||!noPlaceholder.Share.HasValue)throw new Exception("Missing placeholder fallback");
            using(var actual=new Bitmap(390,844)){
                using(var g=Graphics.FromImage(actual)){
                    g.Clear(Color.FromArgb(11,17,19));
                    using(var gray=new SolidBrush(Color.FromArgb(42,49,56))){
                        g.FillRectangle(gray,16,540,95,33);g.FillRectangle(gray,119,540,76,33);g.FillRectangle(gray,204,540,73,33);
                        g.FillRectangle(gray,16,751,172,46);
                    }
                    using(var b=new SolidBrush(Color.FromArgb(65,84,250)))g.FillRectangle(b,204,751,170,46);
                }
                var blue=FindBlueButton(actual);var pos=FindCaptionArea(actual,blue);
                if(!blue.HasValue||!pos.HasValue||Math.Abs(pos.Value.X-.17f)>.01||pos.Value.Y<.50||pos.Value.Y>.58)throw new Exception("Visual composer fallback");
            }
            var picker=Fixture(Lp("New reel",.5f,.07f),Lp("Recents",.13f,.23f),Lp("Next",.85f,.9f));
            if(picker.Next.HasValue||picker.Share.HasValue)throw new Exception("Picker cannot share");
            var blocked=Fixture(final.Lines.Concat(new[]{Lp("Try again later",.5f,.45f)}).ToArray());
            if(!blocked.Blocked||blocked.Share.HasValue)throw new Exception("Block prompt");
            var typed=Fixture(Lp("New reel",.5f,.07f),Lp("Testing caption #test",.5f,.49f),Lp("Tag people",.2f,.47f),Lp("Edit cover",.2f,.17f),Lp("Share",.5f,.9f));
            if(!typed.CaptionVisible("Testing caption #test")||typed.CaptionVisible("Wrong caption")||!typed.Share.HasValue)throw new Exception("Caption OCR");
            if(final.Confirmed||!Fixture(Lp("Your reel has been shared",.5f,.15f)).Confirmed)throw new Exception("Share outcome");
            using(var blue=new Bitmap(390,844)){
                using(var g=Graphics.FromImage(blue)){g.Clear(Color.Black);g.FillRectangle(Brushes.Blue,312,761,62,38);}
                var btn=FindBlueButton(blue);
                if(!btn.HasValue||btn.Value.X<.78||btn.Value.Y<.88)throw new Exception("Blue Next detection");
            }
            string file=Path.Combine(Path.GetTempPath(),"iBridge-caption-"+Guid.NewGuid().ToString("N")+".txt");
            try{
                File.WriteAllLines(file,new[]{"first caption","","second caption","first caption"});
                if(ReadReelCaptions(file).Length!=2||!ReadReelCaptions(file).Contains(PickReelCaption(file)))throw new Exception("Caption TXT");
                var step=new Step{Op=commands[10],PublishReel=true,ReelCaptionFile=file};
                var plan=new Plan{Name="Post reel",Steps={step}};
                var copy=CopyPlan(new JavaScriptSerializer().Deserialize<Plan>(new JavaScriptSerializer().Serialize(plan)));
                Validate(copy);
                if(!copy.Steps[0].PublishReel||copy.Steps[0].ReelCaptionFile!=file||Retryable(plan,0,new IOException())!=null)throw new Exception("Publish persistence or retry");
                File.WriteAllText(file,"");
                try{ReadReelCaptions(file);throw new Exception("Empty caption file allowed");}catch(IOException){}
            }finally{File.Delete(file);}
        }
    }
}
