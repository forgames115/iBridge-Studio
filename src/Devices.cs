using System;
using System.IO;
using System.IO.Compression;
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
    volatile bool receiveText=true;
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
        static byte[] KeyPacket(int key,bool down){
            return new byte[]{4,(byte)(down?1:0),0,0,Lo(key>>24),Lo(key>>16),Hi(key),Lo(key)};
        }
        internal void Key(int key,bool down){Send(KeyPacket(key,down));}
        static byte[] CommandPacket(int key){
            // One queue entry so a stream resize cannot leave the Command key held.
            return KeyPacket(0xffeb,true).Concat(KeyPacket(key,true)).Concat(KeyPacket(key,false)).Concat(KeyPacket(0xffeb,false)).ToArray();
        }
        internal void PasteText(string text){
            if(String.IsNullOrEmpty(text)||text.IndexOf('\0')>=0||Encoding.UTF8.GetByteCount(text)>ClipLimit)
                throw new IOException("Skontroluj dĺžku textu (do 64 kB).");
            if(utfClipboard){Send(TextPacket(text));return;}
            // Legacy RFB accepts Latin-1. Avoid silently corrupting pasted text.
            byte[] b;
            try{b=Encoding.GetEncoding(28591,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback).GetBytes(text);}
            catch(EncoderFallbackException){throw new IOException("Pre diakritiku a emoji zapni UTF-8 schránku v TrollVNC.");}
            int n=b.Length;
            var packet=new byte[n+8];packet[0]=6;packet[4]=Lo(n>>24);packet[5]=Lo(n>>16);packet[6]=Hi(n);packet[7]=Lo(n);
            Buffer.BlockCopy(b,0,packet,8,n);Send(packet);
        }
        volatile bool utfClipboard;
        const int ClipLimit=65536;
        static int Big(byte[] b,int at){return IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,at));}
        static byte[] BigBytes(int n){return BitConverter.GetBytes(IPAddress.HostToNetworkOrder(n));}
        static int Adler(byte[] raw){
            uint a=1,b=0;
            foreach(byte v in raw){a=(a+v)%65521;b=(b+a)%65521;}
            return unchecked((int)((b<<16)|a));
        }
        static byte[] TextPacket(string text){
            var bytes=Encoding.UTF8.GetBytes(text); // TrollVNC preserves the full declared byte count, including any NUL.
            var raw=BigBytes(bytes.Length).Concat(bytes).ToArray();
            using(var buf=new MemoryStream()){
                buf.WriteByte(0x78);buf.WriteByte(0x9c);
                using(var zip=new DeflateStream(buf,CompressionMode.Compress,true))zip.Write(raw,0,raw.Length);
                var data=buf.ToArray().Concat(BigBytes(Adler(raw))).ToArray();
                return new byte[]{6,0,0,0}.Concat(BigBytes(-4-data.Length)).Concat(BigBytes(0x10000001)).Concat(data).ToArray();
            }
        }
        static string DecodeText(byte[] payload){
            if(payload.Length<12||Big(payload,0)!=0x10000001||payload[4]!=120)return null;
            using(var input=new MemoryStream(payload,6,payload.Length-10))
            using(var z=new DeflateStream(input,CompressionMode.Decompress)){
                var size=Read(z,4);
                int n=Big(size,0);
                if(n<1||n>ClipLimit+1)return null;
                var text=Read(z,n);
                if(Adler(size.Concat(text).ToArray())!=Big(payload,payload.Length-4))return null;
                // Older clients left the RFB terminator inside edited iOS text.
                var value=new UTF8Encoding(false,true).GetString(text).Replace("\0","");
                return Encoding.UTF8.GetByteCount(value)<=ClipLimit?value:null;
            }
        }
        internal static bool ClipboardTests(){
            foreach(var value in new[]{"Test","Ďalej • žltá 😄\nriadok",new string('a',ClipLimit)}){
                var packet=TextPacket(value);
                if(Big(packet,4)!=8-packet.Length||DecodeText(packet.Skip(8).ToArray())!=value)return false;
            }
            // Independently encoded zlib data and damaged payloads.
            var fixture=Convert.FromBase64String("EAAAAXjaY2BgkDvSl5iTmqXwqGGRwtF9OSWHFyp8mD+jhasoMzElP5sBAO/tDmc=");
            if(DecodeText(TextPacket("a\0b").Skip(8).ToArray())!="ab")return false;
            if(DecodeText(fixture)!="Ďalej • žltá 😄\nriadok")return false;
            fixture[fixture.Length-1]^=1;
            if(DecodeText(fixture)!=null||DecodeText(TextPacket(new string('x',ClipLimit+1)).Skip(8).ToArray())!=null)return false;
            if(!NotifyText(0x08000001)||NotifyText(0x08000002)||NotifyText(0x11000001))return false;
            foreach(int key in new[]{99,118}){
                var data=CommandPacket(key);
                if(data.Length!=32||Big(data,4)!=0xffeb||Big(data,12)!=key||Big(data,20)!=key||Big(data,28)!=0xffeb||
                    data[1]!=1||data[9]!=1||data[17]!=0||data[25]!=0)return false;
            }
            return true;
        }
        static bool NotifyText(int flags){return (flags&0x7f000001)==0x08000001;}
        void ReadClipboard(int length){
            if(length==Int32.MinValue)throw new IOException("VNC clipboard length");
            int count=Math.Abs(length);
            if(count>131072){
                if(count>32000000)throw new IOException("VNC clipboard length");
                while(count>0){int part=Math.Min(count,8192);Take(part);count-=part;}
                return;
            }
            var data=Take(count);
            string value;
            if(length<0){
                if(count<4)return;
                int flags=Big(data,0);
                if((flags&0x01000000)!=0){
                    utfClipboard=(flags&1)!=0&&(flags&0x10000000)!=0;
                    // Accept direct text and notifications. Request only plain text,
                    // never send Windows contents in response to a server request.
                    Write(new byte[]{6,0,0,0,255,255,255,248,0x1b,0,0,1,0,1,0,1});
                    return;
                }
                if(!ready||!host.receiveText)return;
                if(NotifyText(flags)){
                    Write(new byte[]{6,0,0,0,255,255,255,252,2,0,0,1});return;
                }
                try{value=DecodeText(data);}
                catch(InvalidDataException){return;}
                catch(IOException){return;}
                catch(ArgumentException){return;}
            }else{
                if(!ready||!host.receiveText||count>ClipLimit)return;
                try{value=new UTF8Encoding(false,true).GetString(data);}
                catch(DecoderFallbackException){value=Encoding.GetEncoding(28591).GetString(data);}
            }
            if(String.IsNullOrEmpty(value)||value.Contains("\0")||closed||!IsHandleCreated)return;
            try{BeginInvoke((Action)(()=>ReceiveText(value)));}catch(InvalidOperationException){}
        }
        void ReceiveText(string value){
            if(closed||!ready||!host.receiveText||!host.phones.Contains(this))return;
            CancelClipboardKeys();
            try{
                var data=new DataObject();
                data.SetText(value,TextDataFormat.UnicodeText);
                Clipboard.SetDataObject(data,true,5,40);
                host.Note("Text z iPhonu je v schránke Windows • Ctrl+V");
            }catch(Exception){host.Note("Schránka Windows je obsadená. Skopíruj text znova.");}
        }
        internal void CmdV(){Send(CommandPacket(118));}
        int clipboardGeneration;
        void CancelClipboardKeys(){unchecked{clipboardGeneration++;}}
        bool CanSendClipboardKey(){
            return !closed&&ready&&!IsDisposed&&!navigating&&host.phones.Contains(this)&&!host.IsTaken(this);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern uint GetClipboardSequenceNumber();
        async void ClipboardKey(Keys keys){
            CancelClipboardKeys();
            int request=clipboardGeneration;
            try{
                if(keys==(Keys.Control|Keys.C)){
                    if(!CanSendClipboardKey())return;
                    if(!host.receiveText){host.Note("Zapni kopírovanie textu do Windows v Nastaveniach.");return;}
                    // TrollVNC may suppress the first change after a remote paste.
                    // Retry only while the same phone and clipboard still have focus.
                    uint before=GetClipboardSequenceNumber();
                    for(int i=0;i<3;i++){
                        if(!CanSendClipboardKey()||request!=clipboardGeneration||!ContainsFocus||before!=GetClipboardSequenceNumber())return;
                        Send(CommandPacket(99));
                        await Task.Delay(480);
                    }
                    if(request==clipboardGeneration&&CanSendClipboardKey()&&ContainsFocus&&before==GetClipboardSequenceNumber())
                        host.Note("Neprišiel text. Označ ho v iPhone a over schránku v TrollVNC.");
                    return;
                }
                host.Human(this);
                if(Clipboard.ContainsFileDropList()||Clipboard.ContainsImage()){host.Studio().ShowPanel();host.Studio().PasteMedia();return;}
                if(!Clipboard.ContainsText()||!CanSendClipboardKey())return;
                string value=Clipboard.GetText();
                var peers=host.Targets(this);
                if(!peers.Contains(this)||peers.Any(p=>!p.CanSendClipboardKey()))return;
                foreach(var p in peers)p.PasteText(value);
                if((keys&Keys.Shift)!=0)return;
                await Task.Delay(300);
                if(request!=clipboardGeneration||!CanSendClipboardKey()||!ContainsFocus)return;
                var current=host.Targets(this);
                if(current.Count!=peers.Count||peers.Any(p=>!p.CanSendClipboardKey()||!current.Contains(p)))return;
                foreach(var p in peers)p.CmdV();
            }catch(Exception ex){if(!closed)host.Note(ex.Message);}
        }
        static bool IsClipboardKey(Keys keys){
            return keys==(Keys.Control|Keys.C)||keys==(Keys.Control|Keys.V)||keys==(Keys.Control|Keys.Shift|Keys.V);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
            if(ContainsFocus&&IsClipboardKey(keyData)){
                // Ignore OS key auto-repeat while a clipboard operation is in flight.
                if((msg.LParam.ToInt64()&0x40000000L)==0)ClipboardKey(keyData);
                return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        void EnablePaste(){
            AllowDrop=true;
            DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            DragDrop+=(s,e)=>{host.Studio().AddMedia((string[])e.Data.GetData(DataFormats.FileDrop));};
            box.LostFocus+=(s,e)=>CancelClipboardKeys();
            KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Escape){CancelClipboardKeys();host.CancelTouches();host.Human(this);return;}
                if(!IsClipboardKey(e.KeyData))return;
                e.Handled=true;e.SuppressKeyPress=true;
                ClipboardKey(e.KeyData);
            };
        }
    }
}
