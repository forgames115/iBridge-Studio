using System;
using System.IO;
using System.Linq;
using System.Windows;
using W=System.Windows.Controls;
using System.Globalization;
partial class MultiBridge {
    partial class Chain {
        public sealed class ScheduleSlot { public long Anchor,Due; }
        public sealed class ScheduledMediaAssignment { public string Path=""; public int Minute=-1; }
        internal static int MinuteOf(DateTime time){return time.Hour*60+time.Minute;}
        internal static string MinuteLabel(int minute){return (minute/60).ToString("00")+":"+(minute%60).ToString("00");}
        internal static ScheduledMediaAssignment[] CopyAssignments(ScheduledMediaAssignment[] items){
            return (items??new ScheduledMediaAssignment[0]).Where(a=>a!=null).Select(a=>new ScheduledMediaAssignment{Path=a.Path,Minute=a.Minute}).ToArray();
        }
        static ScheduledMediaAssignment[] CheckAssignments(string[] files,DateTime[] times,ScheduledMediaAssignment[] items){
            var cmp=StringComparer.OrdinalIgnoreCase;
            var valid=times.Select(MinuteOf).ToArray();
            if(valid.Distinct().Count()!=valid.Length)throw new IOException("Zadaj rôzne časy.");
            if(items==null||items.Length!=files.Length||items.Any(a=>a==null||String.IsNullOrWhiteSpace(a.Path)||!valid.Contains(a.Minute))||
                items.Select(a=>a.Path).Distinct(cmp).Count()!=items.Length||files.Any(f=>!items.Any(a=>cmp.Equals(a.Path,f))))
                throw new IOException("Priraď každé médium k jednému z naplánovaných časov.");
            return files.Select(f=>new ScheduledMediaAssignment{Path=f,Minute=items.Single(a=>cmp.Equals(a.Path,f)).Minute}).ToArray();
        }
        static readonly Random scheduling=new Random();
        internal static ScheduleSlot[] ActiveSlots(Plan p){
            if(!p.Armed)return new ScheduleSlot[0];
            return p.ScheduleSlots!=null&&p.ScheduleSlots.Length>0?p.ScheduleSlots:
                new[]{new ScheduleSlot{Anchor=ScheduleAnchor(p).Ticks,Due=p.Due}};
        }
        static void SyncSlots(Plan p){
            p.ScheduleSlots=p.ScheduleSlots.OrderBy(s=>s.Due).ToArray();
            if(p.ScheduleSlots.Length==0){p.Armed=false;return;}
            p.BaseDue=p.ScheduleSlots[0].Anchor;p.Due=p.ScheduleSlots[0].Due;
        }
        static void AdvanceSlot(Plan p,DateTime now){
            var slots=p.ScheduleSlots.OrderBy(s=>s.Due).ToList();
            var fired=slots[0];slots.RemoveAt(0);
            if(p.Daily){
                var next=now.Date+new DateTime(fired.Anchor).TimeOfDay;
                if(next<=now)next=next.AddDays(1);
                var temp=new Plan();SetOccurrence(temp,next,p.RandomMinutes);
                slots.Add(new ScheduleSlot{Anchor=temp.BaseDue,Due=temp.Due});
            }
            p.ScheduleSlots=slots.ToArray();SyncSlots(p);
        }
        internal static Plan[] ScheduleVariants(Plan p){
            var slots=p.ScheduleSlots??new ScheduleSlot[0];
            if(slots.Length<=1)return new[]{p};
            return slots.Select(s=>{
                var variant=CopyPlan(p);variant.ScheduleSlots=new ScheduleSlot[0];variant.Due=s.Due;variant.BaseDue=s.Anchor;return variant;
            }).ToArray();
        }
        static void SetOccurrences(Plan p,DateTime[] times,int spread){
            if(times==null||times.Length==0||times.Length>24||times.Distinct().Count()!=times.Length)
                throw new IOException("Zadaj 1 až 24 rôznych časov.");
            p.ScheduleSlots=new ScheduleSlot[0];
            if(times.Length==1){SetOccurrence(p,times[0],spread);return;}
            p.ScheduleSlots=times.Select(t=>{
                var tmp=new Plan();SetOccurrence(tmp,t,spread);return new ScheduleSlot{Anchor=tmp.BaseDue,Due=tmp.Due};
            }).ToArray();
            SyncSlots(p);
            var variants=ScheduleVariants(p);
            for(int i=0;i<variants.Length;i++)for(int j=i+1;j<variants.Length;j++)
                if(Overlap(variants[i],variants[j]))throw new IOException("Časy tohto postupu sa prekrývajú. Vyber väčší odstup.");
        }
        internal static DateTime[] ParseScheduleTimes(string date,string input,bool daily,DateTime now){
            DateTime d;
            if(!DateTime.TryParseExact(date.Trim(),"dd.MM.yyyy",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))
                throw new IOException("Zadaj dátum dd.MM.rrrr.");
            var values=input.Split(new[]{',',';','\n','\r',' '},StringSplitOptions.RemoveEmptyEntries);
            var times=values.Select(value=>{
                DateTime t;
                if(!DateTime.TryParseExact(value.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out t))
                    throw new IOException("Časy zadaj napr. 10:00, 14:00, 20:00.");
                var next=d.Date+t.TimeOfDay;
                if(daily&&next<=now&&d.Date==now.Date)next=next.AddDays(1);
                if(next<=now)throw new IOException("Vyber budúci dátum a čas.");
                return next;
            }).OrderBy(t=>t).ToArray();
            if(times.Length==0||times.Length>24||times.Distinct().Count()!=times.Length)
                throw new IOException("Zadaj 1 až 24 rôznych časov.");
            return times;
        }
        internal static DateTime ScheduleAnchor(Plan p){
            if(p.BaseDue>0&&p.BaseDue<=DateTime.MaxValue.Ticks)return new DateTime(p.BaseDue);
            return new DateTime(p.Due);
        }
        static void SetOccurrence(Plan p,DateTime first,int spread){
            if(spread<0||spread>180||first.TimeOfDay.TotalMinutes+spread>=1440)
                throw new IOException("Zvoľ 0 až 180 minút tak, aby bol koniec ešte v rovnaký deň.");
            p.BaseDue=first.Ticks;p.RandomMinutes=spread;
            p.Due=first.AddMinutes(scheduling.Next(spread+1)).Ticks;
        }
        static void AdvanceDaily(Plan p,DateTime now){
            var first=now.Date+ScheduleAnchor(p).TimeOfDay;
            if(first<=now)first=first.AddDays(1);
            SetOccurrence(p,first,p.RandomMinutes);
        }
        internal Plan ScheduleFor(string key,DateTime first,int spread,bool repeat,bool arm,bool chime,string[] files=null,DateTime[] additional=null,bool consume=false,ScheduledMediaAssignment[] assignments=null,bool? prefixPool=null,string[] variantIds=null){
            CheckLibrary();
            if(Busy||executing||hub.InUse(identity))throw new IOException("Najprv dokonči alebo zastav postup.");
            var old=plans.FirstOrDefault(x=>x.Id==key);
            if(old==null)throw new IOException("Postup už neexistuje.");
            var p=CopyPlan(old);
            if(arm){
                Validate(p);ValidateStorySources(p);CheckMovieDevice(p);if(p.Steps.Any(s=>s.Op==commands[15]||s.Op==commands[16]))throw new IOException("Change Bio / Name: spusti postup rucne.");
                if(p.Steps.Any(s=>IsManualReview(s)&&s.Op!=commands[11]))throw new IOException("Ručné prezeranie feedu/Reels vyžaduje prítomnosť používateľa. Tento postup spusti ručne.");
                if(first<=DateTime.Now)throw new IOException("Vyber budúci dátum a čas.");
                if(first.Year>9997)throw new IOException("Vyber skorší rok.");
                p.Daily=repeat;p.Chime=chime;p.ScheduledFiles=CheckScheduledFiles(files??new string[0]);
                if(!String.IsNullOrEmpty(old.ScheduledInFlight)&&(p.ScheduledFiles.Contains(old.ScheduledInFlight,StringComparer.OrdinalIgnoreCase)||Chain.UsesSourcePool(old)))
                    throw new IOException("Over neprerušený import vo Fotkách a odober neistý súbor zo zoznamu pred naplánovaním.");
                p.ConsumeScheduledFiles=consume;p.ScheduledInFlight="";p.ScheduledMediaResult="";
                var times=new[]{first}.Concat(additional??new DateTime[0]).ToArray();
                if(times.Any(t=>t<=DateTime.Now||t.Year>9997))throw new IOException("Vyber budúce časy.");
                // Calendar drag of a single occurrence retains its media at
                // the new time; normal UI save passes an explicit assignment.
                if(assignments==null&&old.UseSlotMedia){
                    assignments=times.Length==1?p.ScheduledFiles.Select(f=>new ScheduledMediaAssignment{Path=f,Minute=MinuteOf(first)}).ToArray():CopyAssignments(old.MediaAssignments);
                }
                p.VariantPlanIds=(variantIds??old.VariantPlanIds??new string[0]).ToArray();
                p.VariantMaxSeconds=0;
                if(HasPublishingGroup(p)){
                    if(p.ScheduledFiles.Length!=0)throw new IOException("Skupina pouziva Zdroje, odober manualne media.");
                    p.VariantMaxSeconds=EstimatePublishingGroup(p);
                    p.PrefixPool=true;p.ConsumeScheduledFiles=true;p.UseSlotMedia=false;p.MediaAssignments=new ScheduledMediaAssignment[0];
                }else{
                p.PrefixPool=prefixPool??(old.PrefixPool.HasValue?old.PrefixPool:
                    p.ScheduledFiles.Length==0&&!old.UseSlotMedia&&!consume&&SourcePoolAvailable(p)?(bool?)true:null);
                if(UsesSourcePool(p)){
                    if(p.ScheduledFiles.Length!=0)throw new IOException("Zdroje: odober rucne media alebo vypni priecinok.");
                    ValidateSourcePool(p);
                    p.PrefixPool=true;p.ConsumeScheduledFiles=true;p.UseSlotMedia=false;p.MediaAssignments=new ScheduledMediaAssignment[0];
                }else{
                p.UseSlotMedia=assignments!=null&&(p.ScheduledFiles.Length>0||consume);
                p.MediaAssignments=p.UseSlotMedia?CheckAssignments(p.ScheduledFiles,times,assignments):new ScheduledMediaAssignment[0];
                if(p.UseSlotMedia&&HasAutoPost(p)&&!HasMixedMedia(p)&&!repeat&&p.MediaAssignments.GroupBy(a=>a.Minute).Any(g=>g.Count()>1))throw new IOException("Pri jednorazovom Post Reel priraď najviac jedno médium ku každému času. Pre ďalšie videá pridaj ďalšie časy.");
                CheckMixedAssignments(p,times);
                }
                }
                p.ClaimedMinute=-1;
                SetOccurrences(p,times,spread);
                CheckOverlap(p);
            }
            if(!arm)p.ScheduleSlots=new ScheduleSlot[0];
            p.Armed=arm;p.State=arm?"Naplánované":"Čas vypnutý";
            CommitPlan(p,old);ScheduleRevision++;return CopyPlan(p);
        }
        internal int ScheduleRevision;
        static bool ScheduleTests(){
            var first=new DateTime(2026,12,16,9,30,0);
            var p=new Plan{Daily=true,Armed=true};
            for(int i=0;i<100;i++){
                SetOccurrence(p,first,30);
                var actual=new DateTime(p.Due);
                var copy=CopyPlan(p);
                if(copy.BaseDue!=first.Ticks||copy.RandomMinutes!=30||copy.Due!=actual.Ticks||actual<first||actual>first.AddMinutes(30))return false;
                if(!Claim(p,actual)||Claim(p,actual)||ScheduleAnchor(p)!=first.AddDays(1))return false;
                first=first.AddDays(1);
            }
            try{SetOccurrence(p,first.Date.AddHours(23),60);return false;}catch(IOException){}
            p.Daily=false;SetOccurrence(p,first,0);
            if(Claim(p,first.AddSeconds(-1))||!Claim(p,first)||p.Armed)return false;
            p=new Plan{Name="Multi",Armed=true,Daily=false,Steps={new Step{Op=commands[3],Seconds=1}}};
            var day=new DateTime(2026,12,25);
            var times=new[]{day.AddHours(10),day.AddHours(14),day.AddHours(20)};
            SetOccurrences(p,times,0);
            var clone=CopyPlan(new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Plan>(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(p)));
            if(clone.ScheduleSlots.Length!=3||!Claim(clone,times[0])||clone.Due!=times[1].Ticks||!clone.Armed||Claim(clone,times[0]))return false;
            if(clone.ClaimedMinute!=600)return false;
            if(!Claim(clone,times[1])||clone.ClaimedMinute!=840||clone.Due!=times[2].Ticks||!Claim(clone,times[2])||clone.ClaimedMinute!=1200||clone.Armed)return false;
            p.Daily=true;SetOccurrences(p,times,0);
            if(!Claim(p,times[0])||p.ClaimedMinute!=600||p.Due!=times[1].Ticks||!p.ScheduleSlots.Any(s=>s.Anchor==times[0].AddDays(1).Ticks))return false;
            if(!Claim(p,times[1])||!Claim(p,times[2])||p.Due!=times[0].AddDays(1).Ticks)return false;
            if(ParseScheduleTimes("25.12.2026","10:00, 14:00, 20:00",true,day.AddHours(12)).Length!=3)return false;
            try{SetOccurrences(p,new[]{day.AddHours(10),day.AddHours(10)},0);return false;}catch(IOException){}
            return true;
        }
    }
    partial class Wall {
        sealed partial class LibraryView {
            int scheduleRevision;
            internal static string ScheduleLabel(Chain.Plan p){
                var slots=Chain.ActiveSlots(p);
                if(slots.Length>1)return String.Join(", ",slots.Select(s=>new DateTime(s.Anchor).ToString("HH:mm")).OrderBy(t=>t))+(p.Daily?" · denne":" · raz");
                return new DateTime(p.Due).ToString("dd.MM. HH:mm")+(p.Daily?"  ·  denne":"  ·  raz");
            }
            void ScheduleDialog(){
                if(working||chain.Busy)throw new IOException("Počkaj na dokončenie postupu.");
                if(dirty||original==null){
                    if(MessageBox.Show(View,"Pred plánovaním sa uložia aktuálne kroky. Pokračovať?","Uložiť postup",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
                    Store(false);
                }
                var current=chain.LibraryPlans().Single(x=>x.Id==draft.Id);
                var result=ShowSchedule(wall,View,chain,current);
                if(result!=null){Load(result,true);Note(result.Armed?"Ďalší štart   "+ScheduleLabel(result):"Časovač vypnutý.");}
            }
            internal static Chain.Plan ShowSchedule(Wall wall,Window View,Chain chain,Chain.Plan current){
                bool autoPost=Chain.HasAutoPost(current),mixed=Chain.HasMixedMedia(current);
                var at=Chain.ScheduleAnchor(current);
                if(!current.Armed||at<=DateTime.Now)at=DateTime.Now.AddMinutes(10);
                var win=new Window{Owner=View,Title="Plánovanie",Width=630,Height=Math.Min(705,SystemParameters.WorkArea.Height*.94),ResizeMode=ResizeMode.NoResize,
                    Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=View.FontFamily,FontSize=13};
                var root=GridOf("*,61","*");win.Content=root;
                var pane=new W.StackPanel{Margin=new Thickness(22,16,22,12)};
                At(root,new W.ScrollViewer{Content=pane,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto});
                var caption=T(chain.meta.Name+"   ·   "+current.Name,17,white,true);caption.ToolTip=caption.Text;pane.Children.Add(caption);
                var status=T(current.Armed?"Ďalší štart   "+ScheduleLabel(current):"Časovač je vypnutý",13,current.Armed?green:muted,true);
                status.Margin=new Thickness(0,6,0,14);pane.Children.Add(status);
                var inputs=GridOf("24,40,22,40","1.6*,10,1.3*");
                var date=Field(10);date.Text=at.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);
                var time=Field(180);time.Text=current.Armed&&Chain.ActiveSlots(current).Length>1?String.Join(", ",Chain.ActiveSlots(current).Select(s=>new DateTime(s.Anchor).ToString("HH:mm")).OrderBy(x=>x)):at.ToString("HH:mm");
                var extra=Field(3);extra.Text=current.RandomMinutes.ToString();
                At(inputs,T("Dátum",12,muted));At(inputs,T("Náhodne + min",12,muted),0,2);
                At(inputs,date,1);At(inputs,extra,1,2);
                var timesLabel=T("Časy (napr. 10:00, 14:00, 20:00)",12,muted);At(inputs,timesLabel,2);W.Grid.SetColumnSpan(timesLabel,3);
                At(inputs,time,3);W.Grid.SetColumnSpan(time,3);pane.Children.Add(inputs);
                Action<int> preset=h=>{
                    var when=DateTime.Today.AddHours(h).AddMinutes(30);
                    if(when<=DateTime.Now)when=when.AddDays(1);
                    date.Text=when.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);time.Text=when.ToString("HH:mm");
                };
                var day=new W.CheckBox{Content="Každý deň",IsChecked=current.Daily,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18,0,0,0)};
                var picks=Row(wall.Btn("09:30",()=>preset(9)),wall.Btn("21:30",()=>preset(21)),day);
                picks.Margin=new Thickness(0,10,0,10);pane.Children.Add(picks);
                var chime=new W.CheckBox{Content="Zvuk Windows pri štarte",IsChecked=current.Chime,Margin=new Thickness(0,0,0,10)};pane.Children.Add(chime);var files=current.ScheduledFiles??new string[0];bool consume=current.ConsumeScheduledFiles||files.Length>0;
                var variants=chain.PublishingChoices(current);
                var groupEnabled=new W.CheckBox{Content="N\u00e1hodn\u00e1 skupina publika\u010dn\u00fdch postupov",IsChecked=Chain.HasPublishingGroup(current),IsEnabled=variants.Length>=2||Chain.HasPublishingGroup(current),Margin=new Thickness(0,0,0,5)};
                pane.Children.Add(groupEnabled);
                var groupPanel=new W.StackPanel{Margin=new Thickness(14,0,0,9),Visibility=groupEnabled.IsChecked==true?Visibility.Visible:Visibility.Collapsed};
                var chosenVariants=new System.Collections.Generic.Dictionary<string,W.CheckBox>(StringComparer.OrdinalIgnoreCase);
                foreach(var option in variants){
                    var label=option.Name+"  |  "+(option.Steps.Any(s=>s.Op=="Post reel")?"Reel ":"")+(option.Steps.Any(s=>s.Op=="Post story")?"Story":"")+(Chain.SourcePoolAvailable(option)?"":"  |  chybaju Zdroje");
                    var check=new W.CheckBox{Content=label,IsChecked=(current.VariantPlanIds??new string[0]).Contains(option.Id,StringComparer.OrdinalIgnoreCase),Margin=new Thickness(0,2,0,2)};
                    chosenVariants[option.Id]=check;groupPanel.Children.Add(check);
                }
                var groupHint=T("Pri starte vyberie jeden ozna\u010deny cely postup v rovnakom kontajneri. Potrebne media zoberie z jeho Zdroja.",12,muted);
                groupHint.TextWrapping=TextWrapping.Wrap;groupPanel.Children.Add(groupHint);pane.Children.Add(groupPanel);
                if(variants.Length<2){
                    var insufficient=T("Skupina vyzaduje aspon dva ulozene publikacne postupy v rovnakom kontajneri.",11,muted);
                    insufficient.TextWrapping=TextWrapping.Wrap;pane.Children.Add(insufficient);
                }
                var matched=PlanSource(current.Name);
                bool canPool=Chain.SourcePoolAvailable(current);
                var poolCheck=new W.CheckBox{Content="Automaticky z priecinkov Zdroje",IsChecked=Chain.UsesSourcePool(current),IsEnabled=canPool||Chain.UsesSourcePool(current),Margin=new Thickness(0,0,0,6)};
                pane.Children.Add(poolCheck);
                groupEnabled.Checked+=(sender,args)=>{groupPanel.Visibility=Visibility.Visible;poolCheck.IsChecked=true;poolCheck.IsEnabled=false;};
                groupEnabled.Unchecked+=(sender,args)=>{groupPanel.Visibility=Visibility.Collapsed;poolCheck.IsEnabled=canPool||Chain.UsesSourcePool(current);};
                if(groupEnabled.IsChecked==true){poolCheck.IsChecked=true;poolCheck.IsEnabled=false;}

