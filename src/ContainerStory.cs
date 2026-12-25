using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using W=System.Windows.Controls;

partial class MultiBridge {
    public sealed class ContainerStoryRule {
        public string DeviceId="",DeviceName="",Container="",Link="";
    }
    static string ContainerStoryPath {get{return Path.Combine(V5Root,"container-story-links.json");}}
    static ContainerStoryRule[] ReadContainerStory(){
        lock(SourceLock)return ReadSourceJson(ContainerStoryPath,new ContainerStoryRule[0]);
    }
    static void SaveContainerStory(ContainerStoryRule[] rules){
        var items=rules.Where(r=>r!=null&&!String.IsNullOrWhiteSpace(r.Link)).Select(r=>new ContainerStoryRule{
            DeviceId=(r.DeviceId??"").Trim(),DeviceName=(r.DeviceName??"").Trim(),Container=(r.Container??"").Trim(),Link=(r.Link??"").Trim()}).ToArray();
        if(items.Any(r=>r.DeviceId.Length==0||r.Container.Length==0)||items.GroupBy(r=>r.DeviceId+"\0"+r.Container,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))
            throw new IOException("Story odkazy: jeden link pre jeden kontajner.");
        foreach(var r in items)r.Link=Chain.NormalizeStoryLink(r.Link);
        lock(SourceLock)WriteSourceJson(ContainerStoryPath,items);
    }
    static ContainerStoryRule FindContainerRecord(ContainerStoryRule[] rules,string device,string container){
        if(String.IsNullOrWhiteSpace(device)||String.IsNullOrWhiteSpace(container))return null;
        return rules.FirstOrDefault(r=>r!=null&&String.Equals(r.DeviceId,device,StringComparison.OrdinalIgnoreCase)&&String.Equals(r.Container,container,StringComparison.OrdinalIgnoreCase));
    }
    static string FindStoryLink(ContainerStoryRule[] rules,string device,string container){
        var match=FindContainerRecord(rules,device,container);return match==null?null:match.Link;
    }
    partial class Chain {
        internal string ExpectedStoryLink(Plan p,Step story){
            int index=p.Steps.IndexOf(story);
            var prior=index<0?null:p.Steps.Take(index).LastOrDefault(s=>s.Op==commands[1]);
            string configured=prior==null||prior.Condition!=0?null:FindStoryLink(ReadContainerStory(),identity,prior.Target);
            return String.IsNullOrWhiteSpace(configured)?story.StoryLinkFile:configured;
        }
        string ActiveStoryLink(Step story){
            // Only a container explicitly verified in this run may select its shared link.
            string configured=FindStoryLink(ReadContainerStory(),identity,auditContainer);
            return String.IsNullOrWhiteSpace(configured)?story.StoryLinkFile:configured;
        }
        void ValidateStorySources(Plan p){
            foreach(var story in p.Steps.Where(s=>s.Op==commands[11])){
                string file=ExpectedStoryLink(p,story);
                if(!String.IsNullOrWhiteSpace(file)){if(IsDirectStoryReference(file))NormalizeStoryLink(file);else ReadStoryLinks(file);}
            }
        }
        static bool IsDirectStoryReference(string value){return !String.IsNullOrWhiteSpace(value)&&value.StartsWith("https://",StringComparison.OrdinalIgnoreCase);}
        internal static string StoryReferenceValue(string value){
            return IsDirectStoryReference(value)?NormalizeStoryLink(value):PreviewStoryValue(value);
        }
        static void ContainerStoryTests(){
            var rules=new[]{new ContainerStoryRule{DeviceId="A",Container="Container 8",Link="https://example.com/a"},
                new ContainerStoryRule{DeviceId="B",Container="Container 8",Link="https://example.org/b"}};
            if(FindStoryLink(rules,"A","container 8")!="https://example.com/a"||FindStoryLink(rules,"B","Container 8")!="https://example.org/b"||
                FindStoryLink(rules,"A","Container 9")!=null||FindStoryLink(rules,"","Container 8")!=null)
                throw new Exception("Container link isolation");
        }
    }
    partial class Wall {
        void OpenContainerStoryLinks(){
            if(m.Studio().Busy){Say("Najprv dokonci postup.");return;}
            var rows=ReadContainerStory().ToList();
            var phones=tiles.Values.OrderBy(t=>t.D.Name).ToArray();
            foreach(var tile in phones){
                var chain=m.Studio().EditorFor(tile.D.Identity);
                foreach(var name in chain.Containers){
                    if(!rows.Any(r=>String.Equals(r.DeviceId,tile.D.Identity,StringComparison.OrdinalIgnoreCase)&&String.Equals(r.Container,name,StringComparison.OrdinalIgnoreCase)))
                        rows.Add(new ContainerStoryRule{DeviceId=tile.D.Identity,DeviceName=tile.D.Name+" / USB "+tile.D.Id,Container=name});
                }
            }
            var win=new Window{Owner=this,Title="Story odkazy",Width=Math.Min(1000,SystemParameters.WorkArea.Width),Height=Math.Min(680,SystemParameters.WorkArea.Height),
                Background=night,Foreground=white,WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=FontFamily,FontSize=13};
            var root=GridOf("50,Auto,*,60","*");root.Margin=new Thickness(20,12,20,12);win.Content=root;
            At(root,T("Story odkazy podla kontajnera",22,white,true));
            var help=T("Nazvy kontajnerov nacitaj z Doritos. Zadaj jeden link pre kazdy nazov. Link sa pouzije vo vsetkych jeho Story postupoch.",12,muted);help.TextWrapping=TextWrapping.Wrap;At(root,help,1);
            var body=new W.StackPanel{Margin=new Thickness(0,8,0,8)};
            At(root,new W.ScrollViewer{Content=body,VerticalScrollBarVisibility=W.ScrollBarVisibility.Auto},2);
            if(rows.Count==0)body.Children.Add(T("Najprv nacitaj kontajnery v Editore postupov na pripojenom iPhone.",13,orange));
            foreach(var group in rows.GroupBy(r=>r.DeviceId,StringComparer.OrdinalIgnoreCase)){
                var device=phones.FirstOrDefault(t=>t.D.Identity==group.Key);
                var title=T(device==null?group.First().DeviceName:device.D.Name+" / USB "+device.D.Id,16,purple,true);title.Margin=new Thickness(0,6,0,6);body.Children.Add(title);
                var labels=GridOf("24","230,*,Auto");At(labels,T("Nazov kontajnera",12,muted));At(labels,T("Story link",12,muted),0,1);body.Children.Add(labels);
                foreach(var rule in group.OrderBy(r=>r.Container,StringComparer.OrdinalIgnoreCase)){
                    var row=GridOf("40","230,*,Auto");
                    At(row,T(rule.Container,13,white,true));
                    var link=LibraryView.Field(1024);link.Text=rule.Link??"";link.ToolTip="https://example.com";
                    link.TextChanged+=(a,b)=>rule.Link=link.Text;At(row,link,0,1);
                    At(row,Btn("Vymazat link",()=>{rule.Link="";link.Text="";},"Ghost"),0,2);
                    var card=Box(row,Ink("#1C2031"),8,4);card.Margin=new Thickness(0,0,0,5);body.Children.Add(card);
                }
            }
            var status=T("",12,orange);status.TextWrapping=TextWrapping.Wrap;var footer=GridOf("Auto","*,Auto");At(footer,status);
            At(footer,Row(Btn("Zavriet",()=>win.Close(),"Ghost"),Btn("Ulozit",()=>{try{SaveContainerStory(rows.ToArray());Say("Story odkazy ulozene");win.Close();}catch(Exception e){status.Text=e.Message;}},"Primary")),0,1);At(root,footer,3);
            win.ShowDialog();
        }
    }
}
