using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using W=System.Windows.Controls;

partial class MultiBridge {
    LayoutData touchProfile=new LayoutData();
    partial class Wall {
        void TouchSettings(global::System.Windows.Window parent){
            var dlg=new global::System.Windows.Window{Title="Advanced Touch",Owner=parent,Width=480,Background=night,Foreground=white,
                SizeToContent=global::System.Windows.SizeToContent.Height,WindowStartupLocation=global::System.Windows.WindowStartupLocation.CenterOwner};
            var panel=new W.StackPanel{Margin=new global::System.Windows.Thickness(22)};
            dlg.MaxHeight=global::System.Windows.SystemParameters.WorkArea.Height;dlg.Content=new W.ScrollViewer{Content=panel,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto};
            panel.Children.Add(T("Advanced Touch",21,white,true));
            var trail=new W.CheckBox{Content="Zobraziť dráhu pri zapnutom krúžku dotyku",IsChecked=layout.Trail,Margin=new global::System.Windows.Thickness(0,14,0,14)};
            panel.Children.Add(trail);
            Func<string,int,int,int,string,W.Slider> slider=(label,min,max,value,unit)=>{
                var caption=T("",13,white);
                var control=new W.Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Value=value,Margin=new global::System.Windows.Thickness(0,6,0,14)};
                Action refresh=()=>caption.Text=label+"   ·   "+control.Value.ToString("0")+unit;
                control.ValueChanged+=(o,e)=>refresh();refresh();
                panel.Children.Add(caption);panel.Children.Add(control);return control;
            };
            var gain=slider("Citlivosť ťahu",50,180,layout.Gain," %");
            var inertia=slider("Zotrvačnosť po pustení",0,200,layout.Inertia," ms");
            var pressure=slider("Vizuálny tlak",0,100,layout.Pressure," %");
            var hold=slider("Minimálne stlačenie pri kliknutí",0,900,layout.Hold," ms");
            var variation=new W.CheckBox{Content="Náhodná vizuálna odozva",IsChecked=layout.VaryVisuals,Margin=new global::System.Windows.Thickness(0,0,0,10)};
            panel.Children.Add(variation);
            var low=slider("Od · intenzita odchýlky",0,30,layout.VisualLow," %");
            var high=slider("Do · intenzita odchýlky",0,30,layout.VisualHigh," %");
            Action update=()=>{low.IsEnabled=high.IsEnabled=variation.IsChecked==true;};
            variation.Click+=(o,e)=>update();update();
            low.ValueChanged+=(o,e)=>{if(low.Value>high.Value)high.Value=low.Value;};
            high.ValueChanged+=(o,e)=>{if(high.Value<low.Value)low.Value=high.Value;};
            var info=T("Príklad 3 – 8 %: pri každom dotyku sa mierne zmení veľkosť, jas a doznievanie krúžku aj stopy. Mení sa iba náhľad v PC. Dlhšie stlačenie môže otvoriť ponuku iPhonu.",12,muted);
            info.TextWrapping=global::System.Windows.TextWrapping.Wrap;info.Margin=new global::System.Windows.Thickness(0,0,0,16);panel.Children.Add(info);
            panel.Children.Add(Row(Btn("Predvolené",()=>{gain.Value=100;inertia.Value=hold.Value=0;pressure.Value=50;trail.IsChecked=true;variation.IsChecked=false;low.Value=3;high.Value=8;},"Ghost"),
                Btn("Zrušiť",()=>dlg.Close(),"Ghost"),Btn("Uložiť",()=>{
                    m.CancelTouches();
                    layout.Gain=(int)gain.Value;layout.Inertia=(int)inertia.Value;layout.Hold=(int)hold.Value;
                    layout.VaryVisuals=variation.IsChecked==true;layout.VisualLow=(int)low.Value;layout.VisualHigh=(int)high.Value;
                    layout.Pressure=(int)pressure.Value;layout.Trail=trail.IsChecked==true;m.touchProfile=layout;Save();dlg.Close();
                },"Primary")));
            dlg.ShowDialog();
        }
        readonly Dictionary<string,DateTime> retryAt=new Dictionary<string,DateTime>();
        void RetryOffline(){
            if(m.Studio().Busy||closing)return;
            foreach(var tile in tiles.Values.ToArray()){
                string key=tile.D.Identity;
                if(tile.P!=null&&tile.P.ready){retryAt.Remove(key);continue;}
                DateTime due;
                if(!retryAt.TryGetValue(key,out due)){retryAt[key]=DateTime.UtcNow.AddSeconds(8);continue;}
                if(DateTime.UtcNow<due)continue;
                retryAt[key]=DateTime.UtcNow.AddSeconds(20);
                m.CancelTouches();m.group.Checked=false;Connect(tile);
                Say(tile.D.Name+" · Obnovujem spojenie USB");
            }
        }
    }
    partial class Phone {
        readonly List<PointF> trace60=new List<PointF>();
        void Trace60(PointF p,bool down,Rectangle area){
            if(!ringPressed&&down)trace60.Clear();
            if(host.touchProfile.Trail&&(down||ringPressed)){
                if(trace60.Count>=72)trace60.RemoveAt(0);
                if(trace60.Count==0||trace60.Last()!=p)trace60.Add(p);
            }
            if(trace60.Count>1)box.Invalidate(area);
        }
        static float Clamp60(double n){return (float)Math.Max(0,Math.Min(1,n));}
        PointF Adjust60(DragSession s,PointF p){
            if(s.Button!=1)return p;
            double gain=Math.Max(50,Math.Min(180,host.touchProfile.Gain))*.01;
            var q=new PointF(Clamp60(s.Anchor.X+(p.X-s.Anchor.X)*gain),Clamp60(s.Anchor.Y+(p.Y-s.Anchor.Y)*gain));
            long now=timeline.ElapsedMilliseconds;
            if(q!=s.Last60){
                double dt=Math.Max(12,now-s.Time60);
                s.Speed60=new PointF((float)((q.X-s.Last60.X)/dt),(float)((q.Y-s.Last60.Y)/dt));
                s.Last60=q;s.Time60=now;
                if(Math.Abs(q.X-s.Anchor.X)+Math.Abs(q.Y-s.Anchor.Y)>.014)s.Moved60=true;
            }
            return q;
        }
        async void Finish60(DragSession s){
            if(s.Origin!=this||s.Ending60)return;
            s.Ending60=true;
            try{
                long now=timeline.ElapsedMilliseconds;
                if(s.Button==1&&!s.Moved60){
                    int ms=Math.Min(900,host.touchProfile.Hold)-(int)(now-s.Begin);
                    if(ms>0)await System.Threading.Tasks.Task.Delay(ms);
                }else if(s.Button==1&&s.Moved60&&now-s.Time60<85&&!s.Buffer&&host.touchProfile.Inertia>0){
                    int ms=Math.Min(200,host.touchProfile.Inertia);
                    float dx=Math.Max(-.12f,Math.Min(.12f,s.Speed60.X*ms*.45f));
                    float dy=Math.Max(-.12f,Math.Min(.12f,s.Speed60.Y*ms*.45f));
                    for(int i=1;i<=Math.Max(1,ms/16);i++){
                        await System.Threading.Tasks.Task.Delay(16);
                        if(held!=s||closed||!ready)return;
                        double k=1-Math.Pow(1-i/(double)Math.Max(1,ms/16),2);
                        BroadcastTouch(new PointF(Clamp60(s.Last60.X+dx*k),Clamp60(s.Last60.Y+dy*k)));
                    }
                }
                if(held==s&&ready&&!closed)FinishScroll(s);
            }finally{if(held==s)Release();}
        }
    }
}