                var poolLabel=T(matched==null?"Ziadne pravidlo podla nazvu.":("Pravidlo: "+matched.Prefix+
                    (String.IsNullOrWhiteSpace(matched.CaptionFile)?"":" | TXT: "+Path.GetFileName(matched.CaptionFile))+
                    (canPool?" | priecinky pripravene":" | dopln chybajuce priecinky")),12,canPool?green:muted);
                poolLabel.TextWrapping=TextWrapping.Wrap;pane.Children.Add(poolLabel);
                var fileCount=T("",12,green);fileCount.VerticalAlignment=VerticalAlignment.Center;
                var fileRows=new W.StackPanel{Margin=new Thickness(0,5,0,4)};
                var map=new System.Collections.Generic.Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
                foreach(var a in Chain.CopyAssignments(current.MediaAssignments))map[a.Path]=a.Minute;
                Func<int[]> timeChoices=()=>{
                    var tokens=time.Text.Split(new[]{',',';','\n','\r',' '},StringSplitOptions.RemoveEmptyEntries);
                    DateTime parsed;var parsedMinutes=new System.Collections.Generic.List<int>();
                    foreach(var token in tokens){
                        if(!DateTime.TryParseExact(token.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))return new int[0];
                        parsedMinutes.Add(Chain.MinuteOf(parsed));
                    }
                    return parsedMinutes.Distinct().OrderBy(x=>x).ToArray();
                };
                Action showFiles=null;
                showFiles=()=>{
                    fileCount.Text="Súbory   "+files.Length;fileCount.ToolTip=String.Join(Environment.NewLine,files);
                    fileRows.Children.Clear();
                    int[] available=timeChoices();
                    if(files.Length==0)return;
                    var title=T("Priradenie médií ku konkrétnym časom",12,purple,true);title.Margin=new Thickness(0,5,0,5);fileRows.Children.Add(title);
                    for(int i=0;i<files.Length;i++){
                        string path=files[i];int selected;
                        if(!map.TryGetValue(path,out selected)){
                            // A visible initial suggestion, which can be changed
                            // before saving. Existing assignments are never silently moved.
                            int ordinal=mixed?files.Take(i).Count(f=>Chain.MediaRole(f)==Chain.MediaRole(path)):i;
                            selected=available.Length>0?available[ordinal%available.Length]:-1;map[path]=selected;
                        }
                        var row=GridOf("35","*,10,120,5,28");
                        var name=T((mixed?Chain.MediaRole(path).ToUpperInvariant()+"  |  ":"")+Path.GetFileName(path),12,white);name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=path;name.VerticalAlignment=VerticalAlignment.Center;
                        At(row,name);
                        var choices=new[]{-1}.Concat(available).ToArray();
                        var picker=new W.ComboBox{ItemsSource=choices.Select(t=>t<0?"Vyber čas":Chain.MinuteLabel(t)).ToArray(),VerticalAlignment=VerticalAlignment.Center};
                        picker.SelectedIndex=Array.IndexOf(choices,selected);if(picker.SelectedIndex<0)picker.SelectedIndex=0;
                        picker.SelectionChanged+=(sender,args)=>{if(picker.SelectedIndex>=0)map[path]=choices[picker.SelectedIndex];};
                        At(row,picker,0,2);
                        At(row,wall.Btn("×",()=>{files=files.Where(f=>!String.Equals(f,path,StringComparison.OrdinalIgnoreCase)).ToArray();map.Remove(path);if(files.Length==0)consume=false;showFiles();},"Ghost","Odobrať iba toto médium"),0,4);
                        fileRows.Children.Add(row);
                    }
                };
                time.TextChanged+=(sender,args)=>showFiles();
                var add=wall.Btn("+  Vybrať médiá",()=>{poolCheck.IsChecked=false;var chosen=Chain.PickScheduledFiles();if(chosen!=null){files=files.Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();consume=true;showFiles();}});
                var remove=wall.Btn("Odobrať",()=>{files=new string[0];map.Clear();consume=false;showFiles();},"Ghost");
                showFiles();
                W.StackPanel manualActions;
                if(mixed){
                    var reelAdd=wall.Btn("+ Reel video",()=>{poolCheck.IsChecked=false;var chosen=Chain.PickScheduledFiles("Reel");if(chosen!=null){files=files.Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();consume=true;showFiles();}});
                    var storyAdd=wall.Btn("+ Story fotka",()=>{poolCheck.IsChecked=false;var chosen=Chain.PickScheduledFiles("Story");if(chosen!=null){files=files.Concat(chosen).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();consume=true;showFiles();}});
                    manualActions=Row(reelAdd,storyAdd,remove,fileCount);
                }else manualActions=Row(add,remove,fileCount);
                pane.Children.Add(manualActions);
                pane.Children.Add(fileRows);
                var mediaNote=T("",12,muted);
                mediaNote.Margin=new Thickness(0,6,0,10);mediaNote.TextWrapping=TextWrapping.Wrap;pane.Children.Add(mediaNote);
                Action poolMode=()=>{
                    bool automatic=poolCheck.IsChecked==true;
                    manualActions.Visibility=automatic&&files.Length==0?Visibility.Collapsed:Visibility.Visible;
                    fileRows.Visibility=automatic&&files.Length==0?Visibility.Collapsed:Visibility.Visible;
                    mediaNote.Text=automatic?
                        (files.Length>0?"Odober rucne priradene media alebo vypni automaticke Zdroje.":"Subory vyberie podla prefixu az pri starte; nemusia byt priradene k casom. Po potvrdenom importe idu do Kosa."):
                        ("Po potvrdenom importe sa original presunie do Kosa, ak ho nepouziva iny postup. "+
                         (mixed?"Pre kazdy cas prirad 1 video Reel a 1 fotku Story. Media sa prenesu pred prislusnym krokom.":autoPost?"Jedno Reel medium na cas. Bez media sa start preskoci.":"Media sa prenesu iba v zvolenom case."));
                };
                poolCheck.Checked+=(sender,args)=>poolMode();poolCheck.Unchecked+=(sender,args)=>poolMode();poolMode();
                var source=T("Reels: použijú sa nastavenia z Editora postupov. Tu sa nemenia.",12,purple,true);
                source.TextWrapping=TextWrapping.Wrap;source.Margin=new Thickness(0,0,0,10);pane.Children.Add(source);
                if(!String.IsNullOrEmpty(current.ScheduledInFlight)){
                    var uncertain=T("Neistý import: "+Path.GetFileName(current.ScheduledInFlight)+" — over Fotky a odober ho z výberu.",12,orange);
                    uncertain.TextWrapping=TextWrapping.Wrap;pane.Children.Add(uncertain);
                }
                var help=T("0 = presný čas. Pri +30 min sa štart vyberie medzi zadaným časom a časom o 30 minút neskôr. Každý deň sa vyberá znova.",13,muted);
                help.TextWrapping=TextWrapping.Wrap;pane.Children.Add(help);
                var hint=T("Nechaj iBridge otvorený, PC zapnutý a iPhone pripojený a odomknutý. Použije sa čas Windows. Zvuk videa zostáva na iPhone.",12,white);
                hint.Margin=new Thickness(0,10,0,0);hint.TextWrapping=TextWrapping.Wrap;pane.Children.Add(hint);
                var warn=T("",12,orange);warn.TextWrapping=TextWrapping.Wrap;warn.MinHeight=22;warn.Margin=new Thickness(0,7,0,0);pane.Children.Add(warn);
                Chain.Plan result=null;
                Action<bool> apply=arm=>{
                    try{
                        DateTime[] times=arm?Chain.ParseScheduleTimes(date.Text,time.Text,day.IsChecked==true,DateTime.Now):new[]{DateTime.MinValue};
                        int spread=0;
                        if(arm&&!int.TryParse(extra.Text,out spread))throw new IOException("Zadaj počet minút.");
                        var assigned=files.Select(f=>new Chain.ScheduledMediaAssignment{Path=f,Minute=map.ContainsKey(f)?map[f]:-1}).ToArray();
                        if(arm&&groupEnabled.IsChecked==true&&chosenVariants.Count(kv=>kv.Value.IsChecked==true)<2)throw new IOException("Vyber aspon dva varianty.");
                        result=chain.ScheduleFor(current.Id,times[0],spread,day.IsChecked==true,arm,chime.IsChecked==true,files,times.Skip(1).ToArray(),consume,assigned,poolCheck.IsChecked==true,groupEnabled.IsChecked==true?chosenVariants.Where(kv=>kv.Value.IsChecked==true).Select(kv=>kv.Key).ToArray():new string[0]);
                        win.DialogResult=true;
                    }catch(Exception e){warn.Text=e.Message;}
                };
                var clear=wall.Btn("Zrušiť čas",()=>apply(false),"Danger");clear.IsEnabled=current.Armed;
                var dismiss=wall.Btn("Zavrieť",()=>win.DialogResult=false,"Ghost");dismiss.IsCancel=true;
                var save=wall.Btn("Naplánovať",()=>apply(true),"Primary");save.IsDefault=true;
                var actions=Row(clear,dismiss,save);actions.HorizontalAlignment=HorizontalAlignment.Right;actions.Margin=new Thickness(12,6,22,8);At(root,actions,1);
                return win.ShowDialog()==true?result:null;
            }
        }
    }
}




