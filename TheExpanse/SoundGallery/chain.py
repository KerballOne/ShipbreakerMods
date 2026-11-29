"""Shows a sound object's parents and the game parameters, states and switches each one refers to.
    python chain.py <sound object number> [...]"""
import struct, glob, os, re, sys
src = r"C:\Program Files (x86)\Steam\steamapps\common\Hardspace Shipbreaker\Shipbreaker_Data\StreamingAssets\Audio\GeneratedSoundBanks\Windows"
x = open(os.path.join(src, 'SoundbanksInfo.xml'), encoding='utf-8').read()
known = {}
for kind, tag in (('parameter', 'GameParameter'), ('state group', 'StateGroup'), ('switch group', 'SwitchGroup')):
    for m in re.finditer(r'<%s Id="(\d+)" Name="([^"]+)"' % tag, x):
        known[int(m.group(1))] = kind + ' ' + m.group(2)
objs = {}
for bnk in glob.glob(os.path.join(src, '*.bnk')):
    d = open(bnk, 'rb').read(); pos = 0
    while pos + 8 <= len(d):
        tag, size = d[pos:pos+4], struct.unpack_from('<I', d, pos+4)[0]; body = pos + 8
        if tag == b'HIRC':
            n = struct.unpack_from('<I', d, body)[0]; p = body + 4
            for _ in range(n):
                k, l = struct.unpack_from('<BI', d, p); oid = struct.unpack_from('<I', d, p+5)[0]
                objs.setdefault(oid, (k, d[p+9:p+5+l])); p += 5 + l
        pos = body + size
ids = set(objs)
def parent(oid):
    k, b = objs[oid]
    if k not in (2, 5, 6, 7, 9): return 0
    p = 0
    if k == 2:
        plugin = struct.unpack_from('<I', b, 0)[0]; p = 14
        if (plugin & 0xF) == 2: p += 4 + struct.unpack_from('<I', b, p)[0]
    fx = b[p+1]; q = p + 2 + ((1 + fx*7) if fx else 0)
    for extra in (1, 0):
        par = struct.unpack_from('<I', b, q+extra+4)[0]
        if par in ids: return par
    return 0
def uses(oid):
    b = objs[oid][1]; found = []
    for i in range(0, len(b) - 3):
        v = struct.unpack_from('<I', b, i)[0]
        if v in known and known[v] not in found: found.append(known[v])
    return found
T = {2: 'Sound', 5: 'RanSeq', 6: 'Switch', 7: 'ActorMixer', 9: 'Blend'}
for arg in sys.argv[1:]:
    o = int(arg); print(arg)
    while o:
        print('   ', T.get(objs[o][0], objs[o][0]), o, uses(o)); o = parent(o)
