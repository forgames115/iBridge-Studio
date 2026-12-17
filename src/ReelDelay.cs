using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Globalization;
using W=System.Windows.Controls;
using F=System.Windows.Forms;

partial class MultiBridge {
    bool stagger;
    void ClearScrolls(){
        foreach(var p in phones.ToArray())p.ClearScroll();
    }
    static int[] Seconds(string text){
        var parts=(text??"").Split(';');
        if(parts.Length>16)return null;
        var times=new List<int>();
        foreach(var part in parts){
            decimal value;
            if(!decimal.TryParse(part.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)
                ||value>30||value<0||value*1000!=decimal.Truncate(value*1000))return null;
            times.Add((int)(value*1000));
        }
        return times.ToArray();
    }
    static int[] RangeTimes(Place p){
        var lo=Seconds(p.ScrollMin);var hi=Seconds(p.ScrollMax);
        if(lo==null||hi==null||lo.Length!=1||hi.Length!=1||lo[0]>hi[0])return null;
        return new[]{lo[0],hi[0]};
    }
    partial class Wall {
        void DelayDialog(){
            m.CancelTouches();
            var dialog=new System.Windows.Window{Title="Reels · Odstup posunov",Owner=this,Width=680,
                Background=night,Foreground=white,SizeToContent=System.Windows.SizeToContent.Height,
                WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner,ResizeMode=System.Windows.ResizeMode.NoResize};
            var panel=new W.StackPanel{Margin=new System.Windows.Thickness(22)};
            dialog.Content=panel;
            panel.Children.Add(T("Spoločné gestá na Reels",21,white,true));
            var enabled=new W.CheckBox{Content="Posúvať ostatné iPhony s odstupom",IsChecked=layout.Stagger,
                Margin=new System.Windows.Thickness(0,18,0,12)};
            panel.Children.Add(enabled);
            var help=T("Telefón pod myšou reaguje hneď. Pri každom posune vyberie každý ďalší iPhone nový čas v rozsahu Od – Do. Pre pevné poradie vypni Náhodne a zadaj napr. 1; 2; 1,5.",13,muted);
            help.TextWrapping=System.Windows.TextWrapping.Wrap;panel.Children.Add(help);
            var fields=new Dictionary<Tile,Func<Place>>();
            const string widths="*,110,85,85,160";
            var header=GridOf("28",widths);header.Margin=new System.Windows.Thickness(0,14,0,0);
            string[] labels={"iPhone","Náhodne","Od (s)","Do (s)","Poradie (s)"};
            for(int i=0;i<labels.Length;i++)At(header,T(labels[i],12,muted),0,i);
            panel.Children.Add(header);
            foreach(var tile in tiles.Values){
                var row=GridOf("38",widths);row.Margin=new System.Windows.Thickness(0,5,0,0);
                var pos=tile.Pos;
                Func<string,W.TextBox> field=value=>new W.TextBox{Text=value,MaxLength=128,Margin=new System.Windows.Thickness(0,0,8,0),VerticalContentAlignment=System.Windows.VerticalAlignment.Center};
                var low=field(pos.ScrollMin??"3");var high=field(pos.ScrollMax??"5");var input=field(pos.ScrollTimes??"0");
                var toggle=new W.CheckBox{IsChecked=pos.RandomScroll,Style=(System.Windows.Style)FindResource("Switch"),VerticalAlignment=System.Windows.VerticalAlignment.Center};
                Action update=()=>{
                    bool random=toggle.IsChecked==true;
                    low.IsEnabled=high.IsEnabled=random;input.IsEnabled=!random;
                    low.Opacity=high.Opacity=random?1:.35;input.Opacity=random?.35:1;
                };
                toggle.Click+=(o,e)=>update();update();
                At(row,T(tile.D.Name,14,white,true));At(row,toggle,0,1);At(row,low,0,2);At(row,high,0,3);At(row,input,0,4);
                fields[tile]=()=>new Place{RandomScroll=toggle.IsChecked==true,ScrollMin=low.Text.Trim(),ScrollMax=high.Text.Trim(),ScrollTimes=input.Text.Trim()};
                panel.Children.Add(row);
            }
            var note=T(fields.Count==0?"Najprv pripoj telefóny.":"Koliesko alebo zvislý ťah v strede videa. Esc zruší čakajúce posuny.",12,muted);
            note.TextWrapping=System.Windows.TextWrapping.Wrap;note.Margin=new System.Windows.Thickness(0,14,0,16);panel.Children.Add(note);
            panel.Children.Add(Row(Btn("Zrušiť",()=>dialog.Close(),"Ghost"),Btn("Uložiť",()=>{
                var values=fields.ToDictionary(pair=>pair.Key,pair=>pair.Value());
                foreach(var pair in values){
                    var v=pair.Value;
                    if(v.RandomScroll?RangeTimes(v)==null:Seconds(v.ScrollTimes)==null){
                        note.Text=pair.Key.D.Name+(v.RandomScroll?" · Zadaj 0 až 30 sekúnd. Od musí byť menšie alebo rovné Do.":" · Zadaj 1 až 16 časov od 0 do 30 s oddelených bodkočiarkou.");
                        return;
                    }
                }
                m.CancelTouches();m.stagger=layout.Stagger=enabled.IsChecked==true;
                foreach(var pair in values){
                    var dst=pair.Key.Pos;var v=pair.Value;dst.RandomScroll=v.RandomScroll;
                    if(v.RandomScroll){dst.ScrollMin=v.ScrollMin;dst.ScrollMax=v.ScrollMax;}
                    else dst.ScrollTimes=v.ScrollTimes;
                    pair.Key.P.ConfigureDelay(dst);
                }
                Save();dialog.Close();
            },"Primary")));
            dialog.ShowDialog();
        }
    }
    partial class Phone {
        int[] intervals=new[]{0};
        int intervalIndex;
        bool rangeMode;
        readonly Random delayRandom=new Random(Guid.NewGuid().GetHashCode());
        internal void ConfigureDelay(Place p){
            SetTimes(p.ScrollTimes);
            if(!p.RandomScroll)return;
            intervals=RangeTimes(p)??new[]{0,0};rangeMode=true;
        }
        internal void SetTimes(string value){rangeMode=false;intervals=Seconds(value)??new[]{0};intervalIndex=0;}
        int NextInterval(){
            if(rangeMode)return delayRandom.Next(intervals[0],intervals[1]+1);
            int d=intervals[intervalIndex];
            intervalIndex=(intervalIndex+1)%intervals.Length;return d;
        }
        sealed class Sample {internal Point At;internal int Time;}
        sealed class PendingScroll {
            internal Phone Source;
            internal long Due;
            internal byte[] Wheel;
            internal List<Sample> Path;
            internal Size Native;
            internal int Index;
            internal long Started;
        }
        readonly Queue<PendingScroll> scrolls=new Queue<PendingScroll>();
        static readonly Stopwatch timeline=Stopwatch.StartNew();
        F.Timer replay;
        bool OnReels(){
            Metadata d;
            var frame=box.Image as Bitmap;
            return ready&&!closed&&!navigating&&frame!=null&&host.known.TryGetValue(id,out d)&&IgModel(d.Model)
                &&Chain.ReelsBar(frame)&&Chain.InstagramMouseBar(frame);
        }
        internal void ClearScroll(){
            if(replay!=null)replay.Stop();
            if(scrolls.Count>0){
                var item=scrolls.Peek();
                if(item.Index>0)Send(Up(item.Path[item.Index-1].At));
                scrolls.Clear();
            }
        }
        static byte[] Up(Point at){var packet=new byte[6];WritePointer(packet,0,0,at);return packet;}
        void QueueScroll(PendingScroll item){
            if(scrolls.Count>=32){ClearScroll();return;}
            if(replay==null){
                replay=new F.Timer{Interval=15};
                replay.Tick+=(s,e)=>PlayNext();
                box.Disposed+=(s,e)=>{ClearScroll();replay.Dispose();replay=null;};
            }
            scrolls.Enqueue(item);
            replay.Start();
        }
        void PlayNext(){
            if(scrolls.Count==0){replay.Stop();return;}
            var item=scrolls.Peek();var src=item.Source;
            long now=timeline.ElapsedMilliseconds;
            if(!host.group.Checked||!host.stagger||item.Native!=new Size(w,h)||!src.OnReels()||!OnReels()
                ||!host.Targets(src).Contains(this)){ClearScroll();return;}
            if(now<item.Due){replay.Interval=(int)Math.Min(90,item.Due-now);return;}
            replay.Interval=15;
            if(item.Index==0&&now-item.Due>2000){ClearScroll();return;}
            if(item.Wheel!=null)Send(item.Wheel);
            else{
                if(item.Index==0)item.Started=now;
                var path=item.Path;
                while(item.Index<path.Count&&path[item.Index].Time<=now-item.Started){
                    var data=new byte[6];WritePointer(data,0,1,path[item.Index++].At);Send(data);
                }
                if(item.Index<path.Count)return;
                Send(Up(path.Last().At));
            }
            scrolls.Dequeue();if(scrolls.Count==0)replay.Stop();
        }
        void FinishScroll(DragSession s){
            if(s==null||s.Origin!=this||!s.Buffer)return;
            foreach(var peer in s.Peers){
                var dest=peer.Target;var path=peer.Path;
                if(timeline.ElapsedMilliseconds-s.Begin>2000||path==null||path.Count==0||!OnReels()||!dest.OnReels())continue;
                int dx=Math.Abs(path.Last().At.X-path[0].At.X),dy=Math.Abs(path.Last().At.Y-path[0].At.Y);
                bool vertical=dy>peer.Native.Height*.045&&dy>dx;
                if(!vertical)dest.ClearScroll();
                dest.QueueScroll(new PendingScroll{Source=this,Native=peer.Native,Path=path,
                    Due=s.Begin+(vertical?dest.NextInterval():0)});
            }
        }
        internal static void DelayTests(Action<bool> check){
            check(Seconds("1; 2; 1,5").SequenceEqual(new[]{1000,2000,1500}));
            check(Seconds("0;30;0.125").SequenceEqual(new[]{0,30000,125}));
            foreach(string bad in new[]{"","-1","1;","30.01","0.0001","oops","1;;2"})check(Seconds(bad)==null);
        }
    }
}
