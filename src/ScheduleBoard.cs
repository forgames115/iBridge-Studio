using System;
using System.IO;
using System.Linq;
using System.Windows;
using W=System.Windows.Controls;
using System.Windows.Threading;

partial class MultiBridge {
    partial class Wall {
        Window scheduleBoard;
        void OpenScheduleBoard(){
            if(scheduleBoard!=null){scheduleBoard.Activate();return;}
            var win=new Window{Owner=this,Title="iBridge Studio   •   Plánovač",Background=night,Foreground=white,
                Width=Math.Min(1090,SystemParameters.WorkArea.Width),Height=Math.Min(760,SystemParameters.WorkArea.Height),
                MinWidth=798,MinHeight=428,FontFamily=FontFamily,FontSize=13,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            scheduleBoard=win;
            var grid=GridOf("56,44,*,40","*");grid.Margin=new Thickness(22,8,22,10);win.Content=grid;
            var head=GridOf("*","*,Auto");At(grid,head);
            At(head,Row(T("Plánovač",24,white,true),Btn("Kalendár",()=>CalendarWindow(win),"Ghost")));
            var now=T("",16,purple,true);At(head,now,0,1);
            var summary=T("",13,muted);At(grid,summary,1);
            var content=new W.StackPanel();
            var scroll=new W.ScrollViewer{Content=content,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=W.ScrollBarVisibility.Disabled};
            At(grid,scroll,2);
            var footer=T("Čas Windows   •   Nechaj iBridge otvorený, počítač v bdelom režime a iPhony odomknuté.",12,muted);At(grid,footer,3);
            var refresh=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            var liveLabels=new System.Collections.Generic.Dictionary<string,W.TextBlock>();
            string prior=null;
            Action draw=()=>{
                now.Text=DateTime.Now.ToString("dd.MM.yyyy   •   HH:mm:ss");
                var hub=m.Studio();
                var phones=tiles.Values.OrderBy(x=>x.D.Name).ToArray();
                var signature=String.Join("|",phones.Select(x=>{
                    var c=hub.EditorFor(x.D.Identity);
                    return x.D.Identity+" "+x.D.Id+" "+c.Busy+" "+c.ScheduleRevision+" "+String.Join(",",c.LibraryPlans().Select(y=>y.Id+y.Name+y.Due+y.Armed+y.State+y.Steps.Count));
                }));
                foreach(var pair in liveLabels)pair.Value.Text=hub.InUse(pair.Key)?hub.QuickStatus(pair.Key):"";
                if(prior==signature)return;
                liveLabels.Clear();
                prior=signature;content.Children.Clear();
                int scheduled=0,total=0;long earliest=0;
                foreach(var t in phones){
                    var chain=hub.EditorFor(t.D.Identity);
                    var list=chain.LibraryPlans().OrderByDescending(x=>x.Armed).ThenBy(x=>x.Armed?x.Due:0L).ThenBy(x=>x.Name).ToArray();
                    var stack=new W.StackPanel();
                    var header=GridOf("44","Auto,*,Auto");
                    At(header,T(t.D.Name+"    ·    USB "+t.D.Id,16,white,true));
                    var activity=T(chain.Busy?hub.QuickStatus(t.D.Identity):"",12,green);activity.Margin=new Thickness(20,0,10,0);liveLabels[t.D.Identity]=activity;At(header,activity,0,1);
                    At(header,Btn("Otvoriť postupy",()=>{win.Close();EditLibrary(t.D.Identity);},"Ghost"),0,2);
                    stack.Children.Add(header);
                    if(list.Length==0)stack.Children.Add(T("Najprv vytvor a ulož postup pre tento iPhone.",13,muted));
                    foreach(var plan in list){
                        total++;
                        if(plan.Armed){scheduled++;if(earliest==0||plan.Due<earliest)earliest=plan.Due;}
                        var row=GridOf("25,25","*,10,186,10,Auto");
                        var name=T(plan.Name,14,white,true);name.ToolTip=plan.Name;At(row,name);
                        string sequence=String.Join("  →  ",plan.Steps.Select(x=>x.ToString()));
                        if(plan.ScheduledFiles.Length>0)sequence="Médiá ("+plan.ScheduledFiles.Length+")  →  "+sequence;
                        var detail=T(sequence,12,muted);detail.ToolTip=sequence;At(row,detail,1);
                        At(row,T(plan.Armed?LibraryView.ScheduleLabel(plan):"Bez časovača",13,plan.Armed?green:muted,true),0,2);
                        string label=plan.State+(plan.Armed&&plan.RandomMinutes>0?"   ·   +0–"+plan.RandomMinutes+" min":"");
                        At(row,T(label,12,muted),1,2);
                        var edit=Btn(plan.Armed?"Upraviť čas":"Naplánovať",()=>{
                            var current=chain.LibraryPlans().Single(x=>x.Id==plan.Id);
                            LibraryView.ShowSchedule(this,win,chain,current);
                            prior=null;
                        },plan.Armed?"Ghost":"Primary");
                        edit.Width=117;edit.IsEnabled=!chain.Busy;At(row,edit,0,4);W.Grid.SetRowSpan(edit,2);
                        var item=Box(row,Ink("#10141F"),9,9);item.Margin=new Thickness(0,5,0,2);
                        stack.Children.Add(item);
                    }
                    var card=Box(stack,Ink("#191D2D"));card.Margin=new Thickness(0,0,8,12);content.Children.Add(card);
                }
                summary.Text=phones.Length==0?"Pripoj iPhone cez USB.":"Postupy   "+total+"     •     Naplánované   "+scheduled+(earliest==0?"":"     •     Najbližší štart   "+new DateTime(earliest).ToString("dd.MM. HH:mm"));
            };
            Action update=()=>{try{draw();}catch(Exception e){summary.Text=e.Message;prior=null;}};
            refresh.Tick+=(s,e)=>update();
            win.Closed+=(s,e)=>{refresh.Stop();scheduleBoard=null;};
            win.ContentRendered+=(s,e)=>{update();refresh.Start();};
            win.Show();
        }
    }
}
