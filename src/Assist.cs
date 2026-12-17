using System;
using System.IO;
using System.Drawing;
using System.Net;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Text.RegularExpressions;

partial class MultiBridge {
    static string Clean(string s){return Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\d]","");}
    static async Task<Bitmap> Fresh(Phone p,System.Threading.CancellationToken token=default(System.Threading.CancellationToken)){
        token.ThrowIfCancellationRequested();
        int frame=p.frames;p.RefreshScreen();
        for(int i=0;i<35&&p.ready&&p.frames==frame;i++)await Task.Delay(90,token);
        if(!p.ready||p.frames==frame)throw new IOException("Chýba čerstvý obraz.");
        return p.Snapshot();
    }
    class PhotoState {internal bool loaded; internal PointF icon;internal bool home;}
    static PhotoState PhotoScreen(Bitmap b){
        var res=Reader.Scan(b);var state=new PhotoState();
        var t=Clean(res.Text);
        state.loaded=(t.Contains("pripraven")||t.Contains("uloženévofotkách"))&&(t.Contains("importdofotiek")||t.Contains("naďalší")||t.Contains("ďalšísúbor")||t.Contains("ibridgeusb"));
        state.home=t.Contains("fotky")&&t.Contains("kamera")&&t.Contains("appstore")&&(t.Contains("mapy")||t.Contains("hodiny"))||t.Contains("search")||t.Contains("hľadať")||t.Contains("vyhľadať")||t.Contains("doritoslegacy")||t.Contains("filza")||t.Contains("stocks")&&t.Contains("fitness")&&t.Contains("shortcuts")||t.Contains("trollstore")||t.Contains("settings")&&t.Contains("clock")&&t.Contains("photos");
        var points=new List<PointF>();
        foreach(var line in res.Lines){
            var words=line.Words;
            for(int i=0;i<words.Count;i++){
                string name=Clean(words[i].Text);
                if(name!="ibridge"&&name!="ibridgephotos")continue;
                int j=i;
                if(name=="ibridge"){
                    if(i+1>=words.Count||Clean(words[i+1].Text)!="photos")continue;
                    j=i+1;
                }
                var a=words[i].BoundingRect;var z=words[j].BoundingRect;
                float x=(float)((a.X+z.X+z.Width)*.5/b.Width);
                float y=(float)((a.Y+a.Height*.5-.109*b.Width)/b.Height);
                if(y>.06&&y<.85)points.Add(new PointF(x,y));
            }
        }
        if(points.Count==1)state.icon=points[0];
        return state;
    }
    async Task<PhotoState> Inspect(Phone p,System.Threading.CancellationToken token){
        using(var b=await Fresh(p,token)){
            var view=await Task.Run(()=>PhotoScreen(b),token);
            token.ThrowIfCancellationRequested();
            return view;
        }
    }
    async Task ReadyPhotos(int id,System.Threading.CancellationToken token=default(System.Threading.CancellationToken)){
        token.ThrowIfCancellationRequested();
        var p=phones.FirstOrDefault(x=>x.id==id&&x.ready);
        if(p==null){
            foreach(var stale in phones.Where(x=>x.id==id).ToArray())stale.Close();
            p=new Phone(this,id){fast=speed.Checked,secret=password.Text};
            var opened=p;
            p.FormClosed+=(s,e)=>phones.Remove(opened);phones.Add(p);p.Show(this);
            for(int i=0;i<65&&!p.ready&&!p.IsDisposed;i++)await Task.Delay(100,token);
        }
        if(!p.ready||p.w>=p.h||p.navigating)throw new IOException("Pripoj odomknutý iPhone na výšku cez TrollVNC.");
        p.highDetail=p.navigating=true;
        try{
            await Task.Delay(350,token);
            var view=await Inspect(p,token);
            if(view.loaded)return;
            if(!view.home||view.icon.IsEmpty){
                token.ThrowIfCancellationRequested();
                p.Touch(4,.5f,.5f);
                try{await Task.Delay(70,token);}finally{if(p.ready)p.Touch(0,.5f,.5f);}
                await Task.Delay(1450,token);
                view=await Inspect(p,token);
            }
            if(view.loaded)return;
            if(view.icon.IsEmpty&&!view.home){await Task.Delay(750,token);view=await Inspect(p,token);}
            for(int page=0;page<3&&view.icon.IsEmpty&&view.home;page++){
                token.ThrowIfCancellationRequested();
                float lastX=.83f;
                try{
                    for(int i=0;i<=15;i++){
                        token.ThrowIfCancellationRequested();lastX=.83f-i*.043f;
                        p.Touch(1,lastX,.59f);await Task.Delay(17,token);
                    }
                }finally{if(p.ready)p.Touch(0,lastX,.59f);}
                await Task.Delay(1250,token);view=await Inspect(p,token);
                if(!view.home){await Task.Delay(650,token);view=await Inspect(p,token);}
            }
            if(view.home&&!view.icon.IsEmpty){
                var pos=view.icon;
                token.ThrowIfCancellationRequested();
                p.Touch(1,pos.X,pos.Y);
                try{await Task.Delay(75,token);}finally{if(p.ready)p.Touch(0,pos.X,pos.Y);}
                await Task.Delay(900,token);
            }else Note("Otvor iBridge Photos ručne. Čakám na pripravenosť.");
            for(int i=0;i<12;i++){
                if((await Inspect(p,token)).loaded)return;
                await Task.Delay(800,token);
            }
            throw new IOException("Skontroluj inštaláciu iBridge Photos, otvor ju a povoľ pridávanie do Fotiek.");
        }finally{p.highDetail=p.navigating=false;}
    }
}
