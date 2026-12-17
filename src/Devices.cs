using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

partial class MultiBridge {
    class Metadata {
        public int Id {get;set;}
        public string Model {get;set;}
        public string OS {get;set;}
        public string Identity {get;set;}
        public string Name {get{
            switch(Model){
              case "iPhone13,3":return "iPhone 12 Pro";
              case "iPhone10,2":case "iPhone10,5":return "iPhone 8 Plus";
              case "iPhone10,1":case "iPhone10,4":return "iPhone 8";
              default:return Model;
            }
        }}
    }
    // Use the same USB serial hash as pymobiledevice3 without launching Python
    // for every identity check. Never associate work with a USB slot alone.
    static Metadata[] UsbIdentities(){
        var devices=new List<Metadata>();
        using(var client=new System.Net.Sockets.TcpClient())
        using(var hash=SHA256.Create()){
            foreach(var item in Mux(client,"<string>ListDevices</string>").Descendants("dict")){
                if(Value(item,"ConnectionType")!="USB")continue;
                int id;var serial=Value(item,"SerialNumber");
                if(!Int32.TryParse(Value(item,"DeviceID"),out id)||String.IsNullOrWhiteSpace(serial))return null;
                string key=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(serial))).Replace("-","").ToLowerInvariant();
                devices.Add(new Metadata{Id=id,Identity=key});
            }
        }
        return devices.ToArray();
    }
    static Metadata[] Discover(bool quick=false){
        if(quick){
            var devices=UsbIdentities();
            if(devices!=null)return devices;
        }
        string py=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Python\Python312\python.exe");
        var info=new ProcessStartInfo(py,"-I -X utf8 -"+(quick?" quick":"")){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        using(var proc=Process.Start(info)){
            proc.StandardInput.WriteLine(@"import asyncio,json,hashlib,sys
from pymobiledevice3.usbmux import list_devices
if len(sys.argv)==1: from pymobiledevice3.lockdown import create_using_usbmux
async def inspect(d):
 try:
  async with await create_using_usbmux(serial=d.serial,connection_type='USB',autopair=False) as l:
   if not l.paired:return None
   return dict(Id=d.devid,Model=l.product_type,OS=l.product_version,Identity=hashlib.sha256(d.serial.encode()).hexdigest())
 except Exception:return None
async def run():
 devices=await list_devices()
 if len(sys.argv)>1:
  print(json.dumps([dict(Id=d.devid,Identity=hashlib.sha256(d.serial.encode()).hexdigest()) for d in devices if d.connection_type=='USB']))
  return
 found=await asyncio.gather(*(asyncio.wait_for(inspect(d),15) for d in devices if d.connection_type=='USB'),return_exceptions=True)
 print(json.dumps([x for x in found if isinstance(x,dict)]))
asyncio.run(asyncio.wait_for(run(),25))");
            proc.StandardInput.Close();
            var err=proc.StandardError.ReadToEndAsync();
            var stdout=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(90000)){proc.Kill();throw new TimeoutException("Obnov pripojenie USB.");}
            if(proc.ExitCode!=0)throw new IOException("Identifikácia cez Apple USB zlyhala.");
            return new JavaScriptSerializer().Deserialize<Metadata[]>(stdout.Result);
        }
    }
    Dictionary<int,Metadata> known=new Dictionary<int,Metadata>();
    int generation;
    StudioWindow studio;
    StudioWindow Studio(){if(studio==null)studio=new StudioWindow(this);return studio;}
    void Human(Phone p){if(studio!=null)studio.Interrupt(p);}
    string LabelOf(int id){
        Metadata d;var p=phones.FirstOrDefault(x=>x.id==id&&x.ready);
        return (known.TryGetValue(id,out d)?d.Name+"  ·  iOS "+d.OS:"iPhone")+"  ·  USB "+id+(p!=null?"  ·  "+p.w+"×"+p.h:"");
    }
    void UpdateNames(){
        list.Refresh();
        foreach(var p in phones)if(p.ready)p.Text=LabelOf(p.id);
        if(studio!=null)studio.DeviceStatus();
    }
    static Metadata[] CachedDevices(){
        var live=UsbIdentities();
        if(live==null)return Discover();
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"iBridgeStudio5");
        var js=new JavaScriptSerializer();
        var cached=new List<Metadata>();
        foreach(var item in live){
            try{
                var path=Path.Combine(root,"model-cache",item.Identity+".json");
                if(!File.Exists(path)||File.GetLastWriteTimeUtc(path)<DateTime.UtcNow.AddDays(-1))continue;
                var model=js.Deserialize<Metadata>(File.ReadAllText(path));
                if(model.Identity!=item.Identity||String.IsNullOrEmpty(model.Model))continue;
                model.Id=item.Id;cached.Add(model);
            }catch{}
        }
        if(cached.Count==live.Length)return cached.ToArray();
        var found=Discover();
        foreach(var item in found){
            try{
                if(!live.Any(x=>x.Identity==item.Identity&&x.Id==item.Id))continue;
                var dir=Path.Combine(root,"model-cache");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir,item.Identity+".json"),js.Serialize(item));
            }catch{}
        }
        return found;
    }
    async void Detect(int[] ids){
        int g=++generation;
        if(muxPort!=27015||benchmark)return;
        known.Clear();if(studio!=null)studio.DeviceStatus();Note("Rozpoznávam pripojené iPhony…");
        try{
            var found=ids.Length==0?new Metadata[0]:await Task.Run(()=>CachedDevices());
            if(g!=generation||IsDisposed)return;
            known=found.Where(d=>ids.Contains(d.Id)).ToDictionary(d=>d.Id);
            var checks=list.CheckedItems.Cast<int>().ToArray();
            list.BeginUpdate();
            try{
                list.Items.Clear();
                foreach(int id in ids)list.Items.Add(id,checks.Contains(id));
            }finally{list.EndUpdate();}
            Note("Rozpoznané cez USB: "+known.Count+" / "+ids.Length+(known.Count<ids.Length?"   •   Odomkni telefón a obnov zoznam.":""));UpdateNames();if(studio!=null)studio.RefreshDevices();
        }catch(Exception e){if(g==generation&&!IsDisposed)Note(e.Message);}
    }
    partial class Phone {
        internal volatile bool highDetail;
        internal Bitmap Snapshot(){if(!ready||box.Image==null||closed)throw new IOException("Chýba obraz telefónu.");var src=(Bitmap)box.Image;return src.Clone(new Rectangle(0,0,src.Width,src.Height),System.Drawing.Imaging.PixelFormat.Format32bppArgb);}
        internal void RefreshScreen(){if(ready)Task.Run(()=>{try{Request(false);}catch{}});}
        internal void Touch(int mask,float x,float y){if(!ready||closed)throw new IOException("Odpojený iPhone.");Send(Pointer(mask,new PointF(x,y),w,h));}
        internal void Key(int key,bool down){Send(new byte[]{4,(byte)(down?1:0),0,0,Lo(key>>24),Lo(key>>16),Hi(key),Lo(key)});}
        internal void PasteText(string text){
            byte[] b=Encoding.UTF8.GetBytes(text);int n=b.Length;
            if(n==0||n>65536)throw new IOException("Skontroluj dĺžku textu.");
            var packet=new byte[n+8];packet[0]=6;packet[4]=Lo(n>>24);packet[5]=Lo(n>>16);packet[6]=Hi(n);packet[7]=Lo(n);
            Buffer.BlockCopy(b,0,packet,8,n);Send(packet);
        }
        internal void CmdV(){Key(0xffeb,true);Key(118,true);Key(118,false);Key(0xffeb,false);}
        void EnablePaste(){
            AllowDrop=true;
            DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            DragDrop+=(s,e)=>{host.Studio().AddMedia((string[])e.Data.GetData(DataFormats.FileDrop));};
            KeyDown+=async(s,e)=>{
                if(e.KeyCode==Keys.Escape){host.CancelTouches();host.Human(this);return;}
                if(!e.Control||e.KeyCode!=Keys.V)return;
                e.Handled=true;e.SuppressKeyPress=true;host.Human(this);
                try{
                    if(Clipboard.ContainsFileDropList()||Clipboard.ContainsImage()){host.Studio().ShowPanel();host.Studio().PasteMedia();return;}
                    if(!Clipboard.ContainsText())return;
                    string value=Clipboard.GetText();
                    var peers=host.Targets(this);
                    foreach(var p in peers)p.PasteText(value);
                    await Task.Delay(280);
                    if(!e.Shift)foreach(var p in peers)if(p.ready)p.CmdV();
                }catch(Exception ex){host.Note(ex.Message);}
            };
        }
    }
}
