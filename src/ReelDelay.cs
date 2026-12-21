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
    // A signed adjustment in thousandths of the display width, independent
    // of pixel density. Count successful mirrored strokes, not queue entries.
    sealed class SwipeLength {
        readonly Random random;
        int remaining;
        internal int Adjustment{get;private set;}
        internal SwipeLength(int seed){random=new Random(seed);Draw();}
        void Draw(){
            int next;
            do{next=random.Next(20,46)*(random.Next(2)==0?-1:1);}
            while(Math.Abs(next-Adjustment)<18);
            Adjustment=next;remaining=random.Next(4,16);
        }
        internal void Completed(){if(--remaining==0)Draw();}
    }
    // A group activation owns one stable displacement per receiving phone.
    // Components are fractions of screen width so portrait aspect cannot stretch them.
    sealed class ScrollPositions {
        readonly Dictionary<int,SwipeLength> lengths=new Dictionary<int,SwipeLength>();
        internal SwipeLength LengthFor(int id){
            SwipeLength value;
            if(!lengths.TryGetValue(id,out value))lengths[id]=value=new SwipeLength(random.Next());
            return value;
        }
        readonly Dictionary<int,PointF> offsets=new Dictionary<int,PointF>();
        readonly Random random;
        readonly double phase;
        internal ScrollPositions():this(Guid.NewGuid().GetHashCode()){}
        internal ScrollPositions(int seed){random=new Random(seed);phase=random.NextDouble()*Math.PI*2;}
        internal PointF Offset(int id,Size size){
            PointF delta;
            if(!offsets.TryGetValue(id,out delta)){
                double angle=phase+offsets.Count*2.39996323+(random.NextDouble()-.5)*.24;
                double radius=.034+random.NextDouble()*.010;
                delta=new PointF((float)(radius*Math.Cos(angle)),(float)(radius*Math.Sin(angle)));
                offsets[id]=delta;
            }
            return new PointF(delta.X,delta.Y*size.Width/size.Height);
        }
    }
    ScrollPositions scrollPositions=new ScrollPositions();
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
            var note=T(fields.Count==0?"Najprv pripoj telefóny.":"Poloha voči myši zostáva počas relácie rovnaká. Každý ďalší iPhone mierne zmení dĺžku ťahu po 4 až 15 posunoch. Esc zruší čakajúce posuny.",12,muted);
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
        // The dashboard scales some previews to just 160-250 px. Sampling
        // every other pixel in those previews misses the thin nav glyphs.
        // Look for a filled second tab and outlines on the three other tabs.
        internal static bool ManualReelsBar(Bitmap frame){
            if(frame==null||frame.Width<150)return false;
            int w=frame.Width,h=frame.Height;
            double aspect=(double)h/w;
            if(Math.Abs(aspect-2.164)>.04&&Math.Abs(aspect-16.0/9)>.04)return false;
            int y=(int)Math.Round(Chain.BarY(frame)*h),r=Math.Max(4,(int)Math.Round(w*.032));
            int step=Math.Max(1,r/10),gaps=0;
            var fills=new double[4];
            for(int i=0;i<4;i++){
                int x=(int)Math.Round(w*(.1+.2*i));
                int total=0;double sum=0;
                for(int dx=-r;dx<r;dx+=step)for(int dy=-r;dy<r;dy+=step){
                    var px=frame.GetPixel(x+dx,y+dy);
                    // Fractional coverage for downsampled white-on-dark icons.
                    sum+=Math.Min(1,Math.Max(0,(Math.Min(px.R,Math.Min(px.G,px.B))-50)/180.0));
                    total++;
                }
                fills[i]=sum/total;
                if(fills[i]<.055||fills[i]>.91)return false;
                var gap=frame.GetPixel(w*(i+1)/5,y);
                if(Math.Max(gap.R,Math.Max(gap.B,gap.G))<100)gaps++;
            }
            return gaps>=3&&fills[1]>=.315&&fills[1]>=Math.Max(fills[0],Math.Max(fills[2],fills[3]))+.055;
        }
        sealed class PendingScroll {
            internal Phone Source;
            internal long Due,Started,Unconfirmed;
            internal Size Native;
            internal int Index,Duration;
            internal Point[] Path;
            internal SwipeLength Length;
            internal bool WheelOnly;
            internal bool Group;
            internal Point Last;
        }
        readonly Queue<PendingScroll> scrolls=new Queue<PendingScroll>();
        static readonly Stopwatch timeline=Stopwatch.StartNew();
        F.Timer replay;
        long settled;
        internal string ScrollLabel(){
            if(scrolls.Count==0)return !host.stagger?"Spoločné gestá":"Reels • odstup "+(rangeMode
                ?(intervals[0]/1000.0).ToString("0.###")+" – "+(intervals[1]/1000.0).ToString("0.###")
                :(intervals[intervalIndex]/1000.0).ToString("0.###"))+" s";
            var first=scrolls.Peek();
            double left=(Math.Max(settled,first.Due)-timeline.ElapsedMilliseconds)/1000.0;
            return (first.Index>0?"Posúvam":left>0?"Posun o "+left.ToString("0.0")+" s":"Overujem Reels")+
                (scrolls.Count>1?"  •  v poradí "+scrolls.Count:"");
        }
        internal bool OnReels(){
            Metadata d;
            return ready&&!closed&&!navigating&&host.known.TryGetValue(id,out d)&&IgModel(d.Model)
                &&ManualReelsBar(box.Image as Bitmap);
        }
        internal void ClearScroll(){
            if(replay!=null)replay.Stop();
            if(scrolls.Count>0){
                var item=scrolls.Peek();
                if(item.Index>0)SendScroll(Up(item.Last),item);
                scrolls.Clear();
            }
            settled=0;
        }
        static byte[] Up(Point at){var packet=new byte[6];WritePointer(packet,0,0,at);return packet;}
        const int StrokeSteps=12,StrokeDuration=215,SettleTime=245;
        // Freeze the input before queueing. Do not query the live cursor during replay.
        static Point[] ScrollPath(Size native,int direction,PointF[] track,double[] from,double[] to,PointF offset){
            var start=track[0];var end=track[track.Length-1];
            double y0=RemapHeight(start.Y,from,to);
            double y1=RemapHeight(end.Y,from,to);
            double span=native.Height>native.Width*2?.43:.48;
            double distance=Math.Abs(y1-y0);
            // Retain full manual strokes. A short flick still needs enough travel
            // to switch videos, even if the pointer only moved a few preview pixels.
            double extension=distance>=.28?0:Math.Max(0,span-distance);
            double ox=offset.X,oy=offset.Y;
            if(ox!=0||oy!=0){
                ox=Math.Max(Math.Min(0,.085-start.X),Math.Min(Math.Max(0,.83-start.X),ox));
                oy=Math.Max(Math.Min(0,.12-y0),Math.Min(Math.Max(0,.86-y0),oy));
            }
            double limit=direction<0?.075:.88;
            extension=Math.Min(extension,Math.Max(0,direction*(limit-(y1+oy))));
            var path=new Point[StrokeSteps+1];
            var cumulative=new double[track.Length];
            for(int j=1;j<track.Length;j++){
                double dx=(track[j].X-track[j-1].X)*native.Width,dy=(track[j].Y-track[j-1].Y)*native.Height;
                cumulative[j]=cumulative[j-1]+Math.Sqrt(dx*dx+dy*dy);
            }
            int next=1;
            for(int i=0;i<=StrokeSteps;i++){
                double t=i/(double)StrokeSteps;
                double travel=t*cumulative.Last();
                while(next<track.Length-1&&cumulative[next]<travel)next++;
                double x=start.X,y=start.Y;
                if(track.Length>1){
                    var a=track[next-1];var b=track[next];
                    double len=cumulative[next]-cumulative[next-1];
                    double mix=len>0?(travel-cumulative[next-1])/len:0;
                    x=a.X+(b.X-a.X)*mix;y=a.Y+(b.Y-a.Y)*mix;
                }
                y=RemapHeight(y,from,to)+oy+direction*extension*t*t*(2-t);
                path[i]=NativePoint(new PointF((float)(x+ox),(float)y),native,null,null);
            }
            return path;
        }
        static void SetPeerLength(Point[] path,Size native,int adjustment){
            int start=path[0].Y,delta=path.Last().Y-start;
            if(delta==0)return;
            int direction=Math.Sign(delta);
            double distance=Math.Abs(delta);
            double room=direction>0?.88*(native.Height-1)-path.Last().Y:path.Last().Y-.075*(native.Height-1);
            // Close to a boundary, use a smaller shortening instead of clipping
            // every longer variant to the same endpoint.
            double shift=native.Width*adjustment/1000.0;
            if(shift>room&&shift>0)shift=Math.Min(shift,Math.Max(0,room))-(.055*native.Width-shift)*.45;
            double factor=1+Math.Max(-distance*.16,shift)/distance;
            for(int i=1;i<path.Length;i++){
                int y=start+(int)Math.Round((path[i].Y-start)*factor);
                path[i].Y=Math.Max(0,Math.Min(native.Height-1,y));
            }
        }
        void SendScroll(byte[] packet,PendingScroll item){
            // The source ring follows the physical mouse. Peers show each replayed contact.
            suppressReplayRing=item.Source==this;
            try{Send(packet);}finally{suppressReplayRing=false;}
        }
        // A grouped Reel is a page change. Keep the whole stroke inside the video
        // even for a flick starting near the edge of a shorter display.
        static void FitGroupSwipe(Point[] path,Size native,int direction){
            int h=native.Height-1,lo=(int)Math.Ceiling(.10*h),hi=(int)Math.Floor(.85*h);
            int travel=direction*(path.Last().Y-path[0].Y);
            int span=Math.Min(hi-lo,Math.Max(travel,(int)Math.Round(.48*h)));
            int start=Math.Max(lo+(direction<0?span:0),Math.Min(hi-(direction>0?span:0),path[0].Y));
            int first=path[0].Y;
            for(int i=0;i<path.Length;i++){
                double t=i/(double)(path.Length-1);
                int y=start+path[i].Y-first+(int)Math.Round(direction*(span-travel)*t);
                path[i].Y=Math.Max(lo,Math.Min(hi,y));
            }
        }
        void QueueScroll(Phone src,long now,int direction,bool grouped,PointF[] samples,double[] from,double[] to){
            if(scrolls.Count>=32){
                host.Note("Plný rad posunov • počkaj na dokončenie alebo ho vyprázdni cez Esc.");return;
            }
            if(replay==null){
                replay=new F.Timer{Interval=15};
                replay.Tick+=(s,e)=>PlayNext();
                box.Disposed+=(s,e)=>{ClearScroll();replay.Dispose();replay=null;};
            }
            int delay=grouped&&host.stagger&&this!=src?NextInterval():0;
            var native=new Size(w,h);
            var offset=grouped&&host.stagger&&this!=src?host.scrollPositions.Offset(id,native):PointF.Empty;
            var path=ScrollPath(native,direction,samples,from,to,offset);
            if(grouped&&(samples.Length>1||ReelArea(samples[0])))FitGroupSwipe(path,native,direction);
            int travel=Math.Abs(path.Last().Y-path[0].Y);
            var item=new PendingScroll{Source=src,Group=grouped,Native=native,Due=now+delay,Path=path,
                Duration=Math.Min(StrokeDuration,Math.Max(100,(int)(StrokeDuration*travel/(h*.38)))),
                WheelOnly=samples.Length==1&&(travel<h*.10||samples[0].Y<.075||samples[0].Y>.88)};
            if(src==this&&samples.Length==1)ShowRing(path[0],false);
            // A new draw may be shorter than its predecessor. Preserve FIFO
            // and minimum transition time instead of discarding the queue.
            scrolls.Enqueue(item);
            if(scrolls.Count==1){replay.Start();PlayNext();}
        }
        void PlayNext(){
            if(scrolls.Count==0){replay.Stop();return;}
            var item=scrolls.Peek();var src=item.Source;
            long now=timeline.ElapsedMilliseconds;
            if(!ready||closed||navigating||!src.ready||src.closed||src.navigating||
                item.Native!=new Size(w,h)||item.Group&&!host.group.Checked){
                ClearScroll();return;
            }
            if(item.Index==0){
                long due=Math.Max(item.Due,settled);
                if(now<due){replay.Interval=(int)Math.Min(90,due-now);return;}
                if(!host.Targets(src).Contains(this)){ClearScroll();return;}
                // Do not sample moving video on every timer tick. Verify only
                // immediately before touch-down, with time for a transition.
                if(!src.OnReels()||this!=src&&!OnReels()){
                    if(item.Unconfirmed==0)item.Unconfirmed=now;
                    if(now-item.Unconfirmed<850){replay.Interval=70;return;}
                    scrolls.Dequeue();
                    host.Note("Posun vynechaný • skontroluj kartu Reels na každom iPhone.");
                    if(scrolls.Count==0)replay.Stop();
                    return;
                }
                if(item.WheelOnly){
                    int sign=item.Path.Last().Y.CompareTo(item.Path[0].Y);
                    SendScroll(WheelPacket(sign==0?(item.Path[0].Y<h/2?-1:1):sign,item.Path[0]),item);
                    settled=now+SettleTime;completedScrolls++;scrolls.Dequeue();
                    if(scrolls.Count==0)replay.Stop();
                    return;
                }
                // Do not shorten a shared swipe after scaling it to the target display.
                item.Started=now;replay.Interval=15;
            }
            // Never drop or merge the entire move sequence after a slow UI
            // frame. Keep at least six separate motion updates per stroke.
            int step=(int)Math.Min(StrokeSteps,(now-item.Started)*StrokeSteps/item.Duration);
            if(step<item.Index)return;
            step=Math.Min(step,item.Index+1);
            item.Last=item.Path[step];
            var packet=new byte[6];WritePointer(packet,0,1,item.Last);SendScroll(packet,item);
            item.Index=step+1;
            if(step<StrokeSteps)return;
            SendScroll(Up(item.Last),item);settled=now+SettleTime;completedScrolls++;
            if(item.Length!=null)item.Length.Completed();
            scrolls.Dequeue();if(scrolls.Count==0)replay.Stop();
        }
        static int SwipeDirection(PointF first,PointF last,Size preview){
            double dx=Math.Abs(first.X-last.X)*preview.Width;
            double dy=(last.Y-first.Y)*preview.Height;
            double threshold=Math.Max(5,Math.Min(10,preview.Height*.014));
            if(Math.Abs(dy)>=threshold&&Math.Abs(dy)>dx*1.15)return dy>0?1:-1;
            if(dx>=threshold&&dx>=Math.Abs(dy))return 2;
            return 0;
        }
        static bool ReelArea(PointF p){
            return p.X>.085&&p.X<.83&&p.Y>.12&&p.Y<.86;
        }
        void FlushManualDrag(DragSession s){
            if(held!=s||!s.Buffer)return;
            s.Buffer=false;foreach(var peer in s.Peers)peer.Target.ClearScroll();BroadcastTouch(s.Start);
        }
        async void WaitForHold(DragSession s){
            // Preserve a sustained press and horizontal dragging. A stationary
            // mouse press must not remain buffered until release.
            await System.Threading.Tasks.Task.Delay(320);
            if(held==s&&s.Direction==0&&s.Buffer)FlushManualDrag(s);
        }
        void FinishScroll(DragSession s){
            if(s==null||s.Origin!=this||!s.Buffer)return;
            if(s.Direction==0){FlushManualDrag(s);return;}
            var now=timeline.ElapsedMilliseconds;
            var samples=s.Track.ToArray();
            foreach(var peer in s.Peers)
                peer.Target.QueueScroll(this,now,s.Direction,s.Peers.Length>1,samples,s.Source,peer.Insets);
        }
        internal static void DelayTests(Action<bool> check){
            foreach(var native in new[]{new Size(752,1338),new Size(1244,2212),new Size(1172,2536)}){
                foreach(int direction in new[]{-1,1}){
                    var start=new PointF(.342f,direction<0?.68f:.25f);
                    var path=ScrollPath(native,direction,new[]{start},null,null,PointF.Empty);
                    var first=path.First();var last=path.Last();
                    check(Math.Abs((last.Y-first.Y)/(double)native.Height-direction*(native.Height>native.Width*2?.43:.48))<.002);
                    check(first==NativePoint(start,native,null,null)&&first.X==last.X);
                    var track=new[]{start,new PointF(.36f,start.Y+direction*.10f),new PointF(.39f,start.Y+direction*.32f)};
                    var exact=ScrollPath(native,direction,track,null,null,PointF.Empty);
                    check(exact.First()==first&&exact.Last()==NativePoint(track.Last(),native,null,null));
                    foreach(int side in new[]{-1,1}){
                        var moved=ScrollPath(native,direction,track,null,null,new PointF(side*.035f,.002f));
                        for(int k=0;k<exact.Length;k++){
                            check(Math.Abs((moved[k].X-exact[k].X)-side*.035*native.Width)<=1);
                            check(Math.Abs((moved[k].Y-exact[k].Y)-.002*native.Height)<=1);
                        }
                    }
                    var edge=ScrollPath(native,direction,new[]{new PointF(.13f,direction<0?.15f:.80f)},null,null,PointF.Empty);
                    check(edge.All(pt=>pt.Y>=0&&pt.Y<native.Height)&&Math.Sign(edge.Last().Y-edge.First().Y)==direction);
                }
            }
            for(int seed=1;seed<=100;seed++){
                var session=new ScrollPositions(seed);var phone=new Size(752,1338);
                var a=session.Offset(1,phone);var b=session.Offset(2,phone);
                check(a==session.Offset(1,phone)&&b==session.Offset(2,phone));
                check(a!=new ScrollPositions(seed+1).Offset(1,phone));
                double dx=(a.X-b.X)*phone.Width,dy=(a.Y-b.Y)*phone.Height;
                check(Math.Sqrt(dx*dx+dy*dy)>.05*phone.Width);
                foreach(var shift in new[]{a,b}){
                    double x=shift.X*phone.Width,y=shift.Y*phone.Height;
                    double radius=Math.Sqrt(x*x+y*y)/phone.Width;
                    check(radius>=.0339&&radius<=.0441);
                }
            }
            var runs=new HashSet<int>();
            var positions=new ScrollPositions(572);
            var rhythm=positions.LengthFor(1);var other=positions.LengthFor(2);
            int untouched=other.Adjustment;
            for(int round=0;round<500;round++){
                int shift=rhythm.Adjustment,count=0;
                do{
                    check(positions.LengthFor(1).Adjustment==shift&&other.Adjustment==untouched);
                    rhythm.Completed();count++;
                }while(rhythm.Adjustment==shift&&count<=15);
                check(count>=4&&count<=15&&Math.Abs(shift)>=20&&Math.Abs(shift)<=45&&Math.Abs(rhythm.Adjustment-shift)>=18);
                runs.Add(count);
            }
            check(runs.Count==12);
            foreach(var size in new[]{new Size(752,1338),new Size(1244,2212),new Size(1172,2536)})
                foreach(int dir in new[]{-1,1})
                foreach(float y in new[]{.22f,.50f,.76f}){
                    var shortPath=ScrollPath(size,dir,new[]{new PointF(.36f,y)},null,null,PointF.Empty);
                    var longPath=(Point[])shortPath.Clone();
                    var origin=longPath[0];var original=longPath.Last().Y;
                    SetPeerLength(shortPath,size,-45);SetPeerLength(longPath,size,45);
                    check(shortPath[0]==origin&&longPath[0]==origin);
                    check(dir*(longPath.Last().Y-shortPath.Last().Y)>0);
                    check(Math.Abs(longPath.Last().Y-original)<=size.Width*.045+1);
                    check(longPath.All(q=>q.X==origin.X&&q.Y>=0&&q.Y<size.Height));
                }
            foreach(var screen in new[]{new Size(752,1338),new Size(1244,2212),new Size(1172,2536)})
                foreach(int dir in new[]{-1,1})
                foreach(float y in new[]{.16f,.51f,.82f}){
                    var pts=ScrollPath(screen,dir,new[]{new PointF(.45f,y),new PointF(.45f,y+dir*.03f)},null,null,PointF.Empty);
                    FitGroupSwipe(pts,screen,dir);
                    check(dir*(pts.Last().Y-pts.First().Y)>=.478*screen.Height);
                    check(pts.All(q=>q.Y>=.099*screen.Height&&q.Y<=.851*screen.Height));
                }
            var preview=new Size(216,467);var c=new PointF(.5f,.5f);
            check(SwipeDirection(c,new PointF(.5f,.48f),preview)==-1);
            check(SwipeDirection(c,new PointF(.5f,.52f),preview)==1);
            check(SwipeDirection(c,new PointF(.502f,.496f),preview)==0);
            check(SwipeDirection(c,new PointF(.6f,.49f),preview)==2);
            check(Seconds("1; 2; 1,5").SequenceEqual(new[]{1000,2000,1500}));
            check(Seconds("0;30;0.125").SequenceEqual(new[]{0,30000,125}));
            foreach(string bad in new[]{"","-1","1;","30.01","0.0001","oops","1;;2"})check(Seconds(bad)==null);
        }
    }
}
