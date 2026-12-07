# Dựng tiếng động mẫu cho game từ mục "sounds" trong assets/sources.json (Freesound, chỉ CC0).
#   1. Tải bản nghe thử HQ (OGG) của từng âm vào assets/cache/audio/ (một lần, lần sau đọc từ đĩa).
#   2. Làm sạch / cắt bằng audio_clean.py theo `args` của mục (xem đầu tệp đó); args ["ir"] = đáp ứng xung cho hồi âm: chỉ cắt từ
#      tiếng đầu, tối đa 3 s, chuẩn hoá đỉnh, giữ stereo.
#   3. Nén MP3 (trình duyệt nào cũng giải được) vào apps/client/public/sfx/ — đơn kênh, trừ ir_*; sinh
#      apps/client/src/game/sound/sampleIndex.ts (danh sách tệp theo nhóm) và assets/SOUND-CREDITS.md.
# Chạy: pnpm sfx      (cần python3 có numpy + scipy, và ffmpeg có libmp3lame)
import json, os, shutil, subprocess, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "../.."))
CACHE = os.path.join(ROOT, "assets/cache/audio")
CLEAN = os.path.join(ROOT, "assets/cache/audio-clean")
OUT = os.path.join(ROOT, "apps/client/public/sfx")
INDEX = os.path.join(ROOT, "apps/client/src/game/sound/sampleIndex.ts")
TOOL = os.path.join(HERE, "audio_clean.py")
sys.path.insert(0, HERE)
import audio_clean  # noqa: E402


def fetch(s: dict) -> str:
    p = os.path.join(CACHE, f"o_{s['freesound']}.ogg")
    if not os.path.exists(p):
        req = urllib.request.Request(f"https://cdn.freesound.org/previews/{s['preview']}-hq.ogg", headers={"User-Agent": "asset-build"})
        data = urllib.request.urlopen(req, timeout=60).read()
        with open(p + ".part", "wb") as f:
            f.write(data)
        os.replace(p + ".part", p)
    return p


def impulse(src: str, dst: str):
    x = audio_clean.load(src)
    m = np.abs(x).max(1)
    a = max(0, int(np.argmax(m > 0.1 * m.max())) - int(0.002 * audio_clean.SR))
    y = x[a : a + 3 * audio_clean.SR].copy()
    fo = int(len(y) * 0.3)
    y[-fo:] *= np.linspace(1, 0, fo)[:, None] ** 2
    audio_clean.write(dst, y * (0.9 / np.abs(y).max()))


def build(s: dict) -> list[str]:
    src = fetch(s)
    stem = f"{s['group']}_{s['freesound']}"
    wav = os.path.join(CLEAN, stem + ".wav")
    for f in os.listdir(CLEAN):
        if f == stem + ".wav" or (f.startswith(stem + "_") and f[len(stem) + 1 : -4].isdigit()):
            os.remove(os.path.join(CLEAN, f))
    if s["args"] == ["ir"]:
        impulse(src, wav)
    else:
        p = subprocess.run([sys.executable, TOOL, src, wav, *s["args"]], capture_output=True, text=True)
        if p.returncode:
            raise RuntimeError(f"{stem}: {p.stderr[-400:]}")
    wavs = sorted(f for f in os.listdir(CLEAN) if f == stem + ".wav" or (f.startswith(stem + "_") and f[len(stem) + 1 : -4].isdigit()))
    stereo = s["group"].startswith("ir_")
    rate = "96k" if not s["group"].startswith("amb_") else "80k"
    out = []
    for w in wavs:
        mp3 = w[:-4] + ".mp3"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", os.path.join(CLEAN, w), "-ac", "2" if stereo else "1", "-ar", "48000",
                        "-c:a", "libmp3lame", "-b:a", "128k" if stereo else rate, os.path.join(OUT, mp3)], check=True)
        out.append(mp3)
    return out


def main():
    sounds = json.load(open(os.path.join(ROOT, "assets/sources.json")))["sounds"]
    assert all(s["args"] for s in sounds)
    for d in (CACHE, CLEAN):
        os.makedirs(d, exist_ok=True)
    shutil.rmtree(OUT, ignore_errors=True)
    os.makedirs(OUT)
    with ThreadPoolExecutor(8) as ex:
        files = list(ex.map(build, sounds))
    groups: dict[str, list[str]] = {}
    for s, fs in zip(sounds, files):
        groups.setdefault(s["group"], []).extend(fs)
    lines = ["// Sinh tự động bởi scripts/assets/sfx.py (pnpm sfx) từ mục \"sounds\" của assets/sources.json. Đừng sửa tay.",
             "// Tệp nằm ở apps/client/public/sfx/; tên là <nhóm>_<id Freesound>[_<cụm>].mp3.", "export const SAMPLE_FILES = {"]
    lines += [f"  {g}: {json.dumps(fs)}," for g, fs in groups.items()]
    lines += ["} as const;", "", "export type SampleGroup = keyof typeof SAMPLE_FILES;", ""]
    open(INDEX, "w").write("\n".join(lines))
    credit = ["# Nguồn tiếng động", "", "Sinh tự động bởi `pnpm sfx` từ mục `sounds` của `assets/sources.json`. Mọi âm đều CC0 (Freesound), đã cắt,",
              "giảm nhiễu và chuẩn hoá bằng `scripts/assets/audio_clean.py`.", "", "| Nhóm | Tên | Tác giả | Nguồn | Giấy phép |", "|---|---|---|---|---|"]
    credit += [f"| {s['group']} | {s['name']} | {s['author']} | https://freesound.org/s/{s['freesound']}/ | CC0 |" for s in sounds]
    open(os.path.join(ROOT, "assets/SOUND-CREDITS.md"), "w").write("\n".join(credit) + "\n")
    total = sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT))
    print(f"xong: {sum(map(len, files))} tệp, {len(groups)} nhóm, {total / 1024 / 1024:.1f} MB → {OUT}")


if __name__ == "__main__":
    main()
