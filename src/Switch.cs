using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
partial class MultiBridge {
    partial class Chain:Form {
    Phone phone;
    string identity;

    Label info,session,device,amount;
    TextBox filter=new TextBox(),pwd=new TextBox{UseSystemPasswordChar=true,MaxLength=8};
    ListBox names=new ListBox();
    List<string> catalog=new List<string>();
    string current="";
    Button run,refresh,connect;
    CancellationTokenSource stop;
    static readonly Color mint=Color.FromArgb(95,234,189),field=Color.FromArgb(31,35,43);
    string folder;
    string cache {get{return Path.Combine(folder,"containers.txt");}}
    internal Metadata meta;
    internal bool Busy{get{return stop!=null;}}
    internal bool Manual{get{return manual;}}
    internal void Cancel(){if(stop!=null)stop.Cancel();}
    internal void Shutdown(){clock.Stop();Cancel();}
    StudioWindow hub;
    MultiBridge host;
    void Note(string message){if(!IsDisposed){info.Text=message;hub.Report(this,message);}}
    T Put<T>(T c,int x,int y,int w,int h) where T:Control{c.SetBounds(x,y,w,h);Controls.Add(c);return c;}
    Label L(string s,int x,int y,int w,int h,float sz,Color c){return Put(new Label{Text=s,Font=new Font("Segoe UI Semibold",sz),ForeColor=c},x,y,w,h);}
    Button B(string s,int x,int y,int w,Color color,Action action){
        var b=Put(new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=color,Cursor=Cursors.Hand},x,y,w,39);
        b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>action();return b;
    }
    internal Chain(StudioWindow h,MultiBridge m,Metadata d){
        hub=h;host=m;meta=d;identity=d.Identity;folder=Path.Combine(h.Root,identity);
        Directory.CreateDirectory(folder);
        TopLevel=false;FormBorderStyle=FormBorderStyle.None;Dock=DockStyle.Fill;
        Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(15,17,22);ForeColor=Color.White;
        AutoScroll=true;AutoScrollMinSize=new Size(850,654);
        L("Kontajnery",24,15,340,38,17,Color.White);
        device=L(d.Name,24,62,436,25,10,mint);
        L("DORITOS LEGACY",24,107,208,23,9,Color.Silver);
        amount=L("",246,107,206,23,9,Color.Silver);
        session=L("Aktívny  ·  neoverený",24,132,425,36,14,mint);
        L("Hľadať",24,182,75,24,10,Color.Silver);
        Put(filter,102,178,343,29);filter.TextChanged+=(s,e)=>Render();
        Put(names,24,217,421,196);names.IntegralHeight=false;names.BorderStyle=BorderStyle.None;names.Font=new Font("Segoe UI",11);
        foreach(Control c in new Control[]{filter,pwd,names}){c.BackColor=field;c.ForeColor=Color.White;}
        refresh=B("Načítať z Doritos",24,422,177,field,()=>Start(Sync));
        run=B("Prepnúť a otvoriť Instagram",211,422,234,Color.FromArgb(10,109,84),()=>{string s=names.SelectedItem as string;if(s!=null)Start(()=>Switch(s));else Note("Vyber kontajner.");});
        B("Zastaviť  ·  Esc",24,470,177,Color.FromArgb(108,43,53),Cancel);
        connect=B("Obnoviť spojenie",211,470,234,field,()=>Start(Identity));
        info=L("Vyber kontajner alebo načítaj aktuálny zoznam.",24,526,425,71,10,Color.Gainsboro);
        B("Nastaviť ikonu Reels",24,607,209,field,()=>Start(Calibrate));
        B("Otvoriť Reels",242,607,203,field,()=>Start(Reels));
        BuildPlans();
        catalog=File.Exists(cache)?File.ReadAllLines(cache).Where(x=>x.Length>0).Distinct().Take(200).ToList():new List<string>();Render();
        LoadPlans();
    }
    internal void UpdateDevice(Metadata d){if(meta.Id!=d.Id){ResetFailure();current="";Render();}meta=d;device.Text=d.Name+"   /   USB "+d.Id+(host.phones.Any(x=>x.id==d.Id&&x.ready)?"   ·   pripojený":"   ·   bez obrazu");}
    internal Plan Prepare(){if(Busy||fault)throw new IOException("Postup nie je dostupný.");return Draft();}
    internal void Launch(Plan p){Start(()=>Execute(p));}
    void Render(){
        var old=names.SelectedItem as string;names.BeginUpdate();names.Items.Clear();
        foreach(string s in catalog)if(s.IndexOf(filter.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)names.Items.Add(s);
        if(old!=null&&names.Items.Contains(old))names.SelectedItem=old;names.EndUpdate();
        amount.Text="V zozname   "+names.Items.Count+" / "+catalog.Count;
        session.Text="Aktívny  ·  "+(current==""?"neoverený":current);
    }
    async void Start(Func<Task> work){
        if(hub.running){Note("Počkaj na dokončenie skupinového postupu.");return;}
        try{await Work(work);}
        catch(OperationCanceledException){Note("Zastavené. Pred ďalším krokom skontroluj telefón.");}
        catch(Exception e){Note(e.Message);}
    }
    async Task Connect(){
        var d=meta;
        if(!host.known.Values.Any(v=>v.Id==d.Id&&v.Identity==identity))throw new IOException("Obnov zoznam telefónov.");
        phone=host.phones.FirstOrDefault(x=>x.id==d.Id);
        if(phone==null||phone.IsDisposed){
            phone=new Phone(host,d.Id){fast=host.speed.Checked,secret=host.password.Text};
            var p=phone;p.FormClosed+=(s,e)=>host.phones.Remove(p);host.phones.Add(p);p.Show(host);
        }
        for(int i=0;i<100&&!phone.ready&&!phone.IsDisposed;i++)await Task.Delay(100,stop.Token);
        Check();phone.highDetail=true;
    }
    void Check(){
        stop.Token.ThrowIfCancellationRequested();
        if(phone==null||!phone.ready||phone.w>=phone.h||phone.id!=meta.Id||phone.navigating)throw new IOException("Skontroluj TrollVNC, odomknutie a orientáciu. Obnov spojenie.");
    }
    async Task Delay(int n){await Task.Delay(n,stop.Token);Check();}
    async Task Identity(){
        Check();var id=phone.id;
        var all=await hub.Probe();Check();
        if(!all.Any(d=>d.Id==id&&d.Identity==identity))throw new IOException("Zmena USB. Obnov spojenie.");
        phone.highDetail=true;
    }
    async Task Tap(float x,float y,int button=1,int settleMs=810,int holdMs=82){
        Check();phone.Touch(button,x,y);
        try{await Delay(holdMs);}finally{if(phone.ready)phone.Touch(0,x,y);}
        if(settleMs>0)await Delay(settleMs);
    }
    async Task Drag(float x,float y,float endX,float endY){
        Check();phone.Touch(1,x,y);
        try{for(int i=1;i<=19;i++){float u=i/19f;u=u*u*(3-2*u);await Delay(18);phone.Touch(1,x+(endX-x)*u,y+(endY-y)*u);}await Delay(180);}
        finally{if(phone.ready)phone.Touch(0,endX,endY);}
        await Delay(780);
    }
    class Hit{public string s;public float x,y;public bool card;}
    static string Norm(string s){return Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\d]","");}
    class Page{
        public List<Hit> lines=new List<Hit>();
        public string all,dialog="";
        public bool Has(string s){return all.Contains(Norm(s));}
        public bool Doritos{get{return Has("Containers")&&(Has("Proxy")||Has("Location")||Has("Export")||Has("Ungrouped"));}}
        public bool Top{get{return Doritos&&Has("Export")&&Has("Import")&&lines.Any(l=>l.s=="export"&&l.y>.38f);}}
        public IEnumerable<Hit> Cards{get{return lines.Where(h=>h.card&&h.y>.07f&&h.y<.89f);}}
        public string Active(){
            if(!Top)return "";
            var exp=lines.FirstOrDefault(l=>l.s=="export"&&l.y>.38f);
            if(exp==null)return "";
            var item=Cards.OrderByDescending(h=>h.y).FirstOrDefault(h=>h.y<exp.y&&h.y>exp.y-.18f);
            return item==null?"":item.s;
        }
    }
    static string ReadName(Bitmap image,float yy,string original){
        // Isolate the label from the neighbouring size and the card below it.
        int top=(int)(yy*image.Height-.033*image.Width);
        var rect=new Rectangle((int)(.038*image.Width),top,(int)(.81*image.Width),(int)(.066*image.Width));
        if(rect.Top<0||rect.Bottom>image.Height)return original;
        using(var cut=image.Clone(rect,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        using(var mask=new Bitmap((int)(cut.Width*.75),cut.Height)){
            if(cut.GetPixel(2,cut.Height/2).GetBrightness()>=.5f)return original;
            // A bright storage badge overlaps long names in Doritos dark mode.
            // Keep the dimmer lettering under it, suppress the size and right preview.
            for(int y=0;y<mask.Height;y++)for(int x=0;x<mask.Width;x++){
                int v=cut.GetPixel(x,y).R;
                if(x>.435*cut.Width&&x<.67*cut.Width&&y<27*cut.Height/63&&v>125)v=0;
                mask.SetPixel(x,y,v>=65?Color.Black:Color.White);
            }
            using(var zoom=new Bitmap(mask,mask.Width*2,mask.Height*2)){
            var line=Reader.Scan(zoom).Lines.OrderByDescending(x=>x.Text.Length).FirstOrDefault();
            if(line==null)return original;
            var text=Regex.Replace(line.Text.Trim(),@"\s+(?:Empty|\d+(?:[.,]\d+)?\s*[KMG]B)\b.*$","",RegexOptions.IgnoreCase).Trim();
            if(text.Length<original.Length||text.Length>original.Length+10||text.Length<4)return original;
            return text.StartsWith(original.Substring(0,Math.Min(4,original.Length)),StringComparison.OrdinalIgnoreCase)?text:original;
            }
        }
    }
    static Page Parse(Bitmap b){
        var r=Reader.Scan(b);var p=new Page{all=Norm(r.Text)};
        foreach(var line in r.Lines){
            var words=line.Words;if(words.Count==0)continue;
            var a=words.First().BoundingRect;var z=words.Last().BoundingRect;
            string label=line.Text.Trim();
            float yy=(float)((a.Y+a.Height*.5)/b.Height);
            bool card=false;
            if(a.X/b.Width>.035&&a.X/b.Width<.14&&yy>.06&&yy<.90){
                int vivid=0;
                for(float dx=.085f;dx<.13f;dx+=.005f)
                    for(float dy=.035f;dy<.076f;dy+=.002f){
                        Color px=b.GetPixel((int)(dx*b.Width),(int)((yy+dy)*b.Height));
                        if(px.R>155&&px.R>px.G+45)vivid++;
                    }
                label=Regex.Replace(label,@"\s+(?:Empty|\d+(?:[.,]\d+)?\s*[KMG]B)\b.*$","",RegexOptions.IgnoreCase).Trim();
                var m=Regex.Match(label,@"^Container\s+(\d+[\p{L}\d._-]*)(?=\s|$)",RegexOptions.IgnoreCase);
                if(m.Success&&Regex.IsMatch(label,@"^Container\s+\S+$"))label="Container "+m.Groups[1].Value;
                card=(vivid>=5||m.Success)&&label.Length>0&&!label.StartsWith("iPhone",StringComparison.OrdinalIgnoreCase);
            }
            if(card&&p.Doritos&&!label.StartsWith("Container ",StringComparison.OrdinalIgnoreCase))label=ReadName(b,yy,label);
            p.lines.Add(new Hit{s=label,card=card,x=card?.21f:(float)((a.X+z.X+z.Width)*.5/b.Width),y=yy});
            foreach(var word in words){
                string key=Norm(word.Text);if(key=="doritoslegacy")key="doritos";
                if(key!="popidu"&&key!="instagram"&&key!="doritos"&&key!="switch"&&key!="export")continue;
                var w=word.BoundingRect;
                if(label==key)continue;p.lines.Add(new Hit{s=key,x=(float)((w.X+w.Width/2)/b.Width),y=(float)((w.Y+w.Height/2)/b.Height)});
            }
        }
        return p;
    }
    async Task<Page> ReadPage(bool dialog=false){
        Check();int frame=phone.frames;phone.RefreshScreen();
        for(int i=0;i<42&&phone.frames==frame;i++)await Delay(80);
        if(frame==phone.frames)throw new IOException("Obraz sa neobnovil.");
        using(var b=phone.Snapshot()){
            var page=await Task.Run(()=>{
                var p=Parse(b);
                if(dialog){
                    var box=new Rectangle((int)(b.Width*.16),(int)(b.Height*.33),(int)(b.Width*.68),(int)(b.Height*.35));
                    using(var crop=b.Clone(box,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                        var r=Reader.Scan(crop);
                        p.dialog=r.Text;
                        foreach(var w in r.Lines.SelectMany(l=>l.Words).Where(w=>Norm(w.Text)=="switch")){
                            var q=w.BoundingRect;
                            p.lines.Add(new Hit{s="switch",x=(float)((box.X+q.X+q.Width/2)/b.Width),y=(float)((box.Y+q.Y+q.Height/2)/b.Height)});
                        }
                    }
                }
                return p;
            });Check();return page;
        }
    }
    static bool BlockedPage(Page p){
        return p.Has("App Library")||p.Has("Knižnica apiek")||p.Has("Enter Passcode")||
            p.Has("Zadajte kód")||p.Has("iPhone Unavailable")||p.Has("Switch Container")&&p.Has("Cancel");
    }
    static bool NeedsLogin(Page p){
        return p.Has("Log in to Instagram")||p.Has("Log into Instagram")||p.Has("Forgot password")||
               p.Has("Zabudli ste heslo")||p.Has("Prihlásiť sa do Instagramu")||
               p.Has("Enter security code")||p.Has("Confirm it's you")||
               p.Has("Password")&&p.Has("Log in")||p.Has("Heslo")&&p.Has("Prihlásiť");
    }
    async Task ReturnHome(){
        await Identity();
        var page=await ReadPage();
        if(HomePage(page))return;
        if(page.Has("Switch Container")&&page.Has("Cancel"))throw new IOException("Najprv skontroluj otvorený dialóg Doritos.");
        await Tap(.5f,.5f,4);
        for(int i=0;i<3;i++){
            await Delay(420);
            if(HomePage(await ReadPage()))return;
        }
        throw new IOException("Plochu sa nepodarilo overiť. Odomkni iPhone a skontroluj ikony.");
    }
    async Task Open(string label){
        var page=await ReadPage();
        if(page.Has("Switch Container")&&page.Has("Cancel"))throw new IOException("Skontroluj otvorený dialóg Doritos.");
        if(!HomePage(page)||!page.lines.Any(l=>l.s==label)){await Tap(.5f,.5f,4);await Delay(620);page=await ReadPage();if(!HomePage(page)){await Delay(700);page=await ReadPage();}}
        for(int i=0;i<5;i++){
            if(!HomePage(page)){await Delay(740);page=await ReadPage();if(!HomePage(page))break;}
            var hits=IconHits(page,label);
            if(label=="popidu"&&hits.Length>1)throw new IOException("Na ploche je viac ikon Popidu. Skontroluj názvy.");
            if(hits.Length>0&&hits.All(x=>Math.Abs(x.y-hits[0].y)<.015f&&Math.Abs(x.x-hits[0].x)<.13f)){
                var h=hits[0];float x=(float)(.155+.23*Math.Round((h.x-.155)/.23));
                await Identity();
                var stable=await ReadPage();
                var verified=IconHits(stable,label);
                if(!HomePage(stable)||(label=="popidu"&&verified.Length!=1)||!verified.Any(l=>Math.Abs(l.y-h.y)<.015f&&Math.Abs(l.x-h.x)<.06f))
                    throw new IOException("Plocha sa zmenila. Skontroluj polohu ikony "+label+".");
                await Tap(x,h.y-.11f*phone.w/phone.h,1,label=="popidu"?0:810);
                if(label!="popidu")await Delay(650);
                return;
            }
            if(i<4){await Drag(.81f,.58f,.18f,.58f);await Delay(550);page=await ReadPage();}
        }
        throw new IOException("Na ploche chýba ikona "+label+". Prejdi na jej stránku.");
    }
    static Hit[] IconHits(Page page,string label){
        return page.lines.Where(l=>l.s==label&&l.y>.12f&&l.y<.86f)
            .GroupBy(l=>new {x=Math.Round(l.x,3),y=Math.Round(l.y,3)}).Select(g=>g.First()).ToArray();
    }
    static bool HomePage(Page p){
        return !BlockedPage(p)&&!p.Doritos&&(p.Has("Fotky")&&p.Has("Kamera")&&p.Has("AppStore")&&(p.Has("Mapy")||p.Has("Hodiny"))||p.Has("Filza")||p.Has("Dopamine")||p.Has("Doritos Legacy")||p.Has("iBridge Photos")||p.Has("Sileo")||p.Has("TrollStore")||p.Has("Stocks")&&p.Has("Fitness")&&p.Has("Shortcuts")||p.lines.Any(h=>h.y>.79f&&h.y<.89f&&Math.Abs(h.x-.5f)<.08f&&(Norm(h.s)=="qsearch"||Norm(h.s)=="search"||Norm(h.s)=="hľadať"))||p.Has("Settings")&&p.Has("Clock")&&p.Has("Photos")||p.Has("Safari")&&p.Has("Settings")||((p.Has("Search")||p.Has("Hľadať"))&&(p.Has("Instagram")||p.Has("Doritos")||p.Has("Popidu"))));
    }
    async Task<Page> ReadTop(){
        await Identity();Note("Kontrolujem obraz Doritos Legacy…");
        var p=await ReadPage();
        if(p.Has("Switch Container")&&p.Has("Cancel"))throw new IOException("Otvorený dialóg. Zvoľ Cancel a spusti výber znova.");
        if(!p.Doritos){await Open("doritos");p=await ReadPage();if(!p.Doritos){await Delay(850);p=await ReadPage();}}
        if(!p.Top&&p.Has("Proxy")&&p.Has("Containers")&&!p.Cards.Any()){await Tap(.298f,.93f);p=await ReadPage();}
        if(!p.Doritos||p.Has("Switch Container"))throw new IOException("Otvor kartu Containers v Doritos Legacy.");
        if(!p.Top){await Tap(.50f,.027f);await Delay(650);p=await ReadPage();}
        for(int i=0;i<6&&p.Doritos&&!p.Top;i++){await Drag(.42f,.22f,.42f,.83f);p=await ReadPage();}
        if(!p.Top)throw new IOException("Prejdi hore na Current Session a zopakuj krok.");
        current=p.Active();Render();return p;
    }
    async Task<Hit> Search(string wanted){
        var page=await ReadTop();var seen=new List<string>();string prev=null;
        if(!String.IsNullOrWhiteSpace(current))seen.Add(current);
        bool atEnd=false;
        for(int n=0;n<50;n++){
            if(!page.Doritos)throw new IOException("Zoznam už nie je viditeľný.");
            var rows=page.Cards.Where(x=>!page.Top||x.y>page.lines.First(l=>l.s=="export").y+.035f).OrderBy(x=>x.y).ToList();
            foreach(var row in rows)if(!seen.Contains(row.s))seen.Add(row.s);
            if(wanted!=null){
                if(current==wanted)return null;
                if(rows.Count(x=>x.s==wanted)>1)throw new IOException("Dva kontajnery majú rovnaký názov. Premenuj ich v Doritos.");
                var match=rows.FirstOrDefault(x=>x.s==wanted);
                if(match!=null&&match.y>.12f&&match.y<.83f){
                    await Delay(250);var check=await ReadPage();
                    var stable=check.Cards.Where(h=>h.s==wanted&&Math.Abs(h.y-match.y)<.022f).ToArray();
                    if(check.Doritos&&stable.Length==1)return stable[0];
                    page=check;continue;
                }
                if(match!=null){await Drag(.42f,.52f,.42f,match.y>.8f?.30f:.74f);page=await ReadPage();continue;}
            }
            var key=String.Join("|",rows.Select(x=>x.s));
            if(key==prev&&n>1){atEnd=true;break;}prev=key;
            Note("Načítavam Doritos   ·   "+seen.Count+" názvov");
            await Drag(.41f,.78f,.41f,.36f);page=await ReadPage();
        }
        if(wanted!=null)throw new IOException("Názov sa nezhoduje. Obnov zoznam.");
        if(!atEnd)throw new IOException("Nepodarilo sa načítať celý zoznam. Predošlé názvy zostali uložené.");
        if(seen.Count==0)throw new IOException("Nepodarilo sa prečítať karty.");
        var tmp=cache+".tmp";File.WriteAllLines(tmp,seen);
        if(File.Exists(cache))File.Replace(tmp,cache,null);else File.Move(tmp,cache);
        catalog=seen;filter.Clear();Render();
        Note("Načítané názvy: "+catalog.Count+". Pri chýbajúcej položke zopakuj načítanie.");
        return null;
    }
    async Task Sync(){await Search(null);}
    static bool Confirm(Page p,string wanted){
        if(p==null||String.IsNullOrWhiteSpace(p.dialog))return false;
        var s=Norm(p.dialog);
        if(String.IsNullOrWhiteSpace(wanted)||!s.Contains("switchcontainer")||!s.Contains("cancel")||!s.Contains("appsinstagramalllisted"))return false;
        var m=Regex.Match(p.dialog,@"Switch\s+to\s*[""“”'‘’]?\s*(.+?)\s*[""“”'‘’]?\s*\?\s*Apps\s*:",RegexOptions.IgnoreCase|RegexOptions.Singleline);
        if(m.Success)return String.Equals(Regex.Replace(m.Groups[1].Value.Trim(),@"\s+"," "),wanted,StringComparison.Ordinal);
        // Only accept a missing punctuation mark for simple numeric container names.
        // Never strip punctuation from a custom account name to make it match.
        if(!Regex.IsMatch(wanted,@"^Container [0-9]+$"))return false;
        return Regex.IsMatch(p.dialog,@"Switch\s+to\s+"+Regex.Escape(wanted)+@"\s*\??\s*Apps\s*:?\s*Instagram\s+All\s+listed\b",RegexOptions.IgnoreCase);
    }
    async Task Switch(string name){await SelectContainer(name);await Instagram();}
    async Task SelectContainer(string name){
        var row=await Search(name);
        if(row!=null){
            Note("Overujem výber   ·   "+name);
            await Tap(row.x,row.y);
            Hit button=null;
            for(int i=0;i<4&&button==null;i++){
                if(i>0)await Delay(450);
                var modal=await ReadPage(true);
                if(!Confirm(modal,name))continue;
                var hit=modal.lines.FirstOrDefault(h=>h.s=="switch"&&h.x>.55f&&h.x<.84f&&h.y>.55f&&h.y<.69f);
                if(hit==null)continue;
                await Identity();
                var again=await ReadPage(true);
                if(Confirm(again,name))button=again.lines.FirstOrDefault(h=>h.s=="switch"&&Math.Abs(h.x-hit.x)<.02f&&Math.Abs(h.y-hit.y)<.015f);
            }
            if(button==null)throw new IOException("Neviem overiť "+name+" a Instagram v dialógu. Nič som nepotvrdil. Skontroluj obraz a prípadne zvoľ Cancel.");
            await Tap(button.x,button.y);await Delay(1250);
            current="";Render();await ReadTop();
            if(current!=name){await Delay(850);await ReadTop();}
        }
        if(current!=name)throw new IOException("Aktívny kontajner sa nezhoduje. Instagram som neotvoril.");
        await Identity();
        var final=await ReadPage();
        if(!final.Top||final.Has("Switch Container")||final.Active()!=name){
            current="";Render();
            throw new IOException("Kontajner sa nedá opakovane overiť. Skontroluj aktívnu reláciu v Doritos.");
        }
        Note("Overené   ·   "+name);
    }
    async Task Instagram(){
        Note("Otváram Instagram…");
        await Open("instagram");
        if(IgModel(meta.Model))await ContinueInstagram();
        for(int i=0;i<4;i++){
            if(i>0)await Delay(520);
            var end=await ReadPage();
            if(NeedsLogin(end))throw new IOException("Instagram vyžaduje prihlásenie alebo overenie. Pokračuj ručne.");
            if(end.Doritos||BlockedPage(end)||HomePage(end))continue;
            bool signed=end.lines.Any(l=>Norm(l.s)=="instagram"&&l.y>.025f&&l.y<.21f)
                ||end.Has("Your story")||end.Has("Váš príbeh")||end.Has("Tvoj príbeh");
            if(!signed&&IgModel(meta.Model)){using(var frame=phone.Snapshot())signed=InstagramMouseBar(frame);}
            if(!signed&&Calibrated){
                using(var b=phone.Snapshot())signed=await Task.Run(()=>HasReelsIcon(b));
                Check();
            }
            if(signed){Note("Instagram otvorený. Účet skontroluj na displeji.");return;}
        }
        throw new IOException("Neviem potvrdiť Instagram. Skontroluj obraz a kalibráciu Reels.");
    }
    }
}
