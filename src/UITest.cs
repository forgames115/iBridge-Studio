using System;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
partial class MultiBridge {
    static string testingRoot;
    static void Snap(Form f,string name){
        Application.DoEvents();
        using(var b=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));b.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static int UsbUi(){
        testingRoot=Path.Combine(Path.GetTempPath(),"iBridgeUI-"+Guid.NewGuid());
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try{
            var found=CachedDevices();var live=Discover(true);
            if(found.Length==0||found.Any(d=>!live.Any(x=>d.Identity==x.Identity&&d.Id==x.Id)))throw new Exception("USB mismatch");
            using(var m=new MultiBridge()){
                foreach(var d in found){m.known[d.Id]=d;m.list.Items.Add(d.Id,true);}
                var w=m.Studio();w.RefreshDevices();w.ShowMedia();w.ShowPanel();w.ShowMedia();
                w.CheckUsb(found.Length);w.Shutdown();
            }
            File.WriteAllText("usb-result.txt",String.Join(", ",found.Select(x=>x.Name)));return 0;
        }catch(Exception e){File.WriteAllText("usb-result.txt",e.ToString());return 2;}
    }
    static int UiTest(){
        testingRoot=Path.Combine(Path.GetTempPath(),"iBridgeUI-"+Guid.NewGuid());
        Directory.CreateDirectory(testingRoot);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        try{
            using(var m=new MultiBridge()){
                m.Show();Application.DoEvents();
                var w=m.Studio();
                w.ShowMedia();w.ShowMedia();w.Hide();
                w.Shutdown();m.studio=null;
                for(int i=1;i<=3;i++){
                    var d=new Metadata{Id=i,Identity="test"+i,Model=new[]{"iPhone13,3","iPhone10,4","iPhone10,2"}[i-1],OS="16"};
                    m.known[i]=d;m.list.Items.Add(i,true);
                    var path=Path.Combine(testingRoot,d.Identity);Directory.CreateDirectory(path);
                    File.WriteAllLines(Path.Combine(path,"containers.txt"),new[]{"Container "+i,"Profil "+i});
                }
                Snap(m,"main");
                w=m.Studio();w.DeviceStatus();w.RefreshDevices();w.ShowMedia();w.ShowMedia();w.ShowPanel();
                w.TestCards();
                w.Shutdown();m.studio=null;
                w=m.Studio();w.ShowPanel();w.CheckProfiles();m.Close();
            }
            File.WriteAllText("ui-result.txt","PASS");return 0;
        }catch(Exception e){File.WriteAllText("ui-result.txt",e.ToString());return 2;}
    }
    partial class StudioWindow {
        internal void CheckUsb(int n){
            if(Active().Length!=n||grid.Columns.Count!=1+n)throw new Exception("USB cards or columns missing");
        }
        internal void CheckProfiles(){
            if(Active().Length!=3||Active().Any(v=>v.Account.Text!="@demo"+v.C.meta.Id||v.Mode.SelectedIndex!=2||v.Container.Text!="Container "+v.C.meta.Id))throw new Exception("Profiles not restored");
        }
        internal void TestCards(){
            if(Active().Length!=3)throw new Exception("Device cards missing: "+status.Text);
            foreach(var v in Active()){
                v.Check.Checked=true;v.Account.Text="@demo"+v.C.meta.Id;v.Mode.SelectedIndex=2;v.Container.SelectedIndex=0;
                SaveProfile(v);if(!PlanFor(v,false).Steps.Select(step=>step.Op).SequenceEqual(new[]{"Otvoriť Doritos","Kontajner","Domov","Otvoriť Instagram","Otvoriť Reels"}))throw new Exception("Invalid template");
                for(int j=0;j<v.C.meta.Id;j++){
                    var path=Path.Combine(testingRoot,"Video-"+v.C.meta.Id+"-"+j+".mp4");
                    File.WriteAllBytes(path,new byte[]{1,2,3});AddMedia(new[]{path},v.Id);
                }
                if(MediaCount(v.Id)!=v.C.meta.Id)throw new Exception("Assignment");
            }
            CheckProfiles();Snap(this,"board");ShowMedia();Snap(this,"media");
            tabs.SelectedTab=(TabPage)Active()[0].C.Parent;Snap(this,"steps");
            ShowPanel();LockBoard(true);LockBoard(false);RefreshDevices();CheckProfiles();
        }
    }
}
