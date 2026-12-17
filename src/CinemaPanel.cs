using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using W=System.Windows.Controls;

partial class MultiBridge {
    partial class Wall {
        Popup cinemaPopup;
        Tile cinemaTile;
        StackPanel cinemaFields;
        TextBlock cinemaState;
        W.Button cinemaStart,cinemaStop,groupCinemaArrow;
        TextBlock audience;
        W.CheckBox cinemaMouse;
        readonly W.TextBox[] cinemaNumbers=new W.TextBox[3];
        readonly W.Slider[] cinemaRates=new W.Slider[4];

        void AddCinemaOptions(Tile t,StackPanel strip,StackPanel list,Popup menu){
            var arrow=Btn("▾",()=>OpenCinema(t,t==null?groupCinemaArrow:t.CinemaArrow),null,"Nastaviť sledovanie Reels");
            if(t==null)groupCinemaArrow=arrow;else t.CinemaArrow=arrow;arrow.Foreground=purple;arrow.FontSize=12;
            arrow.Padding=new Thickness(5,5,5,5);arrow.Margin=new Thickness(0,0,4,0);
            strip.Children.Add(arrow);
            var entry=Btn("Nastaviť sledovanie…",()=>{
                menu.IsOpen=false;
                OpenCinema(t,menu.PlacementTarget);
            },"Ghost");
            entry.Foreground=purple;entry.HorizontalContentAlignment=HorizontalAlignment.Left;
            list.Children.Add(entry);
        }
        void OpenCinema(Tile t,UIElement anchor){
            if(anchor==null||!anchor.IsVisible||m.group.Checked!=(t==null)||closing)return;
            if(cinemaPopup==null)BuildCinema();
            audience.Text=t==null?"Označené telefóny · samostatné sledovanie":t.D.Name+" · samostatné sledovanie";
            cinemaTile=t;cinemaMouse.IsChecked=m.softMouse;
            cinemaPopup.PlacementTarget=anchor;
            cinemaPopup.IsOpen=true;
            UpdateCinemaTools();
        }
        static TextBlock CinemaHint(string s){
            var text=T(s,12,muted);text.TextWrapping=TextWrapping.Wrap;
            text.TextTrimming=TextTrimming.None;text.Margin=new Thickness(0,2,0,8);
            return text;
        }
        void BuildCinema(){
            cinemaPopup=new Popup{Placement=PlacementMode.Bottom,VerticalOffset=6,StaysOpen=false,AllowsTransparency=true};
            var panel=new StackPanel{Width=312};
            var header=GridOf("Auto","*,Auto");
            At(header,T("Sledovanie Reels",17,white,true));
            At(header,Mini("\uE711","Zavrieť nastavenia",()=>cinemaPopup.IsOpen=false),0,1);
            panel.Children.Add(header);
            audience=CinemaHint("");panel.Children.Add(audience);
            cinemaFields=new StackPanel();panel.Children.Add(cinemaFields);
            var numbers=GridOf("Auto,Auto","*,10,*,10,*");
            string[] labels={"Dĺžka (min)","Od (s)","Do (s)"};
            int[] initial={layout.CinemaMinutes,layout.CinemaMin,layout.CinemaMax};
            for(int i=0;i<3;i++){
                var field=cinemaNumbers[i]=new W.TextBox{Text=Math.Max(1,Math.Min(180,initial[i])).ToString(),
                    MaxLength=3,Background=Brushes.Transparent,Foreground=white,CaretBrush=white,
                    SelectionBrush=purple,BorderThickness=new Thickness(0),FontSize=15,
                    FontWeight=FontWeights.SemiBold,ToolTip=labels[i]+"   ·   1 – 180"};
                System.Windows.Automation.AutomationProperties.SetName(field,labels[i]);
                field.GotKeyboardFocus+=(s,e)=>field.SelectAll();
                field.TextChanged+=(s,e)=>UpdateCinemaTools();
                var box=Box(field,night,7,7);box.Margin=new Thickness(0,4,0,6);
                field.GotKeyboardFocus+=(s,e)=>box.BorderBrush=purple;
                field.LostKeyboardFocus+=(s,e)=>box.BorderBrush=line;
                At(numbers,T(labels[i],12,muted),0,2*i);At(numbers,box,1,2*i);
            }
            cinemaFields.Children.Add(numbers);
            cinemaFields.Children.Add(CinemaHint("Čas na jednom videu sa vyberá náhodne v zadanom rozsahu."));
            string[] names={"Šanca preskočiť 4 videá za sebou","Pozrieť aspoň","Prejsť na Lupu","Dvojnásobný čas"};
            int[] rates={layout.CinemaBurst,layout.CinemaPercent,layout.CinemaExplore,layout.CinemaLonger};
            for(int i=0;i<4;i++){
                var row=GridOf("Auto,Auto","*,Auto");
                var value=T("",13,purple,true);At(row,T(names[i],13,white,true));At(row,value,0,1);
                var slider=cinemaRates[i]=new W.Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,
                    IsMoveToPointEnabled=true,Height=26,Value=Math.Max(0,Math.Min(100,rates[i]))};
                System.Windows.Automation.AutomationProperties.SetName(slider,names[i]);
                value.Text=(int)slider.Value+" %";
                slider.ValueChanged+=(s,e)=>value.Text=(int)e.NewValue+" %";
                At(row,slider,1);Grid.SetColumnSpan(slider,2);cinemaFields.Children.Add(row);
            }
            cinemaFields.Children.Add(CinemaHint("Minimum platí pre bežné sledovanie. Ak dĺžku videa nemožno zistiť, použijú sa nastavené sekundy."));
            cinemaMouse=new W.CheckBox{Content="Jemné dotyky myšou v Instagrame",IsChecked=m.softMouse,
                ToolTip="Mierne upraví dotyk pri ručnom kliknutí bez vibrácií.",Margin=new Thickness(0,5,0,12)};
            cinemaMouse.Click+=(s,e)=>{m.softMouse=layout.SoftMouse=cinemaMouse.IsChecked==true;Save();};
            panel.Children.Add(cinemaMouse);
            var rings=new W.CheckBox{Content="Zobraziť dotyky na displeji",IsChecked=m.showTouchRing,Margin=new Thickness(0,0,0,9)};
            rings.Click+=(s,e)=>{m.showTouchRing=layout.TouchRing=rings.IsChecked==true;Save();};
            panel.Children.Add(rings);
            var zoom=Btn("Zväčšiť ikony · Like a repost",()=>{var t=cinemaTile;cinemaPopup.IsOpen=false;if(t!=null)OpenReelZoom(t);},"Ghost");
            zoom.Margin=new Thickness(0,0,0,5);panel.Children.Add(zoom);
            cinemaPopup.Opened+=(s,e)=>zoom.Visibility=cinemaTile==null?Visibility.Collapsed:Visibility.Visible;
            cinemaState=CinemaHint("");cinemaState.MinHeight=18;panel.Children.Add(cinemaState);
            var actions=GridOf("Auto","*,8,*");
            cinemaStart=Btn("▶   Spustiť",BeginCinema,"Primary");
            cinemaStop=Btn("■   Zastaviť",()=>{StopCinema();UpdateCinemaTools();},"Danger");
            At(actions,cinemaStart);At(actions,cinemaStop,0,2);panel.Children.Add(actions);
            panel.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){
                    e.Handled=true;
                    if(CinemaRunning)StopCinema();else cinemaPopup.IsOpen=false;
                    UpdateCinemaTools();
                }
            };
            var scroll=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=Math.Max(210,Math.Min(710,SystemParameters.WorkArea.Height*.80))};
            cinemaPopup.Child=Box(scroll,Ink("#171B2A"),13,16);
            cinemaPopup.Opened+=(s,e)=>{if(CinemaRunning)cinemaStop.Focus();else cinemaNumbers[0].Focus();};
            cinemaPopup.Closed+=(s,e)=>{cinemaTile=null;cinemaPopup.PlacementTarget=null;};
        }
        string ReadCinema(out int[] n){
            n=new int[3];
            for(int i=0;i<n.Length;i++)
                if(!int.TryParse(cinemaNumbers[i].Text,out n[i])||n[i]<1||n[i]>180)
                    return "Zadaj celé čísla od 1 do 180.";
            return n[1]>n[2]?"Čas „Od“ nesmie byť väčší ako „Do“.":"";
        }
        void BeginCinema(){
            int[] n;
            if(CinemaRunning||m.group.Checked!=(cinemaTile==null)||closing||checking||loading||m.Studio().Busy||
               !(cinemaTile==null?instagramGroup:cinemaTile.Instagram).IsEnabled||ReadCinema(out n)!="")return;
            layout.CinemaExplore=(int)cinemaRates[2].Value;layout.CinemaLonger=(int)cinemaRates[3].Value;
            layout.CinemaMinutes=n[0];layout.CinemaMin=n[1];layout.CinemaMax=n[2];
            layout.CinemaBurst=(int)cinemaRates[0].Value;layout.CinemaPercent=(int)cinemaRates[1].Value;
            Save();
            StartCinema(cinemaTile,n[0],n[1],n[2],layout.CinemaBurst,layout.CinemaPercent);
            UpdateCinemaTools();
        }
        void UpdateCinemaTools(){
            if(cinemaPopup==null||!cinemaPopup.IsOpen)return;
            var anchor=cinemaPopup.PlacementTarget;
            if(closing||anchor==null||!anchor.IsVisible||cinemaTile!=null&&!tiles.Values.Contains(cinemaTile)||m.group.Checked!=(cinemaTile==null)){
                cinemaPopup.IsOpen=false;return;
            }
            bool playing=CinemaRunning;
            int[] n;string error=ReadCinema(out n);
            cinemaFields.IsEnabled=!playing;
            cinemaStart.IsEnabled=!playing&&error==""&&(cinemaTile==null?instagramGroup:cinemaTile.Instagram).IsEnabled;
            cinemaStop.IsEnabled=playing;
            cinemaState.Foreground=playing?green:error!=""?orange:muted;
            cinemaState.Text=!playing&&error!=""?error:String.IsNullOrEmpty(CinemaStatus)?"Pripravené na sledovanie":CinemaStatus;
        }
    }
}

