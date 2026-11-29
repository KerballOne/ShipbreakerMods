"""Reads the game's .bnk files (never writes there) and copies each embedded .wem out to ./wem/<id>.wem.
Also reports the codec tag of each (RIFF fmt chunk)."""
import struct, sys, os, glob, json, collections

src = sys.argv[1]
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wem')
os.makedirs(out, exist_ok=True)
index = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'index.json')))
codecs = collections.Counter()
info = {}
n = 0
for bnk in sorted(glob.glob(os.path.join(src, '*.bnk'))):
    data = open(bnk, 'rb').read()
    pos = 0
    didx = None
    while pos + 8 <= len(data):
        tag, size = data[pos:pos + 4], struct.unpack_from('<I', data, pos + 4)[0]
        body = pos + 8
        if tag == b'DIDX':
            didx = [struct.unpack_from('<III', data, body + i * 12) for i in range(size // 12)]
        elif tag == b'DATA' and didx:
            for wid, off, length in didx:
                blob = data[body + off: body + off + length]
                fmt = blob.find(b'fmt ')
                codec = channels = rate = 0
                if fmt >= 0:
                    codec, channels, rate = struct.unpack_from('<HHI', blob, fmt + 8)
                codecs[hex(codec)] += 1
                info[str(wid)] = {'codec': codec, 'ch': channels, 'rate': rate, 'bytes': length, 'bank': os.path.basename(bnk)}
                if str(wid) in index:
                    path = os.path.join(out, f'{wid}.wem')
                    if not os.path.exists(path):
                        open(path, 'wb').write(blob)
                    n += 1
        pos = body + size
json.dump(info, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wem_info.json'), 'w'))
print(n, 'files written;', dict(codecs))
