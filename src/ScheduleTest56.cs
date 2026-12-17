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
                    var saved=chain.SaveLibrary(plan,null,true);
                    var settings=new Chain.MovieOptions{Minutes=8+i,Low=5,High=16,Explore=20,Longer=10};
                    chain.ScheduleFor(saved.Id,when.AddMinutes(i*15),0,i==0,true,false,
                        i==0?new[]{sample}:new string[0],new[]{settings});
                }
                var path=Path.Combine(testingRoot,tile.D.Identity,"chains.json");
                var disk=json.Deserialize<Chain.Plan[]>(File.ReadAllText(path)).OrderBy(x=>x.Due).ToArray();
                if(disk.Length!=count||disk.Select(x=>x.Id).Distinct().Count()!=count)throw new Exception("Schedule identity");
                for(int i=0;i<count;i++){
                    var plan=disk[i];
                    if(!plan.Armed||plan.Daily!=(i==0)||plan.Due!=when.AddMinutes(i*15).Ticks||
                       plan.ScheduledFiles.Length!=(i==0?1:0)||i==0&&plan.ScheduledFiles[0]!=sample||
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
            Console.WriteLine("PASS 3 scheduled phones, 10:30 + 10:45, media, Reels settings and planner dialog");
        }
    }
}
