using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;

partial class MultiBridge {
    static bool perfTest;
    partial class Phone {
        List<long[]> assigned;
        internal void ProbeFrame(System.Drawing.Bitmap bitmap){
            if(assigned==null)return;
            long time=Stopwatch.GetTimestamp();
            var c=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
            int marker=((c.R>>4)<<8)|((c.G>>4)<<4)|(c.B>>4);
            assigned.Add(new[]{(long)id,marker,time});
        }
        internal void ProbePaint(List<long[]> output,List<long[]> updates){
            assigned=updates;
            // The server adds a flat 48x48 marker to every update. Sampling on
            // Paint observes presented images, not merely decoded rectangles.
            int last=-1;
            box.Paint+=(s,e)=>{
                var bitmap=box.Image as System.Drawing.Bitmap;
                if(bitmap==null)return;
                var c=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
                int marker=((c.R>>4)<<8)|((c.G>>4)<<4)|(c.B>>4);
                if(last==marker)return;
                last=marker;
                output.Add(new[]{(long)id,marker,Stopwatch.GetTimestamp()});
            };
        }
    }
    partial class Wall {
        async Task TestPerf(){
            if(!mock||muxPort<49152||muxPort>65535||testingRoot==null||!Stopwatch.IsHighResolution)
                throw new Exception("Benchmark requires a loopback test server and QPC");
            var ds=await Task.Run(()=>UsbIdentities());
            if(ds.Length!=3)throw new Exception("Expected three simulated devices");
            foreach(var d in ds)d.Model=new[]{"iPhone10,5","iPhone10,4","iPhone13,3"}[d.Id-1];
            Apply(ds,true);
            var phones=tiles.Values.Select(t=>t.P).OrderBy(p=>p.id).ToArray();
            for(int i=0;i<120&&phones.Any(p=>p.frames<3);i++)await Task.Delay(100);
            if(phones.Length!=3||phones.Any(p=>p.frames<3||!p.ready))throw new Exception("Stream startup failed");
            Update();m.group.Checked=true;
            var painted=new List<long[]>(1600);
            var updates=new List<long[]>(1600);
            foreach(var p in phones)p.ProbePaint(painted,updates);
            await Task.Delay(1300);
            var input=new List<long>();
            var ui=new List<long>();
            using(var process=Process.GetCurrentProcess()){
                var published=phones.Select(p=>p.frames).ToArray();
                var firstCpu=process.TotalProcessorTime;
                var clock=Stopwatch.StartNew();
                long start=Stopwatch.GetTimestamp();
                long next=100;
                while(clock.ElapsedMilliseconds<8000){
                    // One outstanding probe. Measure actual dispatcher service
                    // time, excluding thread pool wake-up and timer granularity.
                    long posted=await Task.Run(async()=>{
                        await Task.Delay(16).ConfigureAwait(false);
                        return Stopwatch.GetTimestamp();
                    });
                    ui.Add(Stopwatch.GetTimestamp()-posted);
                    if(clock.ElapsedMilliseconds>=next&&clock.ElapsedMilliseconds<7700){
                        input.Add(Stopwatch.GetTimestamp());
                        phones[0].MockCenter();
                        next=clock.ElapsedMilliseconds+120;
                    }
                }
                long end=Stopwatch.GetTimestamp();
                double cpu=(process.TotalProcessorTime-firstCpu).TotalSeconds;
                if(phones.Any(p=>!p.ready))throw new Exception("A simulated stream disconnected");
                var record=new{freq=Stopwatch.Frequency,start,end,cpu,working=process.WorkingSet64,
                    peak=process.PeakWorkingSet64,counts=phones.Select((p,i)=>p.frames-published[i]).ToArray(),
                    ui,input,updates=updates.Where(t=>t[2]>=start&&t[2]<=end).ToArray(),painted=painted.Where(t=>t[2]>=start&&t[2]<=end).ToArray()};
                Console.WriteLine("PERF "+json.Serialize(record));
            }
            Close();
        }
    }
}
