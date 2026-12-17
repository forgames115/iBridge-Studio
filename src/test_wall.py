"""Loopback-only dashboard regression. Run python test_wall.py beside the built exe."""
from pathlib import Path
import plistlib
import socket
from socketserver import StreamRequestHandler, ThreadingTCPServer
import struct
import subprocess
import threading
import traceback
import time
import zlib


DISPLAYS = {1: (1244, 2212), 2: (752, 1338), 3: (1172, 2536)}
RFB = b"RFB 003.008\n"


def check(ok, message):
    if not ok:
        raise AssertionError(message)


def check_taps(events):
    for device, (width, height) in DISPLAYS.items():
        points = list(events[device])
        while points and points[0][0] == 0:
            points.pop(0)
        expected = [(1,.5,.5),(0,.5,.5)]
        if device==2: expected += [(1,.5,.5),(0,.5,.5)]
        expected += [(1,.21,.76),(1,.33,.51),(1,.46,.29),(0,.46,.29),(8,.7,.25),(0,.7,.25)]
        top,bot={1:(64/736,49/736),2:(64/667,49/667),3:(91/844,83/844)}[device]
        for target in [top,1-bot]:
            expected += [(1,.5,target),(0,.5,target)]
        expected += [(16,.5,.5),(0,.5,.5)]
        if device==3: expected += [(16,.5,.5),(0,.5,.5)]
        expected += [(1,.5,.5),(1,.5,.3),(0,.5,.3)]
        if device==3: expected += [(16,.5,.5),(0,.5,.5)]
        expected += [(16,.5,.5),(0,.5,.5)]
        check(len(points)==len(expected), f"USB {device}: expected {expected}, raw events {events}")
        for (mask,x,y),(action,u,v) in zip(points,expected):
            check(mask==action and abs(x/(width-1)-u)<.008 and abs(y/(height-1)-v)<.008,
                  f"USB {device}: expected {(action,u,v)} got {(mask,x,y)}")

