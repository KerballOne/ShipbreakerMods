"""Decodes the game's sound files to audio/<id>.ogg for gallery.html.

    python convert.py <path to vgmstream-cli.exe> [<game GeneratedSoundBanks\\Windows folder>]

Reads wem/<id>.wem (copied out of the banks by extract.py) and, for streamed sounds, the loose <id>.wem files in the
game folder. Never writes to the game folder. Needs ffmpeg on PATH. Skips files already converted."""
import json, os, subprocess, sys, tempfile
from concurrent.futures import ThreadPoolExecutor

here = os.path.dirname(os.path.abspath(__file__))
vgm = sys.argv[1]
game = sys.argv[2] if len(sys.argv) > 2 else r'C:\Program Files (x86)\Steam\steamapps\common\Hardspace Shipbreaker\Shipbreaker_Data\StreamingAssets\Audio\GeneratedSoundBanks\Windows'
out = os.path.join(here, 'audio')
os.makedirs(out, exist_ok=True)
ids = json.load(open(os.path.join(here, 'needed.json')))
tmp = tempfile.mkdtemp(prefix='sfxwav_')

def one(i):
    dst = os.path.join(out, i + '.ogg')
    if os.path.exists(dst) and os.path.getsize(dst) > 0:
        return 'had'
    src = os.path.join(here, 'wem', i + '.wem')
    if not os.path.exists(src):
        src = os.path.join(game, i + '.wem')
    if not os.path.exists(src):
        return 'no source'
    wav = os.path.join(tmp, i + '.wav')
    try:
        # -i: play a looping sound once through instead of adding repeats
        a = subprocess.run([vgm, '-i', '-o', wav, src], capture_output=True)
        if a.returncode != 0 or not os.path.exists(wav):
            return 'decode failed'
        b = subprocess.run(['ffmpeg', '-hide_banner', '-loglevel', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '5', dst], capture_output=True)
        return 'done' if b.returncode == 0 else 'encode failed'
    finally:
        if os.path.exists(wav):
            os.remove(wav)

counts = {}
with ThreadPoolExecutor(8) as pool:
    for n, result in enumerate(pool.map(one, ids), 1):
        counts[result] = counts.get(result, 0) + 1
        if n % 250 == 0:
            print(n, 'of', len(ids), counts, flush=True)
print('finished:', counts)
