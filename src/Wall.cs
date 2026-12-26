using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using F=System.Windows.Forms;
using W=System.Windows.Controls;
using B=System.Windows.Media.Brush;
using C=System.Windows.Media.Color;

partial class MultiBridge {
    Wall wall;
    bool IsTaken(Phone p){
        Metadata d;
        return studio!=null && known.TryGetValue(p.id,out d) && studio.InUse(d.Identity) && !studio.AllowManual(p);
    }
    bool awaitingReels;
    void ResumeReels(IEnumerable<Phone> selected){
        if(!awaitingReels||wall.sharedInstagramBusy||!group.Checked)return;
        var active=selected.ToArray();
        if(active.Length>=2&&active.Length==list.CheckedItems.Count&&
            active.All(p=>p!=null&&list.CheckedItems.Contains(p.id)&&!IsTaken(p)&&wall.OnScreen(p)&&p.OnReels())){
            awaitingReels=false;
            Note("Reels • spoločné gestá obnovené");
        }
    }
    List<Phone> WallTargets(Phone src){
        if(!src.ready||IsTaken(src)||!wall.OnScreen(src))return new List<Phone>();
        if(!group.Checked||!list.CheckedItems.Contains(src.id))return new List<Phone>{src};
        if(wall.sharedInstagramBusy)return new List<Phone>();
        var a=phones.Where(p=>p.ready&&wall.OnScreen(p)&&list.CheckedItems.Contains(p.id)).ToList();
        if(a.Count!=list.CheckedItems.Count||a.Any(p=>IsTaken(p)||p.navigating||(p.w>p.h)!=(src.w>src.h))){
            Note("Gestá pozastavené. Skontroluj dostupnosť, orientáciu a spustené postupy.");return new List<Phone>();
        }
        ResumeReels(a);
        return awaitingReels?new List<Phone>{src}:a;
    }
    static string V5Root{get{return testingRoot??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"iBridgeStudio5");}}
    static void CopySettings(Metadata d){
        if(testingRoot!=null||d.Identity.Length!=64||!d.Identity.All(Uri.IsHexDigit))return;
        var source=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"iBridgeStudio3",d.Identity);
        var dest=Path.Combine(V5Root,d.Identity);
        if(Directory.Exists(dest)||!Directory.Exists(source))return;
        var tmp=dest+".tmp-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(tmp);
        foreach(var name in new[]{"containers.txt","profiles.json","chains.json","reels.json"}){
            var path=Path.Combine(source,name);if(!File.Exists(path))continue;
            if(name=="chains.json"){
                var js=new JavaScriptSerializer();var saved=js.Deserialize<List<Chain.Plan>>(File.ReadAllText(path));
                foreach(var plan in saved)plan.Armed=false;
                File.WriteAllText(Path.Combine(tmp,name),js.Serialize(saved));
            }else File.Copy(path,Path.Combine(tmp,name));
        }
        Directory.Move(tmp,dest);
    }
    public class Place{
        public DoubleTapOptions CinemaTap=new DoubleTapOptions();
        public bool Hidden,Detached,Custom,Pinned; public string ScrollTimes; public bool RandomScroll; public string ScrollMin="3",ScrollMax="5";
        public double X,Y,Width,Height,Left,Top,FloatW,FloatH;
        public double Upper=-1,Lower=-1;
        public string Plan,PlanId;
    }
    public class LayoutData{
        public int Gain=100,Inertia=0,Pressure=50,Hold=0;public bool Trail=true;
        public bool VaryVisuals; public int VisualLow=3,VisualHigh=8;
        public bool ReceiveText=true; public bool Stagger; public bool SoftMouse=true,TouchRing=true; public int CinemaExplore,CinemaLonger;
        public DoubleTapOptions CinemaTap=new DoubleTapOptions();
        public int CinemaMinutes=15,CinemaMin=6,CinemaMax=18,CinemaBurst=10,CinemaPercent=20;
        public bool Calibrated=true,Fast=true;
        public Dictionary<string,Place> Items=new Dictionary<string,Place>();
    }
    static int RunWall(string[] args){
        perfTest=args.Length>0&&args[0]=="--wall-perf";
        bool test=perfTest||args.Length>0&&args[0]=="--wall-test", live=args.Length>0&&args[0]=="--wall-live";
        if(test||live){
            testingRoot=Path.Combine(Path.GetTempPath(),"iBridge5-"+Guid.NewGuid());
            if(test){muxPort=int.Parse(args[1]);if(muxPort<49152||muxPort>65535)return 2;}
        }
        if(!test&&!live){
            using(var old=new System.Threading.Mutex(false,"Local\\iBridgeStudioPC")){
                try{if(!old.WaitOne(0)){F.MessageBox.Show("Najprv zatvor otvorené iBridge Studio. Potom spusti verziu 6.25.");return 1;}}catch(System.Threading.AbandonedMutexException){}
                return StartDesktop(false,false);
            }
        }
        return StartDesktop(test,live);
    }
    static int StartDesktop(bool test,bool live){
        try{
            var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml"))
                app.Resources=(ResourceDictionary)XamlReader.Load(s);
            using(var bridge=new MultiBridge()){
                var window=new Wall(bridge,test,live);bridge.wall=window;
                return app.Run(window);
            }
        }catch(Exception e){Console.WriteLine(e);if(!test&&!live)F.MessageBox.Show(e.GetBaseException().Message,"iBridge Studio");return 2;}
    }
    partial class Wall:Window{
        readonly MultiBridge m;readonly bool mock,live;
        readonly Canvas desk=new Canvas{ClipToBounds=true};
        readonly Dictionary<string,Tile> tiles=new Dictionary<string,Tile>();
        readonly DispatcherTimer pulse=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        readonly DispatcherTimer usb=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        LayoutData layout=new LayoutData();
        string layoutFile=Path.Combine(V5Root,"layout.json");
        bool loading,closing,badLayout;
        WindowState dashboardState=WindowState.Normal;
        string signature="";
        int z=1;
        TextBlock message,info,hint,title;
        W.Button run,restore,refresh;
        W.CheckBox sync;
        Grid instagramGroup;
        Border empty;
        class Tile{
            internal Metadata D;
            internal Place Pos;
            internal Border Card;
            internal WindowsFormsHost Host;
            internal F.Panel Surface;
            internal Phone P;
            internal Window Float;
            internal Grid FloatTools;
            internal W.CheckBox Pin;
            internal W.CheckBox Selected;
            internal TextBlock State,Size,ScrollHint;
            internal W.Button AddFiles,FileList,ClearFiles,Start,Detach,Hide,Retry;
            internal W.ComboBox Choices;
            internal Grid Instagram;
            internal W.Button CinemaArrow;
            internal Chain.MovieOptions PlayingSettings;
            internal string CinemaStatus;
            internal readonly List<W.Button> IgCommands=new List<W.Button>();
            internal string[] Options=new string[0];
            internal bool InFill;
        }
        static B Ink(string code){var c=new SolidColorBrush((C)ColorConverter.ConvertFromString(code));c.Freeze();return c;}
        static readonly B white=Ink("#F4F4FF"),muted=Ink("#A7B0C7"),line=Ink("#303648"),purple=Ink("#B59AFF"),green=Ink("#60E1BD"),orange=Ink("#F5BF88"),night=Ink("#0C0D16");
        static TextBlock T(string s,double size=13,B color=null,bool bold=false){
            return new TextBlock{Text=s,FontSize=size,Foreground=color??white,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static Grid GridOf(string rows,string cols){
            var g=new Grid();var cv=new GridLengthConverter();
            foreach(var x in rows.Split(','))g.RowDefinitions.Add(new RowDefinition{Height=(GridLength)cv.ConvertFromInvariantString(x)});
            foreach(var x in cols.Split(','))g.ColumnDefinitions.Add(new ColumnDefinition{Width=(GridLength)cv.ConvertFromInvariantString(x)});
            return g;
        }
        static void At(Grid g,UIElement e,int r=0,int c=0){Grid.SetRow(e,r);Grid.SetColumn(e,c);g.Children.Add(e);}
        static StackPanel Row(params FrameworkElement[] elems){
            var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var e in elems){e.Margin=new Thickness(0,0,10,0);p.Children.Add(e);}return p;
        }
        static Border Box(UIElement content,B fill,int radius=14,int pad=12){
            return new Border{Child=content,Background=fill,CornerRadius=new CornerRadius(radius),Padding=new Thickness(pad),BorderThickness=new Thickness(1),BorderBrush=line};
        }
        W.Button Btn(string text,Action fn,string style=null,string tip=null){
            var b=new W.Button{Content=text,ToolTip=tip??text,Padding=new Thickness(13,8,13,8),VerticalAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
            if(style!=null)b.Style=(Style)FindResource(style);
            b.Click+=(s,e)=>{try{fn();}catch(Exception x){Say(x.GetBaseException().Message);}};return b;
        }
        W.Button Mini(string symbol,string tooltip,Action fn){
            var b=Btn(symbol,fn,"Ghost",tooltip);b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=14;b.Padding=new Thickness(7);return b;
        }
        // A popup keeps compact controls above WindowsFormsHost live video.
        Grid InstagramTools(Tile tile,Grid available){
            bool shared=tile==null;
            var tools=new Grid{VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
            var strip=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var list=new StackPanel();
            var menu=new Popup{Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,VerticalOffset=4,
                Child=Box(list,Ink("#171B2A"),10,6)};
            string target=shared?"Označené telefóny":tile.D.Name;
            if(shared){
                var caption=T("Spoločne",12,purple,true);caption.Margin=new Thickness(0,0,9,0);
                strip.Children.Add(caption);
            }
            var heading=T("Instagram   ·   "+target,12,purple,true);
            heading.Margin=new Thickness(9,6,9,7);list.Children.Add(heading);
            var names=new[]{"Reels watch","Profil","Post reel","Post story"};
            var tips=new[]{"Prejsť na verejné Reels","Otvoriť vlastný profil","Pripraviť najnovšie médium po prvé Next, bez zverejnenia","Otvoriť Story bez výberu média"};
            for(int i=0;i<names.Length;i++){
                int action=i;
                Action invoke=()=>{
                    menu.IsOpen=false;
                    if(!tools.IsVisible||!tools.IsEnabled||shared!=m.group.Checked)return;
                    InstagramAction(tile,action);
                };
                var inline=Btn(names[i],invoke,null,tips[i]+"   ·   "+target);
                inline.FontSize=12;inline.FontWeight=FontWeights.SemiBold;
                inline.Padding=new Thickness(shared?8:4,5,shared?8:4,5);
                inline.Margin=new Thickness(0,0,4,0);
                if(i>=2){inline.Foreground=Ink("#DBCBFF");inline.Background=Ink("#322951");inline.BorderBrush=Ink("#56427D");}
                strip.Children.Add(inline);
                var item=Btn(names[i],invoke,"Ghost",tips[i]);
                item.HorizontalContentAlignment=HorizontalAlignment.Left;
                item.Foreground=i>=2?purple:white;list.Children.Add(item);
                if(!shared){tile.IgCommands.Add(inline);tile.IgCommands.Add(item);}if(i==0)AddCinemaOptions(tile,strip,list,menu);
            }
            if(!shared){
                Action changeBio=()=>{menu.IsOpen=false;if(!tools.IsVisible||!tools.IsEnabled||m.group.Checked)return;ChangeBioAction(tile);};
                var bio=Btn("Change Bio",changeBio,"Ghost");bio.Padding=new Thickness(4,5,4,5);bio.Margin=new Thickness(0,0,4,0);strip.Children.Add(bio);
                var bioMenu=Btn("Change Bio",changeBio,"Ghost");list.Children.Add(bioMenu);tile.IgCommands.Add(bio);tile.IgCommands.Add(bioMenu);
                Action changeName=()=>{menu.IsOpen=false;if(!tools.IsVisible||!tools.IsEnabled||m.group.Checked)return;ChangeBioAction(tile,true);};
                var nm=Btn("Change Name",changeName,"Ghost");nm.Padding=new Thickness(4,5,4,5);nm.Margin=new Thickness(0,0,4,0);strip.Children.Add(nm);
                var nmMenu=Btn("Change Name",changeName,"Ghost");list.Children.Add(nmMenu);tile.IgCommands.Add(nm);tile.IgCommands.Add(nmMenu);
            }
            var compact=Btn("IG ▾",()=>menu.IsOpen=true,null,"Instagram   ·   "+target);
            compact.Foreground=purple;compact.Padding=new Thickness(6,5,6,5);
            compact.FontSize=12;compact.FontWeight=FontWeights.SemiBold;
            compact.HorizontalAlignment=HorizontalAlignment.Left;
            menu.PlacementTarget=compact;
            tools.Children.Add(strip);tools.Children.Add(compact);
            tools.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            tools.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            var doritos=Btn("D",()=>{
                menu.IsOpen=false;
                if(tools.IsVisible&&tools.IsEnabled&&shared==m.group.Checked)InstagramAction(tile,4);
            },null,"Otvoriť Doritos Legacy   ·   "+target);
            doritos.Background=Ink("#FF923B");doritos.Foreground=Ink("#241308");doritos.BorderBrush=Ink("#FFB669");
            doritos.FontSize=13;doritos.FontWeight=FontWeights.Bold;doritos.Padding=new Thickness(8,4,8,4);
            doritos.Margin=new Thickness(4,0,0,0);At(tools,doritos,0,1);
            if(!shared)tile.IgCommands.Add(doritos);
            compact.IsVisibleChanged+=(s,e)=>{if(!compact.IsVisible)menu.IsOpen=false;};
            tools.IsEnabledChanged+=(s,e)=>{if(!tools.IsEnabled)menu.IsOpen=false;};
            Action adapt=()=>{
                strip.Visibility=Visibility.Visible;
                strip.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                bool wide=available.ActualWidth>=strip.DesiredSize.Width+44;
                strip.Visibility=wide?Visibility.Visible:Visibility.Collapsed;
                compact.Visibility=wide?Visibility.Collapsed:Visibility.Visible;
            };
            available.SizeChanged+=(s,e)=>adapt();adapt();
            return tools;
        }
        // The studio-wide Busy flag also includes unrelated phones. Reserve
        // only the addressed phone(s), except during a global transfer or job.
        bool CanUseInstagram(Tile t){
            var hub=m.studio;
            var p=t.P;
            Metadata d;
            return !checking&&!loading&&!closing&&hub!=null&&!hub.running&&!hub.sending&&
                IgModel(t.D.Model)&&p!=null&&!p.IsDisposed&&p.ready&&!p.navigating&&p.h>p.w&&
                p.id==t.D.Id&&m.known.TryGetValue(p.id,out d)&&d.Identity==t.D.Identity&&OnScreen(p)&&
                !hub.InUse(t.D.Identity)&&!cinemaRuns.ContainsKey(p);
        }
        Tile[] InstagramTargets(Tile only){
            if(m.group.Checked!=(only==null)||only==null&&sharedInstagramBusy)return null;
            if(only!=null)return tiles.Values.Contains(only)&&CanUseInstagram(only)?new[]{only}:null;
            var selected=tiles.Values.Where(t=>t.Selected.IsChecked==true&&!t.Pos.Hidden).ToArray();
            return selected.Length>=2&&selected.Length==m.list.CheckedItems.Count&&
                selected.All(t=>CanUseInstagram(t)&&m.list.CheckedItems.Contains(t.D.Id))?selected:null;
        }
        void UpdateInstagramTools(){
            bool grouped=m.group.Checked;
            if(grouped&&m.awaitingReels)m.ResumeReels(tiles.Values.Where(t=>t.Selected.IsChecked==true&&!t.Pos.Hidden).Select(t=>t.P));
            foreach(var t in tiles.Values){
                if(t.Instagram==null)continue;
                bool playing=Playing(t),available=CanUseInstagram(t);
                t.Instagram.Visibility=grouped?Visibility.Collapsed:Visibility.Visible;
                t.ScrollHint.Visibility=grouped?Visibility.Visible:Visibility.Collapsed;
                if(grouped)t.ScrollHint.Text=t.Selected.IsChecked!=true||t.P==null?"Mimo skupiny":
                    sharedInstagramBusy?(Playing(t)?"Sledovanie Reels":"Aplikácia…"):
                    m.awaitingReels?"Samostatne do návratu na Reels":t.P.ScrollLabel();
                t.Instagram.IsEnabled=available||playing;
                foreach(var command in t.IgCommands)command.IsEnabled=available;
                t.CinemaArrow.Foreground=playing?green:purple;
            }
            instagramGroup.Visibility=grouped?Visibility.Visible:Visibility.Collapsed;
            instagramGroup.IsEnabled=grouped&&(Playing(null)||InstagramTargets(null)!=null);
            UpdateCinemaTools();
        }
        void Say(string s){if(message!=null){message.Text=s;message.ToolTip=s;}}
        void LoadLayout(){
            try{
                if(File.Exists(layoutFile)){
                    var d=json.Deserialize<LayoutData>(File.ReadAllText(layoutFile));
                    if(d==null||d.Items==null||d.Items.Values.Any(x=>x==null))throw new IOException();
                    layout=d;
                }
            }catch{badLayout=true;}
            m.receiveText=layout.ReceiveText;m.speed.Checked=layout.Fast;m.calibrated=layout.Calibrated;m.softMouse=layout.SoftMouse;m.showTouchRing=layout.TouchRing;m.stagger=layout.Stagger;m.touchProfile=layout;
        }
        void Save(){
            if(badLayout||live)return;
            try{
                Directory.CreateDirectory(V5Root);
                string temp=layoutFile+".new";File.WriteAllText(temp,json.Serialize(layout));
                if(File.Exists(layoutFile))File.Replace(temp,layoutFile,null);else File.Move(temp,layoutFile);
            }catch(Exception x){Say("Rozloženie sa neuložilo. "+x.Message);}
        }
        internal Wall(MultiBridge bridge,bool simulate,bool check){
            m=bridge;mock=simulate;live=check;LoadLayout();
            Title="iBridge Studio 6.25   •   Dashboard";FontFamily=new FontFamily("Segoe UI");FontSize=13;
            Foreground=white;Background=night;UseLayoutRounding=true;
            Width=Math.Min(1490,SystemParameters.WorkArea.Width);Height=Math.Min(950,SystemParameters.WorkArea.Height);
            MinWidth=940;MinHeight=620;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            if(!mock&&!live)WindowState=WindowState.Maximized;
            dashboardState=WindowState;
            StateChanged+=(s,e)=>{if(WindowState!=WindowState.Minimized)dashboardState=WindowState;};
            var shell=GridOf("68,80,*,44","*");Content=shell;
            var bar=GridOf("*","Auto,*,Auto");bar.Margin=new Thickness(24,0,14,0);
            At(bar,Row(T("∞",40,purple,true),T("iBridge",22,white,true),T("STUDIO   6.25",11,purple,true)));
            var nav=Row(Btn("Postupy",()=>EditLibrary(null),"Ghost"),Btn("Zdroje",OpenSourceRules,"Ghost"),Btn("Zásoby",OpenStock,"Ghost"),Btn("História",OpenHistory,"Ghost"),Btn("IG Dashboard",OpenIgDashboard,"Ghost"),Btn("Plánovač",OpenScheduleBoard,"Ghost"),Btn("Médiá",()=>m.Studio().ShowMedia(),"Ghost"),Btn("Filza",()=>m.Import(true),"Ghost","Odoslať súbory na označené zariadenia cez USB"),Btn("Nastavenia",Settings,"Ghost"));
            nav.HorizontalAlignment=HorizontalAlignment.Center;At(bar,nav,0,1);
            info=T("USB   ·   hľadám zariadenia",12,muted);
            refresh=Mini("\uE72C","Obnoviť zariadenia a neaktívne spojenia",()=>Refresh(true));
            At(bar,Row(info,refresh),0,2);
            At(shell,new Border{Background=Ink("#11131F"),BorderBrush=line,BorderThickness=new Thickness(0,0,0,1),Child=bar});
            var top=GridOf("*","Auto,*,Auto");top.Margin=new Thickness(24,0,13,0);
            title=T("Zariadenia",23,white,true);
            restore=Btn("Pridať späť",Restore);
            var align=Btn("Zarovnať",Align,null,"Ukotviť viditeľné iPhony vedľa seba v rovnakej veľkosti");
            align.Padding=new Thickness(9,6,9,6);
            At(top,Row(title,align,restore));
            var igSpace=new Grid();At(top,igSpace,0,1);
            instagramGroup=InstagramTools(null,igSpace);instagramGroup.HorizontalAlignment=HorizontalAlignment.Left;
            igSpace.Children.Add(instagramGroup);
            sync=new W.CheckBox{Content="Spoločné gestá",Style=(Style)FindResource("Switch"),ToolTip="Zrkadliť ručné dotyky na označených telefónoch s rovnakým rozložením."};
            sync.Click+=(s,e)=>ToggleSync();
            run=Btn("Spustiť vybrané",()=>Launch(null),"Primary");
            At(top,Row(sync,Btn("Zastaviť všetky",()=>{m.CancelTouches();m.Studio().StopAll();},"Ghost"),run),0,2);
            At(shell,top,1);
            var body=new Grid{Margin=new Thickness(20,0,20,0)};body.Children.Add(desk);
            var wait=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            wait.Children.Add(T("iBridge   /   USB",22,purple,true));hint=T("Načítavam telefóny…",15,muted);hint.Margin=new Thickness(0,14,0,18);wait.Children.Add(hint);
            var retry=Btn("Obnoviť pripojenie",()=>Refresh(true),"Primary");retry.HorizontalAlignment=HorizontalAlignment.Left;wait.Children.Add(retry);
            empty=Box(wait,Ink("#121520"));body.Children.Add(empty);At(shell,body,2);
            desk.SizeChanged+=(s,e)=>ArrangeCards();
            message=T("Presuň panel za hlavičku. Veľkosť zmeníš v pravom dolnom rohu.",12,muted);
            message.Margin=new Thickness(25,0,25,0);At(shell,message,3);
            m.note.TextChanged+=(s,e)=>Say(m.note.Text);
            pulse.Tick+=(s,e)=>Update();usb.Tick+=(s,e)=>Refresh(false);
            ContentRendered+=Start;
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){m.CancelTouches();m.Studio().StopAll();}};
            Closing+=(s,e)=>{
                if(closing)return;
                if(!mock&&!live&&m.studio!=null&&m.studio.Busy&&System.Windows.MessageBox.Show(this,"Prebieha úloha. Zastaviť ju a ukončiť Studio?","iBridge Studio",MessageBoxButton.YesNo)!=MessageBoxResult.Yes){e.Cancel=true;return;}
                closing=true;usb.Stop();pulse.Stop();Save();m.CancelTouches();
                if(m.studio!=null)m.studio.Shutdown();
                foreach(var t in tiles.Values.ToArray())Remove(t);
                foreach(var p in m.phones.ToArray())p.Close();
            };
        }

        async void Start(object s,EventArgs e){
            ContentRendered-=Start;
            try{
                pulse.Start();
                if(perfTest){await TestPerf();return;}
                if(mock||live){await TestWall();return;}
                usb.Start();Refresh(true);
                if(badLayout)Say("Rozloženie je poškodené. Používam predvolené hodnoty bez prepísania súboru.");
            }catch(Exception err){Console.WriteLine(err);if(mock||live)System.Windows.Application.Current.Shutdown(3);else Say(err.Message);}
        }
        bool TileVisible(Tile t){
            return !t.Pos.Hidden&&(t.Float??this).WindowState!=WindowState.Minimized;
        }
        bool VisibleGroup(){
            return m.group.Checked&&tiles.Values.Any(t=>t.Selected.IsChecked==true&&TileVisible(t));
        }
        // A visible group member can drive the other selected phones from a
        // detached window even with the whole dashboard minimized.
        bool ActiveTile(Tile t){
            return TileVisible(t)||(!t.Pos.Hidden&&t.Selected.IsChecked==true&&VisibleGroup());
        }
        internal bool OnScreen(Phone p){return tiles.Values.Any(t=>t.P==p&&ActiveTile(t));}
        bool checking;
        static string Scene(string raw){
            string t=Clean(raw);
            if(t.Contains("applibrary")||t.Contains("knižnicaapiek"))return "Knižnica apiek";
            if(t.Contains("containers")&&(t.Contains("proxy")||t.Contains("currentsession")))return "Doritos";
            if(t.Contains("importdofotiek")||t.Contains("ibridgeusb"))return "iBridge Photos";
            if(t.Contains("doritoslegacy")||t.Contains("trollstore")||
               t.Contains("settings")&&t.Contains("clock")&&t.Contains("photos")||
               t.Contains("stocks")&&t.Contains("fitness")&&t.Contains("shortcuts"))return "Plocha";
            if(t.Contains("reels")&&(t.Contains("following")||t.Contains("sledujem")||t.Contains("foryou")))return "Reels";
            return "";
        }
        async Task<string> ScreenKind(Phone p){
            try{
                using(var b=p.Snapshot())return await Task.Run(()=>Scene(Reader.Scan(b).Text));
            }catch{return "";}
        }
        async void ToggleSync(){
            m.CancelTouches();
            if(sync.IsChecked!=true){m.group.Checked=false;return;}
            var selected=tiles.Values.Where(t=>t.Selected.IsChecked==true&&!t.Pos.Hidden).Select(t=>t.P).ToArray();
            if(selected.Length<2||selected.Any(p=>!p.ready||!OnScreen(p)||m.IsTaken(p)||(p.w>p.h)!=(selected[0].w>selected[0].h))){
                sync.IsChecked=false;Say("Vyber aspoň dva dostupné telefóny s rovnakou orientáciou.");return;
            }
            checking=true;sync.IsEnabled=false;Say("Kontrolujem rozloženie obrazoviek…");
            try{
                var kinds=await Task.WhenAll(selected.Select(ScreenKind));
                if(closing)return;
                if(selected.Length!=m.list.CheckedItems.Count||selected.Any(p=>!p.ready||!OnScreen(p)||!m.list.CheckedItems.Contains(p.id)||m.IsTaken(p))){
                    Say("Výber sa zmenil. Znova zapni spoločné gestá.");return;
                }
                var knownViews=kinds.Where(s=>s.Length>0).Distinct().ToArray();
                if(knownViews.Length>1){
                    Say("Rôzne obrazovky ("+String.Join(", ",knownViews)+"). Otvor rovnakú obrazovku a zapni gestá znova.");return;
                }
                m.group.Checked=true;
                Say(kinds.Any(k=>k=="")?"Spoločné gestá zapnuté. Rozloženie sa nepodarilo overiť na každom iPhone. Skontroluj obraz.":"Spoločné gestá zapnuté. Pri rôznych obrazovkách ich vypni.");
            }catch(Exception e){Say(e.Message);}
            finally{checking=false;sync.IsEnabled=true;sync.IsChecked=m.group.Checked;UpdateInstagramTools();}
        }
        internal async void Refresh(bool force){
            if(loading||closing||mock||checking)return;
            loading=true;refresh.IsEnabled=false;
            try{
                var a=await Task.Run(()=>UsbIdentities());
                if(closing)return;
                string sig=a==null?"":String.Join("|",a.OrderBy(x=>x.Id).Select(x=>x.Id+"-"+x.Identity));
                if(!force&&sig==signature&&a!=null&&a.Length==tiles.Count){RetryOffline();if(a.Length==0)ArrangeCards();return;}
                if(m.studio!=null&&m.studio.Busy){
                    if(sig!=signature&&a!=null){
                        foreach(var t in tiles.Values)if(!a.Any(d=>d.Id==t.D.Id&&d.Identity==t.D.Identity))m.studio.QuickStop(t.D.Identity);
                        m.group.Checked=false;
                    }
                    if(force)Say("Počkaj na dokončenie úlohy.");return;
                }
                if(force||signature!=sig){hint.Text="Overujem pripojené iPhony…";Say("Kontrolujem USB a spárované zariadenia…");}
                var found=a!=null&&a.Length==0?a:await Task.Run(()=>CachedDevices());
                if(closing)return;
                if(m.studio!=null&&m.studio.Busy)return;
                var verified=await Task.Run(()=>Discover(true));
                if(closing)return;
                found=found.Where(d=>verified.Any(x=>d.Id==x.Id&&d.Identity==x.Identity)).ToArray();
                Apply(found,force);
                signature=sig;
                if(found.Length!=verified.Length)Say("Odomkni iPhone a over dôveru k počítaču. Rozpoznané "+found.Length+" / "+verified.Length+".");
            }catch(Exception e){hint.Text="Skontroluj Apple USB a odomknutie telefónu.";Say(e.GetBaseException().Message);}
            finally{loading=false;refresh.IsEnabled=true;}
        }
        void Apply(Metadata[] found,bool force){
            m.CancelTouches();m.group.Checked=false;
            bool changed=found.Length!=tiles.Count||found.Any(d=>!tiles.ContainsKey(d.Identity)||tiles[d.Identity].D.Id!=d.Id);
            foreach(var t in tiles.Values.ToArray()){
                if(!found.Any(d=>d.Id==t.D.Id&&d.Identity==t.D.Identity))Remove(t);
            }
            string copyWarning=null;
            foreach(var d in found){
                try{CopySettings(d);}catch(Exception e){copyWarning=d.Name+"   •   Kopírovanie pôvodných nastavení zlyhalo. "+e.GetBaseException().Message;}
            }
            m.known=found.ToDictionary(d=>d.Id);
            m.list.Items.Clear();
            foreach(var d in found.OrderBy(d=>d.Name))m.list.Items.Add(d.Id,false);
            var st=m.Studio();st.RefreshDevices();
            foreach(var d in found.OrderBy(d=>d.Name)){
                Tile t;
                if(!tiles.TryGetValue(d.Identity,out t)){
                    t=Make(d);tiles.Add(d.Identity,t);
                    if(!t.Pos.Hidden)Attach(t,t.Pos.Detached);else t.Selected.IsChecked=false;
                    Connect(t);
                }else if(force&&!t.P.ready)Connect(t);
                Pick(t);
            }
            if(changed)foreach(var card in Docked())card.Pos.Custom=false;
            ArrangeCards();Update();
            if(found.Length==0)Say("Pripoj iPhone dátovým káblom a zapni TrollVNC.");
            else Say(copyWarning??"Panely presunieš za názov. Šípka otvorí samostatné okno.");
        }
        void Pick(Tile t){
            int index=m.list.Items.IndexOf(t.D.Id);if(index<0)return;
            bool on=t.Selected.IsChecked==true&&!t.Pos.Hidden;
            if(m.list.GetItemChecked(index)!=on){m.CancelTouches();m.list.SetItemChecked(index,on);}
        }
        void Connect(Tile t){
            if(t.P!=null&&!t.P.IsDisposed)t.P.Close();
            var d=t.D;
            var p=new Phone(m,d.Id){TopLevel=false,FormBorderStyle=F.FormBorderStyle.None,Dock=F.DockStyle.Fill,fast=m.speed.Checked,secret=m.password.Text};
            t.P=p;p.ConfigureDelay(t.Pos);m.phones.Add(p);p.MinimumSize=new System.Drawing.Size(110,150);
            p.FormClosed+=(s,e)=>{m.phones.Remove(p);if(!closing)m.CancelTouches();};
            t.Surface.Controls.Add(p);
            p.Show();
        }
        Tile Make(Metadata d){
            var t=new Tile{D=d};
            Place pos;if(!layout.Items.TryGetValue(d.Identity,out pos))layout.Items[d.Identity]=pos=new Place();
            t.Pos=pos;
            if(pos.Upper>=0&&pos.Upper<=.4&&pos.Lower>=0&&pos.Lower<=.4)m.SetInsets(d.Id,pos.Upper,pos.Lower);
            var g=GridOf("Auto,*,48,34,25","*");
            t.Card=Box(g,new LinearGradientBrush((C)ColorConverter.ConvertFromString("#1B1F30"),(C)ColorConverter.ConvertFromString("#121520"),105),16,12);
            t.Card.BorderBrush=Ink("#383D56");t.Card.MinWidth=260;t.Card.MinHeight=360;
            var head=GridOf("37,Auto,Auto","Auto,*,Auto");At(g,head);
            t.Selected=new W.CheckBox{IsChecked=true,VerticalAlignment=VerticalAlignment.Center,ToolTip="Vybrať pre skupinové akcie"};
            t.Selected.Click+=(s,e)=>{Pick(t);Update();};At(head,t.Selected);
            var handle=GridOf("*","*");handle.Cursor=Cursors.SizeAll;handle.Background=Brushes.Transparent;
            var name=T(d.Name,15,white,true);name.Margin=new Thickness(5,0,0,0);At(handle,name);
            handle.ToolTip="USB "+d.Id+"   •   iOS "+d.OS+"   •   Potiahni za názov";At(head,handle,0,1);
            t.Detach=Mini("\uE8A7","Samostatné okno / ukotviť",()=>{Attach(t,t.Float==null);ArrangeCards();Save();});
            t.Hide=Mini("\uE738","Skryť panel",()=>HideTile(t));
            var buttons=Row(Mini("\uE8B9","Vybrať súbory pre tento iPhone",()=>m.Studio().PickTarget(d.Identity)),Mini("\uE70F","Upraviť postupy",()=>EditLibrary(d.Identity)),t.Detach,t.Hide);
            foreach(FrameworkElement el in buttons.Children)el.Margin=new Thickness(0);
            if(IgModel(d.Model)){
                foreach(W.Button mini in buttons.Children)mini.Padding=new Thickness(4,7,4,7);
                // Keep the USB preview size stable when switching group controls.
                head.RowDefinitions[1].Height=new GridLength(32);
                t.ScrollHint=T("",12,purple,true);t.ScrollHint.HorizontalAlignment=HorizontalAlignment.Center;
                At(head,t.ScrollHint,1);Grid.SetColumnSpan(t.ScrollHint,3);
                t.Instagram=InstagramTools(t,head);
                At(head,t.Instagram,1);Grid.SetColumnSpan(t.Instagram,3);
                t.Instagram.HorizontalAlignment=HorizontalAlignment.Center;
            }
            At(head,buttons,0,2);
            t.FloatTools=FloatingTools(t);
            At(head,t.FloatTools,2);Grid.SetColumnSpan(t.FloatTools,3);
            t.Host=new WindowsFormsHost{Margin=new Thickness(0,6,0,4)};
            t.Surface=new F.Panel{BackColor=System.Drawing.Color.Black};
            t.Host.Child=t.Surface;At(g,t.Host,1);
            var controls=GridOf("*","*,Auto,Auto");At(g,controls,2);
            t.Retry=Btn("↻",()=>m.Studio().RetryStep(d.Identity),"Ghost","Zopakovať krok");t.Retry.Visibility=Visibility.Collapsed;
            At(controls,t.Retry,0,1);
            t.Choices=new W.ComboBox{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0),ToolTip="Uložený postup pre tento iPhone"};
            t.Choices.SelectionChanged+=(s,e)=>{if(!t.InFill&&t.Choices.SelectedIndex>=0&&t.Options.Length>0){t.Pos.Plan=t.Choices.SelectedItem as string;t.Pos.PlanId=m.Studio().QuickId(t.D.Identity,t.Pos.Plan);Save();}};
            At(controls,t.Choices);
            t.Start=Btn("▶",()=>{if(m.Studio().InUse(d.Identity))m.Studio().QuickStop(d.Identity);else if(t.Options.Length==0)EditLibrary(d.Identity);else Launch(t);},"Primary","Spustiť vybraný postup");
            t.Start.MinWidth=44;At(controls,t.Start,0,2);
            var bottom=GridOf("*","*,Auto,19");At(g,bottom,4);FileRow(t,g);
            t.State=T("Pripájam…",12,muted);t.Size=T("",11,muted);At(bottom,t.State);At(bottom,t.Size,0,1);
            var thumb=new Thumb{Cursor=Cursors.SizeNWSE,Background=Brushes.Transparent,ToolTip="Zmeniť veľkosť"};
            var mark=T("◢",11,muted);mark.HorizontalAlignment=HorizontalAlignment.Right;mark.IsHitTestVisible=false;
            thumb.Opacity=0.01;At(bottom,thumb,0,2);At(bottom,mark,0,2);
            thumb.DragDelta+=(s,e)=>{
                if(t.Float!=null){t.Float.Width=Math.Max(295,t.Float.ActualWidth+e.HorizontalChange);t.Float.Height=Math.Max(430,t.Float.ActualHeight+e.VerticalChange);return;}
                Freeze();pos.Width+=e.HorizontalChange;pos.Height+=e.VerticalChange;Position(t);
            };
            thumb.DragCompleted+=(s,e)=>Save();
            Point start=new Point();double x=0,y=0;
            handle.MouseLeftButtonDown+=(s,e)=>{
                if(t.Float!=null){t.Float.DragMove();return;}
                if(e.ClickCount==2){Attach(t,true);ArrangeCards();return;}
                start=e.GetPosition(desk);x=W.Canvas.GetLeft(t.Card);y=W.Canvas.GetTop(t.Card);
                W.Panel.SetZIndex(t.Card,++z);handle.CaptureMouse();
            };
            handle.MouseMove+=(s,e)=>{
                if(!handle.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                Freeze();var now=e.GetPosition(desk);pos.X=x+now.X-start.X;pos.Y=y+now.Y-start.Y;Position(t);
            };
            handle.MouseLeftButtonUp+=(s,e)=>{
                if(!handle.IsMouseCaptured)return;
                handle.ReleaseMouseCapture();var q=e.GetPosition(desk);
                if(q.X<0||q.Y<0||q.X>desk.ActualWidth||q.Y>desk.ActualHeight){Attach(t,true);ArrangeCards();}Save();
            };
            return t;
        }
        void Freeze(){
            foreach(var tile in Docked())tile.Pos.Custom=true;
        }
        Tile[] Docked(){return tiles.Values.Where(x=>!x.Pos.Hidden&&x.Float==null).OrderBy(x=>x.D.Name).ToArray();}
        static double Limit(double a,double min,double max){return Math.Max(min,Math.Min(max,a));}
        void Position(Tile t){
            if(t.Float!=null||desk.ActualWidth<100||desk.ActualHeight<100)return;
            var p=t.Pos;
            p.Width=Limit(p.Width,260,desk.ActualWidth);p.Height=Limit(p.Height,360,desk.ActualHeight);
            p.X=Limit(p.X,0,desk.ActualWidth-p.Width);p.Y=Limit(p.Y,0,desk.ActualHeight-p.Height);
            t.Card.Width=p.Width;t.Card.Height=p.Height;
            W.Canvas.SetLeft(t.Card,p.X);W.Canvas.SetTop(t.Card,p.Y);
        }
        void ArrangeCards(){
            var a=Docked();
            empty.Visibility=a.Length==0?Visibility.Visible:Visibility.Collapsed;
            hint.Text=tiles.Count==0?"Pripoj odomknutý iPhone cez USB a zapni TrollVNC.":"Panely sú skryté alebo v samostatných oknách.";
            restore.Visibility=tiles.Values.Any(t=>t.Pos.Hidden)?Visibility.Visible:Visibility.Collapsed;
            var w=desk.ActualWidth;var h=desk.ActualHeight;
            if(w<100||h<100||a.Length==0)return;
            int n=a.Length;double gap=16,cw=Math.Min(Math.Max(430,h*.72),(w-gap*(n-1))/n),offset=(w-n*cw-gap*(n-1))/2;
            for(int i=0;i<n;i++){
                var p=a[i].Pos;
                if(!p.Custom){p.Width=cw;p.Height=h;p.X=offset+i*(cw+gap);p.Y=0;}
                Position(a[i]);
            }
        }
        void ShowDashboard(){
            if(WindowState==WindowState.Minimized)WindowState=dashboardState;
            Activate();
        }
        Grid FloatingTools(Tile t){
            var bar=GridOf("35","Auto,*,Auto");bar.Visibility=Visibility.Collapsed;
            t.Pin=new W.CheckBox{Content="Navrchu",ToolTip="Ponechať iPhone vždy navrchu",
                IsChecked=t.Pos.Pinned,FontSize=12,Padding=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            t.Pin.Click+=(s,e)=>{
                if(t.Float==null)return;
                t.Float.Topmost=t.Pos.Pinned=t.Pin.IsChecked==true;
                Save();
            };
            At(bar,t.Pin);
            var dash=Btn("Dashboard",()=>{
                if(WindowState==WindowState.Minimized)ShowDashboard();
                else WindowState=WindowState.Minimized;
            },null,"Minimalizovať alebo obnoviť dashboard");
            dash.FontSize=12;dash.Padding=new Thickness(5,5,5,5);
            At(bar,dash,0,2);
            if(IgModel(t.D.Model)){
                var space=new Grid{Width=101,HorizontalAlignment=HorizontalAlignment.Center};At(bar,space,0,1);
                var tools=InstagramTools(null,space);
                tools.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=instagramGroup});
                tools.SetBinding(IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=instagramGroup});
                space.Children.Add(tools);
            }
            return bar;
        }
        void Unparent(Tile t,bool moving=false){
            // A reparent changes the mouse bounds but not the USB session.
            // Preserve delayed swipes, whose coordinates are already native.
            if(!moving)m.CancelTouches();else if(t.P!=null)t.P.Release();
            if(t.Float!=null){var f=t.Float;t.Float=null;f.Content=null;f.Close();}
            desk.Children.Remove(t.Card);
        }
        void Attach(Tile t,bool floating){
            bool redocking=t.Float!=null&&!floating;
            Unparent(t,true);
            var p=t.Pos;p.Hidden=false;p.Detached=floating;
            t.FloatTools.Visibility=floating?Visibility.Visible:Visibility.Collapsed;
            if(!floating){
                desk.Children.Add(t.Card);t.Detach.Content="\uE8A7";Position(t);
                if(redocking&&WindowState==WindowState.Minimized)ShowDashboard();
            }else{
                // Owned windows would disappear when Windows minimizes the dashboard.
                var f=new Window{Title=t.D.Name+"   /   iBridge",Topmost=p.Pinned,ShowInTaskbar=true,MinWidth=295,MinHeight=460,Width=Math.Max(295,p.FloatW>0?p.FloatW:390),Height=Math.Max(460,p.FloatH>0?p.FloatH:Math.Min(830,SystemParameters.WorkArea.Height)),Background=night,Foreground=white,UseLayoutRounding=true};
                f.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){m.CancelTouches();m.Studio().StopAll();}};
                t.Float=f;t.Card.Width=t.Card.Height=double.NaN;t.Detach.Content="\uE923";
                f.WindowStartupLocation=WindowStartupLocation.Manual;
                var area=SystemParameters.WorkArea;
                f.Left=Limit(p.FloatW>0?p.Left:Left+Math.Max(0,p.X),SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-f.Width);
                f.Top=Limit(p.FloatH>0?p.Top:area.Top+20,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-80);
                Action remember=()=>{if(f.WindowState==WindowState.Normal){p.Left=f.Left;p.Top=f.Top;p.FloatW=f.Width;p.FloatH=f.Height;}};
                f.LocationChanged+=(s,e)=>remember();f.SizeChanged+=(s,e)=>remember();
                f.Closing+=(s,e)=>{if(closing||t.Float!=f)return;e.Cancel=true;Dispatcher.BeginInvoke(new Action(()=>{if(t.Float==f){Attach(t,false);ArrangeCards();Save();}}));};
                f.Content=t.Card;f.Show();
            }
            Pick(t);
        }
        void HideTile(Tile t){
            if(m.Studio().InUse(t.D.Identity)){Say("Najprv dokonči alebo zastav úlohu na tomto iPhone.");return;}
            Unparent(t);t.Pos.Hidden=true;t.Pos.Detached=false;Pick(t);ArrangeCards();Save();
        }
        void Restore(){
            foreach(var t in tiles.Values.Where(x=>x.Pos.Hidden)){t.Selected.IsChecked=false;Attach(t,false);}
            foreach(var t in Docked())t.Pos.Custom=false;
            ArrangeCards();Save();
        }
        void Align(){
            m.CancelTouches();
            foreach(var pos in layout.Items.Values){pos.Custom=false;pos.Detached=false;}
            foreach(var t in tiles.Values.Where(x=>!x.Pos.Hidden)){if(t.Float!=null)Attach(t,false);t.Pos.Custom=false;}
            ArrangeCards();Save();
            Say("Panely sú zarovnané vedľa seba.");
        }
        void Remove(Tile t){
            Unparent(t);
            if(t.P!=null&&!t.P.IsDisposed)t.P.Close();
            t.Host.Dispose();tiles.Remove(t.D.Identity);
        }

        internal void LaunchMedia(){
            var chosen=tiles.Values.Where(t=>!t.Pos.Hidden&&t.Selected.IsChecked==true).ToArray();
            if(chosen.Length==0){Say("Označ iPhony, na ktorých chceš spustiť postup.");return;}
            var hub=m.Studio();
            if(!chosen.Any(t=>hub.MediaCount(t.D.Identity)>0)){
                hub.ShowMedia();Say("Vyber súbory a priraď ich označeným iPhonom.");return;
            }
            if(chosen.Any(t=>!t.P.ready||t.P.IsDisposed||t.Options.Length==0||t.Choices.SelectedIndex<0)){
                Say("Pripoj a vyber postup pod každým označeným iPhonom.");return;
            }
            hub.RunWithFiles(chosen.ToDictionary(t=>t.D.Identity,t=>(string)t.Choices.SelectedItem));
        }
        void Launch(Tile only){
            var chosen=only==null?tiles.Values.Where(t=>!t.Pos.Hidden&&t.Selected.IsChecked==true).ToArray():new[]{only};
            if(chosen.Any(t=>t.Options.Length==0||t.Choices.SelectedIndex<0)){Say("Najprv vyber alebo vytvor postup pre každý označený iPhone.");return;}
            m.CancelTouches();m.group.Checked=false;
            m.Studio().QuickRun(chosen.ToDictionary(t=>t.D.Identity,t=>(string)t.Choices.SelectedItem));Update();
        }
        void Update(){
            if(closing)return;
            int n=0,ready=0;bool valid=true;
            foreach(var t in tiles.Values){
                if(t.P==null)continue;
                var st=m.Studio();var key=t.D.Identity;
                var p=m.phones.FirstOrDefault(x=>x.id==t.D.Id&&!x.IsDisposed);
                if(p!=null&&p!=t.P&&p.ready){
                    p.Hide();p.TopLevel=false;p.FormBorderStyle=F.FormBorderStyle.None;p.Dock=F.DockStyle.Fill;
                    t.Surface.Controls.Add(p);t.P=p;p.Show();
                }
                bool online=t.P.ready&&!t.P.IsDisposed;
                if(online)ready++;
                bool busy=st.InUse(key);UpdateFiles(t,busy);
                t.P.SetPreviewEnabled(ActiveTile(t)||busy||libraryView!=null);
                string msg=st.QuickStatus(key);
                t.Retry.Visibility=online&&!busy&&st.CanRetry(key)?Visibility.Visible:Visibility.Collapsed;
                if(t.Retry.Visibility==Visibility.Visible)t.Retry.ToolTip=st.RetryDescription(key);
                t.State.Text=online?(msg==""?"●   Pripojený":msg):t.P.IsDisposed?"Odpojený · obnov USB":t.P.Text;
                t.State.ToolTip=t.State.Text;
                t.State.Foreground=!online||msg.StartsWith("Chyba")||msg.Contains("skontroluj")?orange:busy?purple:green;
                int queued=st.DashboardCount(key);
                t.Size.Text=online?(queued>0?"Súbory  "+queued:t.P.w+" × "+t.P.h):"USB "+t.D.Id;
                var next=st.QuickNames(key);
                if(!t.Choices.IsDropDownOpen&&(t.Choices.ItemsSource==null||!next.SequenceEqual(t.Options))){
                    t.InFill=true;t.Options=next;
                    t.Choices.ItemsSource=next.Length==0?new[]{"Vytvoriť postup…"}:next;
                    if(!String.IsNullOrEmpty(t.Pos.PlanId))t.Pos.Plan=st.QuickNameById(key,t.Pos.PlanId)??"";
                    else if(!String.IsNullOrEmpty(t.Pos.Plan)){
                        t.Pos.PlanId=st.QuickId(key,t.Pos.Plan);
                        if(!String.IsNullOrEmpty(t.Pos.PlanId))t.Pos.Plan=st.QuickNameById(key,t.Pos.PlanId)??"";
                    }
                    int index=Array.IndexOf(next,t.Pos.Plan);
                    t.Choices.SelectedIndex=next.Length==0||t.Pos.Plan==null?0:index;
                    if(index<0&&t.Pos.Plan!=null&&next.Length>0)Say(t.D.Name+"   •   Uložený postup sa zmenil. Vyber ho znova.");
                    t.InFill=false;
                }
                t.Choices.IsEnabled=!busy&&t.Options.Length!=0;
                t.Start.Content=busy?"■":t.Options.Length==0?"＋":"▶";
                t.Start.ToolTip=busy?"Zastaviť tento postup":t.Options.Length==0?"Vytvoriť postup":"Spustiť uložený postup";
                t.Start.IsEnabled=busy||t.Options.Length==0||online&&t.Choices.SelectedIndex>=0;
                if(!t.Pos.Hidden&&t.Selected.IsChecked==true){
                    n++;valid&=online&&!busy&&t.Options.Length>0&&t.Choices.SelectedIndex>=0;
                }
            }
            if(m.group.Checked&&(n<2||tiles.Values.Any(t=>t.Selected.IsChecked==true&&!t.Pos.Hidden&&(!t.P.ready||!sharedInstagramBusy&&m.IsTaken(t.P)))))m.group.Checked=false;
            UpdateInstagramTools();
            if(!checking){sync.IsChecked=m.group.Checked;sync.IsEnabled=n>=2;}
            run.Content="▶   Spustiť vybrané  ("+n+")";run.IsEnabled=n>0&&valid;
            run.ToolTip="Na každom iPhone najprv preniesť jeho prílohy, potom spustiť vybraný postup.";ToolTipService.SetShowOnDisabled(run,true);
            info.Text=ready+" / "+tiles.Count+"   pripojené";
            info.Foreground=ready>0?green:muted;
        }
        void Settings(){
            var popup=new Window{Owner=this,Title="Nastavenia · iBridge",Background=night,Foreground=white,Width=570,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
            var panel=new StackPanel{Margin=new Thickness(25)};
            popup.Content=panel;
            panel.Children.Add(T("Obraz a spoločné gestá",21,white,true));
            var fast=new W.CheckBox{Content="Rýchly prenos obrazu  ·  16 bitov",IsChecked=layout.Fast,Margin=new Thickness(0,20,0,10)};
            var pwd=new PasswordBox{Password=m.password.Text,MaxLength=8,Width=200};
            panel.Children.Add(Row(Btn("Advanced Touch",()=>TouchSettings(popup),"Ghost"),Btn("Reels · Odstup posunov",DelayDialog,"Ghost")));panel.Children.Add(fast);panel.Children.Add(Row(T("Heslo VNC  ·  len počas relácie",13,muted),pwd));
            var receive=new W.CheckBox{Content="Kopírovať text z iPhonov do schránky Windows",IsChecked=layout.ReceiveText,Margin=new Thickness(0,12,0,0)};
            panel.Children.Add(receive);
            var calibrated=new W.CheckBox{Content="Prispôsobiť hornú a spodnú lištu pri ovládaní na výšku",IsChecked=m.calibrated,Margin=new Thickness(0,22,0,12)};
            panel.Children.Add(calibrated);
            var prompt=T("Hodnoty sú odhady pre každý model v percentách výšky displeja. Pri odlišnom rozložení obrazoviek vypni spoločné gestá.",13,muted);
            prompt.TextWrapping=TextWrapping.Wrap;panel.Children.Add(prompt);
            var rows=new Dictionary<Tile,Slider[]>();
            foreach(var t in tiles.Values){
                var a=m.GetInsets(t.D.Id);var pair=new Slider[2];rows.Add(t,pair);
                var g=GridOf("30,30","130,*,*");g.Margin=new Thickness(0,12,0,0);
                At(g,T(t.D.Name,14,white,true));panel.Children.Add(g);
                for(int i=0;i<2;i++){
                    var slider=pair[i]=new Slider{Minimum=0,Maximum=40,Value=a[i]*100,TickFrequency=.5,Margin=new Thickness(0,0,15,0),VerticalAlignment=VerticalAlignment.Center};
                    string label=i==0?"Horná":"Spodná";var value=T("",12,purple);
                    Action paint=()=>value.Text=label+"   "+slider.Value.ToString("0.0")+" %";
                    slider.ValueChanged+=(s,e)=>paint();paint();At(g,value,0,1+i);At(g,slider,1,1+i);
                }
            }
            var apply=Btn("Uložiť",()=>{
                if(m.studio!=null&&m.studio.Busy){System.Windows.MessageBox.Show(popup,"Počkaj na dokončenie úlohy.");return;}
                m.CancelTouches();
                bool reconnect=layout.Fast!=fast.IsChecked.Value||m.password.Text!=pwd.Password;
                m.password.Text=pwd.Password;layout.Fast=m.speed.Checked=fast.IsChecked.Value;
                layout.ReceiveText=m.receiveText=receive.IsChecked==true;
                layout.Calibrated=m.calibrated=calibrated.IsChecked.Value;
                foreach(var pair in rows){
                    var t=pair.Key;var a=pair.Value;
                    m.SetInsets(t.D.Id,t.Pos.Upper=a[0].Value/100,t.Pos.Lower=a[1].Value/100);
                }
                Save();popup.Close();
                if(reconnect)foreach(var t in tiles.Values)Connect(t);
                Say("Nastavenia uložené.");
            },"Primary");
            var buttons=Row(Btn("Predvolené lišty",()=>{foreach(var pair in rows){var d=DefaultInsets(pair.Key.D.Model);for(int i=0;i<2;i++)pair.Value[i].Value=d[i]*100;}}),Btn("Zrušiť",()=>popup.Close(),"Ghost"),apply);
            buttons.Margin=new Thickness(0,20,0,0);panel.Children.Add(buttons);usb.Stop();
            try{popup.ShowDialog();}finally{if(!closing&&!mock&&!live)usb.Start();}
        }
    }
}