def chart(device,w,h):
    # Synthetic RGB565 calibration pattern for an unmistakable simulated input.
    def rgb(r,g,b):
        return struct.pack('<H',((r>>3)<<11)|((g>>2)<<5)|(b>>3))
    light=rgb(220,224,255)
    colors=[(78,105,234),(24,166,154),(144,79,238)]
    r,g,b=colors[device-1]
    result=bytearray()
    for y in range(h):
        k=1-abs(y/h-.48)*1.45
        base=rgb(int(r*k),int(g*k),int(b*k))
        minor=rgb(int(r*k*.8),int(g*k*.8),int(b*k*.8))
        row=bytearray((minor if y%(h//12)<3 else base)*w)
        for x in range(0,w,w//6):
            row[2*x:2*min(w,x+3)] = minor*min(3,w-x)
        for v in (.2,.5,.8):
            dy=y-round(v*h)
            rad=w//26
            if abs(dy)>rad: continue
            for u in (.2,.5,.8):
                x=int(w*u)
                if abs(dy)<w//190: row[2*(x-rad):2*(x+rad)]=light*(2*rad)
                else:
                    a=w//180
                    row[2*(x-a):2*(x+a)]=light*(2*a)
                    z=int((rad*rad-dy*dy)**.5)
                    for j in [x-z,x+z]:row[2*(j-a):2*(j+a)]=light*(2*a)
        result.extend(row)
    return bytes(result)


class WallServer(ThreadingTCPServer):
    def __init__(self):
        self.stamps = {device: [] for device in DISPLAYS}
        self.events = {device: [] for device in DISPLAYS}
        self.frames = {device: 0 for device in DISPLAYS}
        self.errors = []
        super().__init__(("127.0.0.1", 0), WallConnection)

    def handle_error(self, request, client_address):
        self.errors.append(traceback.format_exc())

    def verify(self):
        check(not self.errors, "\n".join(self.errors))
        check(all(n >= 3 for n in self.frames.values()), f"Frame counts: {self.frames}")
        check_taps(self.events)


class WallConnection(StreamRequestHandler):
    def read(self, n):
        data = self.rfile.read(n)
        if len(data) != n:
            raise EOFError(f"Truncated message, wanted {n} bytes, got {len(data)}")
        return data

    def handle(self):
        self.connection.settimeout(180)
        write = self.wfile.write
        length, version, kind, tag = struct.unpack("<4I", self.read(16))
        check(16 < length <= 65536 and (version, kind) == (1, 8), "Invalid USBMux header")
        request = plistlib.loads(self.read(length - 16))
        listing = request["MessageType"] == "ListDevices"
        if listing:
            response = {"DeviceList": [
                {"Properties": {"DeviceID": i, "ConnectionType": "USB", "SerialNumber": f"wall{i}"}}
                for i in DISPLAYS
            ]}
        else:
            check(request["MessageType"] == "Connect", "Unexpected USBMux request")
            check(socket.ntohs(request["PortNumber"]) == 5901, "Expected VNC only")
            device = request["DeviceID"]
            check(device in DISPLAYS, "Invalid device ID")
            response = {"Number": 0}
        data = plistlib.dumps(response)
        write(struct.pack("<4I", 16 + len(data), 1, 8, tag) + data)
        if listing:
            return

        width, height = DISPLAYS[device]
        write(RFB)
        check(self.read(12) == RFB, "RFB version")
        write(b"\x01\x01")
        check(self.read(1) == b"\x01", "RFB mock authentication")
        write(bytes(4))
        check(self.read(1) == b"\x01", "RFB shared session")
        write(struct.pack(">HH", width, height) + bytes(20))
        fmt = self.read(20)
        check(fmt[0] == 0 and fmt[4] in (16, 32), "Unsupported pixel format")
        enc = self.read(4)
        check(enc[0] == 2, "Missing SetEncodings")
        count = struct.unpack(">H", enc[2:])[0]
        encodings = struct.unpack(f">{count}i", self.read(count * 4))
        compressed = device != 2 and 6 in encodings
        stream = zlib.compressobj(1)
        frames = 0
        while True:
            try:
                msg = self.rfile.read(1)
            except ConnectionResetError:
                return
            if not msg:
                return
            if msg == b"\x05":
                self.server.stamps[device].append(time.monotonic())
                self.server.events[device].append(struct.unpack(">BHH", self.read(5)))
                continue
            check(msg == b"\x03", f"Unexpected RFB packet {msg!r}")
            self.read(9)
            if frames >= 3:
                continue
            pixel = bytes((frames, 38 + device * 12)) if fmt[4] == 16 else bytes((48, 36, 20 * device, 0))
            block = chart(device,width,height) if frames==2 and fmt[4]==16 else pixel * (width * height)
            packet = struct.pack(">BBHHHHHi", 0, 0, 1, 0, 0, width, height, 6 if compressed else 0)
            if compressed:
                block = stream.compress(block) + stream.flush(zlib.Z_SYNC_FLUSH)
                packet += struct.pack(">I", len(block))
            write(packet + block)
            frames += 1
            self.server.frames[device] += 1


def main():
    exe = Path(__file__).resolve().with_name("iBridgeStudio5.exe")
    with WallServer() as server:
        port = server.server_address[1]
        check(49152 <= port <= 65535, f"Unexpected Windows dynamic port {port}")
        worker = threading.Thread(target=server.serve_forever, daemon=True)
        worker.start()
        try:
            result = subprocess.run([str(exe), "--wall-test", str(port)], cwd=exe.parent, timeout=180, capture_output=True)
            print(result.stdout[-1500:], result.stderr[-500:])
        finally:
            server.shutdown()
            worker.join()
    # Exiting the context joins the handlers so late or duplicate events are visible.
    check(result.returncode == 0, f"Wall exited {result.returncode}, events {server.events}, "
          f"frames {server.frames}, errors {server.errors}")
    server.verify()
    stamps=server.stamps
    for target,lag in [(2,.25),(1,.5)]:
        check(lag-.08 < stamps[target][-7]-stamps[3][-11] < lag+.4, 'Delayed wheel timing')
        check(abs(stamps[target][-2]-stamps[3][-2]) < .2, 'Non-Reels wheel timing')
    print("PASS: three live mock streams, grouped center taps, isolated USB 2 tap, drag, scroll, calibrated boundaries and release")


if __name__ == "__main__":
    main()
