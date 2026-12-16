using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Threading;
using System.Collections.Generic;

partial class MultiBridge {
    partial class Phone {
        // Only the stream thread owns pixels. A preview is owned by exactly one
        // of the producer, pending slot, PictureBox or recycle pool at a time.
        readonly object frameLock=new object();
        readonly Stack<Bitmap> spare=new Stack<Bitmap>(2);
        Bitmap pending;
        volatile bool pausedPreview;
        volatile int previewHeight=720;
        bool streamEnded;
        readonly System.Windows.Forms.Timer resizeDone=new System.Windows.Forms.Timer{Interval=175};
        internal void SetPreviewEnabled(bool value){
            if(closed||pausedPreview==!value)return;
            pausedPreview=!value;
            if(value&&ready)RefreshScreen();
        }
        void ResizePreview(){
            previewWidth=Math.Max(1,box.ClientSize.Width);
            previewHeight=Math.Max(1,box.ClientSize.Height);
            if(!closed&&ready&&!pausedPreview){
                resizeDone.Stop();resizeDone.Start();
            }
        }
        Size PreviewSize(bool detail){
            int width=Math.Min(w,detail?960:Math.Max(160,Math.Min(1200,
                Math.Min(previewWidth,(int)Math.Round(previewHeight*(double)w/h)))));
            return new Size(width,Math.Max(1,(int)Math.Round(h*(double)width/w)));
        }
        void RefreshSize(object sender,EventArgs e){
            resizeDone.Stop();
            if(!closed&&ready&&!highDetail&&!pausedPreview&&box.Image!=null&&box.Image.Size!=PreviewSize(false))RefreshScreen();
        }
        Bitmap Rent(Size sz){
            lock(frameLock){
                while(spare.Count>0){
                    var b=spare.Pop();
                    if(b.Size==sz)return b;
                    b.Dispose();
                }
            }
            return new Bitmap(sz.Width,sz.Height,PixelFormat.Format32bppRgb);
        }
        void Recycle(Bitmap b){
            if(b==null)return;
            if(closed||streamEnded||spare.Count>=2)b.Dispose();
            else spare.Push(b);
        }
        // RGB565 -> three independent ten-bit lanes. Four samples can be
        // added without overflow, then averaged and packed into Windows BGRX.
        static readonly uint[] colors=ColorTable();
        static uint[] ColorTable(){
            var map=new uint[65536];
            for(int i=0;i<map.Length;i++){
                int r=i>>11,g=i>>5&63,b=i&31;
                map[i]=(uint)(((r*255+15)/31)<<20|((g*255+31)/63)<<10|(b*255+15)/31);
            }
            return map;
        }
        int[] cols,rows;
        int sourceW,sourceH;
        static int[] Samples(int source,int target){
            int[] map=new int[2*target];
            for(int i=0;i<map.Length;i++)map[i]=(int)((2L*i+1)*source/(4L*target));
            return map;
        }
        unsafe void ScaleFast(Bitmap dst){
            int dw=dst.Width,dh=dst.Height;
            if(cols==null||cols.Length!=dw*2||sourceW!=w){cols=Samples(w,dw);sourceW=w;}
            if(rows==null||rows.Length!=dh*2||sourceH!=h){rows=Samples(h,dh);sourceH=h;}
            if(pixelStride<(fast?2:4)*w||pixels.Length!=(long)pixelStride*h)throw new IOException("Invalid preview buffer");
            var bits=dst.LockBits(new Rectangle(0,0,dw,dh),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
            try{
                fixed(byte* src=pixels)
                fixed(int* mx=cols)
                fixed(uint* lut=colors){
                    for(int y=0;y<dh;y++){
                        uint* outRow=(uint*)((byte*)bits.Scan0+y*bits.Stride);
                        if(!fast){
                            uint* u=(uint*)(src+rows[2*y]*pixelStride);
                            uint* v=(uint*)(src+rows[2*y+1]*pixelStride);
                            for(int x=0;x<dw;x++){
                                int l=mx[2*x],r=mx[2*x+1];
                                uint p=u[l],q=u[r],s=v[l],t=v[r];
                                const uint rb=0xff00ff,green=0xff00;
                                uint redsBlues=(p&rb)+(q&rb)+(s&rb)+(t&rb)+0x20002;
                                uint greens=(p&green)+(q&green)+(s&green)+(t&green)+0x200;
                                outRow[x]=0xff000000u|((redsBlues>>2)&rb)|((greens>>2)&green);
                            }
                            continue;
                        }
                        ushort* a=(ushort*)(src+rows[2*y]*pixelStride);
                        ushort* b=(ushort*)(src+rows[2*y+1]*pixelStride);
                        for(int x=0;x<dw;x++){
                            int l=mx[2*x],r=mx[2*x+1];
                            uint sum=lut[a[l]]+lut[a[r]]+lut[b[l]]+lut[b[r]]+0x200802u;
                            outRow[x]=0xff000000u|((sum>>6)&0xff0000u)|((sum>>4)&0xff00u)|((sum>>2)&255u);
                        }
                    }
                }
            }finally{dst.UnlockBits(bits);}
        }
        void Present(Bitmap bmp){
            bool detail=highDetail;
            if(pausedPreview&&ready&&!detail)return;
            var img=Rent(PreviewSize(detail));
            try{
                if(!detail)ScaleFast(img);
                else using(var g=Graphics.FromImage(img)){
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                    g.DrawImage(bmp,0,0,img.Width,img.Height);
                }
            }catch{img.Dispose();throw;}
            lock(frameLock){
                if(closed||streamEnded){img.Dispose();return;}
                var prev=pending;pending=img;
                if(prev!=null){Recycle(prev);return;}
            }
            try{BeginInvoke((Action)ShowLatest);}
            catch(InvalidOperationException){lock(frameLock){Recycle(pending);pending=null;}}
        }
        void ShowLatest(){
            bool first;
            lock(frameLock){
                var image=pending;pending=null;
                if(image==null)return;
                if(closed||streamEnded){image.Dispose();return;}
                var old=box.Image as Bitmap;
                box.Image=image;if(perfTest)ProbeFrame(image);Recycle(old);
                first=!ready;ready=true;frames++;
            }
            if(first){Text=host.LabelOf(id);host.UpdateNames();}
        }
        void InvalidateStream(bool ended){
            lock(frameLock){
                if(ended)streamEnded=true;
                ready=false;
                if(pending!=null){pending.Dispose();pending=null;}
                while(spare.Count>0)spare.Pop().Dispose();
            }
        }
        // Called only on the owning UI thread. Reuse the editor surface and
        // copy synchronously before a new front buffer can be installed.
        internal System.Windows.Media.Imaging.WriteableBitmap EditorFrame(System.Windows.Media.Imaging.WriteableBitmap frame){
            var bitmap=box.Image as Bitmap;
            if(bitmap==null||!ready||closed)throw new IOException("Chýba obraz telefónu.");
            int width=bitmap.Width,height=bitmap.Height;
            if(frame==null||frame.PixelWidth!=width||frame.PixelHeight!=height)
                frame=new System.Windows.Media.Imaging.WriteableBitmap(width,height,96,96,System.Windows.Media.PixelFormats.Bgr32,null);
            var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{frame.WritePixels(new System.Windows.Int32Rect(0,0,width,height),data.Scan0,data.Stride*height,data.Stride);}
            finally{bitmap.UnlockBits(data);}
            return frame;
        }
        void FinishPreview(){
            closed=true;resizeDone.Dispose();
            InvalidateStream(true);
            var image=box.Image;box.Image=null;
            if(image!=null)image.Dispose();
        }
    }
}
