using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

partial class MultiBridge {
    partial class Wall {
        string ProfileTextDialog(bool changeName){
            string action=changeName?"Change Name":"Change Bio";int limit=changeName?30:150;
            var w=new System.Windows.Window{Owner=this,Title=action,Width=480,Height=245,Background=night,Foreground=white,WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var body=new System.Windows.Controls.StackPanel{Margin=new System.Windows.Thickness(18)};
            w.Content=body;body.Children.Add(T(changeName?"Zobrazovane meno":"Nove bio",18,white,true));
            var field=LibraryView.Field(limit);field.MinHeight=changeName?34:75;field.TextWrapping=System.Windows.TextWrapping.Wrap;field.VerticalContentAlignment=System.Windows.VerticalAlignment.Top;
            field.Margin=new System.Windows.Thickness(0,8,0,6);body.Children.Add(field);
            var hint=T("0 / "+limit+" znakov",12,muted);body.Children.Add(hint);
            string result=null;
            var ok=Btn("Zmenit",()=>{try{result=Chain.ValidateProfileText(field.Text,changeName);w.Close();}catch(Exception e){hint.Text=e.Message;}},"Primary");
            ok.IsEnabled=false;field.TextChanged+=(a,b)=>{hint.Text=field.Text.Length+" / "+limit+" znakov";ok.IsEnabled=!String.IsNullOrWhiteSpace(field.Text);};
            body.Children.Add(Row(Btn("Zrusit",()=>w.Close(),"Ghost"),ok));w.Loaded+=(a,b)=>field.Focus();w.ShowDialog();return result;
        }
        async void ChangeBioAction(Tile tile,bool changeName=false){
            string action=changeName?"Change Name":"Change Bio";
            if(tile==null||m.group.Checked||!CanUseInstagram(tile)){Say(action+": vyber jeden iPhone mimo spolocneho ovladania.");return;}
            string text=ProfileTextDialog(changeName);if(text==null)return;
            try{
                var bio=Chain.ValidateProfileText(text,changeName);
                if(!CanUseInstagram(tile))throw new IOException("iPhone uz nie je dostupny.");
                var session=BeginInstagramInput(tile);
                try{var pending=m.Studio().EditorFor(tile.D.Identity).ChangeBioQuick(bio,changeName);UpdateInstagramTools();await pending;}
                finally{EndInstagramInput(session,true);}
            }catch(OperationCanceledException){Say(action+": zastavene.");}
            catch(Exception e){m.Studio().StepStatus(tile.D.Identity,e.Message);Say(e.Message);}
        }
    }
    partial class Phone {
        internal void CmdA(){Send(CommandPacket(97));}
    }
    partial class Chain {
        internal static string ValidateProfileText(string text,bool changeName){
            string action=changeName?"Change Name":"Change Bio";int limit=changeName?30:150;
            var value=(text??"").Trim();
            if(value.Length==0||value.Length>limit||value.Any(Char.IsControl))
                throw new IOException(action+": zadaj 1 az "+limit+" znakov v jednom riadku.");
            return value;
        }
        static void ValidateProfileStep(Step s){
            bool changeName=s.Op==commands[16];
            if(CleanIgName(s.BioUser)==null)throw new IOException("Zmena profilu: zadaj ocakavany username.");
            if(!String.IsNullOrWhiteSpace(s.ProfileText))ValidateProfileText(s.ProfileText,changeName);
            else ReadBioTexts(s.BioFile,changeName);
        }
        static string ProfileStepText(Step s){
            bool changeName=s.Op==commands[16];
            return !String.IsNullOrWhiteSpace(s.ProfileText)?ValidateProfileText(s.ProfileText,changeName):PickBio(s.BioFile,changeName);
        }
        internal static string[] ReadBioTexts(string path,bool changeName=false){
            string action=changeName?"Change Name":"Change Bio";int limit=changeName?30:150;
            if(String.IsNullOrWhiteSpace(path)||!File.Exists(path))throw new IOException(action+": vyber UTF-8 TXT.");
            if(new FileInfo(path).Length>1024*1024)throw new IOException(action+": TXT je prilis velky.");
            var lines=File.ReadAllLines(path,new UTF8Encoding(false,true)).Select(l=>l.Trim()).Where(l=>l.Length>0).Distinct().ToArray();
            if(lines.Length==0||lines.Any(l=>l.Length>limit||l.Any(Char.IsControl)))throw new IOException(action+": kazdy riadok musi mat 1 az "+limit+" znakov.");
            return lines;
        }
        internal static string PickBio(string path,bool changeName=false){
            var choices=ReadBioTexts(path,changeName);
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
        static BioPage BioScene(PostScene s,bool changeName=false){
            var p=new BioPage{Blocked=s.Blocked,Raw=BioExact(String.Join(" ",s.Lines.Where(l=>l.Y<.65f).Select(l=>l.Raw)))};
            if(changeName&&(s.Contains("changeyournameagain","namechangerequest","tryagainlater","youcantchangeyourname","youcannotchangeyourname","nemozeszmenitmeno")||s.Lines.Any(l=>l.Y<.15f&&(l.K=="accountscenter"||l.K=="centrumuctov"||l.K=="facebook"))))p.Blocked=true;
            if(p.Blocked)return p;
            bool editHeader=s.Lines.Any(l=>l.Y<.15f&&l.X>.18f&&l.X<.82f&&EditBioLabel(l.K));
            bool bioHeader=s.Lines.Any(l=>l.Y<.15f&&l.X>.20f&&l.X<.80f&&(changeName?(l.K=="name"||l.K=="meno"):BioLabel(l.K)));
            p.Done=s.Unique(l=>l.Y<.17f&&l.X>.67f&&SaveBioLabel(l.K));
            int anchors=(s.Has("name","meno")?1:0)+(s.Has("username","pouzivatelskemeno")?1:0)+(s.Has("links","odkazy","website","webstranka")?1:0);
            p.EditForm=editHeader&&anchors>=2;
            if(p.EditForm)p.Bio=s.Unique(l=>l.Y>.14f&&l.Y<.82f&&l.X<.55f&&(changeName?(l.K=="name"||l.K=="meno"):BioLabel(l.K)));
            p.Editor=bioHeader&&!p.EditForm&&p.Done.HasValue&&s.Focused;
            if(p.Editor){
                var field=s.Lines.Where(l=>l.Y>.105f&&l.Y<(changeName?.25f:.52f)&&!(l.X>.78f&&Regex.IsMatch(l.Raw,@"^\d+(?:/\d+)?$"))).OrderBy(l=>l.Y).ThenBy(l=>l.X).ToArray();
                // Name must be the one-line field, not the instructions below it.
                if(changeName&&field.Length!=1){p.Editor=false;return p;}
                p.Value=BioExact(String.Join(" ",field.Select(l=>l.Raw)));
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
        async Task<BioPage> GetBioPage(Func<BioPage,bool> match,int attempts=5,bool changeName=false){
            for(int i=0;i<attempts;i++){
                await Identity();Check();
                using(var bitmap=await Fresh(phone,stop.Token)){
                    var s=await Task.Run(()=>BioScene(ReadPostScene(bitmap),changeName));
                    Check();if(s.Blocked)throw new IOException((changeName?"Change Name":"Change Bio")+": Instagram zobrazil prekazku. Nic neopakujem.");
                    if(match(s))return s;
                }
                if(i+1<attempts)await Delay(420);
            }
            return null;
        }
        async Task<string> VerifiedBioUser(bool changeName=false){
            await Identity();IgProfileReading a,b;
            using(var bitmap=await Fresh(phone,stop.Token))a=await Task.Run(()=>ReadIgProfile(bitmap));
            await Delay(250);Check();
            using(var bitmap=await Fresh(phone,stop.Token))b=await Task.Run(()=>ReadIgProfile(bitmap));
            if(String.IsNullOrEmpty(a.Username)||a.Username!=b.Username)throw new IOException((changeName?"Change Name":"Change Bio")+": vlastny username sa nepodarilo overit.");
            return a.Username;
        }
        static bool ContainsExactBio(string raw,string value){
            return (" "+BioExact(raw)+" ").IndexOf(" "+BioExact(value)+" ",StringComparison.Ordinal)>=0;
        }
        internal Task ChangeBioQuick(string bio,bool changeName=false){
            if(!IgModel(meta.Model)||hub.running||hub.sending||Busy)throw new IOException((changeName?"Change Name":"Change Bio")+": iPhone nie je dostupny.");
            return Work(async()=>{ResetFailure();await UpdateBio(bio,null,changeName);});
        }
        async Task UpdateBio(string bio,string expected,bool changeName=false){
            string action=changeName?"Change Name":"Change Bio";
            if(dryRun||scheduledAudit)throw new IOException(action+": spusti vlastny profil rucne.");
            bio=ValidateProfileText(bio,changeName);
            await NavigateInstagram(1);string user=await VerifiedBioUser(changeName);
            if(expected!=null&&!String.Equals(user,CleanIgName(expected),StringComparison.OrdinalIgnoreCase))throw new IOException(action+": otvoreny @"+user+" nie je ocakavany ucet. Nic nezmenene.");
            Note(action+": @"+user);
            var profile=await GetBioPage(p=>p.Profile&&p.Edit.HasValue,5,changeName);
            if(profile==null)throw new IOException(action+": nevidim Upravit profil.");
            await Tap(profile.Edit.Value.X,profile.Edit.Value.Y);
            var form=await GetBioPage(p=>p.EditForm&&p.Bio.HasValue,5,changeName);
            if(form==null)throw new IOException(action+": formular profilu neovereny.");
            await Tap(form.Bio.Value.X,form.Bio.Value.Y);
            var editor=await GetBioPage(p=>p.Editor,5,changeName);
            if(editor==null)throw new IOException(action+": editor a klavesnica neoverene.");
            // A single user-authorized operation. No automatic retry of any save.
            if(!String.Equals(editor.Value,BioExact(bio),StringComparison.Ordinal)){
                await Identity();phone.CmdA();await Delay(220);
                phone.PasteText(bio);await Delay(400);
                var afterClip=await GetBioPage(p=>p.Editor,2,changeName);
                if(afterClip==null)throw new IOException(action+": pole sa zmenilo, neukladam.");
                if(String.Equals(afterClip.Value,editor.Value,StringComparison.Ordinal)){await Identity();phone.CmdV();await Delay(370);}
                editor=await GetBioPage(p=>p.Editor&&String.Equals(p.Value,BioExact(bio),StringComparison.Ordinal),5,changeName);
                if(editor==null)throw new IOException(action+": novy text sa neda presne overit. Editor ostal otvoreny, nic neukladam.");
            }
            await Identity();await Tap(editor.Done.Value.X,editor.Done.Value.Y);
            var after=await GetBioPage(p=>p.Profile||p.EditForm,5,changeName);
            if(after==null)throw new IOException(action+": odoslanie neoverene. Neopakujem.");
            if(after.EditForm){
                if(!ContainsExactBio(after.Raw,bio))throw new IOException(action+": text v prehlade neovereny. Neopakujem.");
                if(after.Done.HasValue){await Identity();await Tap(after.Done.Value.X,after.Done.Value.Y);after=await GetBioPage(p=>p.Profile,5,changeName);}
            }
            if(after==null||!after.Profile||!ContainsExactBio(after.Raw,bio)||await VerifiedBioUser(changeName)!=user)
                throw new IOException(action+": ulozenie na profile neoverene. Neopakujem.");
            Note(action+": @"+user+" - ulozene a overene.");
        }
        static void ChangeBioTests(){
            var p=Fixture(new PostLabel("Edit profile",.46f,.34f));if(!BioScene(p).Profile||BioScene(p).EditForm)throw new Exception("Own profile row");
            var f=Fixture(new PostLabel("Edit profile",.49f,.07f),new PostLabel("Name",.2f,.25f),new PostLabel("Username",.23f,.31f),new PostLabel("Bio",.14f,.42f));
            var form=BioScene(f);if(!form.EditForm||!form.Bio.HasValue||form.Editor)throw new Exception("Bio form");
            var editor=Fixture(new PostLabel("Bio",.5f,.07f),new PostLabel("Done",.91f,.07f),new PostLabel("Hello world!",.30f,.19f));editor.KeyboardRows=new[]{.7f,.76f,.82f};
            var e=BioScene(editor);if(!e.Editor||e.Value!="Hello world!"||ContainsExactBio(e.Value,"Hello world")||!ContainsExactBio(e.Value,"Hello world!"))throw new Exception("Bio editor text");
            if(BioScene(Fixture(new PostLabel("Bio",.2f,.35f),new PostLabel("Done",.9f,.07f))).Editor)throw new Exception("Unverified Bio editor");
            var nameForm=BioScene(f,true);if(!nameForm.EditForm||!nameForm.Bio.HasValue||nameForm.Bio.Value.Y!=.25f)throw new Exception("Name field must not select username");
            var nameEditor=Fixture(new PostLabel("Name",.5f,.07f),new PostLabel("Done",.91f,.07f),new PostLabel("Anna Novak",.30f,.19f));nameEditor.KeyboardRows=new[]{.7f,.76f,.82f};
            var nm=BioScene(nameEditor,true);if(!nm.Editor||nm.Value!="Anna Novak"||BioScene(nameEditor).Editor)throw new Exception("Name editor");
            var usernameEditor=Fixture(new PostLabel("Username",.5f,.07f),new PostLabel("Done",.91f,.07f),new PostLabel("newusername",.3f,.19f));usernameEditor.KeyboardRows=new[]{.7f,.76f,.82f};
            if(BioScene(usernameEditor,true).Editor)throw new Exception("Username must never be edited by Change Name");
            var own=new Step{Op=commands[16],BioUser="test.ig",ProfileText="  Anna Novak  ",BioFile="unavailable.txt"};
            ValidateProfileStep(own);if(ProfileStepText(own)!="Anna Novak")throw new Exception("Direct profile text precedence");
            var copied=own.CloneStep();if(copied.ProfileText!=own.ProfileText||copied.BioUser!=own.BioUser)throw new Exception("Profile text per step");
            try{ValidateProfileText(new string('x',31),true);throw new Exception("Name field limit");}catch(IOException){}
            if(ValidateProfileText("Hello world!",false)!="Hello world!")throw new Exception("Direct bio");
            var file=Path.GetTempFileName();try{File.WriteAllLines(file,new[]{"Hello","World"},new UTF8Encoding(false));if(ReadBioTexts(file).Length!=2)throw new Exception("Bio TXT");File.WriteAllText(file,new string('x',31));try{ReadBioTexts(file,true);throw new Exception("Name limit");}catch(IOException){} File.WriteAllText(file,new string('x',151));try{ReadBioTexts(file);throw new Exception("Bio limit");}catch(IOException){} }finally{File.Delete(file);}
        }
    }
}
