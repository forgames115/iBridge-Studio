using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Windows.Forms;

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
partial class MultiBridge : Form {
    static int muxPort=27015;
    static byte[] Read(Stream s,int n) {
        if(n<0||n>32000000) throw new IOException("Invalid length");
        byte[] b=new byte[n];
        for(int i=0;i<n;) {int k=s.Read(b,i,n-i); if(k==0) throw new EndOfStreamException(); i+=k;}
        return b;
    }
    static XElement Mux(TcpClient c,string msg) {
        c.Connect(IPAddress.Loopback,muxPort);
        c.ReceiveTimeout=c.SendTimeout=10000;
        var s=c.GetStream();
        var data=Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>ProgName</key><string>iBridge</string><key>ClientVersionString</key><string>iBridge</string><key>kLibUSBMuxVersion</key><integer>3</integer><key>MessageType</key>"+msg+"</dict></plist>");
        var w=new BinaryWriter(s);
        w.Write(data.Length+16); w.Write(1); w.Write(8); w.Write(1); w.Write(data);
        int n=BitConverter.ToInt32(Read(s,16),0);
        return XElement.Parse(Encoding.UTF8.GetString(Read(s,n-16)));
    }
    static string Value(XElement el,string key) {
        var k=el.Elements("key").FirstOrDefault(x=>x.Value==key);
        return k==null?"":k.ElementsAfterSelf().First().Value;
    }
    static TcpClient Open(int id,int port){
        var c=new TcpClient();
        try {
            var r=Mux(c,"<string>Connect</string><key>DeviceID</key><integer>"+id+"</integer><key>PortNumber</key><integer>"+(ushort)IPAddress.HostToNetworkOrder((short)port)+"</integer>");
            if(Value(r.Element("dict"),"Number")!="0") throw new IOException("Port "+port+" je zatvorený.");
            return c;
        } catch { c.Close(); throw; }
    }

