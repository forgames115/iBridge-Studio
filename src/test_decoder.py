"""Verify the shipped RFB rectangle decoder offline. Requires Python 3.9+ and Framework csc."""
import hashlib
import os
from pathlib import Path
import random
import struct
import subprocess
import tempfile
import zlib


def packets(file, width, height, size):
    stride = (width * size + 3) & ~3
    expected = bytearray(stride * height)
    compressor = zlib.compressobj(1)
    rng = random.Random(42)
    # Alternate updates over a single zlib stream with raw rectangles.
    # The odd-width cases must preserve BMP padding at the right edge.
    regions = [
        (0, 0, width, height, 6),
        (0, 31, width, height // 2, 0),
        (12, 57, width - 12, height - 57, 6),
        (width - 1, height - 1, 1, 1, 6),
        (17, 7, 3, 37, 0),
        (0, 0, width, 1, 6),
        (0, 0, width, height, 6),
        (47, 21, 451, 504, 6),
        (41, 5, 37, height - 5, 0),
    ]
    for i, (x, y, w, h, encoding) in enumerate(regions):
        length = w * h * size
        pattern = rng.randbytes(length if i == 7 else 1024)
        raw = (pattern * ((length + len(pattern) - 1) // len(pattern)))[:length]
        for line in range(h):
            start = (line + y) * stride + x * size
            expected[start:start + w * size] = raw[line * w * size:(line + 1) * w * size]
        file.write(struct.pack("<iiiii", x, y, w, h, encoding))
        if encoding:
            data = compressor.compress(raw) + compressor.flush(zlib.Z_SYNC_FLUSH)
            file.write(struct.pack(">I", len(data)) + data)
        else:
            file.write(raw)
        file.write(hashlib.sha256(expected).digest())


# Compile only the production decoder and substitute a fragmented input stream.
# No app startup, phones, Apple drivers, VNC or network sockets are involved.
HARNESS = r"""
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
class Phone {
    class Fragmented : MemoryStream {
        internal Fragmented(byte[] data):base(data){}
        public override int Read(byte[] data,int offset,int size){
            return base.Read(data,offset,Math.Min(3071,size));
        }
    }
    Stream net;
    bool fast;
    int Number(){
        var b=new byte[4];Fill(net,b,0,4);
        return IPAddress.NetworkToHostOrder(BitConverter.ToInt32(b,0));
    }
    /*DECODER*/
    static void Main(string[] args){
        int w=int.Parse(args[0]),h=int.Parse(args[1]);
        var p=new Phone{fast=args[2]=="2",net=new Fragmented(File.ReadAllBytes("updates.bin"))};
        using(var reader=new BinaryReader(p.net))
        using(var hash=SHA256.Create())
        using(var bmp=p.Canvas(w,h,p.fast)){
            int step=0;
            while(p.net.Position<p.net.Length){
                p.RectangleData(bmp,reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32());
                if(!hash.ComputeHash(p.pixels).SequenceEqual(reader.ReadBytes(32)))
                    throw new Exception("Incorrect pixels or stream offset at step "+step);
                ++step;
            }
            if(step!=9)throw new Exception("Missing update");
            using(var target=new Bitmap(200,350))
            using(var g=Graphics.FromImage(target)){
                g.DrawImage(bmp,0,0,200,350);
                var previous=target.GetPixel(30,40);
                Array.Clear(p.pixels,0,p.pixels.Length);
                g.DrawImage(bmp,0,0,200,350);
                if(target.GetPixel(30,40)==previous)throw new Exception("Stale GDI+ image");
            }
        }
        p.inflater.Dispose();p.compressed.Dispose();p.CleanupCanvas();
        if(p.pixelPin.IsAllocated||p.pixels!=null)throw new Exception("Leaked framebuffer");
        Console.WriteLine("PASS {0}x{1} RGB{2}",w,h,p.fast?"565":"32");
    }
}
"""


if __name__ == "__main__":
    source = Path(__file__).with_name("Studio.cs").read_text(encoding="utf-8-sig")
    decoder = source[source.index("        static Phone(){"):source.index("        internal Phone(MultiBridge")]
    compiler = Path(os.environ["windir"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        (root / "Decoder.cs").write_text(HARNESS.replace("/*DECODER*/", decoder), encoding="utf-8-sig")
        subprocess.run([compiler, "/nologo", "Decoder.cs"], cwd=root, check=True, timeout=60)
        for geometry in [(752, 1338, 2), (753, 1001, 2), (640, 810, 4), (1172, 2536, 2), (1244, 2212, 2)]:
            with (root / "updates.bin").open("wb") as file:
                packets(file, *geometry)
            subprocess.run([root / "Decoder.exe", *map(str, geometry)], cwd=root, check=True, timeout=60)
