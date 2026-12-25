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
            var summary=T("",13,muted);
            var filter=new W.ComboBox{Width=188,Margin=new Thickness(8,0,0,0)};filter.ItemsSource=new[]{"Vsetky kontajnery"};filter.SelectedIndex=0;
            var summaryRow=GridOf("*","*,Auto");At(summaryRow,summary);At(summaryRow,filter,0,1);At(grid,summaryRow,1);
            var content=new W.StackPanel();
            var scroll=new W.ScrollViewer{Content=content,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=W.ScrollBarVisibility.Disabled};
            At(grid,scroll,2);
            var footer=T("Čas Windows   •   Nechaj iBridge otvorený, počítač v bdelom režime a iPhony odomknuté.",12,muted);At(grid,footer,3);
            var refresh=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            var liveLabels=new System.Collections.Generic.Dictionary<string,W.TextBlock>();
            string prior=null;bool filtering=false;
            filter.SelectionChanged+=(sender,args)=>{if(!filtering)prior=null;};
            Action draw=()=>{
                now.Text=DateTime.Now.ToString("dd.MM.yyyy   •   HH:mm:ss");
                var hub=m.Studio();
                var phones=tiles.Values.OrderBy(x=>x.D.Name).ToArray();
                string selected=(filter.SelectedItem as string)??"Vsetky kontajnery";
                var options=new[]{"Vsetky kontajnery"}.Concat(phones.SelectMany(t=>hub.EditorFor(t.D.Identity).LibraryPlans()).SelectMany(p=>p.Steps.Where(step=>step.Op=="Kontajner").Select(step=>step.Target)).Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct().OrderBy(x=>x)).ToArray();
                var currentOptions=(filter.ItemsSource as string[])??new string[0];
                if(!currentOptions.SequenceEqual(options)){
                    filtering=true;filter.ItemsSource=options;filter.SelectedItem=options.Contains(selected)?selected:options[0];filtering=false;selected=(string)filter.SelectedItem;
                }
                var signature=String.Join("|",phones.Select(x=>{
                    var c=hub.EditorFor(x.D.Identity);
                    return x.D.Identity+" "+x.D.Id+" "+c.Busy+" "+c.ScheduleRevision+" "+String.Join(",",c.LibraryPlans().Select(y=>y.Id+y.Name+y.Due+y.Armed+y.State+y.Steps.Count+y.ScheduledMediaResult+y.ScheduledFiles.Length));
                }));
                foreach(var pair in liveLabels)pair.Value.Text=hub.InUse(pair.Key)?hub.QuickStatus(pair.Key):"";
                signature+="|"+selected;
                if(prior==signature)return;
                liveLabels.Clear();
                prior=signature;content.Children.Clear();
                int scheduled=0,total=0;long earliest=0;
                foreach(var t in phones){
                    var chain=hub.EditorFor(t.D.Identity);
                    var list=chain.LibraryPlans().Where(p=>selected=="Vsetky kontajnery"||p.Steps.Any(step=>step.Op=="Kontajner"&&step.Target==selected)).OrderByDescending(x=>x.Armed).ThenBy(x=>x.Armed?x.Due:0L).ThenBy(x=>x.Name).ToArray();
                    var stack=new W.StackPanel();
                    var header=GridOf("44","Auto,*,Auto");
                    At(header,T(t.D.Name+"    ·    USB "+t.D.Id,16,white,true));
                    var activity=T(chain.Busy?hub.QuickStatus(t.D.Identity):"",12,green);activity.Margin=new Thickness(20,0,10,0);liveLabels[t.D.Identity]=activity;At(header,activity,0,1);
                    At(header,Btn("Otvoriť postupy",()=>{win.Close();EditLibrary(t.D.Identity);},"Ghost"),0,2);
                    stack.Children.Add(header);
                    if(list.Length==0)stack.Children.Add(T("Najprv vytvor a ulož postup pre tento iPhone.",13,muted));
                    var starts=list.SelectMany(plan=>Chain.ActiveSlots(plan).Select(slot=>new{Plan=plan,Slot=slot})).OrderBy(v=>v.Slot.Due).ThenBy(v=>v.Plan.Name).ToArray();
                    var timeline=new W.StackPanel{Tag="timeline",Margin=new Thickness(0,0,0,14)};
                    var timelineTitle=T("ČASOVÝ ROZPIS  •  "+starts.Length+" štartov",12,purple,true);timelineTitle.Margin=new Thickness(2,5,0,6);timeline.Children.Add(timelineTitle);
                    if(starts.Length==0)timeline.Children.Add(T("Zatiaľ žiadne naplánované štarty.",12,muted));
                    foreach(var entry in starts){
                        var plan=entry.Plan;var slot=entry.Slot;
                        var due=new DateTime(slot.Due);var anchor=new DateTime(slot.Anchor);int minute=Chain.MinuteOf(anchor);
                        var lineRow=GridOf("26,23","115,10,1*,10,1.3*,10,95");
                        var stamp=T(due.ToString("HH:mm"),17,green,true);At(lineRow,stamp);
                        var dayLabel=T(due.ToString("dd.MM.yyyy")+(plan.Daily?" · denne":""),11,muted);At(lineRow,dayLabel,1);
                        var proc=T(plan.Name,14,white,true);proc.TextTrimming=TextTrimming.CharacterEllipsis;proc.ToolTip=plan.Name;At(lineRow,proc,0,2);
                        string nominal=due==anchor?"Naplánované":"Zadaný čas "+anchor.ToString("HH:mm")+" • +"+(int)(due-anchor).TotalMinutes+" min";
                        string selectedContainers=String.Join(", ",plan.Steps.Where(x=>x.Op=="Kontajner").Select(x=>x.Target).Distinct());
                        var note=T((selectedContainers.Length>0?selectedContainers+" | ":"")+nominal,11,muted);At(lineRow,note,1,2);
                        var assigned=plan.UseSlotMedia?Chain.CopyAssignments(plan.MediaAssignments).Where(a=>a.Minute==minute).Select(a=>a.Path).ToArray():new string[0];
                        string media=Chain.HasMixedMedia(plan)&&plan.UseSlotMedia?String.Join("  |  ",assigned.Select(f=>Chain.MediaRole(f)+": "+Path.GetFileName(f))):plan.UseSlotMedia?(assigned.Length>0?Path.GetFileName(assigned[0])+(assigned.Length>1?"  + "+(assigned.Length-1):""):"Bez priradeného média"):
                            (plan.ScheduledFiles.Length>0?"Spoločný rad: "+plan.ScheduledFiles.Length+" médií":"Bez prílohy");
                        bool missing=plan.UseSlotMedia&&(Chain.HasMixedMedia(plan)?!Chain.CompleteMixedPair(assigned):Chain.HasAutoPost(plan)&&assigned.Length==0);
                        if(Chain.HasPublishingGroup(plan)){
                            At(lineRow,T("Skupina: "+plan.VariantPlanIds.Length+" varianty",13,green),0,4);
                            At(lineRow,T(String.IsNullOrEmpty(plan.LastVariantName)?"Vyber pri starte":"Posledny: "+plan.LastVariantName,11,muted),1,4);
                        }else if(Chain.UsesSourcePool(plan)){
                            var src=PlanSource(plan.Name);
                            var poolText=T(src==null?"Zdroje: chyba pravidlo":"Zdroje: "+src.Prefix,13,src==null?orange:white);
                            poolText.TextTrimming=TextTrimming.CharacterEllipsis;At(lineRow,poolText,0,4);
                            At(lineRow,T("Vyber subor pri starte",11,muted),1,4);
                        }else if(Chain.HasMixedMedia(plan)&&plan.UseSlotMedia){
                            string reel=assigned.FirstOrDefault(f=>Chain.MediaRole(f)=="Reel"),story=assigned.FirstOrDefault(f=>Chain.MediaRole(f)=="Story");
                            var reelText=T("REEL: "+(reel==null?"chyba video":Path.GetFileName(reel)),12,reel==null?orange:white);reelText.TextTrimming=TextTrimming.CharacterEllipsis;reelText.ToolTip=reel;At(lineRow,reelText,0,4);
                            var storyText=T("STORY: "+(story==null?"chyba fotka":Path.GetFileName(story)),12,story==null?orange:white);storyText.TextTrimming=TextTrimming.CharacterEllipsis;storyText.ToolTip=story;At(lineRow,storyText,1,4);
                            if(missing){note.Text="Start sa preskoci";note.Foreground=orange;}
                        }else{
                        var mediaText=T(media,13,missing?orange:white);mediaText.TextTrimming=TextTrimming.CharacterEllipsis;mediaText.ToolTip=plan.UseSlotMedia?String.Join(Environment.NewLine,assigned):String.Join(Environment.NewLine,plan.ScheduledFiles);At(lineRow,mediaText,0,4);
                        At(lineRow,T(missing?"Štart sa preskočí":plan.UseSlotMedia?(assigned.Length>0?"Priradené k "+Chain.MinuteLabel(minute):"Nepriradené"):"Médiá",11,missing?orange:muted),1,4);
                        }
                        var editStart=Btn("Upraviť",()=>{var cur=chain.LibraryPlans().Single(x=>x.Id==plan.Id);LibraryView.ShowSchedule(this,win,chain,cur);prior=null;},"Ghost");
                        editStart.IsEnabled=!chain.Busy;At(lineRow,editStart,0,6);W.Grid.SetRowSpan(editStart,2);
                        var item=Box(lineRow,Ink("#10141F"),9,7);item.Margin=new Thickness(0,2,0,3);item.Tag=slot.Due;timeline.Children.Add(item);
                    }
                    stack.Children.Add(timeline);
                    var savedTitle=T("ULOŽENÉ POSTUPY  •  "+list.Length,12,muted,true);savedTitle.Margin=new Thickness(2,5,0,3);stack.Children.Add(savedTitle);
                    foreach(var plan in list){
                        total++;
                        if(plan.Armed){scheduled+=Chain.ActiveSlots(plan).Length;if(earliest==0||plan.Due<earliest)earliest=plan.Due;}
                        var row=GridOf("25,25","*,10,186,10,Auto");
                        var name=T(plan.Name,14,white,true);name.ToolTip=plan.Name;At(row,name);
                        string sequence=String.Join("  →  ",plan.Steps.Select(x=>x.ToString()));
                        if(Chain.HasPublishingGroup(plan))sequence="Skupina "+plan.VariantPlanIds.Length+" variantov  |  "+sequence;
                        else if(Chain.UsesSourcePool(plan))sequence="Zdroje  |  "+sequence;
                        if(plan.ScheduledFiles.Length>0)sequence="Médiá ("+plan.ScheduledFiles.Length+")  →  "+sequence;
                        var detail=T(sequence,12,muted);detail.ToolTip=sequence+(plan.UseSlotMedia?Environment.NewLine+String.Join(Environment.NewLine,Chain.CopyAssignments(plan.MediaAssignments).OrderBy(a=>a.Minute).Select(a=>Chain.MinuteLabel(a.Minute)+" • "+Path.GetFileName(a.Path))):"");At(row,detail,1);
                        var timing=T(plan.Armed?LibraryView.ScheduleLabel(plan):"Bez časovača",13,plan.Armed?green:muted,true);timing.ToolTip=timing.Text;At(row,timing,0,2);
                        string label=plan.State+(plan.Armed&&plan.RandomMinutes>0?"   ·   +0–"+plan.RandomMinutes+" min":"");
                        var mediaState=T(label,12,muted);mediaState.ToolTip=String.IsNullOrEmpty(plan.ScheduledMediaResult)?label:label+"\n"+plan.ScheduledMediaResult;At(row,mediaState,1,2);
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
