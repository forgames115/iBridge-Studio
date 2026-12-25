using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using W=System.Windows.Controls;
using System.Windows.Input;

partial class MultiBridge {
    partial class Chain {
        internal static readonly string[] Conditions={"Vždy","Ak je otvorená plocha","Ak je otvorený Doritos","Ak vidím lištu Instagramu","Ak je otvorená karta Reels","Ak je pracovný deň","Ak je víkend"};
        async Task<bool> Matches(int condition){
            if(condition==0)return true;
            if(condition==5||condition==6){
                var day=DateTime.Now.DayOfWeek;
                bool weekend=day==DayOfWeek.Saturday||day==DayOfWeek.Sunday;
                return condition==6?weekend:!weekend;
            }
            await Identity();Check();
            if(condition==1||condition==2){
                var page=await ReadPage();Check();
                return condition==1?HomePage(page):page.Doritos;
            }
            using(var screen=await Fresh(phone)){
                Check();return InstagramMouseBar(screen)&&(condition==3||condition==4&&ReelsBar(screen));
            }
        }
        static double EstimatedSeconds(Plan p){
            double sec=Chain.UsesSourcePool(p)?(p.Steps.Count(s=>s.Op==commands[10]||s.Op==commands[11])*30d):(p.UseSlotMedia?CopyAssignments(p.MediaAssignments).GroupBy(a=>a.Minute).Select(g=>g.Count()).DefaultIfEmpty(0).Max():(p.ScheduledFiles??new string[0]).Length)*15d;
            for(int i=0;i<p.Steps.Count;i++){
                var step=p.Steps[i];
                sec+=step.Movie!=null?step.Movie.Minutes*60d:step.Op==commands[3]?step.Seconds:step.Op==commands[6]?10:step.Op==commands[10]&&step.PublishReel?180:3;
                if(i+1<p.Steps.Count)sec+=step.MaxAfterSeconds;
            }
            return Math.Max(Math.Max(1,sec),p.VariantMaxSeconds);
        }
        static bool Overlap(Plan a,Plan b){return ScheduleVariants(a).Any(x=>ScheduleVariants(b).Any(y=>OverlapSingle(x,y)));}
        static bool OverlapSingle(Plan a,Plan b){
            DateTime x=ScheduleAnchor(a),y=ScheduleAnchor(b);
            double ax=EstimatedSeconds(a)+60d*a.RandomMinutes,by=EstimatedSeconds(b)+60d*b.RandomMinutes;
            if(x<y&&a.Daily)x=x.AddDays(Math.Max(0,(int)Math.Floor((y-x).TotalDays)));
            if(y<x&&b.Daily)y=y.AddDays(Math.Max(0,(int)Math.Floor((x-y).TotalDays)));
            double gap=(y-x).TotalSeconds;
            return gap<ax&&gap> -by||a.Daily&&gap>=0&&gap+by>86400||b.Daily&&gap<=0&&ax-gap>86400;
        }
        internal void CheckOverlap(Plan p){
            var other=plans.FirstOrDefault(q=>q.Armed&&q.Id!=p.Id&&Overlap(p,q));
            if(other!=null)throw new IOException("Možný konflikt s postupom „"+other.Name+"“ na tomto iPhone. Vyber iný čas. Trvanie je odhad.");
        }
        internal static bool CalendarTest(){
            var a=new Plan{BaseDue=new DateTime(2026,1,1,23,58,0).Ticks,Daily=true,Steps={new Step{Op=commands[3],Seconds=180}}};
            var b=new Plan{BaseDue=new DateTime(2026,1,4,0,0,0).Ticks};
            if(!Overlap(a,b)||!Overlap(b,a))return false;
            b.BaseDue+=TimeSpan.FromMinutes(1).Ticks;
            if(Overlap(a,b)||Overlap(b,a))return false;
            a.RandomMinutes=1;
            return Overlap(a,b)&&CopyPlan(new Plan{Steps={new Step{Op=commands[4],Condition=2}}}).Steps[0].Condition==2;
        }
    }
    partial class Wall {
        static void AddCondition(W.Grid grid,Chain.Step step,Action changed){
            int row=grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new W.RowDefinition{Height=new GridLength(36)});
            var box=new W.ComboBox{ItemsSource=Chain.Conditions,SelectedIndex=step.Condition,ToolTip="Ak podmienka neplatí, krok sa preskočí",VerticalAlignment=VerticalAlignment.Center};
            box.SelectionChanged+=(s,e)=>{if(box.SelectedIndex>=0){step.Condition=box.SelectedIndex;changed();}};
            At(grid,box,row,1);W.Grid.SetColumnSpan(box,2);
        }
        sealed class CalendarItem{
            internal string Device,Id;
            internal long Due;
        }
        void CalendarWindow(Window owner){
            var win=new Window{Owner=owner,Title="Kalendár postupov",Width=Math.Min(1180,SystemParameters.WorkArea.Width),Height=Math.Min(720,SystemParameters.WorkArea.Height),
                Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var root=GridOf("56,40,*,54","*");root.Margin=new Thickness(16);win.Content=root;
            var date=new W.DatePicker{SelectedDate=DateTime.Today,Width=155,VerticalAlignment=VerticalAlignment.Center};
            var week=T("",15,white,true);
            Action<int> shift=n=>date.SelectedDate=(date.SelectedDate??DateTime.Today).AddDays(n);
            At(root,Row(Btn("‹",()=>shift(-7)),Btn("Dnes",()=>date.SelectedDate=DateTime.Today),Btn("›",()=>shift(7)),date,week));
            At(root,T("Potiahni postup na iný deň. Čas upravíš po pustení. Dvojklik otvorí detaily. Pri dennom pláne presúvaš začiatok celej série.",12,muted),1);
            var columns=GridOf("*","*,*,*,*,*,*,*");columns.MinWidth=950;
            var scroll=new W.ScrollViewer{Content=columns,HorizontalScrollBarVisibility=W.ScrollBarVisibility.Auto,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto};
            At(root,scroll,2);
            var info=T("Čas počítača · Na jeden telefón plánuj vždy len jeden postup naraz.",12,muted);info.TextWrapping=TextWrapping.Wrap;At(root,info,3);
            Action draw=null;
            draw=()=>{
                columns.Children.Clear();
                var start=(date.SelectedDate??DateTime.Today).Date;
                start=start.AddDays(-(((int)start.DayOfWeek+6)%7));
                week.Text=start.ToString("dd.MM.yyyy")+" – "+start.AddDays(6).ToString("dd.MM.yyyy");
                for(int i=0;i<7;i++){
                    var day=start.AddDays(i);
                    var panel=new W.StackPanel();
                    var heading=T(new[]{"Po","Ut","St","Št","Pi","So","Ne"}[i]+"  "+day.ToString("dd.MM."),14,day==DateTime.Today?green:white,true);
                    heading.Margin=new Thickness(3,8,0,14);panel.Children.Add(heading);
                    var cell=Box(panel,Ink("#171B2A"),10,5);cell.Margin=new Thickness(2);cell.MinHeight=360;cell.AllowDrop=true;At(columns,cell,0,i);
                    cell.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(typeof(CalendarItem))?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
                    cell.Drop+=(s,e)=>{
                        var move=e.Data.GetData(typeof(CalendarItem)) as CalendarItem;
                        if(move==null)return;
                        try{
                            var chain=m.Studio().EditorFor(move.Device);
                            var plan=chain.LibraryPlans().Single(p=>p.Id==move.Id&&p.Armed&&p.Due==move.Due);
                            if(Chain.ActiveSlots(plan).Length>1){LibraryView.ShowSchedule(this,win,chain,plan);draw();return;}
                            var time=ChooseTime(win,day,Chain.ScheduleAnchor(plan));
                            if(!time.HasValue)return;
                            chain.ScheduleFor(plan.Id,time.Value,plan.RandomMinutes,plan.Daily,true,plan.Chime,plan.ScheduledFiles,null,plan.ConsumeScheduledFiles);
                            info.Text="Presunuté · "+plan.Name+" · "+time.Value.ToString("dd.MM. HH:mm");info.Foreground=green;
                        }catch(Exception ex){info.Text=ex.Message;info.Foreground=orange;}
                        draw();
                    };
                    var entries=tiles.Values.SelectMany(t=>m.Studio().EditorFor(t.D.Identity).LibraryPlans()
                        .Where(p=>p.Armed)
                        .SelectMany(p=>Chain.ActiveSlots(p).Where(s=>new DateTime(s.Due).Date==day||p.Daily&&new DateTime(s.Due).Date<day)
                        .Select(s=>new{Device=t.D.Identity,Name=t.D.Name,Plan=p,Time=new DateTime(s.Due).Date==day?new DateTime(s.Due):day+new DateTime(s.Anchor).TimeOfDay})));
                    foreach(var entry in entries.OrderBy(z=>z.Time.TimeOfDay)){
                        var plan=entry.Plan;
                        var stack=new W.StackPanel();
                        stack.Children.Add(T(entry.Time.ToString("HH:mm")+(plan.Daily?"  ↻":"")+(plan.RandomMinutes>0?"  ~":""),16,purple,true));
                        stack.Children.Add(T(entry.Name,12,green));
                        var title=T(plan.Name,12,white);title.TextWrapping=TextWrapping.Wrap;stack.Children.Add(title);
                        var card=Box(stack,Ink("#272C43"),8,8);card.Margin=new Thickness(1,2,1,5);card.Cursor=Cursors.Hand;card.ToolTip=plan.Name+" · "+entry.Name;
                        Point anchor=new Point();bool down=false;
                        card.MouseLeftButtonDown+=(s,e)=>{
                            if(e.ClickCount==2){
                                down=false;
                                try{var c=m.Studio().EditorFor(entry.Device);LibraryView.ShowSchedule(this,win,c,c.LibraryPlans().Single(q=>q.Id==plan.Id));}
                                catch(Exception ex){info.Text=ex.Message;info.Foreground=orange;}
                                draw();return;
                            }
                            anchor=e.GetPosition(card);down=true;card.CaptureMouse();
                        };
                        card.MouseLeftButtonUp+=(s,e)=>{down=false;card.ReleaseMouseCapture();};
                        card.MouseMove+=(s,e)=>{
                            if(!down||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(card)-anchor).Length<6)return;
                            down=false;card.ReleaseMouseCapture();
                            System.Windows.DragDrop.DoDragDrop(card,new CalendarItem{Device=entry.Device,Id=plan.Id,Due=plan.Due},DragDropEffects.Move);
                        };
                        panel.Children.Add(card);
                    }
                }
            };
            date.SelectedDateChanged+=(s,e)=>draw();draw();win.ShowDialog();
        }
        DateTime? ChooseTime(Window owner,DateTime day,DateTime current){
            var win=new Window{Owner=owner,Title="Presun na "+day.ToString("dd.MM.yyyy"),Width=340,SizeToContent=SizeToContent.Height,Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var input=new W.TextBox{Text=current.ToString("HH:mm"),Margin=new Thickness(0,12,0,12),FontSize=18};
            var panel=new W.StackPanel{Margin=new Thickness(20)};win.Content=panel;
            var note=T("Nový čas (HH:mm)",14,white);panel.Children.Add(note);panel.Children.Add(input);
            DateTime? result=null;
            panel.Children.Add(Row(Btn("Zrušiť",()=>win.Close(),"Ghost"),Btn("Presunúť",()=>{
                TimeSpan ts;
                if(!TimeSpan.TryParseExact(input.Text.Trim(),@"hh\:mm",System.Globalization.CultureInfo.InvariantCulture,out ts)||day+ts<=DateTime.Now){note.Text="Zadaj budúci čas vo formáte HH:mm.";return;}
                result=day+ts;win.Close();
            },"Primary")));
            win.ShowDialog();return result;
        }
    }
}