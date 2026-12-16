using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
partial class MultiBridge {
 partial class StudioWindow {
    internal bool running;
    readonly TabPage board=new TabPage("Moje postupy");
    readonly Panel stack=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
    readonly Label empty=new Label{Left=30,Top=60,Width=800,Height=100,Font=new Font("Segoe UI",12),ForeColor=Color.Gainsboro};
    readonly Dictionary<string,Card> cards=new Dictionary<string,Card>();
    Button launch,select,scan;
    static readonly Color mint=Color.FromArgb(108,231,193),muted=Color.FromArgb(181,191,203);
    class Profile {
        public string Name,Container,Action,PlanId;
        public override string ToString(){return Name;}
    }
    class Card {
        public Chain C;
        public Panel Body;
        public CheckBox Check;
        public Label State;
        public Button Files,Icon;
        public ComboBox Account,Container,Mode;
        public List<Profile> Profiles=new List<Profile>();
        public string FilePath;
        public bool broken;
        public string Id{get{return C.meta.Identity;}}
    }
    Label Caption(Control parent,string text,int x,int y,int w,Color color,int size=9){
        var l=new Label{Text=text,Left=x,Top=y,Width=w,Height=25,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size),AutoEllipsis=true};
        parent.Controls.Add(l);return l;
    }
    void SetupBoard(Panel top){
        MinimumSize=new Size(780,520);
        tabs.SizeMode=TabSizeMode.Fixed;tabs.ItemSize=new Size(162,34);tabs.DrawMode=TabDrawMode.OwnerDrawFixed;
        tabs.DrawItem+=(s,e)=>{
            if(e.Index<0||e.Index>=tabs.TabCount)return;
            bool on=e.Index==tabs.SelectedIndex;
            using(var bg=new SolidBrush(on?Color.FromArgb(58,45,103):Color.FromArgb(31,35,51)))e.Graphics.FillRectangle(bg,e.Bounds);
            TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,Font,e.Bounds,on?Color.White:Color.Gainsboro,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
        board.BackColor=BackColor;board.Controls.Add(stack);stack.Controls.Add(empty);
        tabs.TabPages.Add(board);
        tabs.SelectedIndexChanged+=(s,e)=>{if(tabs.SelectedTab==board)RefreshCards();};
        var heading=Caption(top,"Postupy",18,18,140,Color.White,15);heading.Height=32;
        scan=Btn(top,"Obnoviť USB",163,132,()=>{if(!Busy){if(owner.wall!=null)owner.wall.Refresh(true);else owner.Scan();RefreshCards();Say("Čakám na rozpoznanie zariadení…");}});
        select=Btn(top,"Vybrať všetky",303,145,()=>{var a=Active();bool yes=!a.All(x=>x.Check.Checked);foreach(var v in a)v.Check.Checked=yes;tabs.SelectedTab=board;});
        launch=Btn(top,"Spustiť vybrané",456,204,Launch,true);
        var stopButton=Btn(top,"Zastaviť  •  Esc",668,151,StopAll);
        var back=Btn(top,"Späť na dashboard",303,180,()=>{Hide();if(owner.wall!=null)owner.wall.Activate();},true);
        var sequence=Btn(top,"Odoslať a spustiť postupy",491,206,()=>{
            if(owner.wall==null||Busy)return;
            grid.EndEdit();
            Hide();
            if(owner.wall.WindowState==System.Windows.WindowState.Minimized)owner.wall.WindowState=System.Windows.WindowState.Normal;
            owner.wall.Activate();
            owner.wall.LaunchMedia();
        });
        sequence.Visible=back.Visible=false;
        tabs.SelectedIndexChanged+=(s,e)=>{
            bool media=tabs.SelectedTab==mediaPage;
            heading.Text=media?"Médiá":"Postupy";
            select.Visible=launch.Visible=!media;
            sequence.Visible=back.Visible=media&&owner.wall!=null;
            stopButton.Left=!media?668:owner.wall==null?303:705;
        };
        foreach(var b in top.Controls.OfType<Button>())b.Top=14;
        status.ForeColor=muted;status.Height=42;
        status.Text="Vyber iPhone, pridaj súbory a nastav, čo má nasledovať. Súbory sa odošlú ako prvé.";
    }
    Card[] Active(){return cards.Values.Where(v=>owner.known.Values.Any(d=>d.Identity==v.Id)).OrderBy(v=>v.C.meta.Name).ToArray();}
    ComboBox Choice(Control p,int x,int y,int w,bool edit=false){
        var c=new ComboBox{Left=x,Top=y,Width=w,DropDownWidth=Math.Max(w,240),FlatStyle=FlatStyle.Flat,DropDownStyle=edit?ComboBoxStyle.DropDown:ComboBoxStyle.DropDownList,BackColor=Color.FromArgb(44,50,62),ForeColor=Color.White,MaxLength=50};
        p.Controls.Add(c);return c;
    }
    Button Small(Control p,string name,int x,int y,int w,Action action){
        var b=Btn(p,name,x,w,action);b.Top=y;b.Height=31;b.Cursor=Cursors.Hand;b.Font=new Font("Segoe UI",9);return b;
    }
    void AddCard(Chain c,TabPage advanced){
        var v=new Card{C=c,FilePath=Path.Combine(Root,c.meta.Identity,"profiles.json")};
        var p=v.Body=new Panel{Width=946,Height=164,BackColor=Color.FromArgb(25,29,37)};
        v.Check=new CheckBox{Left=16,Top=10,Width=231,Height=32,Font=new Font("Segoe UI Semibold",12),ForeColor=Color.White};
        p.Controls.Add(v.Check);v.Check.CheckedChanged+=(s,e)=>RefreshCounts();
        v.Files=Small(p,"+ Súbory",250,10,150,()=>{PickFor(v.Id);if(MediaCount(v.Id)>0)v.Check.Checked=true;tabs.SelectedTab=board;});
        Small(p,"Načítať z Doritos",410,10,174,()=>Configure(v,false));
        v.Icon=Small(p,"Nastaviť Reels",594,10,158,()=>Configure(v,true));
        Small(p,"Podrobné kroky",762,10,166,()=>tabs.SelectedTab=advanced);
        Caption(p,"Účet / názov profilu",16,47,218,muted);
        Caption(p,"Kontajner v Doritos",250,47,208,muted);
        Caption(p,"Po prenose súborov",478,47,290,muted);
        v.Account=Choice(p,16,75,222,true);v.Container=Choice(p,250,75,216);
        v.Mode=Choice(p,478,75,274);v.Mode.DropDownWidth=365;
        Small(p,"Uložiť profil",762,72,166,()=>SaveProfile(v));
        v.State=Caption(p,"",16,117,910,mint,10);v.State.Height=36;
        try{
            if(File.Exists(v.FilePath))v.Profiles=new JavaScriptSerializer().Deserialize<List<Profile>>(File.ReadAllText(v.FilePath));
            if(v.Profiles==null||v.Profiles.Any(x=>x==null||String.IsNullOrEmpty(x.Name)))throw new IOException();
        }catch{v.broken=true;v.Profiles=new List<Profile>();v.State.Text="Chyba profiles.json. Pôvodný súbor zostal zachovaný.";}
        v.Account.Items.AddRange(v.Profiles.ToArray());
        v.Account.SelectedIndexChanged+=(s,e)=>{var a=v.Account.SelectedItem as Profile;if(a!=null)Apply(v,a);};
        v.Mode.SelectedIndexChanged+=(s,e)=>v.Container.Enabled=v.Mode.SelectedIndex==1||v.Mode.SelectedIndex==2;
        v.Container.SelectionChangeCommitted+=(s,e)=>{
            var a=v.Profiles.Where(x=>x.Container==v.Container.Text).ToArray();
            if(a.Length==1){v.Account.SelectedItem=a[0];Apply(v,a[0]);}
            else{v.Account.SelectedIndex=-1;v.Account.Text="";v.State.Text=a.Length>1?"Vyber účet z uložených profilov.":"Zadaj názov účtu, ak si chceš uložiť profil.";}
        };
        Fill(v);
        if(v.Profiles.Count>0)v.Account.SelectedIndex=0;
        else if(!v.broken)v.State.Text="Pridaj súbory alebo vyber postup. Kontajnery načítaš z Doritos na tomto iPhone.";
        cards.Add(v.Id,v);stack.Controls.Add(p);ImportProfiles(v);
    }
    void Fill(Card v){
        string t=v.Container.Text,m=v.Mode.Text;
        v.Container.Items.Clear();v.Container.Items.AddRange(v.C.Containers);
        v.Container.SelectedIndex=v.Container.Items.IndexOf(t);
        v.Mode.Items.Clear();v.Mode.Items.AddRange(new[]{"Iba odoslať súbory","Doritos → Instagram","Doritos → Instagram → Reels"});
        foreach(string name in v.C.SavedNames)v.Mode.Items.Add("Postup • "+name);
        v.Mode.SelectedIndex=m==""?2:v.Mode.Items.IndexOf(m);
        v.Container.Enabled=v.Mode.SelectedIndex==1||v.Mode.SelectedIndex==2;
        v.Icon.Text=v.C.Calibrated?"Reels   ✓   Upraviť":"Nastaviť Reels";
        if(t!=""&&v.Container.SelectedIndex<0)v.State.Text="Kontajner už nie je v zozname. Vyber aktuálny názov.";
    }
    void Apply(Card v,Profile a){
        v.Container.SelectedIndex=v.Container.Items.IndexOf(a.Container??"");
        v.Mode.SelectedIndex=v.Mode.Items.IndexOf(a.Action??"");
        v.State.Text=v.Mode.SelectedIndex<0?"Uložený postup už neexistuje. Vyber iný.":(v.Mode.SelectedIndex==1||v.Mode.SelectedIndex==2)&&v.Container.SelectedIndex<0?"Obnov zoznam v Doritos a vyber kontajner.":"Profil načítaný. Súbory vyber pre toto spustenie.";
    }
    void SaveProfile(Card v){
        if(v.broken)throw new IOException("Skontroluj profiles.json.");
        string name=v.Account.Text.Trim();
        if(name=="")throw new IOException("Zadaj názov účtu alebo profilu.");
        PlanFor(v,false);
        var a=new Profile{Name=name,Container=v.Container.Enabled?v.Container.Text:"",Action=v.Mode.Text};
        var list=v.Profiles.Where(x=>!String.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(list.Count<v.Profiles.Count&&MessageBox.Show(this,"Prepísať profil "+name+"?","Uložiť",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
        list.Insert(0,a);
        string tmp=v.FilePath+".tmp";File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(list));
        if(File.Exists(v.FilePath))File.Replace(tmp,v.FilePath,null);else File.Move(tmp,v.FilePath);
        v.Profiles=list;v.Account.Items.Clear();v.Account.Items.AddRange(list.ToArray());v.Account.SelectedIndex=0;
        v.State.Text="Uložené pre "+v.C.meta.Name+". Videá sa do profilu neukladajú.";ImportProfiles(v);
    }
    Chain.Plan PlanFor(Card v,bool check){
        int i=v.Mode.SelectedIndex;
        if(i<0)throw new IOException("Vyber postup.");
        if(i==0){if(check&&MediaCount(v.Id)==0)throw new IOException("Vyber súbory alebo iný postup.");return null;}
        var p=i<=2?v.C.MakePlan(v.Container.Text,i==2):v.C.NamedPlan(v.Mode.Text.Substring("Postup • ".Length));
        if(check&&p.Steps.Any(s=>s.Op=="Otvoriť Reels")&&!v.C.Calibrated)throw new IOException("Najprv otvor Instagram a nastav ikonu Reels.");
        return p;
    }
    void RefreshCards(){
        if(board==null||IsDisposed)return;
        foreach(var v in cards.Values)Fill(v);
        RefreshCounts();
    }
    void RefreshCounts(){
        if(launch==null||IsDisposed)return;
        var active=Active();int count=active.Count(x=>x.Check.Checked);
        empty.Visible=active.Length==0;
        empty.Text=owner.list.Items.Count==0?"Pripoj odomknutý iPhone cez USB a klikni na Obnoviť USB.":"Čakám na identifikáciu iPhonov cez USB.\nAk sa nezobrazia, odomkni ich a klikni na Obnoviť USB.";
        foreach(var v in cards.Values){
            int i=Array.IndexOf(active,v);v.Body.Visible=i>=0;
            if(i<0){v.Check.Checked=false;continue;}
            v.Body.Location=new Point(12+stack.AutoScrollPosition.X,12+176*i+stack.AutoScrollPosition.Y);
            v.Check.Text=v.C.meta.Name+"   ·   USB "+v.C.meta.Id;
            int n=MediaCount(v.Id);v.Files.Text=n==0?"+ Súbory":"+ Súbory   ("+n+")";
        }
        launch.Text="Spustiť vybrané   ("+count+")";launch.Enabled=count>0&&!running&&!sending;
        select.Text=count>0&&count==active.Length?"Zrušiť výber":"Vybrať všetky";
        select.Enabled=active.Length>0&&!running&&!sending;
    }
    void LockBoard(bool on){
        running=on;stack.Enabled=scan.Enabled=!on;
        if(on)cancelMedia=false;
        SetMediaLocked(on);RefreshCounts();
    }
    async void Configure(Card v,bool icon){
        if(Busy){Say("Počkaj na dokončenie úlohy.");return;}
        LockBoard(true);
        try{
            v.State.Text=icon?"Kontrolujem obraz Instagramu…":"Načítavam zoznam z Doritos…";
            if(icon)await v.C.CalibrateIcon();else await v.C.ReloadContainers();
            Fill(v);
            if(!icon){
                var saved=v.Account.SelectedItem as Profile;
                if(saved!=null&&v.Container.SelectedIndex<0&&v.C.Containers.Contains(saved.Container))v.Container.SelectedItem=saved.Container;
                v.State.Text="Načítané kontajnery: "+v.C.Containers.Length;
            }
        }catch(Exception e){v.State.Text=e.Message;}
        finally{if(!quit)LockBoard(false);}
    }
    static async Task Sequence(Func<Task> transfer,Func<Task> run,Func<bool> stopped){
        if(stopped())throw new OperationCanceledException();
        if(transfer!=null)await transfer();
        if(stopped())throw new OperationCanceledException();
        if(run!=null)await run();
    }
    async Task WorkOn(Card v,Chain.Plan p){
        try{
            Func<Task> transfer=null,run=null;
            if(MediaCount(v.Id)>0)transfer=async()=>{
                transferring.Add(v.Id);
                try{v.State.Text="Otváram iBridge Photos a odosielam súbory…";await SendFor(v.C.meta);}
                finally{transferring.Remove(v.Id);}
            };
            if(p!=null)run=()=>{v.State.Text="Spúšťam "+p.Name;return v.C.RunPlan(p);};
            await Sequence(transfer,run,()=>cancelMedia||skipAfterTransfer.Contains(v.Id)||quit);
            v.State.Text="Hotovo   •   "+(p==null?"Súbory uložené":p.Name);
        }catch(OperationCanceledException){v.State.Text="Zastavené.";}
        catch(Exception e){v.State.Text="Chyba   •   "+e.Message;}
        finally{skipAfterTransfer.Remove(v.Id);StepStatus(v.Id,v.State.Text);}
    }
    internal async void Launch(){
        if(Busy){Say("Počkaj na dokončenie úlohy.");return;}
        var chosen=Active().Where(x=>x.Check.Checked).ToArray();
        if(chosen.Length==0){Say("Označ iPhone pri jeho názve.");return;}
        var jobs=new Dictionary<Card,Chain.Plan>();
        foreach(var v in chosen)try{jobs[v]=PlanFor(v,true);}catch(Exception e){v.State.Text=e.Message;Say(v.C.meta.Name+"   •   "+e.Message);return;}
        var desc=String.Join("\n\n",jobs.Select(j=>j.Key.Check.Text+"    "+j.Key.Account.Text+"    •    Súbory: "+MediaCount(j.Key.Id)+"\n"+(j.Value==null?"Iba prenos":String.Join(" → ",j.Value.Steps))));
        LockBoard(true);
        try{
            if(MessageBox.Show(this,desc,"Spustiť vybrané postupy?",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            Say("Overujem pripojené iPhony…");
            var ds=await Probe();
            if(cancelMedia||quit)return;
            if(chosen.Any(v=>!ds.Any(d=>d.Identity==v.Id&&d.Id==v.C.meta.Id)))throw new IOException("Pripojenie sa zmenilo. Obnov USB.");
            await Task.WhenAll(jobs.Select(j=>WorkOn(j.Key,j.Value)));
            Say("Skontroluj výsledok pri každom iPhone.");
        }catch(Exception e){Say(e.Message);}
        finally{if(!quit)LockBoard(false);}
    }
 }
}

