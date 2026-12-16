using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
partial class MultiBridge {

    static int SelfTest(){
        if(!Chain.Tests())return 2;
        Console.WriteLine("PASS plans, device-specific Reels signatures, confirmation");return 0;
    }
    partial class Chain {
        class ReelsIcon { public float X,Y; public int W,H; public int[] Pattern; public ReelsIcon Active; }
        string IconFile{get{return Path.Combine(folder,"reels.json");}}
        static int[] Pattern(Bitmap b,float x,float y){
            var v=new List<int>();
            for(int j=-12;j<=12;j++)for(int i=-12;i<=12;i++){
                var c=b.GetPixel(Math.Max(0,Math.Min(b.Width-1,(int)(b.Width*(x+i*.0035f)))),Math.Max(0,Math.Min(b.Height-1,(int)(b.Height*y+j*.0035f*b.Width))));
                v.Add((c.R+c.G+c.B)/3);
            }
            return v.ToArray();
        }
        internal static bool Tests(){
            if(!ReelsTests())return false;
            var p=new Page{dialog="Switch Container Switch to Container 8? Apps: Instagram All listed apps Cancel Switch"};
            return Confirm(p,"Container 8")&&!Confirm(p,"Container 80")&&PlanTests();
        }
    }
    partial class StudioWindow:Form {
        internal readonly string Root=V5Root;
        MultiBridge owner;
        Dictionary<string,Chain> panels=new Dictionary<string,Chain>();
        TabControl tabs=new TabControl{Dock=DockStyle.Fill};
        Label status=new Label{Dock=DockStyle.Bottom,Height=36,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0)};
        bool quit;
        internal bool sending;
        internal bool Busy{get{return running||sending||panels.Values.Any(c=>c.Busy);}}
        internal bool AllowManual(Phone p){return !sending&&panels.Values.Any(c=>c.Manual&&c.meta.Id==p.id);}
        Task<Metadata[]> probe;
        internal Task<Metadata[]> Probe(){if(probe==null||probe.IsCompleted)probe=Task.Run(()=>Discover(true));return probe;}
        internal void Interrupt(Phone p){
            Metadata d;
            if(owner.known.TryGetValue(p.id,out d)&&!AllowManual(p))QuickStop(d.Identity);
        }
        internal void StopAll(){cancelMedia=true;foreach(var c in panels.Values)c.Cancel();}
        void Say(string s){if(!IsDisposed){status.Text=s;owner.Note(s);}}
        internal void Report(Chain c,string s){StepStatus(c.meta.Identity,s);Card v;if(cards.TryGetValue(c.meta.Identity,out v))v.State.Text=s;Say(c.meta.Name+"  ·  "+s);}
        Button Btn(Control parent,string label,int x,int w,Action action,bool green=false){
            var b=new Button{Text=label,Left=x,Top=7,Width=w,Height=35,BackColor=green?Color.FromArgb(112,75,218):Color.FromArgb(38,42,62),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
            b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>{try{action();}catch(Exception ex){Say(ex.Message);}};parent.Controls.Add(b);return b;
        }
        internal StudioWindow(MultiBridge m){
            owner=m;AutoScaleMode=AutoScaleMode.None;Font=new Font("Segoe UI",10);Text="iBridge Studio 5   /   Postupy a médiá";BackColor=Color.FromArgb(15,17,22);ForeColor=Color.White;
            var rect=Screen.PrimaryScreen.WorkingArea;ClientSize=new Size(Math.Min(1010,rect.Width-30),Math.Min(780,rect.Height-55));StartPosition=FormStartPosition.CenterScreen;
            var top=new Panel{Dock=DockStyle.Top,Height=65,AutoScroll=true};
            Controls.Add(tabs);Controls.Add(top);Controls.Add(status);
            SetupBoard(top);
            KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)StopAll();if(e.Control&&e.KeyCode==Keys.V&&(Clipboard.ContainsFileDropList()||Clipboard.ContainsImage())){e.SuppressKeyPress=true;PasteMedia();}};
            AllowDrop=true;DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
            DragDrop+=(s,e)=>AddMedia((string[])e.Data.GetData(DataFormats.FileDrop));
            FormClosing+=(s,e)=>{if(!quit&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
            BuildMedia();RefreshDevices();
        }
        internal void RefreshDevices(){
            foreach(var d in owner.known.Values.OrderBy(x=>x.Name)){
                if(String.IsNullOrEmpty(d.Identity)||panels.ContainsKey(d.Identity))continue;
                try{
                    var old=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"iBridge12");
                    var dest=Path.Combine(Root,d.Identity);
                    if(!Directory.Exists(dest)&&File.Exists(Path.Combine(old,"device.txt"))&&File.ReadAllText(Path.Combine(old,"device.txt"))==d.Identity){
                        Directory.CreateDirectory(dest);
                        if(File.Exists(Path.Combine(old,"containers.txt")))File.Copy(Path.Combine(old,"containers.txt"),Path.Combine(dest,"containers.txt"));
                        if(File.Exists(Path.Combine(old,"chains.json"))){
                            var js=new JavaScriptSerializer();var plans=js.Deserialize<List<Chain.Plan>>(File.ReadAllText(Path.Combine(old,"chains.json")));
                            foreach(var plan in plans){plan.Armed=false;plan.State="Importované · čas vypnutý";}
                            File.WriteAllText(Path.Combine(dest,"chains.json"),js.Serialize(plans));
                        }
                    }
                    var c=new Chain(this,owner,d);var page=new TabPage(d.Name){BackColor=BackColor};
                    page.Controls.Add(c);tabs.TabPages.Add(page);c.Show();
                    try{AddCard(c,page);panels.Add(d.Identity,c);}catch{tabs.TabPages.Remove(page);page.Dispose();throw;}
                }catch(Exception ex){Say(ex.Message);}
            }
            DeviceStatus();UpdateColumns();RefreshCounts();
        }
        internal void DeviceStatus(){
            RefreshCounts();
            foreach(var c in panels.Values){
                var d=owner.known.Values.FirstOrDefault(x=>x.Identity==c.meta.Identity);
                if(d!=null)c.UpdateDevice(d);
                if(tabs.IsHandleCreated&&c.Parent is TabPage&&tabs.TabPages.Contains((TabPage)c.Parent))c.Parent.Text=c.meta.Name+(d==null?" · offline":" · USB "+d.Id);
            }
        }
        internal void ShowPanel(){if(!Visible)Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();DeviceStatus();
            tabs.SelectedTab=board;RefreshCards();
        }
        internal void Shutdown(){quit=true;cancelMedia=true;foreach(var c in panels.Values)c.Shutdown();Close();}
    }
}

