using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Linq;
using F=System.Windows.Forms;
partial class MultiBridge {
    partial class Phone {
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
                var r=ImageArea();
                int cx=r.Left+r.Width/2,cy=r.Top+r.Height/2;
                Action wheel=()=>StartTouch(new F.MouseEventArgs(F.MouseButtons.None,0,cx,cy,-120),true);
                wheel();
                if(scrolls.Count!=0||peers.Any(p=>p!=this&&p.scrolls.Count!=1))throw new Exception("Delayed peers");
                await Task.Delay(750);
                if(peers.Any(p=>p.scrolls.Count!=0))throw new Exception("Delayed wheel stuck");
                wheel();host.CancelTouches();
                if(peers.Any(p=>p.scrolls.Count!=0))throw new Exception("Scroll not cancelled");
                StartTouch(new F.MouseEventArgs(F.MouseButtons.Left,1,cx,cy,0),false);
                await Task.Delay(55);MoveTouch(new Point(cx,cy-r.Height/5));MouseTouchUp();
                await Task.Delay(800);
                wheel();
                using(var g=Graphics.FromImage(box.Image))g.Clear(Color.Black);
                await Task.Delay(850);
                if(peers.Any(p=>p.scrolls.Count!=0))throw new Exception("Stale delayed gesture");
                wheel();
                await Task.Delay(150);
                Console.WriteLine("PASS delayed Reels wheel, swipe, cancellation, tab exit and normal wheel");
            }finally{
                host.CancelTouches();host.stagger=false;host.calibrated=true;
                foreach(var p in peers){var temp=p.box.Image;p.box.Image=images[p];if(temp!=images[p])temp.Dispose();p.SetTimes("0");}
            }
        }
    }
}
