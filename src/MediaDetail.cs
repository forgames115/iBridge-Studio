using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
partial class MultiBridge {
    partial class StudioWindow {
        sealed class TransferGrid:DataGridView {
            public TransferGrid(){DoubleBuffered=true;}
        }
        enum TransferKind {Sending,Delivered,Failed,Unknown}
        sealed class Delivery {
            public TransferKind Kind;
            public long Sent,Total;
            public string Error;
            public void Report(long bytes,long total){
                Interlocked.Exchange(ref Total,total);
                Interlocked.Exchange(ref Sent,bytes);
            }
        }
        sealed class PreviewItem {
            public Bitmap Image;
            public string Name,Path,Ext,Size;
            public volatile bool Removed;
        }
        Button retryMedia;
        bool mediaLocked;
        readonly System.Windows.Forms.Timer mediaPulse=new System.Windows.Forms.Timer{Interval=140};
        readonly Queue<PreviewItem> thumbQueue=new Queue<PreviewItem>();
        bool worker;
        volatile bool thumbnailsClosed;
        readonly Font smaller=new Font("Segoe UI",8.5f);
        readonly Font medium=new Font("Segoe UI Semibold",9.5f);
        static readonly Color fog=Color.FromArgb(179,186,211),jade=Color.FromArgb(105,236,191),
            lilac=Color.FromArgb(191,165,255),coral=Color.FromArgb(255,154,165),amber=Color.FromArgb(255,203,123);
        IEnumerable<DataGridViewCell> AllTargets(){return Rows.SelectMany(r=>r.Cells.Cast<DataGridViewCell>().Skip(1));}
        static bool Tagged(DataGridViewCell c,TransferKind kind){var t=c.Tag as Delivery;return t!=null&&t.Kind==kind;}
        static bool IsDelivered(DataGridViewCell c){return Tagged(c,TransferKind.Delivered);}
        static bool IsUncertain(DataGridViewCell c){return Tagged(c,TransferKind.Unknown);}
        static bool Retryable(DataGridViewCell c){return Marked(c)&&Tagged(c,TransferKind.Failed);}
        static string ByteLabel(long n){
            if(n>=1073741824L)return (n/1073741824d).ToString("0.00")+" GB";
            if(n>=1048576L)return (n/1048576d).ToString("0.0")+" MB";
            if(n>=1024L)return (n/1024d).ToString("0.0")+" kB";
            return n+" B";
        }
        void ConfirmDelivery(DataGridViewCell c){
            c.Tag=new Delivery{Kind=TransferKind.Delivered};
            c.ToolTipText="Uložené vo Fotkách";c.ReadOnly=true;c.Value=false;
            grid.InvalidateCell(c);
        }
        void FailDelivery(DataGridViewCell c,Exception ex){
            bool uncertain=ex is UncertainUploadException;
            c.Tag=new Delivery{Kind=uncertain?TransferKind.Unknown:TransferKind.Failed,Error=ex.Message};
            c.ToolTipText=ex.Message+(uncertain?" Skontroluj Fotky na telefóne.":" Klikni pre podrobnosti.");
            if(uncertain){c.ReadOnly=true;c.Value=false;}
            grid.InvalidateCell(c);
        }
        void FailBatch(Batch job,Exception ex){
            job.error=ex.Message;
            foreach(var r in job.rows){
                var c=r.Cells[job.d.Identity];if(Marked(c))FailDelivery(c,ex);
            }
        }
        void InitializeDetails(){
            grid.EditMode=DataGridViewEditMode.EditProgrammatically;
            grid.CellPainting+=DrawMediaCell;
            grid.CellClick+=(s,e)=>{if(e.ColumnIndex>0&&e.RowIndex>=0)ActivateTarget(grid[e.ColumnIndex,e.RowIndex]);};
            grid.KeyDown+=(s,e)=>{
                if(e.KeyCode!=Keys.Space||grid.CurrentCell==null||grid.CurrentCell.ColumnIndex<1)return;
                e.Handled=e.SuppressKeyPress=true;ActivateTarget(grid.CurrentCell);
            };
            mediaPulse.Tick+=(s,e)=>{
                if(quit||!mediaLocked||!Visible||tabs.SelectedTab!=mediaPage||WindowState==FormWindowState.Minimized)return;
                var cells=AllTargets().Where(c=>Tagged(c,TransferKind.Sending)).ToArray();
                foreach(var c in cells)grid.InvalidateCell(c);
                if(cells.Length>0)mediaHelp.Text=String.Join("       ",cells.Select(c=>{
                    var t=(Delivery)c.Tag;
                    return c.OwningColumn.Tag+"   "+ByteLabel(Interlocked.Read(ref t.Sent))+" / "+ByteLabel(Interlocked.Read(ref t.Total));
                }));
                else mediaHelp.Text="Čakám na pripravenosť telefónov alebo dokončenie postupu.";
            };
            FormClosed+=(s,e)=>{
                thumbnailsClosed=true;
                mediaPulse.Stop();mediaPulse.Dispose();
                foreach(var r in Rows)DropPreview(r);
                lock(thumbQueue)thumbQueue.Clear();
                smaller.Dispose();medium.Dispose();
            };
        }
        void ActivateTarget(DataGridViewCell c){
            if(mediaLocked||quit||IsDelivered(c))return;
            var t=c.Tag as Delivery;
            if(IsUncertain(c)){
                var answer=MessageBox.Show(this,c.OwningColumn.HeaderText+"\n"+c.OwningRow.Cells[0].Value+"\n\n"+t.Error+
                    "\n\nSkontroluj Fotky na telefóne. Je tam tento súbor?\nÁno – označiť ako uložený.\nNie – povoliť nový pokus.\nZrušiť – nechať zablokované.",
                    "Skontrolovať uloženie",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button3);
                if(answer==DialogResult.Yes)ConfirmDelivery(c);
                else if(answer==DialogResult.No){c.ReadOnly=false;FailDelivery(c,new IOException("Vo Fotkách sa súbor nenašiel."));c.Value=true;}
                Summary();return;
            }
            if(t!=null&&t.Kind==TransferKind.Failed){
                string choice=Marked(c)?"Vyradiť z ďalšieho prenosu?":"Pridať späť do ďalšieho prenosu?";
                if(MessageBox.Show(this,t.Error+"\n\n"+choice,"Chyba prenosu",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            }
            if(!Marked(c)&&!Online().Any(x=>x.Identity==c.OwningColumn.Name)){Say("Cieľ je odpojený. Obnov pripojenie cez USB.");return;}
            if(!c.ReadOnly)c.Value=!Marked(c);
        }
        void RemoveMedia(){
            if(mediaLocked)return;
            var selected=grid.SelectedRows.Cast<DataGridViewRow>().ToArray();
            if(selected.Any(r=>r.Cells.Cast<DataGridViewCell>().Any(IsUncertain))){
                Say("Najprv klikni na Skontrolovať a over uloženie vo Fotkách.");return;
            }
            editingMedia=true;
            try{foreach(var r in selected){DropPreview(r);grid.Rows.Remove(r);}}
            finally{grid.ClearSelection();editingMedia=false;Summary();}
        }
        static void DropPreview(DataGridViewRow r){
            var it=r.Cells[0].Tag as PreviewItem;if(it==null)return;
            it.Removed=true;
            if(it.Image!=null){it.Image.Dispose();it.Image=null;}
        }
        static void DrawLabel(Graphics g,string value,Font f,Rectangle rect,Color color,bool center){
            TextRenderer.DrawText(g,value,f,rect,color,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|
                TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping|(center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }
        void DrawMediaCell(object sender,DataGridViewCellPaintingEventArgs e){
            if(e.ColumnIndex<0||e.RowIndex<0||quit)return;
            var c=grid[e.ColumnIndex,e.RowIndex];var rect=e.CellBounds;
            e.PaintBackground(e.ClipBounds,true);
            var g=e.Graphics;var state=g.Save();
            try{
                g.IntersectClip(rect);
                if(e.ColumnIndex==0){
                    var it=c.Tag as PreviewItem;
                    if(it==null)return;
                    var area=new Rectangle(rect.X+12,rect.Y+9,46,46);
                    using(var brush=new SolidBrush(Color.FromArgb(43,40,73)))g.FillRectangle(brush,area);
                    if(it.Image!=null){
                        var img=it.Image;
                        float ratio=Math.Min(46f/img.Width,46f/img.Height);
                        var width=(int)(img.Width*ratio);var height=(int)(img.Height*ratio);
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img,new Rectangle(area.X+(46-width)/2,area.Y+(46-height)/2,width,height));
                    }else DrawLabel(g,it.Ext,smaller,area,lilac,true);
                    DrawLabel(g,it.Name,medium,new Rectangle(rect.X+68,rect.Y+9,rect.Width-76,23),Color.WhiteSmoke,false);
                    DrawLabel(g,it.Ext+"   ·   "+it.Size,smaller,new Rectangle(rect.X+68,rect.Y+32,rect.Width-76,22),fog,false);
                }else{
                    var t=c.Tag as Delivery;
                    if(t==null){
                        bool on=Marked(c);
                        var box=new Rectangle(rect.Left+(rect.Width-20)/2,rect.Top+(rect.Height-20)/2,20,20);
                        using(var brush=new SolidBrush(on?Color.FromArgb(122,82,232):Color.FromArgb(27,30,46)))g.FillRectangle(brush,box);
                        using(var pen=new Pen(on?lilac:Color.FromArgb(111,121,153)))g.DrawRectangle(pen,box);
                        if(on)DrawLabel(g,"✓",medium,box,Color.White,true);
                    }else if(t.Kind==TransferKind.Sending){
                        long sent=Interlocked.Read(ref t.Sent),total=Interlocked.Read(ref t.Total);
                        double frac=total<=0?0:Math.Min(1.0,(double)sent/total);
                        var bar=new Rectangle(rect.X+13,rect.Y+42,rect.Width-26,4);
                        using(var b=new SolidBrush(Color.FromArgb(52,54,78)))g.FillRectangle(b,bar);
                        bar.Width=(int)(bar.Width*frac);using(var b=new SolidBrush(lilac))g.FillRectangle(b,bar);
                        DrawLabel(g,frac>=1?"Čakám na potvrdenie":Math.Floor(frac*100)+" %",smaller,new Rectangle(rect.X+6,rect.Y+10,rect.Width-12,26),lilac,true);
                    }else if(t.Kind==TransferKind.Delivered)DrawLabel(g,"✓   Uložené",medium,rect,jade,true);
                    else{
                        string caption=t.Kind==TransferKind.Unknown?"Skontrolovať":Marked(c)?"Chyba":"Vyradené";
                        DrawLabel(g,caption,medium,new Rectangle(rect.X+5,rect.Y+9,rect.Width-10,23),t.Kind==TransferKind.Unknown?amber:coral,true);
                        DrawLabel(g,t.Error,smaller,new Rectangle(rect.X+7,rect.Y+32,rect.Width-14,21),fog,true);
                    }
                    if(grid.Focused&&grid.CurrentCell==c){
                        using(var pen=new Pen(lilac))g.DrawRectangle(pen,Rectangle.Inflate(rect,-2,-2));
                    }
                }
                e.Handled=true;
            }finally{g.Restore(state);}
        }
        // Request local thumbnails through the installed Windows thumbnail providers.
        // Unsupported formats and missing codecs retain their extension tile.
        [StructLayout(LayoutKind.Sequential)] struct ThumbSize{public int X,Y;}
        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IThumbnailFactory{
            [PreserveSig] int GetImage(ThumbSize size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IThumbnailFactory factory);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
        static Bitmap ReadThumb(string file){
            Guid iid=typeof(IThumbnailFactory).GUID;IThumbnailFactory factory=null;IntPtr handle=IntPtr.Zero;
            try{
                if(SHCreateItemFromParsingName(file,IntPtr.Zero,ref iid,out factory)!=0)return null;
                if(factory.GetImage(new ThumbSize{X=90,Y=90},8,out handle)!=0||handle==IntPtr.Zero)return null;
                using(var source=Image.FromHbitmap(handle))return new Bitmap(source);
            }catch{return null;}
            finally{if(handle!=IntPtr.Zero)DeleteObject(handle);if(factory!=null)Marshal.ReleaseComObject(factory);}
        }
        void TrackPreview(DataGridViewRow row,string path){
            var it=new PreviewItem{Path=path,Name=Path.GetFileName(path),Ext=Path.GetExtension(path).TrimStart('.').ToUpperInvariant(),Size="Nedostupné"};
            try{it.Size=ByteLabel(new FileInfo(path).Length);}catch{}
            row.Cells[0].Tag=it;
            if(testingRoot!=null||muxPort!=27015||path.StartsWith(@"\\"))return;
            lock(thumbQueue){
                thumbQueue.Enqueue(it);if(worker)return;worker=true;
            }
            var thread=new Thread(LoadPreviews){IsBackground=true};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();
        }
        void LoadPreviews(){
            while(!thumbnailsClosed){
                PreviewItem it;
                lock(thumbQueue){
                    if(thumbQueue.Count==0){worker=false;return;}
                    it=thumbQueue.Dequeue();
                }
                if(it.Removed)continue;
                Bitmap image=ReadThumb(it.Path);
                if(image==null)continue;
                try{
                    if(thumbnailsClosed||it.Removed||!IsHandleCreated){image.Dispose();continue;}
                    Invoke((Action)(()=>{
                        if(it.Removed||thumbnailsClosed||grid.IsDisposed){image.Dispose();return;}
                        it.Image=image;grid.InvalidateColumn(0);
                    }));
                }catch{if(it.Image==null)image.Dispose();}
            }
        }
        void TestDeliveryStates(){
            var first=grid.Rows[0].Cells["mock1"];var second=grid.Rows[1].Cells["mock2"];
            FailDelivery(first,new IOException("Mock rejection"));
            second.Tag=new Delivery{Kind=TransferKind.Unknown,Error="Mock lost acknowledgment"};second.ReadOnly=true;second.Value=false;
            var retry=Batches(true);
            if(retry.Count!=1||retry[0].rows.Count!=1||retry[0].d.Identity!="mock1"||!IsUncertain(second)||Marked(second))throw new Exception("Retry isolation");
            ConfirmDelivery(first);
            try{Batches(true);throw new Exception("Duplicate retry");}catch(IOException){}
            first.ReadOnly=second.ReadOnly=false;first.Tag=second.Tag=null;first.ToolTipText=second.ToolTipText="";first.Value=second.Value=true;
            var d=new Delivery();d.Report(40,100);if(d.Sent!=40||d.Total!=100)throw new Exception("Byte progress");
        }
    }
}
