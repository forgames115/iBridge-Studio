using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Wall {
        async void ChangeBioAction(Tile tile){
            if(tile==null||m.group.Checked||!CanUseInstagram(tile)){Say("Change Bio: vyber jeden iPhone mimo spolocneho ovladania.");return;}
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="Text (*.txt)|*.txt",CheckFileExists=true};
            if(pick.ShowDialog(this)!=true)return;
            try{
                var bio=Chain.PickBio(pick.FileName);
                if(!CanUseInstagram(tile))throw new IOException("iPhone uz nie je dostupny.");
                var session=BeginInstagramInput(tile);
                try{var pending=m.Studio().EditorFor(tile.D.Identity).ChangeBioQuick(bio);UpdateInstagramTools();await pending;}
                finally{EndInstagramInput(session,true);}
            }catch(OperationCanceledException){Say("Change Bio: zastavene.");}
            catch(Exception e){m.Studio().StepStatus(tile.D.Identity,e.Message);Say(e.Message);}
        }
    }
    partial class Phone {
        internal void CmdA(){Send(CommandPacket(97));}
    }
    partial class Chain {
        internal static string[] ReadBioTexts(string path){
            if(String.IsNullOrWhiteSpace(path)||!File.Exists(path))throw new IOException("Change Bio: vyber UTF-8 TXT.");
            if(new FileInfo(path).Length>1024*1024)throw new IOException("Change Bio: TXT je prilis velky.");
            var lines=File.ReadAllLines(path,new UTF8Encoding(false,true)).Select(l=>l.Trim()).Where(l=>l.Length>0).Distinct().ToArray();
            if(lines.Length==0||lines.Any(l=>l.Length>150||l.Any(Char.IsControl)))throw new IOException("Change Bio: kazdy riadok musi mat 1 az 150 znakov.");
            return lines;
        }
        internal static string PickBio(string path){
            var choices=ReadBioTexts(path);
            lock(captionRandom)return choices[captionRandom.Next(choices.Length)];
        }
        static bool BioLabel(string key){return key=="bio"||key=="zivotopis"||key=="biografia"||key=="informacieosebe";}
        static bool EditBioLabel(string key){return key=="editprofile"||key=="upravitprofil";}
        static bool SaveBioLabel(string key){return key=="done"||key=="hotovo"||key=="ok"||key=="save"||key=="ulozit";}
        static string BioExact(string text){return Regex.Replace((text??"").Normalize(NormalizationForm.FormC),@"\s+"," ").Trim();}
        sealed class BioPage {
            public bool Editor,EditForm,Profile,Blocked;
            public string Value="",Raw="";
            public PointF? Edit,Bio,Done;
        }
        static BioPage BioScene(PostScene s){
            var p=new BioPage{Blocked=s.Blocked,Raw=BioExact(String.Join(" ",s.Lines.Where(l=>l.Y<.65f).Select(l=>l.Raw)))};
            if(p.Blocked)return p;
            bool editHeader=s.Lines.Any(l=>l.Y<.15f&&l.X>.18f&&l.X<.82f&&EditBioLabel(l.K));
            bool bioHeader=s.Lines.Any(l=>l.Y<.15f&&l.X>.20f&&l.X<.80f&&BioLabel(l.K));
            p.Done=s.Unique(l=>l.Y<.17f&&l.X>.67f&&SaveBioLabel(l.K));
            int anchors=(s.Has("name","meno")?1:0)+(s.Has("username","pouzivatelskemeno")?1:0)+(s.Has("links","odkazy","website","webstranka")?1:0);
            p.EditForm=editHeader&&anchors>=2;
            if(p.EditForm)p.Bio=s.Unique(l=>l.Y>.14f&&l.Y<.82f&&l.X<.55f&&BioLabel(l.K));
            p.Editor=bioHeader&&!p.EditForm&&p.Done.HasValue&&s.Focused;
            if(p.Editor){
                p.Value=BioExact(String.Join(" ",s.Lines.Where(l=>l.Y>.105f&&l.Y<.52f&&!(l.X>.78f&&Regex.IsMatch(l.Raw,@"^\d+(?:/\d+)?$"))).OrderBy(l=>l.Y).ThenBy(l=>l.X).Select(l=>l.Raw)));
            }
            p.Edit=s.Unique(l=>l.Y>.13f&&l.Y<.55f&&EditBioLabel(l.K));
            if(!p.Edit.HasValue){
                var pairs=(from first in s.Words where first.Y>.13f&&first.Y<.55f&&(first.K=="edit"||first.K=="upravit")
                           from second in s.Words where second.X>first.X&&second.X-first.X<.25f&&Math.Abs(second.Y-first.Y)<.012f&&(second.K=="profile"||second.K=="profil")
                           select new PointF((first.X+second.X)/2,(first.Y+second.Y)/2)).ToArray();
                if(pairs.Length==1)p.Edit=pairs[0];
            }
            p.Profile=!editHeader&&!bioHeader&&p.Edit.HasValue;
            return p;
        }
        async Task<BioPage> GetBioPage(Func<BioPage,bool> match,int attempts=5){
            for(int i=0;i<attempts;i++){
                await Identity();Check();
                using(var bitmap=await Fresh(phone,stop.Token)){
                    var s=await Task.Run(()=>BioScene(ReadPostScene(bitmap)));
                    Check();if(s.Blocked)throw new IOException("Change Bio: Instagram zobrazil prekazku. Nic neopakujem.");
                    if(match(s))return s;
                }
                if(i+1<attempts)await Delay(420);
            }
            return null;
        }
        async Task<string> VerifiedBioUser(){
            await Identity();IgProfileReading a,b;
            using(var bitmap=await Fresh(phone,stop.Token))a=await Task.Run(()=>ReadIgProfile(bitmap));
            await Delay(250);Check();
            using(var bitmap=await Fresh(phone,stop.Token))b=await Task.Run(()=>ReadIgProfile(bitmap));
            if(String.IsNullOrEmpty(a.Username)||a.Username!=b.Username)throw new IOException("Change Bio: vlastny username sa nepodarilo overit.");
            return a.Username;
        }
        static bool ContainsExactBio(string raw,string value){
            return (" "+BioExact(raw)+" ").IndexOf(" "+BioExact(value)+" ",StringComparison.Ordinal)>=0;
        }
        internal Task ChangeBioQuick(string bio){
            if(!IgModel(meta.Model)||hub.running||hub.sending||Busy)throw new IOException("Change Bio: iPhone nie je dostupny.");
            return Work(async()=>{ResetFailure();await UpdateBio(bio,null);});
        }
        async Task UpdateBio(string bio,string expected){
            if(dryRun||scheduledAudit)throw new IOException("Change Bio: spusti vlastny profil rucne.");
            if(String.IsNullOrWhiteSpace(bio)||bio.Length>150||bio.Any(Char.IsControl))throw new IOException("Change Bio: neplatny text.");
            await NavigateInstagram(1);string user=await VerifiedBioUser();
            if(expected!=null&&!String.Equals(user,CleanIgName(expected),StringComparison.OrdinalIgnoreCase))throw new IOException("Change Bio: otvoreny @"+user+" nie je ocakavany ucet. Nic nezmenene.");
            Note("Change Bio: @"+user);
            var profile=await GetBioPage(p=>p.Profile&&p.Edit.HasValue);
            if(profile==null)throw new IOException("Change Bio: nevidim Upravit profil.");
            await Tap(profile.Edit.Value.X,profile.Edit.Value.Y);
            var form=await GetBioPage(p=>p.EditForm&&p.Bio.HasValue);
            if(form==null)throw new IOException("Change Bio: formular profilu neovereny.");
            await Tap(form.Bio.Value.X,form.Bio.Value.Y);
            var editor=await GetBioPage(p=>p.Editor);
            if(editor==null)throw new IOException("Change Bio: editor a klavesnica neoverene.");
            // A single user-authorized operation. No automatic retry of any save.
            if(!String.Equals(editor.Value,BioExact(bio),StringComparison.Ordinal)){
                await Identity();phone.CmdA();await Delay(220);
                phone.PasteText(bio);await Delay(400);
                var afterClip=await GetBioPage(p=>p.Editor,2);
                if(afterClip==null)throw new IOException("Change Bio: pole sa zmenilo, neukladam.");
                if(String.Equals(afterClip.Value,editor.Value,StringComparison.Ordinal)){await Identity();phone.CmdV();await Delay(370);}
                editor=await GetBioPage(p=>p.Editor&&String.Equals(p.Value,BioExact(bio),StringComparison.Ordinal));
                if(editor==null)throw new IOException("Change Bio: novy text sa neda presne overit. Editor ostal otvoreny, nic neukladam.");
            }
            await Identity();await Tap(editor.Done.Value.X,editor.Done.Value.Y);
            var after=await GetBioPage(p=>p.Profile||p.EditForm);
            if(after==null)throw new IOException("Change Bio: odoslanie neoverene. Neopakujem.");
            if(after.EditForm){
                if(!ContainsExactBio(after.Raw,bio))throw new IOException("Change Bio: bio v prehlade neoverene. Neopakujem.");
                if(after.Done.HasValue){await Identity();await Tap(after.Done.Value.X,after.Done.Value.Y);after=await GetBioPage(p=>p.Profile);}
            }
            if(after==null||!after.Profile||!ContainsExactBio(after.Raw,bio)||await VerifiedBioUser()!=user)
                throw new IOException("Change Bio: ulozenie na profile neoverene. Neopakujem.");
            Note("Change Bio: @"+user+" - ulozene a overene.");
        }
        static void ChangeBioTests(){
            var p=Fixture(new PostLabel("Edit profile",.46f,.34f));if(!BioScene(p).Profile||BioScene(p).EditForm)throw new Exception("Own profile row");
            var f=Fixture(new PostLabel("Edit profile",.49f,.07f),new PostLabel("Name",.2f,.25f),new PostLabel("Username",.23f,.31f),new PostLabel("Bio",.14f,.42f));
            var form=BioScene(f);if(!form.EditForm||!form.Bio.HasValue||form.Editor)throw new Exception("Bio form");
            var editor=Fixture(new PostLabel("Bio",.5f,.07f),new PostLabel("Done",.91f,.07f),new PostLabel("Hello world!",.30f,.19f));editor.KeyboardRows=new[]{.7f,.76f,.82f};
            var e=BioScene(editor);if(!e.Editor||e.Value!="Hello world!"||ContainsExactBio(e.Value,"Hello world")||!ContainsExactBio(e.Value,"Hello world!"))throw new Exception("Bio editor text");
            if(BioScene(Fixture(new PostLabel("Bio",.2f,.35f),new PostLabel("Done",.9f,.07f))).Editor)throw new Exception("Unverified Bio editor");
            var file=Path.GetTempFileName();try{File.WriteAllLines(file,new[]{"Hello","World"},new UTF8Encoding(false));if(ReadBioTexts(file).Length!=2)throw new Exception("Bio TXT");File.WriteAllText(file,new string('x',151));try{ReadBioTexts(file);throw new Exception("Bio limit");}catch(IOException){} }finally{File.Delete(file);}
        }
    }
}
