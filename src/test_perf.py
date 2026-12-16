"""Three simulated USB/VNC peers, actual dashboard. python test_perf.py [exe]

All measurements are local Windows QPC deltas. Paint time includes copying,
decoding, downscaling, queueing and painting the WinForms preview. It does
not include iPhone rendering, real USB, the compositor or monitor scan-out.
"""
import os
import ctypes
import json
import math
from pathlib import Path
import plistlib
import socket
from socketserver import ThreadingTCPServer, StreamRequestHandler
import struct
import subprocess
import sys
import threading
import time
import traceback
import zlib

SCREENS = {1:(1244,2212), 2:(752,1338), 3:(1172,2536)}
RATE = int(os.environ.get('IBRIDGE_TEST_FPS','24'))
VERSION = b'RFB 003.008\n'


def ticks():
    stamp = ctypes.c_longlong()
    ctypes.windll.kernel32.QueryPerformanceCounter(ctypes.byref(stamp))
    return stamp.value


def require(ok, message):
    if not ok:
        raise AssertionError(message)


def rect(x,y,w,h,enc):
    return struct.pack('>HHHHi',x,y,w,h,enc)


def frames(device):
    # Every fifth update is full-screen, the rest move a 25%-height strip.
    # Precompute payloads so Python compression isn't part of the device rate.
    # Each zlib sync flush ends on a byte boundary. Independent raw deflate
    # chunks can follow one zlib header without backwards references.
    w,h = SCREENS[device]
    packets = []
    for i in range(10):
        full = i%5 == 0
        y = 0 if full else (i%5-1)*h//4
        rows = h if full else h//4
        rgb = struct.pack('<H',0x1147+device*2048+i*41)
        raw = (rgb*(w-20)+bytes(40))*rows
        enc = 0 if device==2 else 6
        if enc:
            z = zlib.compressobj(1,wbits=-15)
            raw = z.compress(raw)+z.flush(zlib.Z_SYNC_FLUSH)
        packets.append((rect(0,y,w,rows,enc),raw))
    marker = rect(w//2-24,h//2-24,48,48,0)
    for n in range(1,4096):
        header,block = packets[(n-1)%10]
        if enc:
            if n==1:
                block = b'\x78\x01'+block
            block = struct.pack('>I',len(block))+block
        color = ((n>>8)*2+1)<<11 | (((n>>4)&15)*4+2)<<5 | ((n&15)*2+1)
        yield n,b'\0\0\0\2'+header+block+marker+struct.pack('<H',color)*2304


class Peer(StreamRequestHandler):
    def read(self,n):
        data = self.rfile.read(n)
        if len(data)!=n:
            raise ConnectionResetError('EOF')
        return data

    def serve_video(self,device):
        try:
            due = time.perf_counter()
            for n,payload in frames(device):
                while not self.done.is_set() and not self.requests.acquire(timeout=.1):
                    pass
                if self.done.is_set():
                    break
                delay = due-time.perf_counter()
                if delay>0:
                    time.sleep(delay)
                due = max(due+1/RATE,time.perf_counter())
                self.server.sent[device,n] = ticks()
                self.connection.sendall(payload)
        except ConnectionError:
            pass
        except Exception:
            self.server.errors.append(traceback.format_exc())

    def handle(self):
        self.connection.setsockopt(socket.IPPROTO_TCP,socket.TCP_NODELAY,1)
        self.connection.settimeout(45)
        send = self.wfile.write
        size,version,kind,tag = struct.unpack('<4I',self.read(16))
        require(16<size<65536 and (version,kind)==(1,8),'Bad USBMux request')
        req = plistlib.loads(self.read(size-16))
        listing = req['MessageType']=='ListDevices'
        if listing:
            result = {'DeviceList':[{'Properties':{'DeviceID':i,'ConnectionType':'USB','SerialNumber':f'perf{i}'}} for i in SCREENS]}
        else:
            require(req['MessageType']=='Connect' and socket.ntohs(req['PortNumber'])==5901,'VNC only')
            device = req['DeviceID']
            result = {'Number':0}
        data = plistlib.dumps(result)
        send(struct.pack('<4I',len(data)+16,1,8,tag)+data)
        if listing:
            return
        send(VERSION)
        require(self.read(12)==VERSION,'RFB 3.8')
        send(b'\1\1')
        require(self.read(1)==b'\1','Mock auth')
        send(bytes(4))
        require(self.read(1)==b'\1','Shared')
        send(struct.pack('>HH',*SCREENS[device])+bytes(20))
        require(self.read(20)[4]==16,'RGB565 benchmark')
        count = struct.unpack('>H',self.read(4)[2:])[0]
        require(6 in struct.unpack(f'>{count}i',self.read(count*4)),'zlib')
        self.requests = threading.Semaphore(0)
        self.done = threading.Event()
        sender = threading.Thread(target=self.serve_video,args=(device,),daemon=True)
        sender.start()
        try:
            while True:
                k = self.read(1)
                if k==b'\3':
                    self.read(9)
                    self.requests.release()
                elif k==b'\5':
                    if self.read(5)[0]==1:
                        self.server.input[device].append(ticks())
                else:
                    raise AssertionError(f'Unexpected RFB packet {k}')
        except ConnectionError:
            pass
        finally:
            self.done.set()
            sender.join(timeout=1)


class Server(ThreadingTCPServer):
    def handle_error(self,request,address):
        self.errors.append(traceback.format_exc())


def summary(d,server):
    require(not server.errors,server.errors)
    freq = d['freq']
    elapsed = (d['end']-d['start'])/freq
    def pct(values,p=.95):
        require(values,'No samples')
        require(min(values)>=0,'Invalid QPC delta')
        return round(sorted(values)[math.ceil(len(values)*p)-1]*1000/freq,2)
    ages, delays, fps, assigned = [], [], [], []
    for device in SCREENS:
        ids = [(n,t) for i,n,t in d['painted'] if i==device]
        updates = [(n,t) for i,n,t in d['updates'] if i==device]
        require(len(updates)>5,f'Insufficient updates on device {device}')
        require(all(a[0]<b[0] for a,b in zip(updates,updates[1:])),'Out-of-order update')
        assigned.extend(t-server.sent[device,n] for n,t in updates)
        require(all(a[0]<b[0] for a,b in zip(ids,ids[1:])),'Out-of-order frame')
        fps.append(round(len(ids)/elapsed,2))
        ages.extend(t-server.sent[device,n] for n,t in ids)
        taps = server.input[device]
        require(len(taps)==len(d['input'])>0,f'USB {device}: {len(taps)} taps for {len(d["input"])} requests')
        delays.extend(t-s for t,s in zip(taps,d['input']))
    complete = min(fps)>0
    return dict(rate=RATE,seconds=round(elapsed,2),paint_fps=fps,ui_updates=d['counts'],
                ui_frame_ms_p50=pct(assigned,.5),ui_frame_ms_p95=pct(assigned),
                paint_ms_p50=pct(ages,.5) if complete else None,paint_ms_p95=pct(ages) if complete else None,
                dispatcher_ms_p95=pct(d['ui']),tap_ms_p95=pct(delays),taps=len(delays),
                cpu_seconds=round(d['cpu'],2),cpu_ms_per_update=round(1000*d['cpu']/len(assigned),2),
                working_MiB=round(d['working']/1048576,1),peak_MiB=round(d['peak']/1048576,1))


def main():
    exe = Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path(__file__).with_name('iBridgeStudio5.exe').resolve()
    with Server(('127.0.0.1',0),Peer) as server:
        server.sent = {}
        server.input = {i:[] for i in SCREENS}
        server.errors = []
        port = server.server_address[1]
        require(49152<=port<=65535,'Use Windows ephemeral ports only')
        thread = threading.Thread(target=server.serve_forever,daemon=True)
        thread.start()
        try:
            result = subprocess.run([str(exe),'--wall-perf',str(port)],cwd=exe.parent,timeout=60,capture_output=True)
        finally:
            server.shutdown()
            thread.join()
    record = next((s[5:] for s in result.stdout.splitlines() if s.startswith(b'PERF ')),None)
    require(result.returncode==0 and record,(result.stdout[-700:],result.stderr[-700:],server.errors))
    print(json.dumps(summary(json.loads(record),server),sort_keys=True))


if __name__=='__main__':
    main()
