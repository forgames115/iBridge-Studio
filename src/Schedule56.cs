using System;
using System.IO;
using System.Linq;
using System.Windows;
using W=System.Windows.Controls;
using System.Globalization;
partial class MultiBridge {
    partial class Chain {
        static readonly Random scheduling=new Random();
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
        internal Plan ScheduleFor(string key,DateTime first,int spread,bool repeat,bool arm,bool chime,string[] files=null,MovieOptions[] options=null){
            CheckLibrary();
            if(Busy||executing||hub.InUse(identity))throw new IOException("Najprv dokonči alebo zastav postup.");
            var old=plans.FirstOrDefault(x=>x.Id==key);
            if(old==null)throw new IOException("Postup už neexistuje.");
            var p=CopyPlan(old);
            if(arm){
                if(options!=null){
                    var steps=p.Steps.Where(x=>x.Movie!=null).ToArray();
                    if(steps.Length!=options.Length)throw new IOException("Postup sa zmenil. Otvor ho znova.");
                    for(int i=0;i<steps.Length;i++){options[i].Validate();steps[i].Movie=options[i].Copy();}
                }
                Validate(p);CheckMovieDevice(p);
                if(first<=DateTime.Now)throw new IOException("Vyber budúci dátum a čas.");
                if(first.Year>9997)throw new IOException("Vyber skorší rok.");
                SetOccurrence(p,first,spread);
                p.Daily=repeat;p.Chime=chime;p.ScheduledFiles=CheckScheduledFiles(files??new string[0]);
                CheckOverlap(p);
            }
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
            return !Claim(p,first.AddSeconds(-1))&&Claim(p,first)&&!p.Armed;
        }
    }
    partial class Wall {
        sealed partial class LibraryView {
            int scheduleRevision;
            internal static string ScheduleLabel(Chain.Plan p){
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
                var options=current.Steps.Where(x=>x.Movie!=null).Select(x=>x.Movie.Copy()).ToArray();
                var at=Chain.ScheduleAnchor(current);
                if(!current.Armed||at<=DateTime.Now)at=DateTime.Now.AddMinutes(10);
                var win=new Window{Owner=View,Title="Plánovanie",Width=520,Height=Math.Min(565+options.Length*165,SystemParameters.WorkArea.Height*.94),ResizeMode=ResizeMode.NoResize,
                    Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=View.FontFamily,FontSize=13};
                var pane=new W.StackPanel{Margin=new Thickness(22,16,22,12)};win.Content=new W.ScrollViewer{Content=pane,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto};
                var caption=T(chain.meta.Name+"   ·   "+current.Name,17,white,true);caption.ToolTip=caption.Text;pane.Children.Add(caption);
                var status=T(current.Armed?"Ďalší štart   "+ScheduleLabel(current):"Časovač je vypnutý",13,current.Armed?green:muted,true);
                status.Margin=new Thickness(0,6,0,14);pane.Children.Add(status);
                var inputs=GridOf("24,40","1.6*,10,1*,10,1.3*");
                var date=Field(10);date.Text=at.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);
                var time=Field(5);time.Text=at.ToString("HH:mm");
                var extra=Field(3);extra.Text=current.RandomMinutes.ToString();
                At(inputs,T("Dátum",12,muted));At(inputs,T("Čas",12,muted),0,2);At(inputs,T("Náhodne + min",12,muted),0,4);
                At(inputs,date,1);At(inputs,time,1,2);At(inputs,extra,1,4);pane.Children.Add(inputs);
                Action<int> preset=h=>{
                    var when=DateTime.Today.AddHours(h).AddMinutes(30);
                    if(when<=DateTime.Now)when=when.AddDays(1);
                    date.Text=when.ToString("dd.MM.yyyy",CultureInfo.InvariantCulture);time.Text=when.ToString("HH:mm");
                };
                var day=new W.CheckBox{Content="Každý deň",IsChecked=current.Daily,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(18,0,0,0)};
                var picks=Row(wall.Btn("09:30",()=>preset(9)),wall.Btn("21:30",()=>preset(21)),day);
                picks.Margin=new Thickness(0,10,0,10);pane.Children.Add(picks);
                var chime=new W.CheckBox{Content="Zvuk Windows pri štarte",IsChecked=current.Chime,Margin=new Thickness(0,0,0,10)};pane.Children.Add(chime);var files=current.ScheduledFiles??new string[0];
                var fileCount=T("",12,green);fileCount.VerticalAlignment=VerticalAlignment.Center;
                Action showFiles=()=>{fileCount.Text="Súbory   "+files.Length;fileCount.ToolTip=String.Join(Environment.NewLine,files);};
                var add=wall.Btn("+  Vybrať médiá",()=>{var chosen=Chain.PickScheduledFiles();if(chosen!=null){files=chosen;showFiles();}});
                var remove=wall.Btn("Odobrať",()=>{files=new string[0];showFiles();},"Ghost");
                showFiles();pane.Children.Add(Row(add,remove,fileCount));
                var mediaNote=T("Súbory nechaj na pôvodnom mieste. Pri dennom opakovaní sa odošlú každý deň pred prvým krokom.",12,muted);
                mediaNote.Margin=new Thickness(0,6,0,10);mediaNote.TextWrapping=TextWrapping.Wrap;pane.Children.Add(mediaNote);
                for(int i=0;i<options.Length;i++){
                    var movie=GridOf("24,Auto","0,*,0");
                    At(movie,T("Sledovanie Reels · nastavenia uloženého postupu "+(options.Length>1?(i+1).ToString():""),13,purple,true),0,1);
                    MovieFields(movie,options[i],()=>{});
                    pane.Children.Add(movie);
                }
                var help=T("0 = presný čas. Pri +30 min sa štart vyberie medzi zadaným časom a časom o 30 minút neskôr. Každý deň sa vyberá znova.",13,muted);
                help.TextWrapping=TextWrapping.Wrap;pane.Children.Add(help);
                var hint=T("Nechaj iBridge otvorený, PC zapnutý a iPhone pripojený a odomknutý. Použije sa čas Windows. Zvuk videa zostáva na iPhone.",12,white);
                hint.Margin=new Thickness(0,10,0,0);hint.TextWrapping=TextWrapping.Wrap;pane.Children.Add(hint);
                var warn=T("",12,orange);warn.TextWrapping=TextWrapping.Wrap;warn.Height=48;warn.Margin=new Thickness(0,7,0,0);pane.Children.Add(warn);
                Chain.Plan result=null;
                Action<bool> apply=arm=>{
                    try{
                        DateTime first=DateTime.MinValue;int spread=0;
                        if(arm&&(!DateTime.TryParseExact(date.Text.Trim()+" "+time.Text.Trim(),"dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out first)||!int.TryParse(extra.Text,out spread)))
                            throw new IOException("Zadaj dátum dd.MM.rrrr, čas HH:mm a počet minút.");
                        result=chain.ScheduleFor(current.Id,first,spread,day.IsChecked==true,arm,chime.IsChecked==true,files,options);
                        win.DialogResult=true;
                    }catch(Exception e){warn.Text=e.Message;}
                };
                var clear=wall.Btn("Zrušiť čas",()=>apply(false),"Danger");clear.IsEnabled=current.Armed;
                var dismiss=wall.Btn("Zavrieť",()=>win.DialogResult=false,"Ghost");dismiss.IsCancel=true;
                var save=wall.Btn("Naplánovať",()=>apply(true),"Primary");save.IsDefault=true;
                var actions=Row(clear,dismiss,save);actions.HorizontalAlignment=HorizontalAlignment.Right;pane.Children.Add(actions);
                return win.ShowDialog()==true?result:null;
            }
        }
    }
}




