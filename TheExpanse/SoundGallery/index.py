import re, sys, json, collections
src = sys.argv[1]
x = open(src, encoding='utf-8').read()
SEP = chr(92)
banks = {}
for m in re.finditer(r'<SoundBank Id="\d+"[^>]*>\s*<ObjectPath>.*?</ObjectPath>\s*<ShortName>(.*?)</ShortName>(.*?)</SoundBank>', x, re.S):
    bank, body = m.group(1), m.group(2)
    inc = re.search(r'<IncludedMemoryFiles>(.*?)</IncludedMemoryFiles>', body, re.S)
    if not inc:
        continue
    for f in re.finditer(r'<File Id="(\d+)" Language="([^"]*)">\s*<ShortName>(.*?)</ShortName>\s*<Path>.*?</Path>(\s*<PrefetchSize>)?', inc.group(1)):
        if f.group(4):
            continue   # prefetch stub: the real file is streamed
        banks.setdefault(f.group(1), (f.group(3), bank, f.group(2)))
streamed = {}
s = re.search(r'<StreamedFiles>(.*?)</StreamedFiles>', x, re.S)
for f in re.finditer(r'<File Id="(\d+)" Language="([^"]*)">\s*<ShortName>(.*?)</ShortName>', s.group(1)):
    streamed[f.group(1)] = (f.group(3), 'streamed', f.group(2))
allf = dict(streamed)
allf.update(banks)
json.dump(allf, open('index.json', 'w'), indent=0)
print(len(banks), 'in banks,', len(streamed), 'streamed')
c = collections.Counter(v[0].rsplit(SEP, 1)[0] for v in allf.values())
for k, n in sorted(c.items()):
    print(n, k)
