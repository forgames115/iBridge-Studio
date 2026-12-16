using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
partial class MultiBridge {
    partial class StudioWindow {
        TabPage mediaPage=new TabPage("Fotky a videá");
        DataGridView grid=new TransferGrid{Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None,SelectionMode=DataGridViewSelectionMode.FullRowSelect,BackgroundColor=Color.FromArgb(18,21,33),BorderStyle=BorderStyle.None};
        Panel tools=new Panel{Dock=DockStyle.Top,Height=54,AutoScroll=true};
        Label counts=new Label{Dock=DockStyle.Bottom,Height=58,TextAlign=ContentAlignment.MiddleLeft};
        List<string> temp=new List<string>();
        bool cancelMedia,editingMedia;
        Button even,allPhones,sendNow,removeRows;
        Label mediaHelp=new Label{Dock=DockStyle.Top,Height=54,Padding=new Padding(12,0,8,0),TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(192,190,224)};
        void BuildMedia(){
            tabs.TabPages.Add(mediaPage);mediaPage.BackColor=BackColor;
            mediaPage.Controls.Add(grid);mediaPage.Controls.Add(mediaHelp);mediaPage.Controls.Add(tools);mediaPage.Controls.Add(counts);
            counts.Padding=new Padding(12,0,4,0);counts.ForeColor=Color.Gainsboro;
            grid.EnableHeadersVisualStyles=false;grid.RowTemplate.Height=64;grid.ColumnHeadersHeight=52;
            grid.AllowUserToResizeRows=false;grid.AllowUserToResizeColumns=false;
            grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.GridColor=Color.FromArgb(43,48,66);grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
            var header=grid.ColumnHeadersDefaultCellStyle;
            header.BackColor=Color.FromArgb(30,34,52);header.ForeColor=Color.WhiteSmoke;header.SelectionBackColor=header.BackColor;
            header.Alignment=DataGridViewContentAlignment.MiddleCenter;
            var style=grid.DefaultCellStyle;style.BackColor=grid.BackgroundColor;style.ForeColor=Color.WhiteSmoke;
            style.SelectionBackColor=Color.FromArgb(46,43,76);style.SelectionForeColor=Color.White;
            grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(23,26,40);
            var file=new DataGridViewTextBoxColumn{Name="file",HeaderText="Súbor",ReadOnly=true,MinimumWidth=236,Width=255,SortMode=DataGridViewColumnSortMode.NotSortable};
            file.DefaultCellStyle.Padding=new Padding(12,0,4,0);file.HeaderCell.Style.Padding=file.DefaultCellStyle.Padding;
            file.HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleLeft;
            grid.Columns.Add(file);
            grid.SizeChanged+=(s,e)=>FitColumns();
            InitializeDetails();
            grid.CellValueChanged+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>0&&!editingMedia)Summary();};
            grid.SelectionChanged+=(s,e)=>{if(removeRows!=null)removeRows.Enabled=grid.SelectedRows.Count>0;};
            Btn(tools,"+ Súbory",6,98,Pick);
            even=Btn(tools,"Rozdeliť rovnomerne",110,174,()=>Assign(false));
            allPhones=Btn(tools,"Všetkým",290,96,()=>Assign(true));
            removeRows=Btn(tools,"Odobrať",392,100,RemoveMedia);
            retryMedia=Btn(tools,"Opakovať chyby",498,155,()=>SendMedia(true));
            sendNow=Btn(tools,"Odoslať médiá",659,158,()=>SendMedia(false),true);
            foreach(Button b in tools.Controls.OfType<Button>()){
                b.BackColor=b==sendNow?Color.FromArgb(117,77,221):Color.FromArgb(36,40,58);
                b.FlatAppearance.MouseOverBackColor=b==sendNow?Color.FromArgb(137,94,235):Color.FromArgb(62,57,90);
                b.Cursor=Cursors.Hand;
            }
            FormClosed+=(s,e)=>{foreach(var f in temp)try{File.Delete(f);}catch{}};
        }
        void FitColumns(){
            if(grid.IsDisposed||grid.Columns.Count==0||grid.ClientSize.Width<10)return;
            int width=grid.ClientSize.Width-SystemInformation.VerticalScrollBarWidth;
            int n=grid.Columns.Count-1;
            int cell=Math.Max(136,Math.Min(208,(width-240)/Math.Max(1,n)));
            grid.Columns[0].Width=Math.Max(236,width-cell*n);
            for(int i=1;i<=n;i++)grid.Columns[i].Width=cell;
        }
        void SetMediaLocked(bool locked){
            if(quit||IsDisposed)return;
            mediaLocked=locked;
            tools.Enabled=!locked;
            grid.ClearSelection();
            if(locked){mediaHelp.Text="Čakám na pripravenosť telefónov. Esc zastaví ďalšie súbory.";mediaPulse.Start();}
            else mediaPulse.Stop();
            if(!locked){grid.ClearSelection();Summary();}
        }
        IEnumerable<DataGridViewRow> Rows{get{return grid.Rows.Cast<DataGridViewRow>();}}
        Metadata[] Online(){return owner.known.Values.Where(d=>!String.IsNullOrWhiteSpace(d.Identity)).GroupBy(d=>d.Identity).Select(g=>g.First()).OrderBy(x=>x.Name).ThenBy(x=>x.Id).ToArray();}
        void UpdateColumns(){
            if(quit||grid.IsDisposed)return;
            var ds=Online();
            grid.EndEdit();
            foreach(var d in ds){
                if(!grid.Columns.Contains(d.Identity))grid.Columns.Add(new DataGridViewTextBoxColumn{ValueType=typeof(bool),Name=d.Identity,MinimumWidth=132,Width=146,SortMode=DataGridViewColumnSortMode.NotSortable});
                var col=grid.Columns[d.Identity];
                col.Tag=d.Name;col.HeaderText=d.Name+"\nUSB "+d.Id;
                col.HeaderCell.Style.ForeColor=Color.WhiteSmoke;
            }
            foreach(var col in grid.Columns.Cast<DataGridViewColumn>().Skip(1).ToArray()){
                if(ds.Any(d=>d.Identity==col.Name))continue;
                if(!Rows.Any(r=>Marked(r.Cells[col.Index])||r.Cells[col.Index].ReadOnly)){
                    grid.Columns.Remove(col);continue;
                }
                col.HeaderText=col.Tag+"\nOdpojený";col.HeaderCell.Style.ForeColor=Color.SandyBrown;
            }
            FitColumns();Summary();
        }
        static bool Marked(DataGridViewCell c){return !c.ReadOnly&&Object.Equals(c.Value,true);}
        internal int MediaCount(string identity){
            if(String.IsNullOrEmpty(identity)||grid.IsDisposed||!grid.Columns.Contains(identity))return 0;
            return Rows.Count(r=>Marked(r.Cells[identity]));
        }
        readonly Dictionary<string,int> queuedCounts=new Dictionary<string,int>();
        internal int DashboardCount(string key){
            int n;return queuedCounts.TryGetValue(key,out n)?n:0;
        }
        void Summary(){
            if(quit||editingMedia||grid.IsDisposed||sendNow==null)return;
            var ds=Online().Where(d=>grid.Columns.Contains(d.Identity)).ToArray();bool has=grid.Rows.Count!=0;
            queuedCounts.Clear();
            foreach(var d in ds)queuedCounts[d.Identity]=MediaCount(d.Identity);
            int pending=queuedCounts.Values.Sum();
            int failed=ds.Sum(d=>Rows.Count(r=>Retryable(r.Cells[d.Identity])));
            int unclear=AllTargets().Count(IsUncertain);
            int done=AllTargets().Count(IsDelivered);
            retryMedia.Enabled=failed>0;
            even.Enabled=allPhones.Enabled=has&&ds.Length>0;
            removeRows.Enabled=grid.SelectedRows.Count>0;sendNow.Enabled=pending>0;
            if(!mediaLocked)mediaHelp.Text=ds.Length==0?"Pripoj iPhony cez USB, odomkni ich a obnov pripojenie na dashboarde.":
                !has?"Vyber súbory alebo ich sem presuň. Každý súbor môže mať viac cieľov.":
                unclear>0?"Uloženie sa nepodarilo overiť. Klikni na Skontrolovať až po kontrole vo Fotkách.":
                failed>0?"Kliknutím na chybu zobrazíš podrobnosti. Opakovať chyby odošle iba označené neúspešné prenosy.":
                "Odoslať médiá prenesie iba súbory. Horné tlačidlo spustí aj postupy označených iPhonov z dashboardu.";
            counts.Text="Súbory   "+grid.Rows.Count+"      ·      Čaká   "+pending+"      ·      Uložené   "+done+
                "      ·      Chyby   "+failed+"      ·      Overiť   "+unclear+
                "\n"+String.Join("       ",ds.Select(d=>d.Name+"  /  USB "+d.Id+"      "+DashboardCount(d.Identity)));
            RefreshCounts();
        }
        void Assign(bool all){
            UpdateColumns();
            var ds=Online();if(ds.Length==0){Say("Obnov zoznam pripojených iPhonov.");return;}
            if(Rows.Any(r=>r.Cells.Cast<DataGridViewCell>().Any(Marked))&&MessageBox.Show("Nahradiť aktuálne priradenia?","Médiá",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            editingMedia=true;
            try{
                int k=0;
                foreach(var r in Rows){
                    // A partially delivered row already has explicit destinations.
                    // Keep the remaining assignments instead of erasing failed retries.
                    if(!all&&r.Cells.Cast<DataGridViewCell>().Skip(1).Any(c=>c.ReadOnly))continue;
                    foreach(DataGridViewCell c in r.Cells)if(c.ColumnIndex>0&&!c.ReadOnly)c.Value=false;
                    var targets=ds.Where(d=>!r.Cells[d.Identity].ReadOnly).ToArray();
                    if(targets.Length==0)continue;
                    if(all){foreach(var d in targets)r.Cells[d.Identity].Value=true;}
                    else r.Cells[targets[k++%targets.Length].Identity].Value=true;
                }
            }finally{editingMedia=false;Summary();}
        }
        internal void ShowMedia(){
            if(quit||IsDisposed)return;
            if(!Visible)Show();
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            Activate();
            if(tabs.TabPages.Contains(mediaPage)&&tabs.SelectedTab!=mediaPage)tabs.SelectedTab=mediaPage;
            UpdateColumns();
        }
        internal void PickTarget(string identity){ShowMedia();PickFor(identity);}
        internal void Pick(){PickFor(null);}
        internal void PickFor(string identity){
            if(sending||running)return;
            using(var f=new OpenFileDialog{Multiselect=true,Filter="Fotky a videá|*.jpg;*.jpeg;*.png;*.heic;*.mov;*.mp4;*.m4v"})
                if(f.ShowDialog(Visible?(Form)this:owner)==DialogResult.OK)AddMedia(f.FileNames,identity);
        }
        internal void PasteMedia(){
            try{
                if(Clipboard.ContainsFileDropList())AddMedia(Clipboard.GetFileDropList().Cast<string>().ToArray());
                else if(Clipboard.ContainsImage())using(var img=Clipboard.GetImage()){
                    string f=Path.Combine(Path.GetTempPath(),"iBridge-"+Guid.NewGuid()+".png");
                    temp.Add(f);img.Save(f,System.Drawing.Imaging.ImageFormat.Png);AddMedia(new[]{f});
                }
            }catch(Exception e){Say(e.Message);}
        }
        internal void AddMedia(string[] files){AddMedia(files,null);}
        internal void AddMedia(string[] files,string identity){
            if(sending||running||quit||files==null)return;
            if(identity==null)ShowMedia();
            else{
                UpdateColumns();
                if(!Online().Any(d=>d.Identity==identity)){Say("Vybraný iPhone je odpojený.");return;}
            }
            int n=0;editingMedia=true;grid.SuspendLayout();
            try{
                var map=Rows.ToDictionary(r=>(string)r.Tag,StringComparer.OrdinalIgnoreCase);
                foreach(string path in files){
                    if(!File.Exists(path)||!new[]{".jpg",".jpeg",".png",".heic",".mov",".mp4",".m4v"}.Contains(Path.GetExtension(path).ToLowerInvariant()))continue;
                    DataGridViewRow row;
                    if(!map.TryGetValue(path,out row)){
                        row=grid.Rows[grid.Rows.Add(Path.GetFileName(path))];row.Tag=path;row.Cells[0].ToolTipText=path;map[path]=row;TrackPreview(row,path);
                    }else if(identity==null||row.Cells[identity].ReadOnly||Marked(row.Cells[identity]))continue;
                    if(identity!=null)row.Cells[identity].Value=true;
                    n++;
                }
            }finally{grid.ResumeLayout();grid.ClearSelection();editingMedia=false;Summary();}
            Say("Pridané: "+n+"   •   Preskočené alebo duplicitné: "+(files.Length-n));
        }
        class Batch {internal Metadata d;internal List<DataGridViewRow> rows;internal string error;}
        List<Batch> Batches(bool onlyFailed=false){
            grid.EndEdit();
            UpdateColumns();
            var jobs=Online().Select(d=>new Batch{d=d,rows=Rows.Where(r=>onlyFailed?Retryable(r.Cells[d.Identity]):Marked(r.Cells[d.Identity])).ToList()}).Where(j=>j.rows.Count>0).ToList();
            foreach(var r in Rows){
                if(onlyFailed&&!jobs.Any(j=>j.rows.Contains(r)))continue;
                if(!onlyFailed&&r.Cells.Cast<DataGridViewCell>().Any(c=>Marked(c)&&!jobs.Any(j=>j.d.Identity==c.OwningColumn.Name)))throw new IOException("Cieľ je offline: "+r.Cells[0].Value);
                if(!jobs.Any(j=>j.rows.Contains(r))){
                    if(r.Cells.Cast<DataGridViewCell>().Skip(1).Any(c=>c.ReadOnly))continue;
                    throw new IOException("Vyber cieľ pre "+r.Cells[0].Value);
                }
                var f=new FileInfo((string)r.Tag);if(!f.Exists||f.Length<1||f.Length>int.MaxValue)throw new IOException("Skontroluj súbor alebo veľkosť (do 2 GB): "+f.Name);
            }
            if(jobs.Count==0)throw new IOException("Vyber súbory a označ cieľové telefóny.");
            return jobs;
        }
        void CheckMedia(){if(cancelMedia||quit)throw new OperationCanceledException();}
        async Task VerifyPhone(Metadata d){
            CheckMedia();
            var ds=await Probe();CheckMedia();
            if(!ds.Any(v=>v.Id==d.Id&&v.Identity==d.Identity))throw new IOException("Zmena USB. Obnov zoznam zariadení.");
        }
        internal async Task SendFor(Metadata d){
            CheckMedia();
            if(!Online().Any(x=>x.Id==d.Id&&x.Identity==d.Identity)||!grid.Columns.Contains(d.Identity))throw new IOException("Telefón nie je dostupný. Obnov USB.");
            grid.EndEdit();
            if(Rows.Any(r=>IsUncertain(r.Cells[d.Identity])))throw new IOException("Pred pokračovaním postupu over uloženie súborov v časti Fotky a videá.");
            var job=new Batch{d=d,rows=Rows.Where(r=>Marked(r.Cells[d.Identity])).ToList()};
            if(job.rows.Count==0)return;
            foreach(var row in job.rows){
                var f=new FileInfo((string)row.Tag);
                if(!f.Exists||f.Length<1||f.Length>int.MaxValue)throw new IOException("Skontroluj súbor alebo veľkosť (do 2 GB): "+f.Name);
            }
            try{
                await VerifyPhone(d);
                await owner.ReadyPhotos(d.Id);
                await VerifyPhone(d);
            }catch(OperationCanceledException){throw;}
            catch(Exception e){FailBatch(job,e);throw;}
            await Deliver(job);CheckMedia();
            if(job.error!=null)throw new IOException(job.error);
        }
        async Task Deliver(Batch job){
            foreach(var r in job.rows){
                if(cancelMedia||quit)return;
                var c=r.Cells[job.d.Identity];string path=(string)r.Tag;
                if(!Marked(c))continue;
                var state=new Delivery{Kind=TransferKind.Sending};
                c.Tag=state;c.ToolTipText="Prenášam…";grid.InvalidateCell(c);
                try{
                    if(muxPort==27015)await VerifyPhone(job.d);
                    await Task.Run(()=>Upload(job.d.Id,path,state.Report));
                    if(quit)return;
                    ConfirmDelivery(c);
                }catch(OperationCanceledException){
                    if(!quit){c.Tag=null;c.ToolTipText="Zastavené";grid.InvalidateCell(c);}return;
                }catch(Exception e){
                    if(quit)return;
                    job.error=Path.GetFileName(path)+" – "+e.Message;
                    FailDelivery(c,e);break;
                }
            }
        }
        async void SendMedia(bool onlyFailed){
            if(Busy){Say("Počkaj na dokončenie postupu alebo prenosu.");return;}
            try{
                var jobs=Batches(onlyFailed);
                if(MessageBox.Show(this,(onlyFailed?"Opakovať iba neúspešné prenosy?":"Otvoriť iBridge Photos a odoslať súbory?")+"\n\n"+String.Join("\n",jobs.Select(j=>j.d.Name+" / USB "+j.d.Id+"   •   "+j.rows.Count)),"Prenos",MessageBoxButtons.OKCancel)!=DialogResult.OK||Busy)return;
                sending=true;cancelMedia=false;SetMediaLocked(true);
                try{
                    Say("Otváram iBridge Photos na vybraných telefónoch…");
                    await Task.WhenAll(jobs.Select(async j=>{
                        try{
                            await VerifyPhone(j.d);
                            await owner.ReadyPhotos(j.d.Id);
                            await VerifyPhone(j.d);
                            await Deliver(j);
                        }catch(OperationCanceledException){}
                        catch(Exception e){if(!quit)FailBatch(j,e);}
                    }));
                    if(quit)return;
                    var result=String.Join("\n",jobs.Select(j=>j.d.Name+" / "+j.d.Id+"   "+j.rows.Count(r=>IsDelivered(r.Cells[j.d.Identity]))+" / "+j.rows.Count+"   "+j.error));
                    Say(cancelMedia?"Prenos zastavený.":"Prenos skončil. Skontroluj výsledky.");
                    MessageBox.Show(this,result,"Potvrdené uloženia");
                }finally{sending=false;SetMediaLocked(false);}
            }catch(Exception e){Say(e.Message);}
        }
        internal async Task MockRoutes(string dir){
            owner.known.Clear();
            ShowMedia();ShowMedia();
            if(sendNow.Enabled||grid.Columns.Count!=1)throw new Exception("No-device media state");
            var files=Directory.GetFiles(dir,"*.mp4").OrderBy(x=>x).ToArray();
            AddMedia(files);
            if(grid.Rows.Count!=10||sendNow.Enabled)throw new Exception("Staging before USB discovery");
            for(int i=1;i<=3;i++)owner.known[i]=new Metadata{Id=i,Identity="mock"+i,Model="mock"+i};
            UpdateColumns();AddMedia(Directory.GetFiles(dir,"*.mp4").OrderBy(x=>x).ToArray());Assign(false);
            TestDeliveryStates();
            var jobs=Batches();if(jobs.Count!=3||jobs.Sum(j=>j.rows.Count)!=10)throw new Exception();
            AddMedia(new[]{files[0]},"mock2");
            if(MediaCount("mock2")!=4||grid.Rows.Count!=10)throw new Exception("Targeted assignment");
            var old=owner.known[2];owner.known[2]=new Metadata{Id=2,Identity="other",Model="other"};
            UpdateColumns();
            if(MediaCount("other")!=0||MediaCount("mock2")!=4)throw new Exception("Reused USB id");
            try{Batches();throw new Exception("Offline target accepted");}catch(IOException){}
            owner.known[2]=old;UpdateColumns();
            jobs=Batches();
            if(jobs.Sum(j=>j.rows.Count)!=11)throw new Exception();
            var after=new List<int>();
            await Task.WhenAll(jobs.Select(j=>Sequence(()=>Deliver(j),()=>{
                if(j.error!=null||j.rows.Any(r=>!r.Cells[j.d.Identity].ReadOnly))throw new Exception("Premature continuation");
                after.Add(j.d.Id);return Task.FromResult(true);
            },()=>false)));
            if(after.Distinct().Count()!=3)throw new Exception("Missing continuation");
            bool blocked=true;int completed=0;
            try{
                await Task.WhenAll(Sequence(async()=>{await Task.Delay(20);throw new IOException("mock failure");},()=>{blocked=false;return Task.FromResult(true);},()=>false),
                    Sequence(()=>Task.Delay(30),()=>{completed++;return Task.FromResult(true);},()=>false));
                throw new Exception("Missing error");
            }catch(IOException){if(!blocked||completed!=1)throw new Exception("Failure isolation");}
            if(jobs.Any(j=>j.error!=null||j.rows.Any(r=>!r.Cells[j.d.Identity].ReadOnly)))throw new Exception();
            try{Batches();throw new Exception();}catch(IOException){}
            AddMedia(new[]{Path.Combine(dir,"errors","10.mp4")},"mock1");
            AddMedia(new[]{Path.Combine(dir,"errors","11.mp4")},"mock2");
            var failures=Batches();
            await Task.WhenAll(failures.Select(Deliver));
            if(failures.Count!=2||failures.Any(j=>j.error==null)||!IsUncertain(grid.Rows[11].Cells["mock2"]))
                throw new Exception("Unexpected ACK states");
            var retries=Batches(true);
            if(retries.Count!=1||retries[0].d.Id!=1||retries[0].rows.Count!=1)throw new Exception("Unsafe retry");
            await Deliver(retries[0]);
            if(!IsDelivered(grid.Rows[10].Cells["mock1"])||!IsUncertain(grid.Rows[11].Cells["mock2"]))
                throw new Exception("Retry changed an uncertain delivery");
        }
    }

}
