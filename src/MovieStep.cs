using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using W=System.Windows.Controls;

partial class MultiBridge {
    public sealed class DoubleTapOptions {
        public bool Enabled;
        public int Low=10,High=30,Chance=100;
        internal DoubleTapOptions Copy(){return (DoubleTapOptions)MemberwiseClone();}
        internal string Error(){
            if(!Enabled)return "";
            if(Low<1||High<Low||High>3600)return "Double tap • nastav 1 až 3600 s, Od najviac Do.";
            return Chance<0||Chance>100?"Double tap • šanca musí byť 0 až 100 %.":"";
        }
    }
    partial class Chain {
        public sealed class MovieOptions {
            public int Minutes=15, Low=6, High=18, Burst=10, Percent=20, Explore=0, Longer=0;
            public DoubleTapOptions DoubleTap=new DoubleTapOptions();
            internal MovieOptions Copy(){
                var result=(MovieOptions)MemberwiseClone();
                result.DoubleTap=(DoubleTap??new DoubleTapOptions()).Copy();return result;
            }
            internal int[] Values(){return new[]{Minutes,Low,High,Burst,Percent,Explore,Longer};}
            internal void Update(int[] a){
                Minutes=a[0];Low=a[1];High=a[2];Burst=a[3];Percent=a[4];Explore=a[5];Longer=a[6];
            }
            internal void Validate(){
                if(DoubleTap==null)DoubleTap=new DoubleTapOptions();
                if(DoubleTap.Error()!="")throw new IOException(DoubleTap.Error());
                if(Minutes<1||Minutes>180||Low<1||High<Low||High>180)
                    throw new IOException("Sledovanie Reels • minúty a sekundy musia byť 1 až 180, čas Od najviac Do.");
                if(Values().Skip(3).Any(n=>n<0||n>100))
                    throw new IOException("Sledovanie Reels • zadaj percentá od 0 do 100.");
            }
        }
        internal bool CanWatch{get{return meta!=null&&new[]{"iPhone13,3","iPhone10,1","iPhone10,4","iPhone10,2","iPhone10,5"}.Contains(meta.Model);}}
        internal void CheckMovieDevice(Plan p){
            if(!CanWatch&&p.Steps.Any(s=>s.Op==commands[10]||s.Op==commands[11]))throw new IOException("Post reel a Post story sú dostupné na iPhone 12 Pro, 8 a 8 Plus.");
            if(!CanWatch&&p.Steps.Any(s=>IsManualReview(s)))throw new IOException("Ručné prezeranie feedu a Reels je dostupné na iPhone 12 Pro, 8 a 8 Plus.");
            if(!CanWatch&&p.Steps.Any(s=>s.Op==commands[9]))throw new IOException("Sledovanie Reels je dostupné na iPhone 12 Pro, 8 a 8 Plus.");
        }
        static void TestMovieOptions(){
            var p=new Plan{Name="Movie"};
            p.Steps.Add(new Step{Op=commands[9],Movie=new MovieOptions{Minutes=21,Low=4,High=35,Burst=22,Percent=30,Explore=13,Longer=8,DoubleTap=new DoubleTapOptions{Enabled=true,Low=12,High=32,Chance=56}},AfterSeconds=5});
            var js=new JavaScriptSerializer();
            var q=CopyPlan(js.Deserialize<Plan>(js.Serialize(p)));
            Validate(q);
            var taps=q.Steps[0].Movie.DoubleTap;
            if(!taps.Enabled||taps.Low!=12||taps.High!=32||taps.Chance!=56)throw new Exception("Double tap save");
            if(!q.Steps[0].Movie.Values().SequenceEqual(p.Steps[0].Movie.Values())||q.Steps[0].AfterSeconds!=5)throw new Exception("Reels step save");
            var copy=CopyPlan(p);copy.Steps[0].Movie.Low=99;
            Validate(p);
            foreach(var bad in new[]{copy.Steps[0].Movie,new MovieOptions{DoubleTap=new DoubleTapOptions{Enabled=true,Low=33,High=12}},new MovieOptions{Explore=101},new MovieOptions{Minutes=0},new MovieOptions{Longer=-1},null}){
                q.Steps[0].Movie=bad;
                try{Validate(q);throw new Exception("Invalid Reels options accepted");}catch(IOException){}
            }
        }
    }
    partial class Wall {
        static StackPanel TapControls(DoubleTapOptions opt,Action changed){
            var panel=new StackPanel{Margin=new Thickness(2,7,2,6)};
            var toggle=new W.CheckBox{Content="Randomizácia double tap",IsChecked=opt.Enabled,Foreground=white};
            panel.Children.Add(toggle);
            var fields=GridOf("Auto,Auto","*,*,*");
            var labels=new[]{"Od (s)","Do (s)","Šanca %"};
            var values=new[]{opt.Low,opt.High,opt.Chance};
            var inputs=new W.TextBox[3];
            Action update=()=>{
                opt.Enabled=toggle.IsChecked==true;
                fields.Visibility=opt.Enabled?Visibility.Visible:Visibility.Collapsed;
                opt.Low=values[0];opt.High=values[1];opt.Chance=values[2];
                foreach(var field in inputs)field.BorderBrush=opt.Error()==""?line:orange;
            };
            for(int i=0;i<3;i++){
                int k=i;
                At(fields,T(labels[k],12,muted),0,k);
                var field=inputs[k]=new W.TextBox{MaxLength=4,Padding=new Thickness(5),Margin=new Thickness(1,3,4,4),
                    Background=night,Foreground=white,CaretBrush=white,Text=values[k].ToString(),ToolTip=k==2?"Šanca po každom intervale, 0 až 100 %":"Interval medzi pokusmi, 1 až 3600 sekúnd"};
                System.Windows.Automation.AutomationProperties.SetName(field,"Double tap "+labels[k]);
                field.GotKeyboardFocus+=(s,e)=>field.SelectAll();
                field.TextChanged+=(s,e)=>{int n;values[k]=Int32.TryParse(field.Text,out n)?n:-1;update();changed();};
                At(fields,field,1,k);
            }
            toggle.Click+=(s,e)=>{update();changed();};
            panel.Children.Add(fields);
            panel.Children.Add(CinemaHint("Dvojklik pri strede môže dať videu lajk. Každý iPhone vyberá čas aj miesto samostatne."));
            update();return panel;
        }
        static void MovieFields(Grid row,Chain.MovieOptions options,Action changed){
            var grid=GridOf("Auto,Auto,Auto,Auto,Auto","*,*,*,*");
            var names=new[]{"Minúty","Od (s)","Do (s)","Aspoň %","4 rýchle %","Lupa %","Dlhšie %"};
            var tips=new[]{
                "Celé sledovanie, 1 až 180 minút","Najkratší bežný čas, 1 až 180 sekúnd","Najdlhší bežný čas, 1 až 180 sekúnd",
                "Minimálna časť videa pri čitateľnom priebehu. Inak sa použijú sekundy.",
                "Šanca rýchlo preskočiť štyri videá","Šanca prejsť na Lupu","Šanca pozerať dlhšie"};
            var values=options.Values();
            var fields=new W.TextBox[7];
            Action refresh=()=>{
                for(int j=0;j<7;j++){
                    var ok=j<3?values[j]>=1&&values[j]<=180:values[j]>=0&&values[j]<=100;
                    if((j==1||j==2)&&values[1]>values[2])ok=false;
                    fields[j].BorderBrush=ok?line:orange;
                }
            };
            for(int j=0;j<7;j++){
                int k=j,col=k%4,r=k/4*2;
                var label=T(names[k],12,muted,true);label.ToolTip=tips[k];
                label.Margin=new Thickness(3,5,0,2);At(grid,label,r,col);
                var input=fields[k]=new W.TextBox{MaxLength=3,Padding=new Thickness(6,4,6,4),Margin=new Thickness(2),
                    Background=night,Foreground=white,CaretBrush=white,SelectionBrush=purple,BorderThickness=new Thickness(1),
                    ToolTip=tips[k],Text=values[k]<0?"":values[k].ToString()};
                System.Windows.Automation.AutomationProperties.SetName(input,names[k]);
                input.GotKeyboardFocus+=(s,e)=>input.SelectAll();
                input.TextChanged+=(s,e)=>{
                    int n;values[k]=Int32.TryParse(input.Text,out n)?n:-1;
                    options.Update(values);refresh();changed();
                };
                At(grid,input,r+1,col);
            }
            var tap=TapControls(options.DoubleTap??(options.DoubleTap=new DoubleTapOptions()),changed);
            At(grid,tap,4);Grid.SetColumnSpan(tap,4);
            refresh();At(row,grid,1,1);Grid.SetColumnSpan(grid,2);
        }
    }
}
