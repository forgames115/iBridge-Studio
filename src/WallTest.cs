using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using F=System.Windows.Forms;
partial class MultiBridge {
    partial class Phone {
        internal static void PreviewTests(MultiBridge m){
            if(muxPort==27015)throw new Exception("Test mode only");
            using(var t=new Phone(m,0)){
                try{
                    foreach(bool fastMode in new[]{true,false}){
                        t.fast=fastMode;t.w=5;t.h=4;
                        using(var source=t.Canvas(t.w,t.h,fastMode))
                        using(var target=new System.Drawing.Bitmap(5,4,System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                        using(var small=new System.Drawing.Bitmap(2,2,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
                            for(int y=0;y<t.h;y++)
                            for(int x=0;x<t.w;x++){
                                int offset=y*t.pixelStride+x*(fastMode?2:4);
                                int type=(x+y)%3;
                                if(fastMode){
                                    int pixel=new[]{0xf800,0x07e0,0x001f}[type];
                                    t.pixels[offset]=(byte)pixel;t.pixels[offset+1]=(byte)(pixel>>8);
                                }else t.pixels[offset+2-type]=255;
                            }
                            t.ScaleFast(target);t.ScaleFast(small);
                            for(int y=0;y<t.h;y++)
                            for(int x=0;x<t.w;x++){
                                var rgb=target.GetPixel(x,y);
                                if((rgb.ToArgb()&0xffffff)!=new[]{0xff0000,0xff00,0xff}[(x+y)%3])
                                    throw new Exception("Incorrect preview channel");
                            }
                            // The first sample covers R G / G B, including odd stride padding.
                            if((small.GetPixel(0,0).ToArgb()&0xffffff)!=0x408040)throw new Exception("Incorrect preview scale");
                            t.previewWidth=441;t.previewHeight=526;
                            t.w=1172;t.h=2536;
                            if(t.PreviewSize(false).Width!=243||t.PreviewSize(true).Width!=960)throw new Exception("Preview/OCR size");
                        }
                    }
                    t.InvalidateStream(true);
                    if(t.ready)throw new Exception("Stale stream ready");
                }finally{t.CleanupCanvas();t.FinishPreview();}
            }
        }
        internal void MockMotion(bool bands){
            if(muxPort==27015)throw new Exception("Test mode only");
            var r=ImageArea();
            Func<double,double,System.Drawing.Point> point=(x,y)=>new System.Drawing.Point(r.Left+(int)Math.Round((r.Width-1)*x),r.Top+(int)Math.Round((r.Height-1)*y));
            Action<System.Drawing.Point,int> down=(p,scroll)=>StartTouch(new F.MouseEventArgs(F.MouseButtons.Left,1,p.X,p.Y,scroll),scroll!=0);
            if(bands){
                var limits=host.GetInsets(id);
                down(point(.5,limits[0]),0);Release();
                down(point(.5,1-limits[1]),0);Release();
            }else{
                down(new System.Drawing.Point(r.Left-1,r.Top),0);Release();
                down(point(.21,.76),0);MoveTouch(point(.33,.51));MoveTouch(point(.46,.29));Release();
                down(point(.7,.25),120);
            }
        }
        internal void MockCenter(){
            if(muxPort==27015)throw new Exception("Test mode only");
            var r=ImageArea();
            StartTouch(new F.MouseEventArgs(F.MouseButtons.Left,1,r.Left+(r.Width-1)/2,r.Top+(r.Height-1)/2,0),false);
            Release();
        }
    }
    partial class Wall {
        void CaptureExample(string name){
            if(!mock)return;
            UpdateLayout();
            var b=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
            b.Render(this);
            // Render hosted native children, which RenderTargetBitmap omits.
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                foreach(var tile in tiles.Values){
                    var host=tile.Host;
                    var size=tile.Surface.ClientSize;
                    using(var frame=new System.Drawing.Bitmap(size.Width,size.Height))
                    using(var stream=new MemoryStream()){
                        tile.Surface.DrawToBitmap(frame,new System.Drawing.Rectangle(System.Drawing.Point.Empty,size));
                        frame.Save(stream,System.Drawing.Imaging.ImageFormat.Png);stream.Position=0;
                        var source=new BitmapImage();source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.StreamSource=stream;source.EndInit();
                        dc.DrawImage(source,new Rect(host.TranslatePoint(new Point(),this),new Size(host.ActualWidth,host.ActualHeight)));
                    }
                }
            }
            b.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));
            using(var f=File.Create(name+".png"))png.Save(f);
        }
        internal void TestInstagramReturn(Phone source){
            if(!mock||muxPort==27015||!m.group.Checked||tiles.Count!=3)throw new Exception("Group test mode only");
            var session=m.scrollPositions;
            var input=BeginInstagramInput(null);
            Update();
            if(!m.group.Checked||m.Targets(source).Count!=0)throw new Exception("Shared manual input during navigation");
            EndInstagramInput(input,false);
            if(m.Targets(source).Count!=3||session!=m.scrollPositions)throw new Exception("Profile reset group");
            EndInstagramInput(BeginInstagramInput(null),true);
            Update();
            if(!m.group.Checked||m.Targets(source).Count!=1||session!=m.scrollPositions)
                throw new Exception("Story media mirrored or session lost");
        }
        async Task TestFloatingGroup(Tile source){
            var session=m.scrollPositions;
            Attach(source,true);ArrangeCards();await Task.Delay(180);
            if(source.Float.Owner!=null||!source.Pin.IsVisible)throw new Exception("Independent window");
            source.Pin.IsChecked=true;
            source.Pin.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.CheckBox.ClickEvent));
            WindowState=WindowState.Minimized;
            await Task.Delay(390);Update();
            if(!source.Float.Topmost||!source.Float.IsVisible||source.Float.WindowState==WindowState.Minimized||
                m.Targets(source.P).Count!=3||InstagramTargets(null)==null||session!=m.scrollPositions)
                throw new Exception("Minimized group");
            await source.P.MockDelay();
            source.Float.Close();await Task.Delay(220);Update();
            if(source.Float!=null||WindowState==WindowState.Minimized||!m.group.Checked||session!=m.scrollPositions)
                throw new Exception("Redock lost group");
            Console.WriteLine("PASS independent pinned phone, minimized dashboard and group reattach");
        }
        async Task TestParallelPlans(){
            if(!mock||muxPort==27015||tiles.Count!=3)throw new Exception("Test mode only");
            var hub=m.Studio();
            foreach(var tile in tiles.Values){
                var c=hub.EditorFor(tile.D.Identity);
                var p=new Chain.Plan{Name="Parallel "+tile.D.Id,Due=DateTime.Now.AddHours(1).Ticks};
                p.Steps.Add(new Chain.Step{Op=c.Commands[3],Seconds=1,AfterSeconds=tile.D.Id==1?10:tile.D.Id==2?1:0});
                p.Steps.Add(new Chain.Step{Op=c.Commands[3],Seconds=1,AfterSeconds=60});
                c.SaveLibrary(p,null,true);
                tile.Selected.IsChecked=true;
            }
            Update();
            foreach(var tile in tiles.Values)
                tile.Choices.SelectedItem=tile.Options.Single(s=>s.EndsWith("Parallel "+tile.D.Id,StringComparison.Ordinal));
            hub.TestSelection(tiles.Values.ToDictionary(t=>t.D.Identity,t=>(string)t.Choices.SelectedItem));
            Launch(null);
            if(tiles.Values.Any(t=>!hub.InUse(t.D.Identity)))throw new Exception("Expected three concurrent plans");
            var firstKey=tiles.Values.Single(t=>t.D.Id==1).D.Identity;
            for(int k=0;k<100&&!hub.QuickStatus(firstKey).StartsWith("Ďalší krok");k++)await Task.Delay(50);
            if(!hub.QuickStatus(firstKey).StartsWith("Ďalší krok"))throw new Exception("Missing step countdown");
            hub.QuickStop(tiles.Values.Single(t=>t.D.Id==1).D.Identity);
            for(int i=0;i<100&&tiles.Values.Any(t=>hub.InUse(t.D.Identity));i++)await Task.Delay(70);
            foreach(var tile in tiles.Values){
                string key=tile.D.Identity, status=hub.QuickStatus(key);
                if(hub.InUse(key)||!status.StartsWith(tile.D.Id==1?"Zastaven":"Hotovo"))throw new Exception("Parallel launch "+tile.D.Id+" "+status);
            }
            Console.WriteLine("PASS 3 independent saved plans and isolated stop");
        }
        async Task TestWall(){
            GestureTests();ReelPace.Tests();Chain.Instagram56Tests();Chain.ExploreTests();ReelTimeline.Tests();if(mock)Phone.PreviewTests(m);
            if(Scene("Q App Library")==Scene("Doritos Legacy   Instagram")||Scene("Current session Containers")!="Doritos")throw new Exception("View detector");
            var ds=await Task.Run(()=>mock?UsbIdentities():CachedDevices());
            if(mock){
                foreach(var d in ds){
                    d.Model=new[]{"iPhone10,5","iPhone10,4","iPhone13,3"}[d.Id-1];d.OS="test";
                    string path=Path.Combine(testingRoot,d.Identity);Directory.CreateDirectory(path);
                    var plan=new Chain.Plan{Name="Container "+(d.Id*2)+" · Reels",Due=DateTime.Now.AddHours(1).Ticks,Steps=new System.Collections.Generic.List<Chain.Step>{new Chain.Step{Op="Domov"}}};
                    File.WriteAllText(Path.Combine(path,"chains.json"),json.Serialize(new[]{plan}));
                    File.WriteAllLines(Path.Combine(path,"containers.txt"),new[]{"Container 2","Container 3","Container 8"});
                }
            }
            if(!mock&&Environment.GetEnvironmentVariable("IBRIDGE_TEST_12")=="1")
                ds=ds.Where(d=>d.Model=="iPhone13,3").ToArray();
            Apply(ds,true);
            if(ds.Length==0)throw new Exception("No devices");
            for(int i=0;i<200&&tiles.Values.Any(t=>!t.P.ready||t.P.frames<1||mock&&t.P.received<3);i++)await Task.Delay(100);
            Update();
            foreach(var t in tiles.Values){
                Console.WriteLine(t.D.Name+" "+t.P.w+"x"+t.P.h+" frames "+t.P.frames+" "+t.P.Text);
                if(!t.P.ready||t.P.frames<1||mock&&t.P.received<3)throw new Exception("No frames");
            }
            if(mock){
                var a=tiles.Values.Single(t=>t.D.Id==1);var b=tiles.Values.Single(t=>t.D.Id==2);
                if(!run.IsEnabled)throw new Exception("Saved plans missing");
                await Task.Delay(350);
                a.Choices.IsDropDownOpen=true;
                await Task.Delay(150);
                if(!a.Choices.IsDropDownOpen)throw new Exception("Menu did not open");
                a.Choices.IsDropDownOpen=false;
                Say("Testovacia zostava   •   3 simulované obrazovky   /   kontrola polohy dotykov");
                UpdateInstagramTools();
                if(tiles.Values.Any(t=>t.Instagram==null||t.IgCommands.Count(c=>Equals(c.Content,"Post reel"))!=2||t.IgCommands.Count(c=>Equals(c.Content,"Post story"))!=2))throw new Exception("Missing Instagram controls");
                var igPhone=tiles.Values.Single(t=>t.D.Model=="iPhone13,3");
                if(igPhone.D.Model!="iPhone13,3"||igPhone.Instagram.Visibility!=Visibility.Visible||instagramGroup.Visibility!=Visibility.Collapsed)
                    throw new Exception("IG local controls");
                using(var blank=new System.Drawing.Bitmap(390,844)){
                    foreach(string state in new[]{"profile","watch","plus","menu","media","next"})
                        if(Chain.IgTarget(blank,state).HasValue)throw new Exception("Blank Instagram target "+state);
                }
                CaptureExample("dashboard-test");
                OpenCinema(igPhone,igPhone.CinemaArrow.IsVisible?(UIElement)igPhone.CinemaArrow:igPhone.Instagram);
                await Task.Delay(180);
                if(cinemaPopup==null||!cinemaPopup.IsOpen||!cinemaStart.IsEnabled||cinemaStop.IsEnabled)throw new Exception("Cinema popup");
                cinemaNumbers[1].Text="181";
                if(cinemaStart.IsEnabled)throw new Exception("Cinema range");
                cinemaNumbers[1].Text="6";
                var dialog=cinemaPopup.Child;
                dialog.UpdateLayout();
                var shot=new RenderTargetBitmap((int)dialog.RenderSize.Width+1,(int)dialog.RenderSize.Height+1,96,96,PixelFormats.Pbgra32);
                shot.Render(dialog);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot));
                using(var output=File.Create("cinema-test.png"))encoder.Save(output);
                cinemaPopup.IsOpen=false;
                var original=a.P;
                a.Pos.Plan=a.Options[0];Save();
                var recorded=json.Deserialize<LayoutData>(File.ReadAllText(layoutFile));
                if(recorded.Items[a.D.Identity].Plan!=a.Options[0])throw new Exception("Layout persistence");
                Attach(a,true);ArrangeCards();await Task.Delay(220);
                if(a.Float==null||a.Host.Child!=a.Surface||!a.P.IsHandleCreated)throw new Exception("Detach");
                Attach(a,false);HideTile(a);await Task.Delay(200);
                if(OnScreen(a.P)||m.list.CheckedItems.Contains(a.D.Id))throw new Exception("Hidden target");
                Restore();a.Selected.IsChecked=true;Pick(a);
                Freeze();a.Pos.Width-=20;a.Pos.X+=12;Position(a);await Task.Delay(240);
                Align();await Task.Delay(230);
                var aligned=Docked();
                if(aligned.Length!=3||aligned.Any(t=>t.Pos.Custom||t.Pos.Width!=aligned[0].Pos.Width||t.Pos.Height!=aligned[0].Pos.Height||
                    !t.IgCommands.Any(cmd=>Equals(cmd.Content,"D"))))throw new Exception("Reset cards / Doritos");
                for(int i=1;i<aligned.Length;i++)if(aligned[i].Pos.X<aligned[i-1].Pos.X+aligned[i-1].Pos.Width)throw new Exception("Card overlap");
                if(!OnScreen(a.P)||original!=a.P||!a.P.ready||!a.P.IsHandleCreated||a.P.IsDisposed)throw new Exception("Reattach");
                m.calibrated=false;sync.IsChecked=true;ToggleSync();
                for(int i=0;i<100&&checking;i++)await Task.Delay(100);
                if(!m.group.Checked)throw new Exception("Toggle sync failed");
                UpdateInstagramTools();
                if(igPhone.Instagram.Visibility!=Visibility.Collapsed||instagramGroup.Visibility!=Visibility.Visible)
                    throw new Exception("IG group controls");
                CaptureExample("dashboard-group-test");
                original.MockCenter();await Task.Delay(280);
                m.group.Checked=false;b.P.MockCenter();await Task.Delay(160);
                m.group.Checked=true;b.P.MockMotion(false);
                m.calibrated=true;original.MockMotion(true);
                await Task.Delay(450);
                await TestFloatingGroup(tiles.Values.Single(t=>t.D.Id==3));
                m.group.Checked=false;
                m.Studio().LibraryTests();
                EditorSmoke(a.D.Identity);
                await TestParallelPlans();await ScheduleSmoke();
            }else{
                foreach(var tile in tiles.Values){
                    var source=tile.P;
                    await Task.Delay(100);
                    var count=source.frames;
                    source.RefreshScreen();
                    for(int i=0;i<60&&source.frames==count;i++)await Task.Delay(90);
                    if(source.frames==count||!source.ready)throw new Exception(tile.D.Name+" refresh failed");
                    Console.WriteLine(tile.D.Name+" live refresh OK");
                }
                foreach(var a in tiles.Values){var p=a.P;var before=p.frames;
                Attach(a,true);await Task.Delay(350);Attach(a,false);ArrangeCards();await Task.Delay(300);p.RefreshScreen();
                for(int n=0;n<50&&p.frames==before;n++)await Task.Delay(100);
                if(!p.ready||a.P!=p||p.frames==before)throw new Exception("No fresh frame after docking");
                Console.WriteLine(a.D.Name+" redock passed, frames "+p.frames);}
            }
            Console.WriteLine("PASS wall");
            Close();
        }
    }
}
