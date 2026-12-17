using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using System.Windows.Input;
using W=System.Windows.Controls;

partial class MultiBridge {
    partial class Wall {
        async void OpenReelZoom(Tile t){
            var p=t.P;
            try{
                if(p==null||!p.ready||m.group.Checked||!OnScreen(p))return;
                var hub=m.Studio();
                InterruptPlayback(p);
                if(hub.InUse(t.D.Identity))hub.QuickStop(t.D.Identity);
                for(int i=0;i<30&&hub.InUse(t.D.Identity);i++)await Task.Delay(100);
                if(hub.InUse(t.D.Identity)||t.P!=p||m.group.Checked||!p.ready)return;
                var chain=hub.EditorFor(t.D.Identity);
                await chain.ZoomTouch(this,p);
            }catch(OperationCanceledException){Say("Ovládanie zatvorené.");}
            catch(Exception e){Say(e.Message);}
        }
        internal Task<System.Drawing.PointF?> ChooseIcon(Phone phone,Func<bool> active){
            var done=new TaskCompletionSource<System.Drawing.PointF?>();
            var w=new Window{Title="Reels · zväčšené ikony",Owner=this,Width=300,Height=Math.Min(770,SystemParameters.WorkArea.Height*.88),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=night,Foreground=white,ResizeMode=ResizeMode.NoResize};
            var panel=GridOf("Auto,*,Auto","*");panel.Margin=new Thickness(14);
            At(panel,CinemaHint("Kliknutie sa prenesie priamo na iPhone. Vyber srdce alebo šípky repostu iba pri videu, na ktoré chceš reagovať."));
            var pic=new W.Image{Stretch=Stretch.Uniform,Cursor=Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            At(panel,pic,1);
            At(panel,Btn("Zavrieť bez dotyku",()=>w.Close(),"Ghost"),2);
            w.Content=panel;
            var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
            System.Drawing.PointF? chosen=null;
            int last=0;
            Action draw=()=>{
                if(!active()||!phone.ready||m.group.Checked||!OnScreen(phone)){w.Close();return;}
                try{
                    using(var frame=phone.Snapshot()){
                        if(!Chain.ReelsBar(frame)||!Chain.InstagramMouseBar(frame)){w.Close();return;}
                        var r=new System.Drawing.Rectangle(frame.Width*82/100,frame.Height*32/100,frame.Width*18/100,frame.Height*55/100);
                        using(var part=frame.Clone(r,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                        using(var stream=new MemoryStream()){
                            part.Save(stream,System.Drawing.Imaging.ImageFormat.Bmp);stream.Position=0;
                            var src=new BitmapImage();src.BeginInit();src.CacheOption=BitmapCacheOption.OnLoad;src.StreamSource=stream;src.EndInit();
                            pic.Source=src;last=Environment.TickCount;
                        }
                    }
                }catch(Exception){w.Close();}
            };
            pic.MouseLeftButtonUp+=(s,e)=>{
                if(pic.Source==null||pic.ActualWidth<1||pic.ActualHeight<1||unchecked(Environment.TickCount-last)>450||!active())return;
                var q=e.GetPosition(pic);
                chosen=new System.Drawing.PointF((float)(.82+.18*q.X/pic.ActualWidth),(float)(.32+.55*q.Y/pic.ActualHeight));
                w.Close();
            };
            w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)w.Close();};
            tick.Tick+=(s,e)=>draw();
            w.Closed+=(s,e)=>{tick.Stop();pic.Source=null;done.TrySetResult(chosen);};
            w.Show();tick.Start();draw();
            return done.Task;
        }
    }
    partial class Chain {
        internal Task ZoomTouch(Wall view,Phone src){
            return Work(async()=>{
                await Identity();
                if(src!=phone)throw new IOException("Obnov spojenie.");
                using(var b=await Fresh(phone))if(!ReelsBar(b)||!InstagramMouseBar(b))throw new IOException("Otvor verejné Reels.");
                Check();
                var pt=await view.ChooseIcon(phone,()=>!stop.IsCancellationRequested&&src==phone&&!phone.navigating);
                Check();
                if(!pt.HasValue||host.group.Checked)return;
                using(var frame=phone.Snapshot())if(!ReelsBar(frame)||!InstagramMouseBar(frame))return;
                await Tap(pt.Value.X,pt.Value.Y,1,100);
            });
        }
    }
}
