using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Linq;
using F=System.Windows.Forms;
partial class MultiBridge {
    partial class Phone {
        int completedScrolls;
        static async Task AwaitScrollIdle(Phone[] peers){
            for(int i=0;i<120&&peers.Any(p=>p.scrolls.Count!=0);i++)await Task.Delay(25);
        }
        internal async Task MockDelay(){
            if(muxPort<49152||host.phones.Count!=3||id!=3)throw new Exception("Test mode only");
            var config=new Place{RandomScroll=true,ScrollMin="3",ScrollMax="5"};
            ConfigureDelay(config);
            var draws=Enumerable.Range(0,500).Select(i=>NextInterval()).ToArray();
            if(draws.Min()<3000||draws.Max()>5000||draws.Distinct().Count()<2)throw new Exception("Random range");
            config.ScrollMin="5,5";if(RangeTimes(config)!=null)throw new Exception("Inverted range");
            config.ScrollMax="5.5";ConfigureDelay(config);
            if(NextInterval()!=5500)throw new Exception("Fixed range");
            config.ScrollMax="6;7";if(RangeTimes(config)!=null)throw new Exception("Multiple upper bounds");
            Console.WriteLine("PASS 500 random scrolls within 3-5 seconds, fixed and invalid ranges");
            var peers=host.phones.ToArray();
            var images=peers.ToDictionary(p=>p,p=>p.box.Image);
            try{
                host.stagger=true;host.calibrated=false;
                foreach(var p in peers){
                    p.completedScrolls=0;
                    if(p.id==2)p.ConfigureDelay(new Place{RandomScroll=true,ScrollMin="0,25",ScrollMax="0,32"});
                    else p.SetTimes("0.5; 0.7");
                    var b=new Bitmap(390,p.id==3?844:693);
                    using(var g=Graphics.FromImage(b)){
                        g.Clear(Color.Black);
                        int y=(int)(Chain.BarY(b)*b.Height);
                        for(int i=0;i<5;i++){
                            int x=39+i*78;
                            g.FillEllipse(Brushes.White,x-12,y-12,24,24);
                            if(i!=1)g.FillEllipse(Brushes.Black,x-9,y-9,18,18);
                        }
                    }
                    p.box.Image=b;
                    if(!p.OnReels())throw new Exception("Mock Reels missing "+p.id);
                }
                if(host.wall!=null){
                    var peer=peers.First(p=>p!=this);
                    var prior=peer.box.Image;
                    using(var blank=new Bitmap(390,693)){
                        try{peer.box.Image=blank;host.wall.TestInstagramReturn(this);}
                        finally{peer.box.Image=prior;}
                    }
                    if(host.Targets(this).Count!=3||host.awaitingReels||!host.stagger)
                        throw new Exception("Story reset stagger");
                    Console.WriteLine("PASS Profile / Story / Reels preserves selected group, offsets and stagger");
                }
                var r=ImageArea();
                int cx=r.Left+r.Width/2,cy=r.Top+r.Height/2;
                Action wheel=()=>StartTouch(new F.MouseEventArgs(F.MouseButtons.None,0,cx,cy,-120),true);
                wheel();
                if(scrolls.Count!=1||scrolls.Peek().Index!=1||peers.Any(p=>p!=this&&(p.scrolls.Count!=1||p.scrolls.Peek().Index!=0)))
                    throw new Exception("Delayed peers");
                await AwaitScrollIdle(peers);
                if(peers.Any(p=>p.scrolls.Count!=0||p.completedScrolls!=1))throw new Exception("Delayed wheel not delivered");
                wheel();host.CancelTouches();
                if(peers.Any(p=>p.scrolls.Count!=0))throw new Exception("Scroll not cancelled");
                StartTouch(new F.MouseEventArgs(F.MouseButtons.Left,1,cx,cy,0),false);
                MouseTouchUp(new Point(cx,cy-11));
                await AwaitScrollIdle(peers);
                if(peers.Any(p=>p.completedScrolls!=2))throw new Exception("Short flick not delivered");
                wheel();
                using(var g=Graphics.FromImage(box.Image))g.Clear(Color.Black);
                await AwaitScrollIdle(peers);
                if(peers.Any(p=>p.scrolls.Count!=0||p!=this&&p.completedScrolls!=2))throw new Exception("Stale delayed gesture");
                wheel();
                await Task.Delay(150);
                // First wheel during the return transition must wait for the
                // source frame rather than send a synchronous raw scroll.
                if(peers.Any(p=>p.scrolls.Count!=1||p.scrolls.Peek().Index!=0))throw new Exception("Unconfirmed return");
                using(var g=Graphics.FromImage(box.Image)){
                    int y=(int)(Chain.BarY((Bitmap)box.Image)*box.Image.Height);
                    for(int i=0;i<5;i++){
                        int x=39+i*78;
                        g.FillEllipse(Brushes.White,x-12,y-12,24,24);
                        if(i!=1)g.FillEllipse(Brushes.Black,x-9,y-9,18,18);
                    }
                }
                await AwaitScrollIdle(peers);
                if(peers.Any(p=>p!=this&&p.completedScrolls!=3))throw new Exception("Reels return lost delayed scroll");
                Console.WriteLine("PASS delayed Reels wheel, swipe, cancellation, tab exit and return");
            }finally{
                host.CancelTouches();host.stagger=false;host.calibrated=true;
                foreach(var p in peers){var temp=p.box.Image;p.box.Image=images[p];if(temp!=images[p])temp.Dispose();p.SetTimes("0");}
            }
        }
    }
}
