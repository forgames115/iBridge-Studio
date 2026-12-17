using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using W=System.Windows.Controls;

partial class MultiBridge {
    partial class Chain {
        public sealed class MovieOptions {
            public int Minutes=15, Low=6, High=18, Burst=10, Percent=20, Explore=0, Longer=0;
            internal MovieOptions Copy(){return (MovieOptions)MemberwiseClone();}
            internal int[] Values(){return new[]{Minutes,Low,High,Burst,Percent,Explore,Longer};}
            internal void Update(int[] a){
                Minutes=a[0];Low=a[1];High=a[2];Burst=a[3];Percent=a[4];Explore=a[5];Longer=a[6];
            }
            internal void Validate(){
                if(Minutes<1||Minutes>180||Low<1||High<Low||High>180)
                    throw new IOException("Sledovanie Reels • minúty a sekundy musia byť 1 až 180, čas Od najviac Do.");
                if(Values().Skip(3).Any(n=>n<0||n>100))
                    throw new IOException("Sledovanie Reels • zadaj percentá od 0 do 100.");
            }
        }
        internal bool CanWatch{get{return meta!=null&&new[]{"iPhone13,3","iPhone10,1","iPhone10,4","iPhone10,2","iPhone10,5"}.Contains(meta.Model);}}
        internal void CheckMovieDevice(Plan p){
            if(!CanWatch&&p.Steps.Any(s=>s.Op==commands[9]))throw new IOException("Sledovanie Reels je dostupné na iPhone 12 Pro, 8 a 8 Plus.");
        }
        static void TestMovieOptions(){
            var p=new Plan{Name="Movie"};
            p.Steps.Add(new Step{Op=commands[9],Movie=new MovieOptions{Minutes=21,Low=4,High=35,Burst=22,Percent=30,Explore=13,Longer=8},AfterSeconds=5});
            var js=new JavaScriptSerializer();
            var q=CopyPlan(js.Deserialize<Plan>(js.Serialize(p)));
            Validate(q);
            if(!q.Steps[0].Movie.Values().SequenceEqual(p.Steps[0].Movie.Values())||q.Steps[0].AfterSeconds!=5)throw new Exception("Reels step save");
            var copy=CopyPlan(p);copy.Steps[0].Movie.Low=99;
            Validate(p);
            foreach(var bad in new[]{copy.Steps[0].Movie,new MovieOptions{Explore=101},new MovieOptions{Minutes=0},new MovieOptions{Longer=-1},null}){
                q.Steps[0].Movie=bad;
                try{Validate(q);throw new Exception("Invalid Reels options accepted");}catch(IOException){}
            }
        }
    }
    partial class Wall {
        static void MovieFields(Grid row,Chain.MovieOptions options,Action changed){
            var grid=GridOf("Auto,Auto,Auto,Auto","*,*,*,*");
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
            refresh();At(row,grid,1,1);Grid.SetColumnSpan(grid,2);
        }
    }
}
