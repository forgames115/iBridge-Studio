using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using W=System.Windows.Controls;

partial class MultiBridge {
    partial class Wall {
        static void ScheduleCapture(Window w,string file){
            var surface=(FrameworkElement)w.Content;
            surface.UpdateLayout();
            var img=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth),(int)Math.Ceiling(w.ActualHeight),96,96,PixelFormats.Pbgra32);
            img.Render(surface);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
            using(var output=File.Create(file))enc.Save(output);
        }

        async Task ScheduleSmoke(){
            if(!mock||live||muxPort==27015||String.IsNullOrEmpty(testingRoot)||tiles.Count!=3)
                throw new InvalidOperationException("Simulated schedule test only");
            var when=DateTime.Today.AddDays(1).AddHours(10).AddMinutes(30);
            string sample=Path.Combine(testingRoot,"schedule-test.png");
            File.WriteAllBytes(sample,new byte[]{137,80,78,71});
            var devices=tiles.Values.OrderBy(t=>t.D.Name).ToArray();
            foreach(var tile in devices){
                var chain=m.Studio().EditorFor(tile.D.Identity);
                foreach(var old in chain.LibraryPlans())chain.DeleteLibrary(old.Name);
                int count=tile==devices[0]?2:1;
                for(int i=0;i<count;i++){
                    var name="Container "+(i+1);
                    var plan=chain.MakePlan(name,false);
                    plan.Name=name+" · Reels";
                    plan.Steps.Insert(0,new Chain.Step{Op=chain.Commands[8]});
                    plan.Steps.Add(new Chain.Step{Op=chain.Commands[9],Movie=new Chain.MovieOptions()});
                    plan.Steps.Last().Movie=new Chain.MovieOptions{Minutes=8+i,Low=5,High=16,Explore=20,Longer=10};
                    var saved=chain.SaveLibrary(plan,null,true);
                    chain.ScheduleFor(saved.Id,when.AddMinutes(i*15),0,i==0,true,false,
                        i==0?new[]{sample}:new string[0],null,i==0);
                }
                var firstPlan=chain.LibraryPlans().OrderBy(x=>x.Due).First();
                // One plan can be scheduled several times, retaining one ID and one set of steps.
                var mult=chain.ScheduleFor(firstPlan.Id,when,0,true,true,false,new[]{sample},new[]{when.AddHours(3),when.AddHours(9)},true,
                    new[]{new Chain.ScheduledMediaAssignment{Path=sample,Minute=Chain.MinuteOf(when)}});
                if(!mult.UseSlotMedia||mult.MediaAssignments.Length!=1||mult.MediaAssignments[0].Minute!=Chain.MinuteOf(when))throw new Exception("Media assignment persistence");
                if(mult.ScheduleSlots.Length!=3||chain.LibraryPlans().Length!=count)throw new Exception("Multiple starts");
                var path=Path.Combine(testingRoot,tile.D.Identity,"chains.json");
                var disk=json.Deserialize<Chain.Plan[]>(File.ReadAllText(path)).OrderBy(x=>x.Due).ToArray();
                if(disk.Length!=count||disk.Select(x=>x.Id).Distinct().Count()!=count)throw new Exception("Schedule identity");
                for(int i=0;i<count;i++){
                    var plan=disk[i];
                    if(!plan.Armed||plan.Daily!=(i==0)||plan.Due!=when.AddMinutes(i*15).Ticks||
                       (i==0&&(plan.ScheduleSlots.Length!=3||!plan.ConsumeScheduledFiles))||plan.ScheduledFiles.Length!=(i==0?1:0)||i==0&&plan.ScheduledFiles[0]!=sample||
                       plan.Steps.Last().Movie.Minutes!=8+i||plan.Steps.Last().Movie.Explore!=20)
                        throw new Exception("Schedule persistence");
                }
            }
            OpenScheduleBoard();
            try{
                await Task.Delay(250);
                var board=scheduleBoard;
                if(board==null||!board.IsVisible)throw new Exception("Planner did not open");
                var grid=(W.Grid)board.Content;
                var cards=(W.StackPanel)grid.Children.OfType<W.ScrollViewer>().Single().Content;
                if(cards.Children.Count!=3)throw new Exception("Planner needs three devices");
                var rows=cards.Children.Cast<W.Border>().SelectMany(card=>((W.StackPanel)card.Child).Children.OfType<W.Border>()).ToArray();
                if(rows.Length!=4)throw new Exception("Missing scheduled rows");
                var timelines=cards.Children.Cast<W.Border>().Select(card=>((W.StackPanel)card.Child).Children.OfType<W.StackPanel>().Single(x=>Equals(x.Tag,"timeline"))).ToArray();
                var timelineCount=0;
                foreach(var timeline in timelines){
                    var due=timeline.Children.OfType<W.Border>().Select(b=>(long)b.Tag).ToArray();
                    if(!due.SequenceEqual(due.OrderBy(t=>t)))throw new Exception("Timeline not chronological");
                    timelineCount+=due.Length;
                }
                if(timelineCount!=10)throw new Exception("Missing schedule occurrences in timeline");
                ScheduleCapture(board,"schedule-test.png");
                var button=((W.Grid)rows[0].Child).Children.OfType<W.Button>().Single();
                Exception dialogError=null;
                bool captured=false;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=(s,e)=>{
                    timer.Stop();
                    var dialog=board.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
                    try{
                        if(dialog==null)throw new Exception("Schedule editor missing");
                        ScheduleCapture(dialog,"schedule-dialog.png");
                        captured=true;
                    }catch(Exception ex){dialogError=ex;}
                    finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();
                try{button.RaiseEvent(new RoutedEventArgs(W.Button.ClickEvent));}
                finally{timer.Stop();}
                if(dialogError!=null)throw dialogError;
                if(!captured)throw new Exception("No schedule dialog");
            }finally{if(scheduleBoard!=null)scheduleBoard.Close();}
            // One mixed container, two separate times and explicit roles.
            var mixedChain=m.Studio().EditorFor(devices[0].D.Identity);
            var pairPlan=mixedChain.MakePlan("Container 8",false);pairPlan.Name="Mixed Story + Reel";
            pairPlan.Steps.Clear();pairPlan.Steps.Add(new Chain.Step{Op=mixedChain.Commands[10]});
            pairPlan.Steps.Add(new Chain.Step{Op=mixedChain.Commands[11]});
            var savedPair=mixedChain.SaveLibrary(pairPlan,null,true);
            string v1=Path.Combine(testingRoot,"reel-10.mp4"),v2=Path.Combine(testingRoot,"reel-14.mp4"),i1=Path.Combine(testingRoot,"story-10.png"),i2=Path.Combine(testingRoot,"story-14.png");
            foreach(var file in new[]{v1,v2,i1,i2})File.WriteAllBytes(file,new byte[]{1,2,3});
            var first=when.AddDays(2).AddHours(1);var second=first.AddHours(4);
            var assignments=new[]{new Chain.ScheduledMediaAssignment{Path=v1,Minute=Chain.MinuteOf(first)},new Chain.ScheduledMediaAssignment{Path=i1,Minute=Chain.MinuteOf(first)},
                new Chain.ScheduledMediaAssignment{Path=v2,Minute=Chain.MinuteOf(second)},new Chain.ScheduledMediaAssignment{Path=i2,Minute=Chain.MinuteOf(second)}};
            try{mixedChain.ScheduleFor(savedPair.Id,first,0,false,true,false,new[]{v1},null,true,new[]{assignments[0]});throw new Exception("Incomplete mixed slot accepted");}catch(IOException){}
            var mixed=mixedChain.ScheduleFor(savedPair.Id,first,0,false,true,false,new[]{v1,i1,v2,i2},new[]{second},true,assignments);
            if(!Chain.HasMixedMedia(mixed)||mixed.MediaAssignments.Length!=4||mixed.ScheduleSlots.Length!=2)throw new Exception("Mixed schedule persistence");
            OpenScheduleBoard();
            try{
                await Task.Delay(250);
                var board=scheduleBoard;bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=board.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
                    try{if(dialog==null)throw new Exception("Mixed schedule dialog missing");ScheduleCapture(dialog,"schedule-mixed-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();
                try{LibraryView.ShowSchedule(this,board,mixedChain,mixed);}
                finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Mixed dialog not captured");
            }finally{if(scheduleBoard!=null)scheduleBoard.Close();}
            // The test root is isolated: configure a named source rule and exercise
            // caption lookup, per-role FIFO reservations and confirmed-use ledger.
            string sourceRoot=Path.Combine(testingRoot,"sources-fixture"),rv=Path.Combine(sourceRoot,"videos"),st=Path.Combine(sourceRoot,"photos");
            Directory.CreateDirectory(rv);Directory.CreateDirectory(st);
            string txt=Path.Combine(sourceRoot,"captions.txt"),v=Path.Combine(rv,"sample.mp4"),pic=Path.Combine(st,"sample.png");
            File.WriteAllText(txt,"Test caption");File.WriteAllBytes(v,new byte[]{1,2,3});File.WriteAllBytes(pic,new byte[]{4,5,6});
            var sourceRules=DefaultSources();sourceRules[0].CaptionFile=txt;sourceRules[0].ReelFolder=rv;sourceRules[0].StoryFolder=st;
            SaveSources(sourceRules);
            var sourcePlan=mixedChain.MakePlan("Container 8",false);sourcePlan.Name="Ita Goth 3";
            sourcePlan.Steps.Clear();sourcePlan.Steps.Add(new Chain.Step{Op=mixedChain.Commands[10],PublishReel=true});
            sourcePlan.Steps.Add(new Chain.Step{Op=mixedChain.Commands[11]});
            if(Chain.CaptionSource(sourcePlan.Name,sourcePlan.Steps[0])!=txt||!Chain.SourcePoolAvailable(sourcePlan))throw new Exception("Rule caption/folder routing");
            var sourceSaved=mixedChain.SaveLibrary(sourcePlan,null,true);
            var auto=mixedChain.ScheduleFor(sourceSaved.Id,first.AddHours(1),0,false,true,false);
            if(!Chain.UsesSourcePool(auto)||auto.PrefixPool!=true||auto.ScheduledFiles.Length!=0)throw new Exception("Source schedule automatic mode");
            var sourceRule=PlanSource(auto.Name);
            var tickets=ReservePool(sourceRule,new[]{"Reel","Story"},x=>false);
            if(tickets==null||tickets.Length!=2||tickets[0].Path!=v||tickets[1].Path!=pic)throw new Exception("Source pool roles");
            try{
                if(ReservePool(sourceRule,new[]{"Reel","Story"},x=>false)!=null)throw new Exception("Concurrent pool duplicate");
                RecordPool(tickets[0],"inflight");RecordPool(tickets[0],"imported");
            }finally{ReleasePool(tickets);}
            if(ReservePool(sourceRule,new[]{"Reel","Story"},x=>false)!=null)throw new Exception("Imported pool file repeated");
            OpenScheduleBoard();
            try{
                await Task.Delay(250);
                var board=scheduleBoard;bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=board.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
                    try{if(dialog==null)throw new Exception("Source schedule dialog missing");ScheduleCapture(dialog,"source-schedule-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();
                try{LibraryView.ShowSchedule(this,board,mixedChain,auto);}
                finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Source schedule dialog not captured");
            }finally{if(scheduleBoard!=null)scheduleBoard.Close();}
            // Show the actual global rules UI and capture it inside the mock work area.
            {
                bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible&&w.Title.Contains("Zdroje"));
                    try{if(dialog==null)throw new Exception("Source rules window missing");ScheduleCapture(dialog,"source-rules-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();try{OpenSourceRules();}finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Source rules not captured");
            }
            var stock=StockSnapshot(x=>false).Single(x=>x.Prefix=="Ita Goth");
            if(stock.Captions!=1||stock.Reels!=0||stock.Stories!=1||!stock.Low)throw new Exception("Stock excludes consumed file");
            var log=new AuditEntry{Id="mock-test",Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),Device="Test iPhone",Container="Container 8",Plan="Ita Goth 3",Mode="Test",Step="Post reel",Result="Rozpracovane",Media="sample.mp4"};
            AppendAudit(log);log.Result="Test - bez publikovania";log.Caption="Test caption";AppendAudit(log);
            var results=ReadAudit().Where(x=>x.Id=="mock-test").ToArray();
            if(results.Length!=1||results[0].Result!=log.Result||results[0].Caption!="Test caption")throw new Exception("History final event");
            if(mixedChain.Preflight(auto,false).Length==0)throw new Exception("Preflight failed to detect disconnected device and missing source");
            // Actual history and stock window smoke tests; these tests never touch live phones.
            foreach(var kind in new[]{"History","Stock"}){
                string title=kind=="History"?"Historia":"Zasoby";
                bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible&&w.Title.Contains(title));
                    try{if(dialog==null)throw new Exception(title+" not open");ScheduleCapture(dialog,"audit-"+kind+".png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();try{if(kind=="History")OpenHistory();else OpenStock();}finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Audit UI not captured");
            }
            Console.WriteLine("PASS stock counts, history, preflight and audit windows");
            {
                using(var bitmap=new System.Drawing.Bitmap(1172,2536))
                using(var g=System.Drawing.Graphics.FromImage(bitmap))
                using(var font=new System.Drawing.Font("Segoe UI",39,System.Drawing.FontStyle.Regular,System.Drawing.GraphicsUnit.Pixel)){
                    g.Clear(System.Drawing.Color.FromArgb(11,17,18));
                    g.DrawString("demo.profile",font,System.Drawing.Brushes.White,330,145);
                    g.DrawString("Edit profile",font,System.Drawing.Brushes.White,50,450);
                    g.DrawString("Professional dashboard",font,System.Drawing.Brushes.White,50,550);
                    g.DrawString("1,250 views in the last 30 days",font,System.Drawing.Brushes.White,50,615);
                    var read=Chain.ReadIgProfile(bitmap);
                    if(read.Username!="demo.profile"||read.Metric!="Views"||read.Value!=1250)throw new Exception("IG profile OCR: "+read.Username+" "+read.Metric+" "+read.Value);
                    Console.WriteLine("PASS IG Profile OCR (synthetic screen)");
                }
                var demo=new System.Collections.Generic.List<IgDashAccount>();var day=new DateTime(2026,12,24,10,0,0);
                UpsertIgDash(demo,"demo.profile","Mock iPhone",new IgProfileReading{Metric="Views",Value=1000},day);
                UpsertIgDash(demo,"demo.profile","Mock iPhone",new IgProfileReading{Metric="Views",Value=1250},day.AddDays(1));
                lock(IgDashLock)WriteSourceJson(IgDashPath,demo.ToArray());
                bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible&&w.Title.Contains("IG Dashboard"));
                    try{if(dialog==null)throw new Exception("IG Dashboard window missing");ScheduleCapture(dialog,"ig-dashboard-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();try{OpenIgDashboard();}finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("IG Dashboard not captured");
                Console.WriteLine("PASS IG Dashboard window and storage");
            }
            // Group variants use only their own approved publication steps and
            // share the explicitly selected container. Group test is offline.
            var pa=mixedChain.MakePlan("Container 8",false);pa.Name="Ita Goth A";
            pa.Steps.Clear();pa.Steps.Add(new Chain.Step{Op=mixedChain.Commands[1],Target="Container 8"});
            pa.Steps.Add(new Chain.Step{Op=mixedChain.Commands[14]});pa.Steps.Add(new Chain.Step{Op=mixedChain.Commands[10],PublishReel=true});
            var pb=mixedChain.MakePlan("Container 8",false);pb.Name="Ita Goth B";
            pb.Steps.Clear();pb.Steps.Add(new Chain.Step{Op=mixedChain.Commands[1],Target="Container 8"});
            SaveContainerStory(new[]{new ContainerStoryRule{DeviceId=devices[0].D.Identity,DeviceName=devices[0].D.Name,Container="Container 8",Link="example.com/one"},
                new ContainerStoryRule{DeviceId=devices[1].D.Identity,DeviceName=devices[1].D.Name,Container="Container 8",Link="example.org/two"}});
            pb.Steps.Add(new Chain.Step{Op=mixedChain.Commands[11]});
            if(mixedChain.ExpectedStoryLink(pb,pb.Steps.Last())!="https://example.com/one"||
                m.Studio().EditorFor(devices[1].D.Identity).ExpectedStoryLink(pb,pb.Steps.Last())!="https://example.org/two")
                throw new Exception("Container link routing");

            var aa=mixedChain.SaveLibrary(pa,null,true);var bb=mixedChain.SaveLibrary(pb,null,true);
            var watch=mixedChain.MakePlan("Container 8",false);watch.Name="Ineligible watch";
            watch.Steps.Clear();watch.Steps.Add(new Chain.Step{Op=mixedChain.Commands[1],Target="Container 8"});
            watch.Steps.Add(new Chain.Step{Op=mixedChain.Commands[9],Movie=new Chain.MovieOptions()});
            var ww=mixedChain.SaveLibrary(watch,null,true);
            var available=mixedChain.PublishingChoices(aa);
            if(!available.Any(x=>x.Id==aa.Id)||!available.Any(x=>x.Id==bb.Id)||available.Any(x=>x.Id==ww.Id))throw new Exception("Publishing group filtering");
            var groupTime=first.AddDays(1).AddHours(3);
            try{mixedChain.ScheduleFor(aa.Id,groupTime,0,false,true,false,null,null,false,null,true,new[]{aa.Id,ww.Id});throw new Exception("Invalid group allowed");}catch(IOException){}
            var group=mixedChain.ScheduleFor(aa.Id,groupTime,0,false,true,false,null,new[]{groupTime.AddHours(2)},false,null,true,new[]{aa.Id,bb.Id});
            if(!Chain.HasPublishingGroup(group)||group.VariantPlanIds.Length!=2||group.ScheduleSlots.Length!=2||group.VariantMaxSeconds<=0||group.ScheduledFiles.Length!=0)
                throw new Exception("Group schedule persistence");
            OpenScheduleBoard();
            try{
                await Task.Delay(250);
                var board=scheduleBoard;bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=board.OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible);
                    try{if(dialog==null)throw new Exception("Group dialog missing");ScheduleCapture(dialog,"group-schedule-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();try{LibraryView.ShowSchedule(this,board,mixedChain,group);}finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Group dialog not captured");
            }finally{if(scheduleBoard!=null)scheduleBoard.Close();}
            {
                bool captured=false;Exception err=null;
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
                timer.Tick+=(sender,args)=>{
                    timer.Stop();var dialog=OwnedWindows.Cast<Window>().FirstOrDefault(w=>w.IsVisible&&w.Title=="Story odkazy");
                    try{if(dialog==null)throw new Exception("Container links window missing");ScheduleCapture(dialog,"container-story-test.png");captured=true;}
                    catch(Exception ex){err=ex;}finally{if(dialog!=null)dialog.Close();}
                };
                timer.Start();try{OpenContainerStoryLinks();}finally{timer.Stop();}
                if(err!=null)throw err;if(!captured)throw new Exception("Container link UI not captured");
            }
            Console.WriteLine("PASS distinct Story links per device/container");
            Console.WriteLine("PASS publishing variant group, one candidate per start and same container");
            Console.WriteLine("PASS prefix TXT, automatic folders, concurrent reservations and receipt ledger");
            Console.WriteLine("PASS mixed slot: Reel video and Story photo, separate times and planner dialog");
            Console.WriteLine("PASS 3 scheduled phones, 10:30 + 10:45, media, Reels settings and planner dialog");
        }
    }
}
