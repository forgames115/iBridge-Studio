using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class MultiBridge {
    internal bool calibrated=true;
    readonly Dictionary<string,double[]> touchInsets=new Dictionary<string,double[]>();

    string TouchIdentity(int id){
        Metadata d;
        return known.TryGetValue(id,out d)&&!String.IsNullOrEmpty(d.Identity)?d.Identity:"pending-"+id;
    }
    internal void SetInsets(int id,double top,double bottom){
        if(!(top>=0&&top<=.4&&bottom>=0&&bottom<=.4))
            throw new ArgumentOutOfRangeException("top/bottom","Lišty musia byť v rozsahu 0 až 40 %.");
        touchInsets[TouchIdentity(id)]=new[]{top,bottom};
    }
    // Both anchors include the app's navigation bars. These portrait estimates
    // can be replaced by measured boundaries in the calibration settings.
    static double[] DefaultInsets(string model){
        switch(model){
            case "iPhone13,3":return new[]{91d/844,83d/844};
            case "iPhone10,1":case "iPhone10,4":return new[]{64d/667,49d/667};
            case "iPhone10,2":case "iPhone10,5":return new[]{64d/736,49d/736};
            default:return new[]{0d,0d};
        }
    }
    internal double[] GetInsets(int id){
        double[] a;Metadata d;
        if(touchInsets.TryGetValue(TouchIdentity(id),out a))return (double[])a.Clone();
        return DefaultInsets(known.TryGetValue(id,out d)?d.Model:null);
    }
    internal void CancelTouches(){
        ClearScrolls();
        foreach(var p in phones.ToArray())p.Release();
    }

    // PictureBox.Zoom truncates scaled dimensions to whole pixels before centering.
    // Use actual preview dimensions; the decoder may downsample the native frame.
    static Rectangle ZoomArea(Size client,Size frame){
        if(client.Width<1||client.Height<1||frame.Width<1||frame.Height<1)return Rectangle.Empty;
        float s=Math.Min((float)client.Width/frame.Width,(float)client.Height/frame.Height);
        int w=(int)(s*frame.Width),h=(int)(s*frame.Height);
        return new Rectangle((client.Width-w)/2,(client.Height-h)/2,w,h);
    }
    static bool NormalizeTouch(Rectangle r,Point pt,out PointF q){
        q=PointF.Empty;
        if(r.Width<2||r.Height<2||!r.Contains(pt))return false;
        q=new PointF((pt.X-r.X)/(float)(r.Width-1),(pt.Y-r.Y)/(float)(r.Height-1));
        return true;
    }
    static double RemapHeight(double y,double[] from,double[] to){
        if(from==null||to==null||from[0]+from[1]==0||to[0]+to[1]==0)return y;
        double u=from[0],v=1-from[1],a=to[0],b=1-to[1];
        if(y<u)return y*a/u;
        if(y>v)return 1-(1-y)*(1-b)/(1-v);
        return a+(y-u)*(b-a)/(v-u);
    }
    static Point NativePoint(PointF p,Size native,double[] source,double[] dest){
        double y=RemapHeight(p.Y,source,dest);
        int xPos=Math.Max(0,Math.Min(native.Width-1,(int)Math.Round((double)p.X*(native.Width-1))));
        int yPos=Math.Max(0,Math.Min(native.Height-1,(int)Math.Round(y*(native.Height-1))));
        return new Point(xPos,yPos);
    }
    static void WritePointer(byte[] data,int at,int mask,Point p){
        data[at]=5;data[at+1]=(byte)mask;
        data[at+2]=Hi(p.X);data[at+3]=Lo(p.X);
        data[at+4]=Hi(p.Y);data[at+5]=Lo(p.Y);
    }
    static byte[] TouchPacket(int mask,PointF p,Size native,double[] source,double[] dest){
        var data=new byte[6];
        WritePointer(data,0,mask,NativePoint(p,native,source,dest));
        return data;
    }
    partial class Phone {
        // A single immutable geometry snapshot covers a complete drag, including
        // its release. Participants share the same session and FIFO event order.
        sealed class Endpoint {
            public Phone Target;
            public Size Native;
            public double[] Insets;
            public byte[] Last;
            public int Packets;
        }
        sealed class DragSession {
            public PointF Anchor,Last60,Speed60;public long Begin,Time60;public bool Ending60,Moved60;
            public Phone Origin;public int Direction;public bool Buffer;
            public Rectangle Bounds;
            public Endpoint[] Peers;
            public double[] Source;
            public List<PointF> Track; public int Button; public PointF Start; public SoftPress Press;
        }
        DragSession held;
        int wheelRemainder;
        // RFB scrolls by discrete notches. Windows may split one notch over
        // multiple precision-wheel events, or deliver several in one event.
        static int WheelNotches(int delta,ref int remainder){
            int total=Math.Min(32767,Math.Max(-32768,delta))+remainder;
            remainder=total%120;
            return total/120;
        }
        static byte[] WheelPacket(int count,Point location){
            var data=new byte[Math.Abs(count)*12];
            for(int i=0;i<data.Length;i+=12){
                WritePointer(data,i,count>0?8:16,location);
                WritePointer(data,i+6,0,location);
            }
            return data;
        }
        Rectangle ImageArea(){
            return ZoomArea(box.ClientSize,box.Image!=null?box.Image.Size:new Size(w,h));
        }
        void StartTouch(MouseEventArgs e,bool wheel){
            PointF point;
            Rectangle bounds=ImageArea();
            if(!ready||closed||!NormalizeTouch(bounds,e.Location,out point))return;
            host.InterruptCinema(this);
            if(held!=null&&held.Ending60)Release();
            if(held!=null||navigating)return;
            if(!wheel&&e.Button==MouseButtons.Middle){
                if(e.Clicks==2){host.Human(this);Navigate(2);}
                return;
            }
            if(wheel?e.Delta==0:e.Button!=MouseButtons.Left&&e.Button!=MouseButtons.Right)return;
            host.Human(this);
            var targets=host.Targets(this);
            if(!targets.Contains(this))return;
            foreach(var t in targets)if(!t.ready||t.closed||t.held!=null||t.navigating||
                t.w<2||t.h<2||(t.w>t.h)!=(w>h))return;
            bool remap=host.calibrated&&h>w&&targets.Count>1;
            // During a tab transition the source may render its navigation bar
            // a frame later than the peers. Queue and recheck before touch-down
            // instead of broadcasting an immediate wheel event to every phone.
            bool reel=(wheel||ReelArea(point))&&(OnReels()||
                host.stagger&&targets.Count>1&&targets.Any(p=>p!=this&&p.OnReels()));
            if(wheel){
                int count=WheelNotches(e.Delta,ref wheelRemainder);
                if(count==0)return;
                if(reel){
                    var now=timeline.ElapsedMilliseconds;
                    var samples=new[]{point};
                    var sourceInsets=remap?host.GetInsets(id):null;
                    for(int i=0;i<Math.Min(32,Math.Abs(count));i++){
                        foreach(var t in targets){
                            bool peer=t!=this;
                            t.QueueScroll(this,now,Math.Sign(count),targets.Count>1,samples,sourceInsets,
                                remap&&peer?host.GetInsets(t.id):null);
                        }
                    }
                    return;
                }
                foreach(var t in targets)t.ClearScroll();
                var from=remap?host.GetInsets(id):null;
                foreach(var t in targets){
                    var target=remap&&t!=this?host.GetInsets(t.id):null;
                    var at=NativePoint(point,new Size(t.w,t.h),from,target);
                    t.Send(WheelPacket(count,at));
                }
                return;
            }
            var s=new DragSession{Origin=this,Bounds=bounds,Button=e.Button==MouseButtons.Right?4:1,
                Source=remap?host.GetInsets(id):null,
                Peers=targets.Select(t=>new Endpoint{Target=t,Native=new Size(t.w,t.h),
                    Insets=remap&&t!=this?host.GetInsets(t.id):null}).ToArray()};
            s.Anchor=s.Last60=point;s.Begin=s.Time60=timeline.ElapsedMilliseconds;
            s.Buffer=reel&&s.Button==1;
            if(s.Buffer){s.Start=point;s.Track=new List<PointF>{point};}
            else foreach(var t in targets)t.ClearScroll();
            foreach(var peer in s.Peers)peer.Target.held=s;
            box.Capture=true;
            // Creating or reparenting a host handle can synchronously trigger a resize.
            if(held!=s){if(box.Capture)box.Capture=false;return;}
            if(!box.Capture){Release();return;}
            if(s.Buffer){ShowRing(NativePoint(point,new Size(w,h),null,null),true);WaitForHold(s);return;}
            if(PrepareMousePress(s,point)){StartMousePress(s);return;}
            BroadcastTouch(point);
        }
        void MoveTouch(Point pt){
            var s=held;
            if(s==null||s.Origin!=this)return;
            PointF point;
            if(s.Buffer){
                pt=new Point(Math.Max(s.Bounds.Left,Math.Min(pt.X,s.Bounds.Right-1)),
                    Math.Max(s.Bounds.Top,Math.Min(pt.Y,s.Bounds.Bottom-1)));
            }
            if(s.Ending60)return;
            if(!NormalizeTouch(s.Bounds,pt,out point)){Release();return;}
            point=Adjust60(s,point);
            if(s.Buffer){
                int direction=SwipeDirection(s.Start,point,s.Bounds.Size);
                if(direction!=2){
                    s.Direction=direction;
                    if(point!=s.Track[s.Track.Count-1]){
                        if(s.Track.Count==256)s.Track.RemoveRange(1,64);
                        s.Track.Add(point);
                    }
                    ShowRing(NativePoint(point,new Size(w,h),null,null),true);
                    return;
                }
                FlushManualDrag(s);
                if(held!=s)return;
            }
            if(s.Press!=null){
                if(point==s.Press.Center&&s.Press.Pending)return;
                FlushMousePress(s);
                if(held!=s)return;
                point=s.Press.Motion(point);
            }
            BroadcastTouch(point);
        }
        // Called with commands locked. Down, first motion and release are never
        // collapsed. Only rewrite the unsent tail of this same drag. Once the
        // writer dequeues it, or a key event intervenes, that packet is immutable.
        static byte[] NextMotion(Queue<byte[]> queue,Endpoint peer,int mask,Point point){
            var last=peer.Last;
            if(last!=null&&U(last,2)==point.X&&U(last,4)==point.Y)return null;
            if(peer.Packets>=3&&queue.Count>=3){
                byte[] tail=null;
                foreach(var data in queue)tail=data;
                if(tail==last){WritePointer(last,0,mask,point);return null;}
            }
            peer.Last=new byte[6];peer.Packets++;
            WritePointer(peer.Last,0,mask,point);
            return peer.Last;
        }
        void BroadcastTouch(PointF p){
            var s=held;
            if(s==null||s.Origin!=this)return;
            foreach(var t in s.Peers)if(!t.Target.ready||t.Target.closed||t.Native.Width!=t.Target.w||
                t.Native.Height!=t.Target.h){Release();return;}
            foreach(var peer in s.Peers){
                var point=NativePoint(p,peer.Native,s.Source,peer.Insets);
                byte[] data;
                lock(peer.Target.commands)data=NextMotion(peer.Target.commands,peer,s.Button,point);
                if(data!=null)peer.Target.Send(data);else if(s.Button==1)peer.Target.ShowRing(point,true);
            }
        }
        internal void Release(){
            wheelRemainder=0;
            var s=held;
            if(s==null)return;
            if(s.Buffer&&s.Origin.ringPressed)
                s.Origin.ShowRing(NativePoint(s.Track.Last(),new Size(s.Origin.w,s.Origin.h),null,null),false);
            foreach(var peer in s.Peers){
                var p=peer.Target;p.held=null;
                if(peer.Last==null||p.closed)continue;
                var up=(byte[])peer.Last.Clone();up[1]=0;
                p.Send(up);
            }
            if(!s.Origin.box.IsDisposed&&s.Origin.box.Capture)s.Origin.box.Capture=false;
        }
        void EndTouchOnStreamChange(){
            if(!closed&&IsHandleCreated){
                try{BeginInvoke((Action)(()=>{host.ClearScrolls();Release();}));}catch(InvalidOperationException){}
            }
        }
        internal static void GestureQueueTests(Action<bool> check){
            RingTests(check);DelayTests(check);
            var queue=new Queue<byte[]>();
            var peer=new Endpoint();
            for(int x=0;x<10000;x++){
                var move=NextMotion(queue,peer,1,new Point(x,50));
                if(move!=null)queue.Enqueue(move);
            }
            check(queue.Count==3&&U(queue.Peek(),2)==0);
            check(NextMotion(queue,peer,1,new Point(9999,50))==null);
            var key=new byte[]{4,1,0,0,0,0,0,65};
            queue.Enqueue(key);
            var after=NextMotion(queue,peer,1,new Point(10,20));
            check(after!=null&&U(after,2)==10);
            queue.Dequeue();
            check(U(queue.Dequeue(),2)==1&&U(queue.Dequeue(),2)==9999&&queue.Dequeue()==key);
            int remainder=0;
            check(WheelNotches(30,ref remainder)==0&&WheelNotches(90,ref remainder)==1);
            check(WheelNotches(-240,ref remainder)==-2&&remainder==0);
            var wheel=WheelPacket(-2,new Point(300,501));
            check(wheel.Length==24&&wheel[1]==16&&wheel[7]==0&&wheel[13]==16&&wheel[19]==0&&
                U(wheel,20)==300&&U(wheel,22)==501);
        }
    }
    internal static void GestureTests(){
        var frames=new[]{new Size(1172,2536),new Size(752,1338),new Size(1244,2212),new Size(1080,1920)};
        var zones=new[]{DefaultInsets("iPhone13,3"),DefaultInsets("iPhone10,4"),DefaultInsets("iPhone10,5")};
        Action<bool> check=ok=>{if(!ok)throw new InvalidOperationException("Chyba prepočtu gesta.");};
        Phone.GestureQueueTests(check);Phone.VariationTests(check);Phone.MouseTouchTests(check);
        foreach(var client in new[]{new Size(350,628),new Size(640,350),new Size(225,812)}){
            foreach(var img in frames){
                var rect=ZoomArea(client,img);PointF q;
                check(!NormalizeTouch(rect,new Point(rect.Left-1,rect.Top),out q));
                check(!NormalizeTouch(rect,new Point(rect.Right,rect.Top),out q));
                check(!NormalizeTouch(rect,new Point(rect.Left,rect.Top-1),out q));
                check(!NormalizeTouch(rect,new Point(rect.Left,rect.Bottom),out q));
                for(int x=0;x<=2;x++)for(int y=0;y<=2;y++){
                    check(NormalizeTouch(rect,new Point(rect.Left+(rect.Width-1)*x/2,rect.Top+(rect.Height-1)*y/2),out q));
                    check(Math.Abs(q.X-.5*x)<.01&&Math.Abs(q.Y-.5*y)<.01);
                    foreach(var f in frames){
                        var b=TouchPacket(1,q,f,null,null);
                        check(b[0]==5&&b[1]==1&&Math.Abs(U(b,2)/(double)(f.Width-1)-q.X)<.001&&Math.Abs(U(b,4)/(double)(f.Height-1)-q.Y)<.001);
                    }
                }
            }
        }
        foreach(var a in zones)foreach(var b in zones){
            check(Math.Abs(RemapHeight(a[0],a,b)-b[0])<1e-8);
            check(Math.Abs(RemapHeight(1-a[1],a,b)-(1-b[1]))<1e-8);
            double last=-1;
            for(int i=0;i<=1000;i++){
                double y=i/1000d,t=RemapHeight(y,a,b);
                check(t>last&&t>=0&&t<=1&&Math.Abs(RemapHeight(t,b,a)-y)<1e-8);
                last=t;
            }
        }
    }
}
