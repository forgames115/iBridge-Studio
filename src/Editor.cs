using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using W=System.Windows.Controls;

partial class MultiBridge {
    partial class Wall {
        LibraryView libraryView;
        internal void EditLibrary(string identity){
            if(libraryView!=null){
                libraryView.View.WindowState=WindowState.Normal;
                libraryView.View.Activate();
                if(!String.IsNullOrEmpty(identity))libraryView.SwitchDevice(identity);
                return;
            }
            if(tiles.Count==0){Say("Najprv pripoj iPhone cez USB.");return;}
            var view=new LibraryView(this);
            view.View.Closed+=(s,e)=>libraryView=null;
            view.SwitchDevice(String.IsNullOrEmpty(identity)?tiles.Values.OrderBy(x=>x.D.Name).First().D.Identity:identity);
            if(!view.Attached){Say("Zariadenie nie je dostupné. Obnov pripojenie cez USB.");return;}
            libraryView=view;
            view.View.Show();
        }
        sealed partial class LibraryView {
            readonly Wall wall;
            internal readonly Window View;
            readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(225)};
            readonly JavaScriptSerializer serializer=new JavaScriptSerializer();
            readonly W.ComboBox device=new W.ComboBox(),container=new W.ComboBox(),choice=new W.ComboBox();
            readonly W.TextBox name=Field(120);
            readonly TextBlock message=T("",13,muted),state=T("",12,muted),heading=T("",14,white,true),count=T("",12,purple),libCount=T("",12,purple);
            readonly W.Image preview=new W.Image{Stretch=Stretch.Uniform};
            readonly StackPanel library=new StackPanel(),steps=new StackPanel();
            readonly ScrollViewer stepArea=Scroll();
            W.Button stop,start,retry;
            Grid edit,files;
            string[] devices=new string[0],commands;
            string id,original;
            Chain chain;
            Chain.Plan draft;
            bool dirty,filling,working,closed;
            int lastFrame=-1;
            Phone lastPhone;
            internal bool Attached{get{return chain!=null;}}
            StudioWindow Hub{get{return wall.m.Studio();}}
            Tile Tile{get{Tile t;return id!=null&&wall.tiles.TryGetValue(id,out t)?t:null;}}
            internal static W.TextBox Field(int limit){
                return new W.TextBox{MaxLength=limit,Padding=new Thickness(10,8,10,8),VerticalContentAlignment=VerticalAlignment.Center,Foreground=white,CaretBrush=white,Background=Ink("#10141F"),BorderBrush=line,BorderThickness=new Thickness(1),SelectionBrush=purple,VerticalAlignment=VerticalAlignment.Center};
            }
            static ScrollViewer Scroll(){return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false};}
            W.Button Button(string text,Action action,string style=null,string help=null){
                return wall.Btn(text,()=>{try{action();}catch(Exception ex){Note(ex.GetBaseException().Message,true);}},style,help);
            }
            W.Button Icon(string glyph,string label,Action action){
                var b=Button(glyph,action,"Ghost",label);b.Padding=new Thickness(7);b.FontSize=14;b.FontFamily=new FontFamily("Segoe MDL2 Assets");return b;
            }
            void Note(string s,bool error=false){message.Text=s;message.ToolTip=s;message.Foreground=error?orange:green;}
            internal LibraryView(Wall owner){
                wall=owner;
                View=new Window{Owner=owner,Title="iBridge Studio 5   •   Editor postupov",Width=Math.Min(1320,SystemParameters.WorkArea.Width),Height=Math.Min(834,SystemParameters.WorkArea.Height),
                    MinWidth=980,MinHeight=590,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=night,Foreground=white,FontFamily=new FontFamily("Segoe UI"),FontSize=13,UseLayoutRounding=true};
                var shell=GridOf("64,*,52","*");shell.Margin=new Thickness(16,0,16,0);View.Content=shell;
                var top=GridOf("*","*,Auto");At(shell,top);
                At(top,T("Editor postupov",22,white,true));
                start=Button("▶   Spustiť postup",()=>Test(-1),"Primary","Vykonať aktuálne kroky na vybranom iPhone");
                stop=Button("Zastaviť",()=>chain.Cancel(),"Danger");
                At(top,Row(Button("Kopírovať postup",Duplicate),Button("Uložiť",()=>Store(false)),Button("Kontrola",CheckDraft),Button("Test bez publikovania",()=>Test(-1,true)),stop,start),0,1);
                var body=GridOf("*","1.05*,12,2.4*,12,1.14*");At(shell,body,1);
                files=GridOf("43,40,*,49,41","*");At(body,Box(files,Ink("#151826")),0,0);
                device.VerticalAlignment=VerticalAlignment.Center;
                device.SelectionChanged+=(s,e)=>{if(!filling&&device.SelectedIndex>=0)SwitchDevice(devices[device.SelectedIndex]);};
                At(files,device);At(files,libCount,1);
                var libScroll=Scroll();libScroll.Content=library;At(files,libScroll,2);
                At(files,Button("＋  Nový postup",()=>{if(CanLeave())Load(New(),false);},"Primary"),3);
                At(files,Button("Odstrániť postup",Delete,"Danger"),4);
                edit=GridOf("23,44,41,43,38,*,48","*");At(body,Box(edit,Ink("#151826")),0,2);
                At(edit,T("Názov postupu",12,muted));At(edit,name,1);
                name.TextChanged+=(s,e)=>{if(!filling)Mark();};
                var sub=GridOf("*","*,Auto");At(edit,sub,2);
                At(sub,T("Kontajner pre šablónu",13,white,true));
                At(sub,Button("Načítať z iPhonu",()=>Work(()=>chain.ReloadContainers(),"Obnovujem kontajnery…",true),"Ghost"),0,1);
                var line1=GridOf("*","*,9,Auto");At(edit,line1,3);
                container.VerticalAlignment=VerticalAlignment.Center;At(line1,container);
                At(line1,Button("Použiť šablónu Reels",Template),0,2);
                At(edit,count,4);stepArea.Content=steps;At(edit,stepArea,5);
                var add=GridOf("*","*,9,Auto");At(edit,add,6);
                choice.VerticalAlignment=VerticalAlignment.Center;At(add,choice);
                At(add,Button("＋  Pridať krok",Add),0,2);
                var right=GridOf("32,*,54,44,44","*");At(body,Box(right,Ink("#151826")),0,4);
                At(right,heading);At(right,Box(preview,Ink("#080913"),9,2),1);
                state.TextWrapping=TextWrapping.Wrap;At(right,state,2);
                At(right,Button("Nastaviť Reels",()=>Work(()=>chain.CalibrateIcon(),"Nastav ikonu v dolnej lište Instagramu.",false),"Ghost","Najprv otvor domovskú kartu Instagramu."),3);
                At(right,Button("Plánovanie",ScheduleDialog),4);
                var bottom=GridOf("*","*,Auto");At(shell,bottom,2);
                message.TextWrapping=TextWrapping.Wrap;At(bottom,message);
                retry=Button("Zopakovať chybný krok",()=>Hub.RetryStep(id),"Primary");
                retry.Visibility=Visibility.Collapsed;At(bottom,retry,0,1);
                View.PreviewKeyDown+=(s,e)=>{
                    if(e.Key==Key.Escape&&chain!=null&&chain.Busy){chain.Cancel();e.Handled=true;}
                    if(e.Key==Key.S&&Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)&&!working){e.Handled=true;try{Store(false);}catch(Exception ex){Note(ex.Message,true);}}
                };
                View.Closing+=(s,e)=>{if(!wall.closing&&!CanLeave())e.Cancel=true;};
                View.Closed+=(s,e)=>{closed=true;timer.Stop();preview.Source=null;};
                timer.Tick+=(s,e)=>Tick();
                View.Loaded+=(s,e)=>{Tick();timer.Start();};
            }
            void Mark(){dirty=true;View.Title="iBridge Studio 5   •   Editor postupov   •   Neuložené zmeny";}
            bool CanLeave(){
                if(working){Note("Počkaj na dokončenie úlohy alebo ju zastav.",true);return false;}
                if(!dirty)return true;
                var choice=MessageBox.Show(View,"Uložiť zmeny v otvorenom postupe?","Neuložené zmeny",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                if(choice==MessageBoxResult.Cancel)return false;
                if(choice==MessageBoxResult.No){dirty=false;return true;}
                try{Store(false);return true;}catch(Exception e){Note(e.Message,true);return false;}
            }
            void RefreshDevices(){
                var a=wall.tiles.Values.OrderBy(t=>t.D.Name).ThenBy(t=>t.D.Id).ToArray();
                var keys=a.Select(t=>t.D.Identity).ToArray();
                if(devices.SequenceEqual(keys)&&device.SelectedIndex==Array.IndexOf(keys,id))return;
                filling=true;
                devices=keys;device.ItemsSource=a.Select(t=>t.D.Name+"  ·  "+t.D.Id).ToArray();
                device.SelectedIndex=Array.IndexOf(devices,id);filling=false;
            }
            internal void SwitchDevice(string identity){
                if(id==identity||String.IsNullOrEmpty(identity))return;
                try{
                    if(!wall.tiles.ContainsKey(identity)||!CanLeave())return;
                    var next=Hub.EditorFor(identity);
                    if(next==null)throw new IOException("Obnov zoznam zariadení.");
                    id=identity;chain=next;commands=chain.Commands;
                    heading.Text=chain.meta.Name+"   •   Náhľad";preview.Source=null;lastFrame=-1;
                    choice.ItemsSource=commands;choice.SelectedIndex=0;
                    container.ItemsSource=chain.Containers;container.SelectedIndex=-1;
                    var saved=chain.LibraryPlans();
                    var selected=Tile.Choices.SelectedItem as string;
                    var p=saved.FirstOrDefault(x=>"Postup • "+x.Name==selected)??saved.FirstOrDefault();
                    Load(p??New(),p!=null);
                }catch(Exception e){Note(e.GetBaseException().Message,true);}
                finally{RefreshDevices();}
            }
            Chain.Plan New(){return new Chain.Plan{Name="Nový postup",Due=DateTime.Now.AddMinutes(10).Ticks};}
            Chain.Plan Copy(Chain.Plan p){return serializer.Deserialize<Chain.Plan>(serializer.Serialize(p));}
            void Load(Chain.Plan p,bool saved){
                draft=Copy(p);original=saved?p.Name:null;
                filling=true;name.Text=p.Name;filling=false;
                var first=p.Steps.FirstOrDefault(x=>x.Op==commands[1]);
                if(first!=null)container.SelectedItem=first.Target;
                dirty=false;View.Title="iBridge Studio 5   •   Editor postupov";
                RefreshList();PaintSteps();stepArea.ScrollToTop();
                Note(p.Armed?"Časovač je aktívny. Pred úpravou ho zruš v Plánovaní alebo ulož kópiu.":saved?"Načítané. Kontajner zmeň priamo v kroku a zvoľ Uložiť ako nový.":"Vyber kontajner pre šablónu alebo pridaj prvý krok.");
            }
            void RefreshList(){
                library.Children.Clear();var plans=chain.LibraryPlans();
                libCount.Text="KNIŽNICA    /    "+plans.Length;
                if(plans.Length==0){var help=T("Zatiaľ nemáš uložený postup. Začni šablónou Reels.",13,muted);help.TextWrapping=TextWrapping.Wrap;library.Children.Add(help);}
                foreach(var plan in plans){
                    string key=plan.Name;
                    var button=Button(key,()=>{if(CanLeave()){var item=chain.LibraryPlans().FirstOrDefault(x=>x.Name==key);if(item!=null)Load(item,true);else RefreshList();}},key==original?"Primary":null);
                    button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    button.Margin=new Thickness(0,0,3,7);button.Padding=new Thickness(11,10,11,10);
                    var content=new StackPanel();
                    content.Children.Add(T(key,13,white,true));
                    content.Children.Add(T("Kroky   "+plan.Steps.Count+(plan.Armed?"   "+ScheduleLabel(plan):""),11,key==original?white:muted));
                    button.Content=content;library.Children.Add(button);
                }
            }
            string Pick(){
                string value=container.SelectedItem as string;
                if(String.IsNullOrWhiteSpace(value))throw new IOException("Načítaj kontajnery z Doritos a vyber jeden zo zoznamu.");
                return value;
            }
            void Template(){
                string target=Pick();
                if(draft.Steps.Count>0&&MessageBox.Show(View,"Nahradiť kroky v editore šablónou Reels? Uložený originál sa nezmení, kým ho neuložíš.","Šablóna",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
                var plan=chain.MakePlan(target,true);
                draft.Steps=plan.Steps;name.Text=plan.Name;Mark();PaintSteps();
                Note("Šablóna je pripravená. Po poslednom kroku budeš ovládať iPhone ručne.");
            }
            void Add(){
                if(draft.Steps.Count>=50)throw new IOException("Postup môže mať najviac 50 krokov.");
                int kind=choice.SelectedIndex;if(kind<0)return;
                draft.Steps.Add(new Chain.Step{Op=commands[kind],Movie=kind==9?new Chain.MovieOptions():null,Target=kind==1?Pick():"",Seconds=kind==3?5:0});
                Mark();PaintSteps();stepArea.ScrollToEnd();
            }
            void Move(int from,int to){
                if(working||to<0||to>=draft.Steps.Count||from==to)return;
                var item=draft.Steps[from];draft.Steps.RemoveAt(from);draft.Steps.Insert(to,item);Mark();PaintSteps();
                ((FrameworkElement)steps.Children[to]).BringIntoView();
            }
            void PaintSteps(){
                steps.Children.Clear();count.Text="KROKY    /    "+draft.Steps.Count+"      ·      Čas pri kroku určuje, kedy začne ďalší.";
                if(draft.Steps.Count==0){
                    var help=T("Pridaj krok zo zoznamu nižšie alebo použi šablónu.",13,muted);
                    help.TextWrapping=TextWrapping.Wrap;steps.Children.Add(Box(help,night));return;
                }
                for(int n=0;n<draft.Steps.Count;n++){
                    int i=n;var step=draft.Steps[i];int kind=Array.IndexOf(commands,step.Op);
                    var g=GridOf(kind==9?"37,Auto":kind==1||kind==3?"37,43":"37","32,*,Auto");
                    var index=T((i+1).ToString("00"),13,purple,true);index.Cursor=Cursors.SizeAll;At(g,index);
                    var action=new W.ComboBox{ItemsSource=commands,SelectedIndex=kind,VerticalAlignment=VerticalAlignment.Center};
                    action.SelectionChanged+=(s,e)=>{
                        if(action.SelectedIndex<0||commands[action.SelectedIndex]==step.Op)return;
                        step.Op=commands[action.SelectedIndex];step.Movie=action.SelectedIndex==9?new Chain.MovieOptions():null;step.Target=step.Op==commands[1]?(container.SelectedItem as string??""):"";step.Seconds=step.Op==commands[3]?5:0;step.PublishReel=false;step.ReelCaptionFile="";step.PreviewRandomEmoji=false;step.PreviewEmojiList=Chain.DefaultEmojiList;step.StoryLinkFile="";step.BioFile="";step.BioUser="";step.ProfileText="";
                        Mark();PaintSteps();
                    };At(g,action,0,1);
                    var up=Icon("\uE74A","Posunúť hore",()=>Move(i,i-1));up.IsEnabled=i>0;
                    var down=Icon("\uE74B","Posunúť dole",()=>Move(i,i+1));down.IsEnabled=i+1<draft.Steps.Count;
                    var ops=Row(Icon("\uE768","Otestovať iba tento krok",()=>Test(i)),up,down,Icon("\uE74D","Odobrať krok",()=>{draft.Steps.RemoveAt(i);Mark();PaintSteps();}));
                    foreach(FrameworkElement el in ops.Children)el.Margin=new Thickness(0);
                    if(i+1<draft.Steps.Count){
                        var values=new[]{0,5,10,1,2,3,4,6,7,8,9}.Concat(Enumerable.Range(11,50))
                            .Concat(new[]{90,120,180,300,600,900,1800,3600,step.AfterSeconds}).Distinct().ToArray();
                        var wait=new W.ComboBox{Width=106,Margin=new Thickness(6,0,2,0),VerticalAlignment=VerticalAlignment.Center,
                            IsEditable=true,IsTextSearchEnabled=false,StaysOpenOnEdit=true,
                            ToolTip="Ďalší krok po dokončení. Zadaj sekundy alebo rozsah, napr. 5-10 (0–3600 s).",MaxDropDownHeight=280,
                            ItemsSource=values.Where(v=>v>=0&&v<=3600).Select(v=>v==0?"Hneď":"Po "+v+" s").ToArray(),
                            Text=Chain.AfterText(step)};
                        Action<string> applyWait=value=>{
                            int lo,hi;bool valid=Chain.TryAfterText(value,out lo,out hi);
                            int nextMin=valid?lo:-1,nextMax=valid?(lo==hi?-1:hi):-1;
                            wait.BorderBrush=valid?line:orange;
                            if(step.AfterSeconds!=nextMin||step.AfterMaxSeconds!=nextMax){
                                step.AfterSeconds=nextMin;step.AfterMaxSeconds=nextMax;Mark();
                            }
                        };
                        wait.SelectionChanged+=(sender,args)=>{if(wait.SelectedItem is string)applyWait((string)wait.SelectedItem);};
                        wait.AddHandler(W.Primitives.TextBoxBase.TextChangedEvent,new W.TextChangedEventHandler((sender,args)=>{
                            var field=args.OriginalSource as W.TextBox;if(field!=null)applyWait(field.Text);
                        }));
                        ops.Children.Insert(0,wait);
                    }
                    At(g,ops,0,2);if(kind==9)MovieFields(g,step.Movie??(step.Movie=new Chain.MovieOptions()),Mark);
                    if(kind==1){
                        var pick=new W.ComboBox{ItemsSource=chain.Containers,SelectedItem=step.Target,VerticalAlignment=VerticalAlignment.Center,ToolTip="Cieľový kontajner"};
                        if(pick.SelectedIndex<0){
                            pick.BorderBrush=orange;pick.ToolTip="Vyber aktuálny kontajner. Pôvodný názov je "+step.Target;
                        }
                        pick.SelectionChanged+=(s,e)=>{if(pick.SelectedIndex>=0){step.Target=(string)pick.SelectedItem;container.SelectedItem=step.Target;pick.BorderBrush=line;Mark();}};
                        At(g,pick,1,1);Grid.SetColumnSpan(pick,2);
                    }else if(kind==3){
                        var input=Field(4);input.Text=step.Seconds.ToString();input.Width=80;
                        input.TextChanged+=(s,e)=>{int value;bool ok=Int32.TryParse(input.Text,out value)&&value>0&&value<=3600;step.Seconds=ok?value:0;input.BorderBrush=ok?line:orange;Mark();};
                        var controls=Row(input,T("sekúnd   ·   1 až 3 600",12,muted));At(g,controls,1,1);Grid.SetColumnSpan(controls,2);
                    }
                    if(kind==10){
                        var options=new StackPanel{Margin=new Thickness(0,5,0,5)};
                        var publish=new W.CheckBox{Content="Automaticky zverejniť Reel",IsChecked=step.PublishReel,Foreground=white};
                        var caption=Field(1024);caption.Text=step.ReelCaptionFile??"";
                        caption.ToolTip="TXT súbor: jeden caption na riadok. Ak názov postupu zodpovedá pravidlu Zdroje, použije sa TXT z pravidla.";
                        var label=T("Náhodný caption z TXT",12,muted);
                        var pickFile=Button("Vybrať TXT",()=>{
                            var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Text (*.txt)|*.txt",CheckFileExists=true};
                            if(dlg.ShowDialog(View)==true)caption.Text=dlg.FileName;
                        });
                        var fileRow=GridOf("Auto","*,Auto");At(fileRow,caption);At(fileRow,pickFile,0,1);
                        var hint=T("Pri neoverenej obrazovke alebo výsledku sa postup zastaví bez opakovania.",11,muted);hint.TextWrapping=TextWrapping.Wrap;
                        Action refresh=()=>{
                            fileRow.IsEnabled=true;
                            try{
                                string resolved=Chain.CaptionSource(name.Text,step);
                                bool fromRule=!String.IsNullOrWhiteSpace(resolved)&&!String.Equals(resolved,caption.Text,StringComparison.OrdinalIgnoreCase);
                                label.Text=fromRule?"TXT z pravidla: "+Path.GetFileName(resolved):"N\u00e1hodn\u00fd caption z TXT";
                                label.ToolTip=fromRule?resolved:null;
                                caption.BorderBrush=step.PublishReel&&String.IsNullOrWhiteSpace(resolved)?orange:line;
                            }catch(Exception ex){label.Text="Chyba pravidla Zdroje";label.ToolTip=ex.Message;caption.BorderBrush=orange;}
                        };
                        publish.Click+=(s,e)=>{step.PublishReel=publish.IsChecked==true;refresh();Mark();};
                        caption.TextChanged+=(s,e)=>{step.ReelCaptionFile=caption.Text;refresh();Mark();};
                        var previewRandom=new W.CheckBox{Content="Nahr\u00e1dza\u0165 emoji v n\u00e1h\u013eade n\u00e1hodne",IsChecked=step.PreviewRandomEmoji,Foreground=white,Margin=new Thickness(0,7,0,3)};
                        var emoji=Field(512);emoji.Text=step.PreviewEmojiList??Chain.DefaultEmojiList;emoji.FontFamily=new FontFamily("Segoe UI Emoji");
                        var preview=Field(2200);preview.IsReadOnly=true;preview.TextWrapping=TextWrapping.Wrap;preview.MinHeight=46;preview.FontFamily=new FontFamily("Segoe UI Emoji");
                        preview.ToolTip="N\u00e1h\u013ead nov\u00e9ho captionu pred ru\u010dn\u00fdm vlo\u017een\u00edm.";
                        var copyCaption=Button("Kop\u00edrova\u0165",()=>{System.Windows.Clipboard.SetText(preview.Text);Note("Caption skop\u00edrovan\u00fd. Vlo\u017e ho ru\u010dne do iPhonu.");});
                        copyCaption.IsEnabled=false;
                        Action clearPreview=()=>{preview.Text="";copyCaption.IsEnabled=false;};
                        previewRandom.Click+=(s,e)=>{step.PreviewRandomEmoji=previewRandom.IsChecked==true;emoji.IsEnabled=step.PreviewRandomEmoji;clearPreview();Mark();};
                        emoji.TextChanged+=(s,e)=>{step.PreviewEmojiList=emoji.Text;clearPreview();Mark();};
                        caption.TextChanged+=(s,e)=>clearPreview();
                        emoji.IsEnabled=step.PreviewRandomEmoji;
                        var generate=Button("Nov\u00fd n\u00e1h\u013ead",()=>{clearPreview();preview.Text=Chain.PreviewCaption(step,name.Text);copyCaption.IsEnabled=true;});
                        var captionActions=Row(generate,copyCaption);
                        var manualHint=T("N\u00e1h\u013ead pripravuje text na ru\u010dn\u00e9 vlo\u017eenie. Ni\u010d nezverej\u0148uje.",11,muted);manualHint.TextWrapping=TextWrapping.Wrap;
                        options.Children.Add(publish);options.Children.Add(label);options.Children.Add(fileRow);options.Children.Add(hint);
                        options.Children.Add(previewRandom);options.Children.Add(emoji);options.Children.Add(captionActions);options.Children.Add(preview);options.Children.Add(manualHint);refresh();
                        int rr=g.RowDefinitions.Count;g.RowDefinitions.Add(new W.RowDefinition{Height=GridLength.Auto});
                        At(g,options,rr,1);Grid.SetColumnSpan(options,2);
                    }
                    if(kind==11){
                        var options=new StackPanel{Margin=new Thickness(0,5,0,5)};
                        var preview=Field(1024);preview.IsReadOnly=true;preview.TextWrapping=TextWrapping.Wrap;preview.MinHeight=40;
                        string storySource=chain.ExpectedStoryLink(draft,step);
                        var storyLabel=T(!String.IsNullOrWhiteSpace(storySource)&&!String.Equals(storySource,step.StoryLinkFile,StringComparison.OrdinalIgnoreCase)?"Link kontajnera: "+storySource:"Dom\u00e9ny a odkazy z TXT (volite\u013en\u00e9)",12,muted);
                        storyLabel.ToolTip=storySource;options.Children.Add(storyLabel);
                        var input=Field(1024);input.Text=step.StoryLinkFile??"";
                        input.TextChanged+=(sender,args)=>{step.StoryLinkFile=input.Text;preview.Text="";Mark();};
                        var picker=Button("Vybra\u0165 TXT",()=>{var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Text (*.txt)|*.txt",CheckFileExists=true};if(dlg.ShowDialog(View)==true)input.Text=dlg.FileName;});
                        var row=GridOf("Auto","*,Auto");At(row,input);At(row,picker,0,1);options.Children.Add(row);
                        var copy=Button("Kop\u00edrova\u0165",()=>{if(!String.IsNullOrWhiteSpace(preview.Text))System.Windows.Clipboard.SetText(preview.Text);});
                        options.Children.Add(Row(Button("N\u00e1h\u013ead odkazu",()=>preview.Text=Chain.StoryReferenceValue(chain.ExpectedStoryLink(draft,step))),copy));
                        options.Children.Add(preview);
                        var guide=T("Vyber m\u00e9dium. Aplik\u00e1cia over\u00ed n\u00e1lepku, vlo\u017e\u00ed URL a otvor\u00ed zdie\u013eanie. Posledn\u00fd krok vy\u017eaduje potvrdenie. Story neprid\u00e1va hudbu.",11,muted);
                        guide.TextWrapping=TextWrapping.Wrap;options.Children.Add(guide);
                        int rr=g.RowDefinitions.Count;g.RowDefinitions.Add(new W.RowDefinition{Height=GridLength.Auto});
                        At(g,options,rr,1);Grid.SetColumnSpan(options,2);
                    }
                    if(kind==15||kind==16){
                        var options=new StackPanel{Margin=new Thickness(0,5,0,5)};
                        var user=Field(31);user.Text=step.BioUser??"";user.TextChanged+=(a,b)=>{step.BioUser=user.Text;Mark();};
                        options.Children.Add(T("Ocakavany Instagram username",12,muted));options.Children.Add(user);
                        int limit=kind==16?30:150;
                        var input=Field(limit);input.Text=step.ProfileText??"";input.MinHeight=kind==16?32:55;input.TextWrapping=TextWrapping.Wrap;
                        var profileCount=T(input.Text.Length+" / "+limit+" znakov",11,muted);
                        options.Children.Add(T(kind==16?"Nove zobrazovane meno":"Nove bio (text pre tento postup)",12,muted));
                        options.Children.Add(input);options.Children.Add(profileCount);
                        input.TextChanged+=(a,b)=>{step.ProfileText=input.Text;profileCount.Text=input.Text.Length+" / "+limit+" znakov";Mark();};
                        if(!String.IsNullOrWhiteSpace(step.BioFile)){
                            var legacy=T("Povodny TXT sa pouzije iba ak je nove pole prazdne.",11,muted);legacy.TextWrapping=TextWrapping.Wrap;options.Children.Add(legacy);options.Children.Add(Button("Odstranit povodny TXT",()=>{step.BioFile="";legacy.Text="TXT odstraneny. Pouzije sa textove pole.";Mark();}));
                        }
                        var info=T("Spusti postup rucne. Aplikacia overi ucet a text pred ulozenim; pri chybe neuklada ani neopakuje.",11,muted);info.TextWrapping=TextWrapping.Wrap;options.Children.Add(info);
                        int rr=g.RowDefinitions.Count;g.RowDefinitions.Add(new W.RowDefinition{Height=GridLength.Auto});At(g,options,rr,1);Grid.SetColumnSpan(options,2);
                    }
                    if(kind!=11&&Chain.IsManualReview(step)){
                        var hint=T("Otvorí kartu a pozastaví postup. Posun riadiš myšou alebo tlačidlami. Bez automatických interakcií.",11,muted);
                        hint.TextWrapping=TextWrapping.Wrap;int rr=g.RowDefinitions.Count;g.RowDefinitions.Add(new W.RowDefinition{Height=GridLength.Auto});
                        At(g,hint,rr,1);Grid.SetColumnSpan(hint,2);
                    }
                    AddCondition(g,step,()=>Mark());
                    var card=Box(g,Ink("#1C2031"),10,7);card.Margin=new Thickness(0,0,4,7);card.AllowDrop=true;
                    Point origin=new Point();bool downOnHandle=false;
                    index.MouseLeftButtonDown+=(s,e)=>{origin=e.GetPosition(index);downOnHandle=true;index.CaptureMouse();};
                    index.MouseLeftButtonUp+=(s,e)=>{index.ReleaseMouseCapture();downOnHandle=false;};
                    index.MouseMove+=(s,e)=>{
                        if(!downOnHandle||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(index)-origin).Length<5)return;
                        downOnHandle=false;index.ReleaseMouseCapture();System.Windows.DragDrop.DoDragDrop(index,new System.Windows.DataObject("iBridge.Step",i),DragDropEffects.Move);
                    };
                    card.DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent("iBridge.Step")?DragDropEffects.Move:DragDropEffects.None;if(e.Effects==DragDropEffects.Move)card.BorderBrush=purple;e.Handled=true;};
                    card.DragLeave+=(s,e)=>card.BorderBrush=line;
                    card.Drop+=(s,e)=>{card.BorderBrush=line;var value=e.Data.GetData("iBridge.Step");if(value is int&&(int)value>=0&&(int)value<draft.Steps.Count)Move((int)value,i);e.Handled=true;};
                    steps.Children.Add(card);
                }
            }

            void ValidateSteps(Chain.Plan plan){
                if(plan.Steps.Count==0)throw new IOException("Pridaj aspoň jeden krok.");
                for(int i=0;i<plan.Steps.Count;i++){
                    var st=plan.Steps[i];int kind=Array.IndexOf(commands,st.Op);
                    if(kind<0)throw new IOException("Neznáma akcia v kroku "+(i+1)+".");
                    if(!Chain.ValidAfter(st))throw new IOException("Odstup pri kroku "+(i+1)+": napíš 0 až 3600 s alebo rozsah napr. 5-10.");
                    if(kind==9)st.Movie.Validate();
                    if(kind==1&&!chain.Containers.Contains(st.Target))throw new IOException("Vyber platný kontajner. Skontroluj krok "+(i+1)+".");
                    if(kind==3&&(st.Seconds<1||st.Seconds>3600))throw new IOException("Zadaj čas od 1 do 3 600 sekúnd.");
                }
            }
            void Store(bool copy,string label=null){
                if(working||chain.Busy)throw new IOException("Najprv dokonči alebo zastav úlohu.");
                var next=Copy(draft);next.Name=(label??name.Text).Trim();
                if(next.Name.Length==0)throw new IOException("Zadaj názov postupu.");
                ValidateSteps(next);
                var result=chain.SaveLibrary(next,original,copy||original==null);
                Load(result,true);
                wall.Update();var tile=Tile;
                if(tile!=null&&tile.Choices.Items.Contains("Postup • "+result.Name))tile.Choices.SelectedItem="Postup • "+result.Name;
                Note("Uložené   •   "+result.Name);
            }
            void Duplicate(){
                ValidateSteps(draft);
                string proposed=name.Text.Trim();
                if(original!=null&&proposed==original){
                    var target=draft.Steps.FirstOrDefault(x=>x.Op==commands[1]);
                    if(target!=null&&draft.Steps.Last().Op==commands[7])proposed=target.Target+" · Reels";
                }
                if(proposed.Length==0)proposed="Nový postup";
                string root=proposed.Substring(0,Math.Min(113,proposed.Length));int index=2;
                while(chain.SavedNames.Contains(proposed,StringComparer.OrdinalIgnoreCase))proposed=root+" ("+(index++)+")";
                var dialog=new Window{Owner=View,Title="Uložiť ako nový",Width=430,Height=222,Background=night,Foreground=white,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var grid=GridOf("29,49,26,*","*");grid.Margin=new Thickness(18);dialog.Content=grid;
                At(grid,T("Názov nového postupu",15,white,true));
                var field=Field(120);field.Text=proposed.Substring(0,Math.Min(120,proposed.Length));At(grid,field,1);
                var info=T("Pôvodný postup ostane zachovaný. Kópia nemá časovač.",12,muted);At(grid,info,2);
                var ok=Button("Uložiť kópiu",()=>{
                    if(String.IsNullOrWhiteSpace(field.Text)||chain.SavedNames.Contains(field.Text.Trim(),StringComparer.OrdinalIgnoreCase)){
                        info.Text="Zadaj jedinečný názov.";info.Foreground=orange;return;
                    }
                    dialog.DialogResult=true;
                },"Primary");ok.IsDefault=true;
                var cancel=Button("Zrušiť",()=>dialog.DialogResult=false,"Ghost");cancel.IsCancel=true;
                var row=Row(cancel,ok);row.HorizontalAlignment=HorizontalAlignment.Right;At(grid,row,3);
                dialog.Loaded+=(s,e)=>{field.Focus();field.SelectAll();};
                if(dialog.ShowDialog()==true)Store(true,field.Text);
            }
            void Delete(){
                if(original==null)throw new IOException("Vyber uložený postup.");
                if(MessageBox.Show(View,"Odstrániť „"+original+"“ vrátane rozpísaných zmien?","Odstrániť postup",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                chain.DeleteLibrary(original);
                var next=chain.LibraryPlans().FirstOrDefault();Load(next??New(),next!=null);wall.Update();
                Note("Postup odstránený.");
            }
            void Test(int index,bool safeTest=false){
                var plan=Copy(draft);plan.Armed=false;plan.Daily=false;plan.Name=name.Text.Trim();
                if(plan.Name=="")plan.Name="Test";
                if(index>=0)plan.Steps=new List<Chain.Step>{plan.Steps[index]};
                ValidateSteps(plan);
                if(index>=0&&plan.Steps.Any(x=>x.Op=="Post reel"||x.Op=="Post story"))safeTest=true;
                if(safeTest){
                    if(MessageBox.Show(View,"Test zastavi pred prvym zverejnenim. Ak sa prenesie medium, kopia zostane vo Fotkach; PC original nezmaze. Pokracovat?","Test bez publikovania",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    Work(()=>chain.RunDryPlan(plan),"Test bez publikovania",false,true);
                }else Work(()=>chain.RunPlan(plan),index>=0?"Testujem krok "+(index+1):"Spustam postup",false,true);
            }
            void CheckDraft(){
                var plan=Copy(draft);plan.Name=name.Text.Trim();
                var errors=chain.Preflight(plan,Tile!=null&&Tile.P!=null&&Tile.P.ready);
                MessageBox.Show(View,errors.Length==0?"Kontrola nastaveni presla. Skutocne obrazovky overi test bez publikovania.":String.Join("\n",errors),
                    "Kontrola pripravenosti",MessageBoxButton.OK,errors.Length==0?MessageBoxImage.Information:MessageBoxImage.Warning);
            }
            async void Work(Func<Task> action,string text,bool reload,bool executing=false){
                if(working||Hub.InUse(id)||Hub.sending||Hub.running){Note("Prebieha iná úloha. Počkaj na jej dokončenie.",true);return;}
                if(Tile==null||Tile.P==null||!Tile.P.ready){Note("Obnov spojenie s iPhonom cez USB.",true);return;}
                working=true;wall.m.CancelTouches();wall.m.group.Checked=false;
                SetEnabled();Note(text);
                try{
                    await action();
                    if(closed)return;
                    if(reload){
                        var old=container.SelectedItem;
                        container.ItemsSource=chain.Containers;container.SelectedItem=old;PaintSteps();
                        Note("Načítané kontajnery   •   "+chain.Containers.Length);
                    }else Note("Akcia skončila. Skontroluj obraz iPhonu.");
                    if(executing)Hub.StepStatus(id,"Hotovo   •   pokračuj ručne");
                }catch(OperationCanceledException){Note("Zastavené. Ovládanie je opäť ručné.");if(executing&&!closed)Hub.StepStatus(id,message.Text);}
                catch(Exception e){Note(e.GetBaseException().Message,true);if(executing&&!closed&&chain.Failure==null)Hub.StepStatus(id,"Chyba   •   "+message.Text);}
                finally{working=false;if(!closed)SetEnabled();}
            }
            void SetEnabled(){
                bool busy=working||chain.Busy;
                edit.IsEnabled=files.IsEnabled=start.IsEnabled=!busy;
                stop.IsEnabled=chain.Busy;
                bool canRetry=!busy&&Hub.CanRetry(id);
                retry.Visibility=canRetry?Visibility.Visible:Visibility.Collapsed;
                if(canRetry)retry.ToolTip=Hub.RetryDescription(id);
            }
            void Tick(){
                if(closed||chain==null)return;
                RefreshDevices();SetEnabled();if(scheduleRevision!=chain.ScheduleRevision){scheduleRevision=chain.ScheduleRevision;RefreshList();}
                var t=Tile;var p=t==null?null:t.P;
                if(p==null||!p.ready||p.IsDisposed){
                    preview.Source=null;lastFrame=-1;state.Text="Odpojený   •   obnov USB";return;
                }
                string text=Hub.QuickStatus(id);
                state.Text=text.Length==0?"Pripojený   •   USB "+p.id:text;state.ToolTip=state.Text;
                if(p==lastPhone&&p.frames==lastFrame||View.WindowState==WindowState.Minimized)return;
                try{
                    preview.Source=p.EditorFrame(preview.Source as WriteableBitmap);
                    lastFrame=p.frames;lastPhone=p;
                }catch(Exception e){state.Text=e.GetBaseException().Message;}
            }
            internal void Smoke(){
                if(!wall.mock||testingRoot==null)throw new InvalidOperationException();
                var template=chain.MakePlan("Container 8",true);
                if(template.Steps.Count!=5||template.Steps[2].Op!=commands[4])throw new Exception("Template");
                Load(template,false);Move(0,1);Move(1,0);
                if(draft.Steps[1].Op!=commands[1]||steps.Children.Count!=5)throw new Exception("Editor reorder");
                Tick();if(preview.Source==null)throw new Exception("Missing live preview");
                Note("Testovacia zostava   •   šablóna Reels na simulovanom iPhone");
                stepArea.ScrollToTop();View.UpdateLayout();
                var image=new RenderTargetBitmap((int)View.ActualWidth,(int)View.ActualHeight,96,96,PixelFormats.Pbgra32);
                image.Render(View);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using(var output=File.Create("editor-test.png"))png.Save(output);
                Load(New(),false);choice.SelectedIndex=8;Add();choice.SelectedIndex=4;Add();
                var row=(W.Grid)((Border)steps.Children[0]).Child;
                row.Children.OfType<W.ComboBox>().Last().SelectedIndex=5;
                var wait=(W.ComboBox)row.Children.OfType<StackPanel>().First().Children[0];
                wait.SelectedItem="Po 5 s";if(draft.Steps[0].AfterSeconds!=5)throw new Exception("5 s selection");
                wait.SelectedItem="Hneď";if(draft.Steps[0].AfterSeconds!=0)throw new Exception("Zero delay");
                wait.SelectedItem="Po 10 s";if(draft.Steps[0].AfterSeconds!=10||draft.Steps[0].MaxAfterSeconds!=10)throw new Exception("Fixed delay");
                wait.ApplyTemplate();
                var rangeInput=wait.Template.FindName("PART_EditableTextBox",wait) as W.TextBox;
                if(rangeInput==null)throw new Exception("Editable delay field");
                rangeInput.Text="5-10";
                if(draft.Steps[0].AfterSeconds!=5||draft.Steps[0].MaxAfterSeconds!=10)throw new Exception("Range delay selection");
                Move(0,1);Move(1,0);
                string a="UI A "+Guid.NewGuid().ToString("N").Substring(0,6),b=a+" copy";
                name.Text=a;Store(false);Store(true,b);
                if(!chain.SavedNames.Contains(a)||!chain.SavedNames.Contains(b))throw new Exception("Editor save as");
                var copy=chain.NamedPlan(b).Steps[0];
                if(copy.Op!=commands[8]||copy.AfterSeconds!=5||copy.MaxAfterSeconds!=10||copy.Condition!=5)throw new Exception("Popidu delay persistence");
                chain.DeleteLibrary(b);chain.DeleteLibrary(a);Load(New(),false);
                if(chain.CanWatch){
                    choice.SelectedItem="Post reel";Add();
                    var postCard=(W.Grid)((Border)steps.Children[0]).Child;
                    var postControls=postCard.Children.OfType<StackPanel>().Single(x=>x.Children.OfType<W.CheckBox>().Any());
                    var publish=postControls.Children.OfType<W.CheckBox>().First();publish.IsChecked=true;publish.RaiseEvent(new RoutedEventArgs(W.CheckBox.ClickEvent));
                    string captions=Path.Combine(testingRoot,"captions-test.txt");File.WriteAllLines(captions,new[]{"Testing caption #test \U0001F60D"});
                    postControls.Children.OfType<W.Grid>().Single().Children.OfType<W.TextBox>().Single().Text=captions;
                    var randomEmoji=postControls.Children.OfType<W.CheckBox>().Last();randomEmoji.IsChecked=true;randomEmoji.RaiseEvent(new RoutedEventArgs(W.CheckBox.ClickEvent));
                    postControls.Children.OfType<W.TextBox>().First().Text="\U0001F525";
                    var previewActions=postControls.Children.OfType<StackPanel>().Single();
                    var previewButton=previewActions.Children.OfType<W.Button>().First();
                    previewButton.RaiseEvent(new RoutedEventArgs(W.Button.ClickEvent));
                    if(postControls.Children.OfType<W.TextBox>().Last().Text!="Testing caption #test \U0001F525"||
                        !previewActions.Children.OfType<W.Button>().Last().IsEnabled)throw new Exception("Caption emoji preview UI");
                    View.UpdateLayout();
                    var emojiImage=new RenderTargetBitmap((int)View.ActualWidth,(int)View.ActualHeight,96,96,PixelFormats.Pbgra32);
                    emojiImage.Render(View);
                    var emojiPng=new PngBitmapEncoder();emojiPng.Frames.Add(BitmapFrame.Create(emojiImage));
                    using(var output=File.Create("emoji-preview-test.png"))emojiPng.Save(output);

                    choice.SelectedItem="Post story";Add();
                    var storyCard=(W.Grid)((Border)steps.Children[1]).Child;
                    var storyOptions=storyCard.Children.OfType<StackPanel>().Single(x=>x.Children.OfType<W.TextBox>().Any());
                    var storyFiles=storyOptions.Children.OfType<W.Grid>().Select(x=>x.Children.OfType<W.TextBox>().Single()).ToArray();
                    string domains=Path.Combine(testingRoot,"story-domains.txt");
                    File.WriteAllText(domains,"example.com");
                    if(storyFiles.Length!=1)throw new Exception("Unexpected Story field");storyFiles[0].Text=domains;
                    var storyActions=storyOptions.Children.OfType<StackPanel>().Single();
                    storyActions.Children.OfType<W.Button>().First().RaiseEvent(new RoutedEventArgs(W.Button.ClickEvent));
                    if(storyOptions.Children.OfType<W.TextBox>().Single().Text!="https://example.com/")throw new Exception("Story link UI preview");
                    ((FrameworkElement)steps.Children[1]).BringIntoView();View.UpdateLayout();
                    var storyImage=new RenderTargetBitmap((int)View.ActualWidth,(int)View.ActualHeight,96,96,PixelFormats.Pbgra32);
                    storyImage.Render(View);
                    var storyPng=new PngBitmapEncoder();storyPng.Frames.Add(BitmapFrame.Create(storyImage));
                    using(var output=File.Create("story-preview-test.png"))storyPng.Save(output);

                    name.Text=a;Store(false);
                    if(chain.NamedPlan(a).Steps[1].StoryLinkFile!=domains)throw new Exception("Story TXT persistence");
                    var savedPost=chain.NamedPlan(a).Steps[0];
                    if(!savedPost.PublishReel||savedPost.ReelCaptionFile!=captions||!savedPost.PreviewRandomEmoji||savedPost.PreviewEmojiList!="\U0001F525")throw new Exception("Post Reel options persistence");
                    if(!chain.NamedPlan(a).Steps.Select(step=>step.Op).SequenceEqual(new[]{"Post reel","Post story"}))throw new Exception("Post reel persistence");
                    chain.DeleteLibrary(a);Load(New(),false);
                    choice.SelectedItem="Prezerať feed ručne";Add();
                    choice.SelectedItem="Prezerať Reels ručne";Add();name.Text=a;Store(false);
                    var review=chain.NamedPlan(a);
                    if(review.Steps.Count!=2||!review.Steps.All(s=>Chain.IsManualReview(s)))throw new Exception("Manual review persistence");
                    try{chain.ScheduleFor(review.Id,DateTime.Now.AddHours(1),0,false,true,false);throw new Exception("Unattended manual review accepted");}
                    catch(IOException){}
                    chain.DeleteLibrary(a);Load(New(),false);
                    choice.SelectedItem="Change Bio";Add();
                    choice.SelectedItem="Change Name";Add();
                    for(int j=0;j<2;j++){
                        var card=(W.Grid)((Border)steps.Children[j]).Child;
                        var options=card.Children.OfType<StackPanel>().Single(x=>x.Children.OfType<W.TextBox>().Count()==2);
                        var profileInputs=options.Children.OfType<W.TextBox>().ToArray();
                        profileInputs[0].Text="demo.profile";profileInputs[1].Text=j==0?"Bio for this plan":"Anna Novak";
                    }
                    name.Text=a;Store(false);
                    var profilePlan=chain.NamedPlan(a);
                    if(profilePlan.Steps.Count!=2||profilePlan.Steps[0].ProfileText!="Bio for this plan"||profilePlan.Steps[1].ProfileText!="Anna Novak"||profilePlan.Steps[1].BioUser!="demo.profile")
                        throw new Exception("Profile direct text persistence");
                    try{chain.ScheduleFor(profilePlan.Id,DateTime.Now.AddHours(1),0,false,true,false);throw new Exception("Unattended profile change accepted");}catch(IOException){}
                    ((FrameworkElement)steps.Children[1]).BringIntoView();View.UpdateLayout();
                    var profileImage=new RenderTargetBitmap((int)View.ActualWidth,(int)View.ActualHeight,96,96,PixelFormats.Pbgra32);
                    profileImage.Render(View);
                    var profilePng=new PngBitmapEncoder();profilePng.Frames.Add(BitmapFrame.Create(profileImage));
                    using(var output=File.Create("profile-text-test.png"))profilePng.Save(output);
                    Console.WriteLine("PASS Change Bio and Name direct text editor and plan storage");
                    chain.DeleteLibrary(a);Load(New(),false);
                    choice.SelectedIndex=9;Add();
                    var group=((W.Grid)((Border)steps.Children[0]).Child).Children.OfType<W.Grid>().Single();
                    var inputs=group.Children.OfType<W.TextBox>().ToArray();
                    if(inputs.Length!=7)throw new Exception("Movie controls");
                    var tapArea=group.Children.OfType<StackPanel>().Single();
                    var toggle=tapArea.Children.OfType<W.CheckBox>().Single();
                    toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(W.CheckBox.ClickEvent));
                    var tapBoxes=tapArea.Children.OfType<W.Grid>().Single().Children.OfType<W.TextBox>().ToArray();
                    tapBoxes[0].Text="8";tapBoxes[1].Text="45";tapBoxes[2].Text="80";
                    inputs[0].Text="24";inputs[5].Text="17";inputs[6].Text="33";
                    name.Text=a;Store(false);
                    var movie=chain.NamedPlan(a).Steps.Single().Movie;
                    if(!movie.DoubleTap.Enabled||movie.DoubleTap.Low!=8||movie.DoubleTap.High!=45||movie.DoubleTap.Chance!=80)throw new Exception("Double tap persistence");
                    if(movie.Minutes!=24||movie.Explore!=17||movie.Longer!=33)throw new Exception("Movie persistence");
                    chain.DeleteLibrary(a);Load(New(),false);
                }
            }
        }
        internal void EditorSmoke(string identity){
            if(!mock||testingRoot==null)throw new InvalidOperationException();
            EditLibrary(identity);
            var view=libraryView;
            if(view==null)throw new Exception("Editor not open");
            view.View.UpdateLayout();view.Smoke();view.View.Close();
        }
    }
}


