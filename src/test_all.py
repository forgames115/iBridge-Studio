import concurrent.futures as cf
import subprocess
def run(a):
 r=subprocess.run(a,timeout=240,capture_output=True)
 print(a,r.returncode,r.stdout[:400],r.stderr[:500])
 return r.returncode==0
with cf.ThreadPoolExecutor(4) as e:
 checks=list(e.map(run,[['./iBridgeStudio5.exe',s] for s in ['--ui-test','--selftest','--usb-ui']]+[['python','test_routes.py'],['python','test_studio.py']]))
assert all(checks)
assert run(['python','test_decoder.py'])
assert run(['python','test_wall.py'])
assert run(['./iBridgeStudio5.exe','--wall-live'])