    static int[] Devices(){
        using(var c=new TcpClient())return Mux(c,"<string>ListDevices</string>").Descendants("dict")
            .Where(x=>Value(x,"ConnectionType")=="USB").Select(x=>int.Parse(Value(x,"DeviceID"))).OrderBy(x=>x).ToArray();
    }
    static int U(byte[] b,int i){return b[i]*256+b[i+1];}
    static byte Hi(int n){return (byte)(n>>8);}
    static byte Lo(int n){return (byte)n;}
    static Point Project(PointF p,int w,int h){
        return new Point(Math.Max(0,Math.Min(w-1,(int)(p.X*w))),Math.Max(0,Math.Min(h-1,(int)(p.Y*h))));
    }
    static byte[] Pointer(int mask,PointF p,int w,int h){
        Point q=Project(p,w,h);
        return new byte[]{5,(byte)mask,Hi(q.X),Lo(q.X),Hi(q.Y),Lo(q.Y)};
    }
    class UncertainUploadException:IOException{
        internal UncertainUploadException():base("Chýba potvrdenie. Skontroluj Fotky pred opakovaním."){}
    }
    static void Upload(int id,string file){Upload(id,file,null);}
    static byte[] Upload(int id,string file,Action<long,long> progress){
        string ext=Path.GetExtension(file).ToLowerInvariant().TrimStart('.');
        int type=Array.IndexOf(new[]{"jpg","png","heic","mp4","mov","m4v"},ext=="jpeg"?"jpg":ext);
        using(var f=File.OpenRead(file)){
            if(type<0||f.Length<1||f.Length>int.MaxValue)throw new IOException("Nepodporovaný formát alebo veľkosť");
            using(var c=Open(id,49171))
            using(var hash=SHA256.Create()){
                c.SendTimeout=30000;c.ReceiveTimeout=180000;
                var s=c.GetStream();int n=(int)f.Length;
                byte[] h={73,66,80,49,(byte)type,Lo(n>>24),Lo(n>>16),Hi(n),Lo(n)};
                s.Write(h,0,h.Length);
                var b=new byte[262144];int k;
                var elapsed=Stopwatch.StartNew();
                while((k=f.Read(b,0,b.Length))>0){
                    hash.TransformBlock(b,0,k,null,0);s.Write(b,0,k);
                    if(progress!=null&&(elapsed.ElapsedMilliseconds>90||f.Position==n)){progress(f.Position,n);elapsed.Restart();}
                }
                hash.TransformFinalBlock(b,0,0);
                int ack;
                try{s.Write(hash.Hash,0,32);ack=s.ReadByte();}catch(IOException){throw new UncertainUploadException();}
                if(ack==0)throw new IOException("iBridge Photos odmietlo uloženie.");
                if(ack!=1)throw new UncertainUploadException();
                return hash.Hash;
            }
        }
    }
    partial class Phone:Form{
        internal int id;
        MultiBridge host;
        // Make this hosted WinForms surface an actual keyboard target. Plain
        // PictureBox does not participate in selection inside WindowsFormsHost.
        sealed class PhoneImage:PictureBox {
            internal PhoneImage(){SetStyle(ControlStyles.Selectable,true);TabStop=true;}
        }
        PictureBox box=new PhoneImage{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.Black};
        NetworkStream net;
        TcpClient client;
        volatile bool closed;
        internal volatile bool ready;
        internal int w,h;
        readonly object sync=new object();
        readonly Queue<byte[]> commands=new Queue<byte[]>();
        bool writerActive,writerStopped;
        internal bool fast;
        internal volatile int frames,received;
        internal bool navigating;
        volatile int previewWidth=400;
        void AddNavigation(){
            var bar=new TableLayoutPanel{Dock=DockStyle.Bottom,Height=44,RowCount=1,ColumnCount=3,Padding=new Padding(3),BackColor=Color.FromArgb(16,17,21)};
            string[] labels={"Späť","Domov","Apky"};
            for(int j=0;j<3;j++){
                int action=j;
                bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
                var button=new Button{Text=labels[j],Font=new Font("Segoe UI",9),TabStop=false,Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(40,43,50)};
                button.FlatAppearance.BorderSize=0;
                button.Click+=(s,e)=>{box.Focus();host.Human(this);Navigate(action);};
                bar.Controls.Add(button,j,0);
            }
            Controls.Add(bar);
            MinimumSize=new Size(220,280);
            resizeDone.Tick+=RefreshSize;
            box.Resize+=(s,e)=>ResizePreview();ResizePreview();
        }
        internal async void Navigate(int action){
            host.ClearScrolls();
            if(!ready||closed||held!=null)return;
            var targets=host.Targets(this);
            if(targets.Any(p=>p.navigating||p.held!=null))return;
            foreach(var p in targets)p.navigating=true;
            Action<int,float,float> point=(button,x,y)=>{
                foreach(var d in targets)d.Send(Pointer(button,new PointF(x,y),d.w,d.h));
            };
            try{
                if(action==0){
                    point(1,0,.50f);
                    for(int step=1;step<=12;step++){
                        await Task.Delay(14);
                        point(1,.74f*step/12,.50f);
                    }
                    point(0,.74f,.50f);
                }else{
                    for(int i=0;i<(action==2?2:1);i++){
                        if(i!=0)await Task.Delay(85);
                        point(4,.5f,.5f);
                        await Task.Delay(55);
                        point(0,.5f,.5f);
                    }
                }
            }finally{foreach(var d in targets)d.navigating=false;}
        }
        static Phone(){
            // Legacy csc builds default to the managed inflater even on .NET 4.8.
            // Opt this process into the Framework's native implementation when present.
            var context=typeof(object).Assembly.GetType("System.AppContext");
            if(context!=null&&File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(),"clrcompression.dll"))){
                var set=context.GetMethod("SetSwitch",new[]{typeof(string),typeof(bool)});
                if(set!=null)set.Invoke(null,new object[]{"Switch.System.IO.Compression.DoNotUseNativeZipLibraryForDecompression",false});
            }
        }
        // The stream worker owns this memory. It disposes the Bitmap before
        // releasing the pin, including on DesktopSize events and disconnects.
        GCHandle pixelPin;
        byte[] pixels;
        int pixelStride;
        void CleanupCanvas(){
            if(pixelPin.IsAllocated)pixelPin.Free();
            pixels=null;
        }
        Bitmap Canvas(int width,int height,bool lowDepth){
            CleanupCanvas();
            if(width<1||height<1||(long)width*height>16000000)throw new IOException("Rozlíšenie");
            pixelStride=(width*(lowDepth?2:4)+3)&~3;
            pixels=new byte[checked(pixelStride*height)];
            pixelPin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try{
                return new Bitmap(width,height,pixelStride,lowDepth?PixelFormat.Format16bppRgb565:PixelFormat.Format32bppRgb,pixelPin.AddrOfPinnedObject());
            }catch{CleanupCanvas();throw;}
        }
        readonly MemoryStream compressed=new MemoryStream();
        System.IO.Compression.DeflateStream inflater;
        byte[] scratch=new byte[0];
        void RectangleData(Bitmap bmp,int x,int y,int a,int b,int enc){
            int bytes=fast?2:4, stride=checked(a*bytes), len=checked(stride*b);
            Stream source=net;
            if(enc==6){
                int size=Number();
                if(size<=0||size>34000000)throw new IOException("Zlib length");
                // RFB keeps a single zlib stream across rectangles. Preserve any unread tail.
                int tail=(int)(compressed.Length-compressed.Position);
                if(tail>8192)throw new IOException("Zlib tail");
                if(tail>0)Buffer.BlockCopy(compressed.GetBuffer(),(int)compressed.Position,compressed.GetBuffer(),0,tail);
                compressed.SetLength(size+tail);
                Fill(net,compressed.GetBuffer(),tail,size);
                compressed.Position=0;
                if(inflater==null){
                    int cmf=compressed.ReadByte(),flg=compressed.ReadByte();
                    if((cmf&15)!=8||flg<0||(cmf*256+flg)%31!=0||(flg&32)!=0)throw new IOException("Zlib header");
                    inflater=new System.IO.Compression.DeflateStream(compressed,System.IO.Compression.CompressionMode.Decompress,true);
                }
                source=inflater;
            }
            // Full-width updates decode directly to the image. For subrectangles
            // read a slab at a time, avoiding both per-row reads and a second canvas.
            int offset=checked(y*pixelStride+x*bytes);
            if(stride==pixelStride||b==1){
                Fill(source,pixels,offset,len);
                return;
            }
            if(scratch.Length<stride)scratch=new byte[Math.Max(65536,stride)];
            int batch=scratch.Length/stride;
            for(int rows=b;rows>0;){
                int n=Math.Min(batch,rows);
                Fill(source,scratch,0,n*stride);
                for(int row=0;row<n;row++,offset+=pixelStride)
                    Buffer.BlockCopy(scratch,row*stride,pixels,offset,stride);
                rows-=n;
            }
        }
        static void Fill(Stream s,byte[] buf,int offset,int size){
            while(size>0){int k=s.Read(buf,offset,size);if(k==0)throw new EndOfStreamException();offset+=k;size-=k;}
        }
        internal Phone(MultiBridge parent,int number){
            host=parent;id=number;Text="USB "+id+"  •  pripájam";
            ClientSize=new Size(325,Math.Min(620,Screen.PrimaryScreen.WorkingArea.Height-95));
            Controls.Add(box);AddNavigation();KeyPreview=true;EnablePaste();InstallRing();
            box.MouseDown+=(o,e)=>{CancelClipboardKeys();box.Focus();StartTouch(e,false);};
            box.MouseMove+=(o,e)=>MoveTouch(e.Location);
            box.Resize+=(o,e)=>Release();
            box.VisibleChanged+=(o,e)=>{if(!box.Visible)Release();};
            box.MouseUp+=(o,e)=>MouseTouchUp(e.Location);
            box.MouseCaptureChanged+=(o,e)=>{if(!box.Capture&&held!=null&&!held.Ending60)Release();};
            Deactivate+=(o,e)=>Release();
            box.MouseWheel+=(o,e)=>StartTouch(e,true);
            box.MouseEnter+=(o,e)=>{if(ContainsFocus)box.Focus();};
            KeyPress+=(o,e)=>{
                host.Human(this);int key=e.KeyChar;
                if(navigating)return;
                if(key==13)key=0xff0d;else if(key==8)key=0xff08;else if(key<32)return;
                else if(key>255)key|=0x1000000;
                foreach(var d in host.Targets(this))foreach(byte down in new byte[]{1,0})
                    d.Send(new byte[]{4,down,0,0,Lo(key>>24),Lo(key>>16),Hi(key),Lo(key)});
                e.Handled=true;
            };
            FormClosing+=(o,e)=>{Release();FinishPreview();if(client!=null)client.Close();};
            Shown+=async(o,e)=>{
                string status=await Task.Factory.StartNew<string>(StreamPhone,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
                if(!closed){Text="USB "+id+"  •  "+status;host.Note(Text);box.Visible=false;}
            };
        }
        void Write(byte[] data){lock(sync)net.Write(data,0,data.Length);}
        void Send(byte[] packet){
            // A desktop-size event temporarily clears ready. Release any drag on
            // that still-connected stream before accepting new pointer events.
            if(closed||(!ready&&!(packet.Length==6&&packet[0]==5&&packet[1]==0&&client!=null&&net!=null)))return;
            ShowRingPacket(packet);
            lock(commands){
                if(writerStopped)return;
                if(commands.Count>250){client.Close();return;}
                commands.Enqueue(packet);
                if(writerActive){Monitor.Pulse(commands);return;}
                writerActive=true;
            }
            new Thread(DrainCommands){IsBackground=true,Name="iBridge input "+id}.Start();
        }
        // Drain already queued inputs in wire order without waiting for more.
        // Never hold the gesture lock during a potentially blocking network write.
        readonly byte[] combined=new byte[4096];
        void DrainCommands(){
            try{
                while(true){
                    byte[] data;
                    int length;
                    lock(commands){
                        while(commands.Count==0&&!writerStopped)Monitor.Wait(commands);
                        if(writerStopped)return;
                        data=commands.Dequeue();length=data.Length;
                        if(commands.Count>0&&length+commands.Peek().Length<=combined.Length){
                            Buffer.BlockCopy(data,0,combined,0,length);
                            while(commands.Count>0&&length+commands.Peek().Length<=combined.Length){
                                var next=commands.Dequeue();
                                Buffer.BlockCopy(next,0,combined,length,next.Length);
                                length+=next.Length;
                            }
                            data=combined;
                        }
                    }
                    lock(sync)net.Write(data,0,length);
                }
            }catch{StopWriter();client.Close();}
        }
        void StopWriter(){
            lock(commands){writerStopped=true;commands.Clear();Monitor.PulseAll(commands);}
        }
        byte[] Take(int n){return Read(net,n);}
        readonly byte[] header=new byte[12];
        int Number(){Fill(net,header,0,4);return IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,0));}
        void Handshake(string password){
            if(Encoding.ASCII.GetString(Take(12))!="RFB 003.008\n")throw new IOException("Vyžaduje RFB 3.8");
            Write(Encoding.ASCII.GetBytes("RFB 003.008\n"));
            var types=Take(Take(1)[0]);
            if(types.Contains((byte)2)){
                if(String.IsNullOrEmpty(password))throw new IOException("Zadaj VNC heslo a otvor okno znova");
                Write(new byte[]{2});
                byte[] key=Encoding.ASCII.GetBytes(password.PadRight(8).Substring(0,8));
                for(int i=0;i<8;i++){int v=key[i];key[i]=0;for(int j=0;j<8;j++){key[i]=(byte)(key[i]*2+(v&1));v>>=1;}}
                using(var des=DES.Create()){
                    des.Mode=CipherMode.ECB;des.Padding=PaddingMode.None;des.Key=key;
                    using(var cipher=des.CreateEncryptor())Write(cipher.TransformFinalBlock(Take(16),0,16));
                }
            }else if(types.Contains((byte)1))Write(new byte[]{1});else throw new IOException("VNC autentifikácia");
            if(Number()!=0)throw new IOException("Heslo odmietnuté");
            Write(new byte[]{1});var init=Take(20);w=U(init,0);h=U(init,2);Take(Number());
            if(fast){
                Write(new byte[]{0,0,0,0,16,16,0,1,0,31,0,63,0,31,11,5,0,0,0,0});
                Write(new byte[]{2,0,0,5,0,0,0,6,0,0,0,0,255,255,255,33,255,255,255,1,192,161,229,206});
                return;
            }
            Write(new byte[]{0,0,0,0,32,24,0,1,0,255,0,255,0,255,16,8,0,0,0,0});
            Write(new byte[]{2,0,0,3,0,0,0,0,255,255,255,33,192,161,229,206});
        }
        void Request(bool incremental){Write(new byte[]{3,(byte)(incremental?1:0),0,0,0,0,Hi(w),Lo(w),Hi(h),Lo(h)});}
        string StreamPhone(){
            Bitmap bmp=null;
            try{
                client=Open(id,5901);if(closed)return "Zatvorené";
                net=client.GetStream();client.NoDelay=true;
                Handshake(secret);secret=null;
                bmp=Canvas(w,h,fast);Request(false);client.ReceiveTimeout=0;
                while(!closed){
                    Fill(net,header,0,1);int kind=header[0];
                    if(kind==2)continue;
                    if(kind==3){Take(3);ReadClipboard(Number());continue;}
                    if(kind!=0)throw new IOException("RFB správa "+kind);
                    Fill(net,header,0,3);int count=U(header,1);bool resize=false;
                    while(count-->0){
                        Fill(net,header,0,12);int x=U(header,0),y=U(header,2),a=U(header,4),b=U(header,6),enc=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(header,8));
                        if(enc==-223){InvalidateStream(false);EndTouchOnStreamChange();bmp.Dispose();w=a;h=b;bmp=Canvas(w,h,fast);resize=true;continue;}
                        if((enc!=0&&enc!=6)||x+a>w||y+b>h||a*b==0)throw new IOException("RFB obdĺžnik");
                        RectangleData(bmp,x,y,a,b,enc);
                    }
                    Request(!resize&&!benchmark);
                    if(!resize&&!closed){received++;Present(bmp);}
                }
                return "Odpojené";
            }catch(Exception e){return e.Message;}
            finally{StopWriter();if(inflater!=null)inflater.Dispose();compressed.Dispose();InvalidateStream(true);EndTouchOnStreamChange();secret=null;if(bmp!=null)bmp.Dispose();CleanupCanvas();if(client!=null)client.Close();}
        }
        internal void TestTap(){var point=new PointF(.25f,.75f);Send(Pointer(1,point,w,h));Send(Pointer(0,point,w,h));}
        internal string secret;
    }

    List<Phone> phones=new List<Phone>();
    CheckedListBox list=new CheckedListBox{CheckOnClick=true,Left=18,Top=56,Width=400,Height=118,BorderStyle=BorderStyle.None,BackColor=Color.FromArgb(34,48,69),ForeColor=Color.White};
    CheckBox group=new CheckBox{Left=18,Top=182,Width=396,Height=33,Text="Spoločné ovládanie označených telefónov",Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat};
    TextBox password=new TextBox{UseSystemPasswordChar=true,Left=215,Top=228,Width=200,MaxLength=8};
    Label note=new Label{Left=18,Top=400,Width=400,Height=105};
    static bool benchmark;
    CheckBox speed=new CheckBox{Left=18,Top=363,Width=402,Height=30,Checked=true,Text="Rýchly prenos  •  16-bit + kompresia"};
    Button upload, filza;
    static void CopyUSB(int id,string file){
        var start=new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\Python\Python312\python.exe"),
            "-I -X utf8 - "+id+" \""+file+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        if(!File.Exists(start.FileName))throw new IOException("Chýba Python 3.12 s pymobiledevice3.");
        using(var proc=Process.Start(start)){
            var error=proc.StandardError.ReadToEndAsync();
            proc.StandardInput.WriteLine(@"import asyncio, hashlib, sys, uuid
from pathlib import Path
from pymobiledevice3.usbmux import list_devices
from pymobiledevice3.lockdown import create_using_usbmux
from pymobiledevice3.services.afc import AfcService

async def send():
    device = next((d for d in await list_devices() if d.connection_type == 'USB' and d.devid == int(sys.argv[1])), None)
    if not device:
        raise RuntimeError('USB disconnected')
    f = Path(sys.argv[2])
    if not f.is_file() or f.stat().st_size == 0:
        raise RuntimeError('Empty file')
    async with await create_using_usbmux(serial=device.serial, connection_type='USB', autopair=False) as lock:
        async with AfcService(lock) as afc:
            folder='/Downloads/iBridge/'
            if not await afc.exists(folder[:-1]):
                await afc.makedirs(folder[:-1])
            tmp=folder+uuid.uuid4().hex+'.part'
            h=hashlib.sha1()
            try:
                handle=await afc.fopen(tmp,'w')
                try:
                    with f.open('rb') as src:
                        while block:=src.read(1024*1024):
                            h.update(block)
                            await afc.fwrite(handle,block)
                finally:
                    await afc.fclose(handle)
                if h.digest()!=await afc.get_file_hash(tmp):
                    raise RuntimeError('Checksum mismatch')
                dest=folder+f.name
                if await afc.exists(dest):
                    dest=folder+f.stem+'-'+uuid.uuid4().hex[:10]+f.suffix
                await afc.rename(tmp,dest)
                print('OK')
            except Exception:
                if await afc.exists(tmp):
                    await afc.rm_single(tmp)
                raise

asyncio.run(send())");
            proc.StandardInput.Close();
            var response=proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            if(proc.ExitCode!=0||response.Trim()!="OK"){
                string reason=error.Result.Trim().Split('\n').LastOrDefault()??"";
                throw new IOException("Prenos zlyhal. "+reason.Substring(0,Math.Min(72,reason.Length)));
            }
        }
    }
    void Note(string message){note.Text=message;}
    List<Phone> Targets(Phone source){
        if(wall!=null)return WallTargets(source);
        var ids=list.CheckedItems.Cast<int>().ToArray();
        if(studio!=null&&studio.Busy)return studio.AllowManual(source)?new List<Phone>{source}:new List<Phone>();
        if(!group.Checked||!ids.Contains(source.id))return new List<Phone>{source};
        var peers=phones.Where(p=>p.ready&&ids.Contains(p.id)&&(p.w>p.h)==(source.w>source.h)).ToList();
        if(peers.Count!=ids.Length){Note("Skupina pozastavená. Skontroluj pripojenie a orientáciu všetkých označených telefónov.");return new List<Phone>();}
        return peers;
    }
    bool CanChangeDevices(){
        if(studio==null||!studio.Busy)return true;
        Note("Počkaj na dokončenie prenosu alebo postupu.");return false;
    }
    void Scan(){
        if(wall!=null){wall.Refresh(true);return;}
        if(studio!=null&&studio.Busy){Note("Počkaj na dokončenie postupu.");return;}
        group.Checked=false;
        try{
            int[] ids=Devices();

            foreach(var p in phones.ToArray())if(!ids.Contains(p.id))p.Close();
            list.Items.Clear();foreach(int id in ids)list.Items.Add(id,ids.Length==1);
            Detect(ids);
            if(ids.Length==0)Note("Pripoj odomknutý iPhone cez USB a klikni na Obnoviť.");
        }catch(Exception e){Note(e.Message);}
    }
    void ShowPhones(){
        if(!CanChangeDevices())return;
        var ids=list.CheckedItems.Cast<int>().ToArray();
        if(ids.Length==0){Note("Označ aspoň jeden iPhone.");return;}
        var rect=Screen.FromControl(this).WorkingArea;
        int cw=Math.Min(375,Math.Max(220,(rect.Width-450)/ids.Length));
        int i=0;
        foreach(int id in ids){
            var old=phones.FirstOrDefault(item=>item.id==id);
            if(old!=null&&old.ready&&(ids.Length==1&&!separate||old.TopLevel)){old.WindowState=FormWindowState.Normal;if(old.TopLevel)old.Activate();else old.BringToFront();i++;continue;}
            if(old!=null)old.Close();
            var p=new Phone(this,id){fast=speed.Checked,secret=password.Text,StartPosition=FormStartPosition.Manual};
            p.SetBounds(rect.Left+445+i*cw,rect.Top,cw,Math.Min(rect.Height,cw*2+76));
            p.FormClosed+=(s,e)=>phones.Remove(p);phones.Add(p);if(ids.Length==1 && muxPort==27015 && !benchmark && !separate){
                p.TopLevel=false;p.FormBorderStyle=FormBorderStyle.None;p.Dock=DockStyle.Fill;
                screen.Controls.Add(p);p.Show();p.BringToFront();
            }else p.Show(this);i++;
        }
        password.Clear();
    }
    async void Import(bool local){
        if(!CanChangeDevices())return;
        var ids=list.CheckedItems.Cast<int>().ToArray();
        if(ids.Length==0){Note("Označ cieľové telefóny.");return;}
        using(var pick=new OpenFileDialog{Multiselect=true,Title=(local?"Filza • USB ":"Odoslať do Fotiek • USB ")+String.Join(", ",ids),Filter=local?"Súbory|*.*":"Fotky a videá|*.jpg;*.jpeg;*.png;*.heic;*.mov;*.mp4;*.m4v"}){
            if(pick.ShowDialog()!=DialogResult.OK)return;
            var files=pick.FileNames;
            filza.Enabled=upload.Enabled=false;Note(local?"Prenášam do Filzy…":"Prenášam do Fotiek…");
            try{
                var results=await Task.WhenAll(ids.Select(async id=>{
                    try{
                        if(!local)await ReadyPhotos(id);
                        return await Task.Run(()=>{
                    int n=0;
                    try{foreach(string file in files){if(local)CopyUSB(id,file);else Upload(id,file);n++;}return "USB "+id+": uložených "+n;}
                    catch(Exception ex){return "USB "+id+" ("+n+"/"+files.Length+"): "+ex.Message;}
                });}catch(Exception err){return "USB "+id+" • "+err.Message;}}));
                Note((local?"Filza  /var/mobile/Media/Downloads/iBridge\r\n":"")+String.Join(Environment.NewLine,results));
            }finally{filza.Enabled=upload.Enabled=true;}
        }
    }
    bool separate;
    Panel screen=new Panel{BackColor=Color.FromArgb(7,8,10)};
    static Color surface=Color.FromArgb(25,29,37),subtle=Color.FromArgb(172,183,199),accent=Color.FromArgb(97,228,190);
    static Label Caption(Control area,string text,int x,int y,int width,int h,float size,Color color,bool bold=false){
        var label=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(bold?"Segoe UI Semibold":"Segoe UI",size),ForeColor=color,AutoEllipsis=true};
        label.SetBounds(x,y,width,h);area.Controls.Add(label);return label;
    }
    Button DashboardButton(Control area,string text,int x,int y,int width,int height,Action action,bool primary=false){
        var b=new Button{Text=text,FlatStyle=FlatStyle.Flat,BackColor=primary?accent:Color.FromArgb(42,49,61),
            ForeColor=primary?Color.FromArgb(9,43,35):Color.White,Font=new Font("Segoe UI Semibold",10),Cursor=Cursors.Hand};
        b.SetBounds(x,y,width,height);
        b.FlatAppearance.BorderSize=0;
        b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(132,240,207):Color.FromArgb(58,69,84);
        b.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(66,194,156):Color.FromArgb(36,43,54);
        b.Click+=(o,e)=>{try{action();}catch(Exception ex){Note(ex.Message);}};
        area.Controls.Add(b);return b;
    }
    void Dashboard(){
        var available=Screen.PrimaryScreen.WorkingArea;
        AutoScroll=true;
        MinimumSize=new Size(Math.Min(890,available.Width),Math.Min(580,available.Height));
        ClientSize=new Size(Math.Min(1120,available.Width-26),Math.Min(692,available.Height-48));
        var layout=new TableLayoutPanel{ColumnCount=3,RowCount=1,Padding=new Padding(14),Dock=DockStyle.Fill,MinimumSize=new Size(904,650)};
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,373));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,334));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var left=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0,0,12,0),BackColor=surface};
        var right=new Panel{Dock=DockStyle.Fill,Margin=new Padding(12,0,0,0),BackColor=surface};
        screen.Dock=DockStyle.Fill;screen.Margin=Padding.Empty;
        layout.Controls.Add(left,0,0);layout.Controls.Add(screen,1,0);layout.Controls.Add(right,2,0);
        Controls.Add(layout);
        Caption(left,"iBridge",18,10,128,48,21,Color.White,true);
        Caption(left,"STUDIO 4   /   USB",151,19,181,33,9,accent,true);
        Caption(left,"Zariadenia",18,74,201,36,13,Color.White,true);
        DashboardButton(left,"Obnoviť",235,75,108,34,Scan);
        list.SetBounds(18,122,325,106);list.Font=new Font("Segoe UI",10);list.BackColor=BackColor;
        list.IntegralHeight=false;list.HorizontalScrollbar=true;
        left.Controls.Add(list);
        DashboardButton(left,"Označiť všetky",18,239,148,34,()=>{
            if(!CanChangeDevices())return;
            if(list.Items.Count==0){Note("Pripoj iPhony cez USB a obnov zoznam.");return;}
            for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,true);
            Note("Vybrané zariadenia: "+list.CheckedItems.Count+". Gestá sa zdieľajú iba po zapnutí.");
        });
        group.SetBounds(181,239,166,34);group.Text="Spoločné gestá";
        group.Appearance=Appearance.Normal;group.FlatStyle=FlatStyle.Standard;
        group.Cursor=Cursors.Hand;left.Controls.Add(group);
        Caption(left,"Heslo VNC",18,293,119,32,10,subtle);
        password.SetBounds(141,296,202,28);password.BackColor=BackColor;password.ForeColor=Color.White;password.BorderStyle=BorderStyle.FixedSingle;
        speed.SetBounds(18,332,325,31);speed.Text="Rýchly prenos obrazu";
        left.Controls.AddRange(new Control[]{password,speed});
        DashboardButton(left,"Pripojiť vybrané",18,378,325,43,ShowPhones);
        DashboardButton(left,"Samostatné okná",18,431,167,38,()=>{
            if(!CanChangeDevices()||list.CheckedItems.Count==0){Note("Najprv vyber iPhone a dokonči prípadný prenos.");return;}
            separate=true;try{ShowPhones();}finally{separate=false;}
        });
        DashboardButton(left,"Odpojiť",195,431,148,38,()=>{
            if(!CanChangeDevices())return;
            group.Checked=false;foreach(var p in phones.ToArray())p.Close();
            Note("Okná telefónov sú zatvorené.");
        });
        Caption(left,"Stav pripojenia",18,490,325,28,10,accent,true);
        note.SetBounds(18,522,325,86);note.Font=new Font("Segoe UI",9.5f);note.ForeColor=subtle;note.AutoEllipsis=true;left.Controls.Add(note);
        screen.Controls.Add(new Label{Text="Živý obraz\n\nVyber iPhone a klikni na Pripojiť vybrané.",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=subtle});
        Caption(right,"Postupy",18,18,286,38,15,Color.White,true);
        Caption(right,"Vyber iPhone, priraď mu videá a nastav účet aj kroky v Instagrame.",18,58,286,56,10,subtle);
        DashboardButton(right,"Moje postupy",18,125,286,48,()=>Studio().ShowPanel(),true);
        Caption(right,"Súbory",18,202,286,34,13,Color.White,true);
        upload=DashboardButton(right,"Rozdeliť médiá",18,248,286,43,()=>Studio().ShowMedia());
        filza=DashboardButton(right,"Odoslať do Filzy",18,300,286,40,()=>Import(true));
        Caption(right,"Rýchle ovládanie",18,369,286,34,13,Color.White,true);
        for(int i=0;i<3;i++){int j=i;DashboardButton(right,new[]{"Späť","Domov","Apky"}[j],18+98*i,414,90,40,()=>{
            var p=phones.FirstOrDefault(z=>z.ready&&list.CheckedItems.Contains(z.id));
            if(p==null){Note("Pripoj vybraný iPhone.");return;}
            if(!CanChangeDevices())return;
            p.Navigate(j);
        });}
        Caption(right,"Klávesové skratky",18,490,286,28,10,accent,true);
        Caption(right,"Ctrl + V     Vložiť v okne telefónu",18,525,286,28,9.5f,subtle);
        Caption(right,"Esc           Zastaviť postup",18,557,286,28,9.5f,subtle);
        KeyPreview=true;KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape&&studio!=null)studio.StopAll();};
    }
    MultiBridge(){
        SuspendLayout();
        Text="iBridge Studio 4   /   USB";Font=new Font("Segoe UI",10);
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(13,16,22);ForeColor=Color.White;
        speed.CheckedChanged+=(s,e)=>Note("Zmena sa prejaví po zatvorení a opätovnom otvorení okien.");
        list.Format+=(o,e)=>{if(e.ListItem is int)e.Value="  "+LabelOf((int)e.ListItem);};
        list.FormattingEnabled=true;
        list.ItemCheck+=(o,e)=>{if(e.CurrentValue!=e.NewValue)group.Checked=false;};
        group.CheckedChanged+=(o,e)=>{
            ClearScrolls();
            scrollPositions=new ScrollPositions();
            awaitingReels=false;
            foreach(var p in phones.ToArray())p.Release();
            group.ForeColor=group.Checked?accent:Color.White;
            Note(group.Checked?"Spoločné gestá sú zapnuté pre označené zariadenia. Skontroluj rozloženie displejov.":"Každé okno ovláda iba svoj iPhone.");
        };
        ResumeLayout(false);
        Dashboard();Shown+=(s,e)=>{if(testingRoot!=null)return;Scan();if(benchmark)for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,true);if(list.Items.Count==1||benchmark)ShowPhones();if(muxPort==27015&&!benchmark)Studio();};
        FormClosing+=(s,e)=>{if(studio!=null)studio.Shutdown();foreach(var p in phones.ToArray())p.Close();};
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length==0||args[0]=="--wall-perf"||args[0]=="--wall-test"||args[0]=="--wall-live")return RunWall(args);
        if(args.Length>0&&args[0]=="--ui-test")return UiTest();
        if(args.Length>0&&args[0]=="--usb-ui")return UsbUi();
        if(args.Length>0&&args[0]=="--selftest")return SelfTest();
        if(args.Length>0&&args[0]=="--recycle-test"){
            string fixture=Path.Combine(Path.GetTempPath(),"iBridge-recycle-test-"+Guid.NewGuid().ToString("N")+".mp4");
            try{
                File.WriteAllBytes(fixture,new byte[]{1,2,3});
                byte[] hash;using(var sha=SHA256.Create())hash=sha.ComputeHash(File.ReadAllBytes(fixture));
                if(!DesktopRecycle.MatchesUpload(fixture,hash)||!DesktopRecycle.SafePath(fixture))return 2;
                return DesktopRecycle.Move(fixture)&&!File.Exists(fixture)?0:3;
            }catch(Exception e){Console.WriteLine(e.Message);return 4;}
            finally{if(File.Exists(fixture))File.Delete(fixture);}
        }
        if(args.Length>0&&args[0]=="--identify"){try{var found=CachedDevices();var fast=Discover(true);foreach(var item in found)Console.WriteLine(item.Id+" "+item.Model+" "+item.OS);return found.Length>0&&found.All(v=>fast.Any(x=>x.Identity==v.Identity&&x.Id==v.Id))?0:3;}catch(Exception ex){Console.WriteLine(ex.Message);return 4;}}
        if(args.Length>0&&args[0]=="--bench"){
            benchmark=true;
            var main=new MultiBridge();int result=1;
            var poll=new System.Windows.Forms.Timer{Interval=100};
            var clock=Stopwatch.StartNew();
            poll.Tick+=(s,e)=>{
                var phone=main.phones.FirstOrDefault();
                if(phone!=null&&main.phones.All(p=>p.frames>=4)){
                    foreach(var ph in main.phones)Console.WriteLine("OK "+ph.id+" "+ph.w+"x"+ph.h+" received="+ph.received+" frames="+ph.frames+" elapsed="+clock.ElapsedMilliseconds);result=0;main.Close();
                }else if(clock.ElapsedMilliseconds>12000){Console.WriteLine(main.note.Text);main.Close();}
            };
            poll.Start();Application.Run(main);return result;
        }
        if(args.Length>0&&(args[0]=="--test"||args[0]=="--routes")){
            muxPort=int.Parse(args[1]);if(muxPort<49152||muxPort>65535)return 2;
            var app=new MultiBridge();int phase=0,ticks=0,rc=1;
            var t=new System.Windows.Forms.Timer{Interval=120};
            t.Tick+=async(o,e)=>{
                if(++ticks>90){Console.WriteLine(app.note.Text);app.Close();return;}
                if(phase==0){
                    if(app.list.Items.Count!=3)return;
                    for(int i=0;i<3;i++)app.list.SetItemChecked(i,true);
                    app.ShowPhones();phase++;return;
                }
                if(phase==1&&app.phones.Count==3&&app.phones.All(p=>p.ready&&p.received>=3&&p.frames>=1)){
                    app.group.Checked=true;
                    var first=app.phones.First();
                    foreach(var p in app.Targets(first))p.TestTap();
                    first.Navigate(1);phase++;return;
                }
                if(phase==2||phase==3){
                    if(app.phones.Any(p=>p.navigating))return;
                    app.phones.First().Navigate(phase==2?2:0);phase++;return;
                }
                if(phase==4){
                    if(app.phones.Any(p=>p.navigating))return;
                    app.group.Checked=false;
                    foreach(var p in app.Targets(app.phones.First()))p.TestTap();
                    if(args[0]=="--routes"){
                        phase=99;t.Stop();
                        try{await app.Studio().MockRoutes(args[2]);rc=0;}catch(Exception ex){Console.WriteLine(ex);}
                        app.Close();return;
                    }
                    Parallel.ForEach(new[]{1,2,3},id=>Upload(id,args[2]));phase++;return;
                }
                if(phase>=5&&++phase>10){rc=0;app.Close();}
            };
            t.Start();Application.Run(app);return rc;
        }
        using(var mutex=new Mutex(false,"Local\\iBridgeStudioPC")){if(!mutex.WaitOne(0)){MessageBox.Show("iBridge Studio už beží.");return 0;}Application.Run(new MultiBridge());}return 0;
    }
}

