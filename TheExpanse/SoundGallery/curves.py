"""For a sound object and its parents: every game parameter curve on it (which property, and its points).
    python curves.py <sound object number> [...]"""
import struct, glob, os, re, sys
src = r"C:\Program Files (x86)\Steam\steamapps\common\Hardspace Shipbreaker\Shipbreaker_Data\StreamingAssets\Audio\GeneratedSoundBanks\Windows"
x = open(os.path.join(src, 'SoundbanksInfo.xml'), encoding='utf-8').read()
params = {int(m.group(1)): m.group(2) for m in re.finditer(r'<GameParameter Id="(\d+)" Name="([^"]+)"', x)}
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
PROP = {0: 'Volume', 2: 'Pitch', 3: 'LPF', 4: 'HPF', 5: 'BusVolume', 6: 'MakeUpGain', 11: 'OutputBusVolume'}
T = {2: 'Sound', 5: 'RanSeq', 6: 'Switch', 7: 'ActorMixer', 9: 'Blend'}
def curves(oid):
    b = objs[oid][1]; out = []
    for i in range(0, len(b) - 16):
        v = struct.unpack_from('<I', b, i)[0]
        if v not in params: continue
        # RTPCID u32, type u8, accum u8, param u8, curveID u32, scaling u8, count u16, points (from f32, to f32, interp u32)
        try:
            rtype, accum, prop = struct.unpack_from('<BBB', b, i + 4)
            scaling, count = struct.unpack_from('<BH', b, i + 11)
            if rtype > 4 or accum > 4 or scaling > 8 or not 1 <= count <= 16 or i + 14 + 12 * count > len(b): raise ValueError
            pts = [struct.unpack_from('<ff', b, i + 14 + 12 * k) for k in range(count)]
            out.append('%s -> %s: %s' % (params[v], PROP.get(prop, 'prop %d' % prop), ', '.join('%g=%g' % p for p in pts)))
        except (struct.error, ValueError):
            out.append('%s (not a property curve here: a blend track or switch)' % params[v])
    return out
for arg in sys.argv[1:]:
    o = int(arg); print(arg)
    while o:
        print('   ', T.get(objs[o][0], objs[o][0]), o)
        for c in curves(o): print('        ', c)
        o = parent(o)
