using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows;
using W=System.Windows.Controls;

partial class MultiBridge {
    public sealed class IgDashAccount {
        public string Username="",Device="",Seen="";
        public List<IgDashDay> Days=new List<IgDashDay>();
    }
    public sealed class IgDashDay {
        public string Date="",Time="",Metric="";
        public long Value;
        public bool Approx;
    }
    internal sealed class IgProfileReading {
        public string Username="",Metric="";
        public long? Value;
        public bool Approx;
    }
    static string IgDashPath {get{return Path.Combine(V5Root,"ig-dashboard.json");}}
    static readonly object IgDashLock=new object();
    static string CleanIgName(string text){
        text=(text??"").Trim().TrimStart('@');
        return Regex.IsMatch(text,@"^[A-Za-z0-9._]{1,30}$")?text.ToLowerInvariant():null;
    }
    static string IgProfileUrl(string user){
        var name=CleanIgName(user);
        if(name==null)throw new IOException("Neplatny Instagram username.");
        return "https://www.instagram.com/"+name+"/";
    }
    static string FoldIg(string text){
        var b=new StringBuilder();
        foreach(char c in (text??"").Normalize(NormalizationForm.FormD))
            if(CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)b.Append(Char.ToLowerInvariant(c));
        return Regex.Replace(b.ToString(),@"\s+"," ").Trim();
    }
    static bool TryIgCount(string count,string scale,out long value,out bool approximate){
        value=0;approximate=!String.IsNullOrEmpty(scale);
        count=Regex.Replace(count??"",@"\s+","");
        if(approximate){
            decimal n; if(!Decimal.TryParse(count.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n))return false;
            decimal factor=scale=="m"||scale=="mil"||scale=="milion" ?1000000m:1000m;
            n*=factor;if(n<0||n>1000000000000m)return false;value=(long)Math.Round(n);return true;
        }
        if(!Regex.IsMatch(count,@"^\d+$|^\d{1,3}([.,]\d{3})+$"))return false;
        return Int64.TryParse(count.Replace(".","").Replace(",",""),out value)&&value>=0&&value<=1000000000000L;
    }
    static IgProfileReading ParseIgMetric(string content){
        var result=new IgProfileReading();string text=FoldIg(content);
        if(!Regex.IsMatch(text,@"(?:last|past|posledn\w*)\s+30\s+(?:days|dni)|30\s+(?:days|dni)\s*(?:ago)?"))return result;
        var matches=Regex.Matches(text,@"(?<![\d.,])(?<n>\d+(?:(?:[.,]\d+)|(?: \d{3}))*)\s*(?<s>tis|milion|mil|k|m)?\.?\s*(?<kind>accounts reached|reached accounts|reach|dosah(?:nut\w*)?(?: uct\w*)?|oslov\w* uct\w*|views|zobrazen\w*|pozreti\w*)(?![a-z])");
        if(matches.Count!=1)return result;
        var m=matches[0];long value;bool approx;
        if(!TryIgCount(m.Groups["n"].Value,m.Groups["s"].Value,out value,out approx))return result;
        var kind=m.Groups["kind"].Value;
        result.Metric=kind=="views"||kind.StartsWith("zobrazen")||kind.StartsWith("pozreti")?"Views":"Reach";
        result.Value=value;result.Approx=approx;return result;
    }
    static IgDashAccount[] ReadIgDash(){lock(IgDashLock)return ReadSourceJson(IgDashPath,new IgDashAccount[0]);}
    static void UpsertIgDash(List<IgDashAccount> all,string username,string device,IgProfileReading reading,DateTime now){
        string name=CleanIgName(username);if(name==null)throw new IOException("Neplatny Instagram username.");
        var account=all.FirstOrDefault(a=>String.Equals(a.Username,name,StringComparison.OrdinalIgnoreCase));
        if(account==null){account=new IgDashAccount{Username=name};all.Add(account);}
        if(!String.IsNullOrWhiteSpace(device))account.Device=device;
        account.Seen=now.ToString("yyyy-MM-dd HH:mm");
        if(reading==null||!reading.Value.HasValue)return;
        if(reading.Value.Value<0||reading.Value.Value>1000000000000L||reading.Metric!="Views"&&reading.Metric!="Reach")throw new IOException("Neplatna hodnota statistiky.");
        var date=now.ToString("yyyy-MM-dd");
        account.Days.RemoveAll(d=>d.Date==date&&d.Metric==reading.Metric);
        account.Days.Add(new IgDashDay{Date=date,Time=account.Seen,Metric=reading.Metric,Value=reading.Value.Value,Approx=reading.Approx});
    }
    static void SaveIgReading(string name,string device,IgProfileReading reading){
        lock(IgDashLock){
            var all=ReadIgDash().ToList();UpsertIgDash(all,name,device,reading,DateTime.Now);WriteSourceJson(IgDashPath,all.ToArray());
        }
    }
    static double? IgDelta(IgDashDay latest,IEnumerable<IgDashDay> past,int offset){
        DateTime day;
        if(latest==null||!DateTime.TryParseExact(latest.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day))return null;
        var previous=past.FirstOrDefault(d=>d.Metric==latest.Metric&&d.Date==day.AddDays(-offset).ToString("yyyy-MM-dd"));
        if(previous==null||previous.Value==0)return null;
        return ((double)latest.Value-previous.Value)/previous.Value*100;
    }
    static string DeltaText(double? change){return !change.HasValue?"\u2014":change.Value.ToString("+0.0;-0.0;0.0",CultureInfo.CurrentCulture)+" %";}
    partial class Chain {
        internal static IgProfileReading ReadIgProfile(Bitmap b){
            var result=new IgProfileReading();
            if(b==null||!IgFrame(b))return result;
            var scan=Reader.Scan(b);
            string text=FoldIg(String.Join(" ",scan.Lines.Where(l=>l.Words.Any(w=>w.BoundingRect.Y/b.Height<.5)).Select(l=>l.Text)));
            // The profile needs an owner-only control; a public visitor page must not be recorded.
            if(!(text.Contains("edit profile")||text.Contains("upravit profil")))return result;
            var candidates=scan.Lines.SelectMany(l=>l.Words).Where(w=>{
                double x=(w.BoundingRect.X+w.BoundingRect.Width*.5)/b.Width;
                double y=(w.BoundingRect.Y+w.BoundingRect.Height*.5)/b.Height;
                return y>=.034&&y<=.13&&x>=.13&&x<=.76;
            }).Select(w=>CleanIgName(w.Text)).Where(s=>s!=null&&s.Length>=2&&!Regex.IsMatch(s,@"^\d+$")&&s!="instagram"&&s!="profile").Distinct().ToArray();
            if(candidates.Length!=1)return result;
            result.Username=candidates[0];
            // Only the professional panel line and its following two lines, never grid captions.
            var lines=scan.Lines.Select(l=>l.Text).ToArray();
            for(int i=0;i<lines.Length;i++){
                string l=FoldIg(lines[i]);
                if(!l.Contains("professional dashboard")&&!l.Contains("profesionalny panel")&&!l.Contains("vas panel"))continue;
                result=ParseIgMetric(String.Join(" ",lines.Skip(i).Take(3)));
                result.Username=candidates[0];return result;
            }
            return result;
        }
        async Task RecordOpenedIgProfile(){
            try{
                await Identity();IgProfileReading a,b;
                using(var bitmap=await Fresh(phone,stop.Token))a=await Task.Run(()=>ReadIgProfile(bitmap));
                await Delay(250);Check();
                using(var bitmap=await Fresh(phone,stop.Token))b=await Task.Run(()=>ReadIgProfile(bitmap));
                Check();
                if(String.IsNullOrEmpty(a.Username)||a.Username!=b.Username){Note("Profil otvoreny. IG Dashboard: username neovereny.");return;}
                if(a.Value!=b.Value||a.Metric!=b.Metric||a.Approx!=b.Approx)b.Value=null;
                SaveIgReading(b.Username,meta.Name,b);
                Note("IG Dashboard: @"+b.Username+(b.Value.HasValue?" - udaj ulozeny":" - statistika neoverena"));
            }catch(OperationCanceledException){throw;}
            catch(Exception e){Note("IG Dashboard: "+e.Message);}
        }
        internal Task ReadOpenedIgProfile(){if(hub.running||hub.sending||Busy)throw new IOException("Najprv dokonci postup.");return Work(async()=>{await RecordOpenedIgProfile();});}
        static void IgDashboardTests(){
            var a=ParseIgMetric("Vas panel 12,5 tis. zobrazeni za poslednych 30 dni.");
            if(a.Value!=12500||a.Metric!="Views"||!a.Approx)throw new Exception("IG abbreviated views");
            var b=ParseIgMetric("Professional dashboard 1,234 accounts reached in the last 30 days.");
            if(b.Value!=1234||b.Metric!="Reach"||b.Approx)throw new Exception("IG exact reach");
            if(ParseIgMetric("1,234 views").Value.HasValue||ParseIgMetric("30 days 100 likes").Value.HasValue||CleanIgName("../x")!=null)throw new Exception("IG invalid data");
            var all=new List<IgDashAccount>();var start=new DateTime(2026,12,1,7,0,0);
            UpsertIgDash(all,"@Test.ig","Phone 1",new IgProfileReading{Metric="Reach",Value=100},start);
            UpsertIgDash(all,"TEST.IG","Phone 2",new IgProfileReading{Metric="Reach",Value=125},start.AddDays(1));
            UpsertIgDash(all,"test.ig","Phone 2",new IgProfileReading{Metric="Reach",Value=150},start.AddDays(1));
            UpsertIgDash(all,"other","Phone 1",null,start);
            if(all.Count!=2||all[0].Days.Count!=2||IgDelta(all[0].Days.Last(),all[0].Days,1)!=50||IgDelta(all[0].Days.Last(),all[0].Days,7)!=null||IgProfileUrl("@Test.ig")!="https://www.instagram.com/test.ig/")throw new Exception("IG daily history");
            var roundtrip=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<IgDashAccount[]>(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(all));
            if(roundtrip[0].Days.Count!=2||roundtrip[0].Days.Last().Value!=150)throw new Exception("IG persistence");
        }
    }
    partial class Wall {
        void OpenIgDashboard(){
            var win=new Window{Owner=this,Title="iBridge Studio - IG Dashboard",Width=Math.Min(1180,SystemParameters.WorkArea.Width),Height=Math.Min(760,SystemParameters.WorkArea.Height),Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("50,Auto,Auto,*,42","*");root.Margin=new Thickness(20,12,20,12);win.Content=root;
            At(root,T("IG Dashboard",24,white,true));
            var help=T("Vlastne profily | tlacidlo Profil ulozi rozpoznany username a 30-dnovy udaj. Percenta porovnavaju rovnaky typ 30-dnovej statistiky, nie denny dosah. ~ znamena zaokruhleny udaj.",12,muted);help.TextWrapping=TextWrapping.Wrap;At(root,help,1);
            var body=new W.StackPanel{Margin=new Thickness(0,8,0,0)};
            At(root,new W.ScrollViewer{Content=body,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=W.ScrollBarVisibility.Auto},3);
            var status=T("",12,muted);At(root,status,4);
            var find=LibraryView.Field(80);find.Width=180;
            var sort=new W.ComboBox{Width=150,ItemsSource=new[]{"Username","Najnovsie","Najvyssia hodnota"},SelectedIndex=0,Margin=new Thickness(5,0,5,0)};
            Action redraw=()=>{
                try{
                    body.Children.Clear();var all=ReadIgDash();string query=find.Text.Trim().TrimStart('@');
                    var list=all.Where(r=>r.Username.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||r.Device.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
                    if(sort.SelectedIndex==1)list=list.OrderByDescending(r=>r.Seen);
                    else if(sort.SelectedIndex==2)list=list.OrderByDescending(r=>r.Days.Count==0?-1:r.Days.OrderByDescending(d=>d.Time).First().Value);
                    else list=list.OrderBy(r=>r.Username);
                    var head=GridOf("30","170,110,110,100,100,90,90,145,Auto");
                    string[] labels={"Username","iPhone","Metrika","30 dni","1 den","7 dni","30 dni","Merane","Profil"};
                    for(int i=0;i<labels.Length;i++)At(head,T(labels[i],12,muted,true),0,i);
                    body.Children.Add(head);
                    foreach(var a in list){
                        var metrics=a.Days.GroupBy(d=>d.Metric).Select(g=>g.OrderByDescending(d=>d.Date).ThenByDescending(d=>d.Time).First()).ToList();
                        if(metrics.Count==0)metrics.Add(null);
                        foreach(var d in metrics){
                            var row=GridOf("44","170,110,110,100,100,90,90,145,Auto");
                            At(row,T("@"+a.Username,12,white,true));At(row,T(a.Device,12,muted),0,1);
                            At(row,T(d==null?"-":d.Metric=="Views"?"Zobrazenia":"Dosah",12,muted),0,2);
                            At(row,T(d==null?"-":(d.Approx?"~":"")+d.Value.ToString("N0"),13,white,true),0,3);
                            for(int i=0;i<3;i++){var change=IgDelta(d,a.Days,new[]{1,7,30}[i]);At(row,T(DeltaText(change),12,change.HasValue?(change.Value>=0?green:Ink("#F87171")):muted,true),0,4+i);}
                            At(row,T(d==null?"Neoverene":d.Time,11,muted),0,7);
                            string u=a.Username;At(row,Row(Btn("Otvoriť IG",()=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(IgProfileUrl(u)){UseShellExecute=true});}catch(Exception e){status.Text=e.Message;}},"Ghost"),Btn("Historia",()=>ShowIgHistory(win,u),"Ghost")),0,8);
                            var card=Box(row,Ink("#1C2031"),8,4);card.Margin=new Thickness(0,0,0,4);body.Children.Add(card);
                        }
                    }
                    status.Text=all.Length+" uctov | chybajuce alebo nulove porovnanie: \u2014";
                }catch(Exception e){status.Text=e.Message;}
            };
            var phones=tiles.Values.OrderBy(t=>t.D.Name).ToArray();var pick=new W.ComboBox{Width=135,ItemsSource=phones.Select(t=>t.D.Name+" / USB "+t.D.Id).ToArray(),SelectedIndex=phones.Length>0?0:-1};
            var toolbar=Row(T("Hladat:",12,muted),find,sort,Btn("Obnovit",()=>redraw(),"Ghost"),Btn("Pridat / zapisat",()=>{EditIgReading(win);redraw();},"Primary"),pick,Btn("Nacitat otvoreny profil",async()=>{try{int i=pick.SelectedIndex;if(i<0||i>=phones.Length||!CanUseInstagram(phones[i]))throw new IOException("Vyber dostupny iPhone s otvorenym vlastnym profilom.");await m.Studio().EditorFor(phones[i].D.Identity).ReadOpenedIgProfile();redraw();}catch(Exception e){status.Text=e.Message;}},"Ghost"));
            At(root,toolbar,2);
            find.TextChanged+=(a,b)=>redraw();sort.SelectionChanged+=(a,b)=>redraw();
            var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
            timer.Tick+=(a,b)=>redraw();win.Closed+=(a,b)=>timer.Stop();redraw();timer.Start();win.ShowDialog();
        }
        void ShowIgHistory(Window parent,string user){
            var w=new Window{Owner=parent,Title="IG Dashboard - @"+user,Width=630,Height=550,Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var body=new W.StackPanel{Margin=new Thickness(16)};
            w.Content=new W.ScrollViewer{Content=body,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto};
            body.Children.Add(T("Historia 30-dnovych merani",18,white,true));
            var account=ReadIgDash().FirstOrDefault(a=>a.Username==user);
            if(account==null||account.Days.Count==0)body.Children.Add(T("Zatial ziadne merania.",13,muted));
            else foreach(var d in account.Days.OrderByDescending(d=>d.Time)){
                var line=GridOf("35","160,150,*,100");
                At(line,T(d.Time,12,muted));At(line,T(d.Metric=="Views"?"Zobrazenia":"Dosah",12,white),0,1);
                At(line,T((d.Approx?"~":"")+d.Value.ToString("N0"),13,white,true),0,2);
                var change=IgDelta(d,account.Days,1);
                At(line,T(DeltaText(change),12,change.HasValue?(change.Value>=0?green:Ink("#F87171")):muted),0,3);
                body.Children.Add(line);
            }
            w.ShowDialog();
        }
        void EditIgReading(Window parent){
            var w=new Window{Owner=parent,Title="IG Dashboard - zapis",Width=470,Height=335,Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("Auto,40,40,40,Auto,50","135,*");root.Margin=new Thickness(20);w.Content=root;
            var title=T("Rucny zapis vlastneho profilu",16,white,true);W.Grid.SetColumnSpan(title,2);At(root,title);
            var name=LibraryView.Field(31);At(root,T("Username",12,muted),1);At(root,name,1,1);
            var metric=new W.ComboBox{ItemsSource=new[]{"Zobrazenia","Dosah"},SelectedIndex=0};At(root,T("Metrika",12,muted),2);At(root,metric,2,1);
            var count=LibraryView.Field(20);At(root,T("Hodnota (30 dni)",12,muted),3);At(root,count,3,1);
            var note=T("Ak hodnotu nepoznas, nechaj pole prazdne.",12,muted);note.TextWrapping=TextWrapping.Wrap;W.Grid.SetColumnSpan(note,2);At(root,note,4);
            var footer=Row(Btn("Zavriet",()=>w.Close(),"Ghost"),Btn("Ulozit",()=>{
                try{long n=0;if(!String.IsNullOrWhiteSpace(count.Text)&&(!Int64.TryParse(count.Text,out n)||n<0||n>1000000000000L))throw new IOException("Zadaj cele nezaporne cislo.");
                    SaveIgReading(name.Text,"",String.IsNullOrWhiteSpace(count.Text)?null:new IgProfileReading{Value=n,Metric=metric.SelectedIndex==0?"Views":"Reach"});w.Close();}
                catch(Exception e){note.Text=e.Message;}
            },"Primary"));W.Grid.SetColumnSpan(footer,2);At(root,footer,5);
            w.ShowDialog();
        }
    }
}
