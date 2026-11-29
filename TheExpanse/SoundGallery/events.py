"""Maps each Wwise event name to the sound files it can play (reads the game's .bnk files; writes events.json here)."""
import struct, sys, os, glob, json, re, collections

src = sys.argv[1]
here = os.path.dirname(os.path.abspath(__file__))
index = json.load(open(os.path.join(here, 'index.json')))
xml = open(os.path.join(src, 'SoundbanksInfo.xml'), encoding='utf-8').read()
names = {}
meta = {}
for m in re.finditer(r'<Event Id="(\d+)" Name="([^"]+)" ObjectPath="([^"]*)"([^>]*)>', xml):
    names[int(m.group(1))] = m.group(2)
    rest = m.group(4)
    d = re.search(r'DurationType="(\w+)"', rest)
    lo = re.search(r'DurationMin="([\d.]+)"', rest)
    hi = re.search(r'DurationMax="([\d.]+)"', rest)
    meta[m.group(2)] = {'path': m.group(3), 'type': d.group(1) if d else '', 'min': float(lo.group(1)) if lo else 0, 'max': float(hi.group(1)) if hi else 0}

objects = {}    # id -> (type, bytes after the id)
for bnk in sorted(glob.glob(os.path.join(src, '*.bnk'))):
    data = open(bnk, 'rb').read()
    pos = 0
    while pos + 8 <= len(data):
        tag, size = data[pos:pos + 4], struct.unpack_from('<I', data, pos + 4)[0]
        body = pos + 8
        if tag == b'HIRC':
            count = struct.unpack_from('<I', data, body)[0]
            p = body + 4
            for _ in range(count):
                kind, length = struct.unpack_from('<BI', data, p)
                oid = struct.unpack_from('<I', data, p + 5)[0]
                objects.setdefault(oid, (kind, data[p + 9: p + 5 + length]))
                p += 5 + length
        pos = body + size
ids = set(objects)
print(len(objects), 'objects;', collections.Counter(k for k, _ in objects.values()))

def parent_at(b, p):
    """NodeBaseParams starting at p: returns the parent id, trying both layouts."""
    fx = b[p + 1]
    q = p + 2 + ((1 + fx * 7) if fx else 0)
    for extra in (1, 0):
        if q + extra + 8 <= len(b):
            parent = struct.unpack_from('<I', b, q + extra + 4)[0]
            if parent in ids:
                return parent
    return 0

children = collections.defaultdict(list)
media = {}
unparented = 0
for oid, (kind, b) in objects.items():
    try:
        if kind == 2:
            plugin, stream, source, size, bits = struct.unpack_from('<IBIIB', b, 0)
            p = 14
            if (plugin & 0xF) == 2:
                p += 4 + struct.unpack_from('<I', b, p)[0]
            media[oid] = source
            parent = parent_at(b, p)
        elif kind in (5, 6, 7, 9):
            parent = parent_at(b, 0)
        else:
            continue
    except (struct.error, IndexError):
        continue
    if parent:
        children[parent].append(oid)
    else:
        unparented += 1
print(len(media), 'sounds,', unparented, 'objects with no parent found')

def sounds_under(oid, seen):
    if oid in seen:
        return
    seen.add(oid)
    if oid in media:
        yield (oid, media[oid])
    for c in children.get(oid, ()):
        yield from sounds_under(c, seen)

out = {}
nodes = {}    # event -> [sound object id, file id, file name]: the object id plays one file by itself
plays = 0
for oid, (kind, b) in objects.items():
    if kind != 4 or oid not in names:
        continue
    n = b[0]
    files = []
    for i in range(n):
        action = struct.unpack_from('<I', b, 1 + 4 * i)[0]
        if action not in objects:
            continue
        ab = objects[action][1]
        atype, target = struct.unpack_from('<HI', ab, 0)
        if (atype >> 8) != 0x04:      # Play only
            continue
        for node, src_id in sounds_under(target, set()):
            entry = index.get(str(src_id))
            if entry:
                nodes.setdefault(names[oid], []).append([node, str(src_id), entry[0]])
            if entry and [str(src_id), entry[0], entry[1]] not in files:
                files.append([str(src_id), entry[0], entry[1]])
    if files:
        plays += 1
        out[names[oid]] = {'files': files, **meta.get(names[oid], {})}
json.dump(out, open(os.path.join(here, 'events.json'), 'w'), indent=0)
json.dump(nodes, open(os.path.join(here, 'nodes.json'), 'w'), indent=0)
used = {f[0] for e in out.values() for f in e['files']}
print(plays, 'named events play', len(used), 'distinct files of', len(index))
big = sorted(out.items(), key=lambda kv: -len(kv[1]['files']))[:5]
print('largest:', [(k, len(v['files'])) for k, v in big])
