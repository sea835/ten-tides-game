# Làm sạch và cắt một bản ghi trước khi nén vào game.
# Chạy: python3 scripts/assets/audio_clean.py <vào> <ra.wav> [--shot N] [--max 2.5] [--hp 30] [--floor -30] [--whole] [--dark S]
#       python3 scripts/assets/audio_clean.py <vào> <ra.wav> --gap 0.12 [--all] [--max 1]   (tiếng rời: bước chân, thay đạn)
#       python3 scripts/assets/audio_clean.py <vào> <ra.wav> --loop 4                       (vòng lặp liền: động cơ, còi)
#       python3 scripts/assets/audio_clean.py --test
#
# Mặc định (tiếng súng):
# 1. Tìm các phát (transient), chọn một phát: --shot N (đếm từ 0), mặc định phát to nhất có đuôi sạch dài nhất.
# 2. Cắt từ ngay trước mẫu đầu tiên của phát tới trước phát/tiếng kế tiếp (bỏ tiếng lên đạn, phát thứ hai, tiếng người phía sau),
#    tối đa --max s, và dừng khi đuôi chìm xuống nền nhiễu.
# 3. Giảm nhiễu phổ: hồ sơ nhiễu lấy từ các khung yên nhất của cả tệp (nhiễu nền, tiếng ù điện, gió đều), trừ khỏi phổ với độ lợi
#    làm mượt theo thời gian/tần số; không trừ quá --floor dB để khỏi sinh "nhiễu nhạc". Đầu phát to hơn nhiễu nhiều nên giữ nguyên.
# 4. Dìm tiếng lạ trong đuôi (click, vỏ đạn, phát khác) trên dải > 1,5 kHz; --dark S: làm tối đuôi từ giây S (chim, côn trùng).
# 5. Lọc cao 30 Hz (rung, lệch DC), fade đầu 1 ms, fade đuôi, chuẩn hoá theo mức 99,9% về −1 dBFS, nén mềm mẫu vượt −3 dBFS về
#    trần −0,3 dBFS (gai nhọn không kéo nhỏ cả bản). Ghi WAV 16 bit, giữ số kênh.
# --keep: tiếng nổ — bắt đầu ở tiếng mạnh đầu tiên (trong 6 dB của đỉnh), giữ cả tiếng rền/vọng phía sau (không tách, không dìm), tới khi chìm vào nền hoặc --max.
# --gap G: gom các tiếng cách nhau chưa tới G s im thành một cụm (một bước chân, một lần tháo băng đạn), cắt cụm to nhất,
#          hoặc tối đa 6 cụm to nhất với --all (ra <tên>_1.wav, <tên>_2.wav...); bước 3 và 5 như trên, không dìm đuôi.
# --detone D: hạ các vạch âm sắc hẹp (tiếng rít đạn pháo bay) D dB, phần nổ băng rộng giữ nguyên.
# --loop N: lấy đoạn N s đều nhất (bỏ khúc nổ máy/tắt máy), nối đuôi vào đầu bằng crossfade công suất bằng nhau; không giảm nhiễu
#           (tiếng máy chính là "nhiễu" đều), chỉ lọc cao và chuẩn hoá.
import argparse, json, os, subprocess, sys

import numpy as np
from scipy.io import wavfile
from scipy.ndimage import uniform_filter
from scipy.signal import butter, istft, sosfiltfilt, stft

SR = 48000
HOP = int(0.005 * SR)  # khung đường bao 5 ms
NPER = 2048


def load(path: str) -> np.ndarray:
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    ch = int(subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=channels", "-of", "csv=p=0", path],
                            capture_output=True, text=True, check=True).stdout.strip() or 1)
    return np.frombuffer(raw, np.float32).reshape(-1, ch).copy()


def envelope_db(m: np.ndarray, hop: int) -> np.ndarray:
    n = len(m) // hop
    fr = m[: n * hop].reshape(n, hop)
    return 20 * np.log10(np.sqrt((fr ** 2).mean(1)) + 1e-9)


def onsets(db: np.ndarray, hop_s: float) -> list[int]:
    """Khung bắt đầu của từng tiếng: nhảy > 15 dB so với mức thấp nhất 60 ms trước đó và trong 30 dB của đỉnh cả tệp.
    Đệm im phía trước để thấy cả tiếng nằm ngay đầu tệp (nhiều bản đã được cắt sát phát)."""
    look = max(1, int(0.06 / hop_s))
    top = db.max()
    pad = np.concatenate([np.full(look, min(db.min(), top - 60)), db])
    out = []
    for i in range(look, len(pad)):
        if pad[i] > top - 30 and pad[i] - pad[i - look : i].min() > 15 and (not out or i - look - out[-1] > int(0.08 / hop_s)):
            out.append(i - look)
    return out or [int(np.argmax(db))]


def attack_start(m: np.ndarray, frame: int) -> int:
    """Mẫu bắt đầu thật của tiếng có khung khởi phát `frame`: mẫu đầu tiên trong 30 ms trước đó vượt cả −36 dB so với đỉnh của tiếng
    lẫn 6 lần RMS của khung 5 ms yên nhất trong 60 ms trước (để không lùi vào đuôi của tiếng trước), lùi 2 ms."""
    lo = max(0, frame * HOP - int(0.03 * SR))
    pk = np.abs(m[frame * HOP : frame * HOP + int(0.05 * SR)]).max() if frame * HOP < len(m) else 0.0
    f0 = max(0, frame - 12)
    pre = m[f0 * HOP : frame * HOP]
    base = np.sqrt((pre[: len(pre) // HOP * HOP].reshape(-1, HOP) ** 2).mean(1)).min() if len(pre) >= HOP else 0.0
    hit = np.nonzero(np.abs(m[lo : frame * HOP + HOP]) > max(pk * 10 ** (-36 / 20), 6 * base))[0]
    s = lo + int(hit[0]) if len(hit) else frame * HOP
    return max(0, s - int(0.002 * SR))


def duck_tail(y: np.ndarray, start: int, jump_db: float = 6.0) -> int:
    """Dìm tiếng lạ trong đuôi (click, vỏ đạn, phát súng khác, tiếng vọng dội). Tiếng lạ giàu dải cao còn đuôi súng nặng dải trầm,
    nên dò và dìm trên phần > 1,5 kHz: khung 5 ms nào cao hơn đường tắt dần (trung vị 80 ms) quá jump_db thì hạ về đường đó,
    chuyển mượt; phần trầm giữ nguyên cho đuôi liền mạch. Trả số ms đã dìm."""
    from scipy.ndimage import median_filter
    hop = HOP
    n = (len(y) - start) // hop
    if n < 20:
        return 0
    hi = sosfiltfilt(butter(4, 1500, "highpass", fs=SR, output="sos"), y, axis=0)
    fr = hi[start : start + n * hop].mean(1).reshape(n, hop)
    db = 20 * np.log10(np.sqrt((fr ** 2).mean(1)) + 1e-9)
    base = median_filter(db, 17, mode="nearest")
    over = np.where(db - base > jump_db, db - base - 1.0, 0.0)
    if not over.any():
        return 0
    over = np.maximum(over, np.maximum(np.roll(over, 1), np.roll(over, -1)) * 0.5)  # lan nửa khung hai bên cho mềm
    g = np.repeat(10 ** (-over / 20), hop)
    g = np.convolve(g, np.hanning(hop) / np.hanning(hop).sum(), "same")
    seg = slice(start, start + n * hop)
    y[seg] -= hi[seg] * (1 - g)[:, None]
    return int((db - base > jump_db).sum() * 5)


def level(y: np.ndarray, ref_db: float = -1.0, knee_db: float = -3.0, ceil_db: float = -0.3) -> np.ndarray:
    """Chuẩn hoá theo mức 99,9% thay vì đỉnh tuyệt đối, để vài mẫu nhọn (đỉnh bị clip, gai do lọc cao trên đoạn clip phẳng) không
    kéo nhỏ cả bản; mẫu vượt gối −3 dBFS được nén mềm (tanh) về trần −0,3 dBFS."""
    y = y * (10 ** (ref_db / 20) / (np.percentile(np.abs(y), 99.9) + 1e-9))
    k, c = 10 ** (knee_db / 20), 10 ** (ceil_db / 20)
    a = np.abs(y)
    over = a > k
    y[over] = np.sign(y[over]) * (k + (c - k) * np.tanh((a[over] - k) / (c - k)))
    return y


def noise_profile(x: np.ndarray) -> np.ndarray:
    """Phổ trung bình của 15% khung yên nhất cả tệp (trừ khung im tuyệt đối)."""
    _, _, Z = stft(x.T, SR, nperseg=NPER, noverlap=NPER * 3 // 4)
    P = (np.abs(Z) ** 2).mean(0)  # [bin, frame]
    fe = P.sum(0)
    ok = fe > 1e-12
    qi = ok & (fe <= np.percentile(fe[ok], 15)) if ok.any() else ok
    return P[:, qi].mean(1, keepdims=True) if qi.any() else np.zeros((P.shape[0], 1))


def polish(x: np.ndarray, a_s: int, b_s: int, N: np.ndarray, hp: float, floor_db: float, duck_from: int | None = None,
           dark: float | None = None, detone: float | None = None) -> tuple[np.ndarray, float, int]:
    """Giảm nhiễu phổ, lọc cao, dìm đuôi (nếu duck_from), làm tối đuôi (nếu dark), fade, chuẩn hoá. Trả (y, tỉ lệ năng lượng bỏ, ms dìm)."""
    seg = x[a_s:b_s]
    _, _, S = stft(seg.T, SR, nperseg=NPER, noverlap=NPER * 3 // 4)
    PS = (np.abs(S) ** 2).mean(0)
    g = np.clip(1 - 2.0 * N / (PS + 1e-12), (10 ** (floor_db / 20)) ** 2, 1.0)
    g = uniform_filter(g, size=(3, 5))  # làm mượt: bớt nhiễu nhạc
    g = np.sqrt(g)
    if detone is not None:  # hạ vạch âm sắc (tiếng rít đạn pháo, tiếng hú): bin nào cao hơn trung vị dải lân cận quá 10 dB thì hạ `detone` dB
        from scipy.ndimage import median_filter
        P2 = PS * g ** 2
        med = median_filter(P2, size=(41, 1), mode="nearest")
        tone = 10 * np.log10((P2 + 1e-20) / (med + 1e-20)) > 10
        tone = uniform_filter(tone.astype(float), size=(3, 9)) > 0.2  # nới ra hai bên và theo thời gian cho mượt
        g = g * np.where(tone, 10 ** (-detone / 20), 1.0)
    _, y = istft(S * g[None], SR, nperseg=NPER, noverlap=NPER * 3 // 4)
    y = y.T[: len(seg)]
    if len(y) < len(seg):
        y = np.pad(y, ((0, len(seg) - len(y)), (0, 0)))
    sos = butter(2, hp, "highpass", fs=SR, output="sos")
    y = sosfiltfilt(sos, y, axis=0)
    ducked = duck_tail(y, duck_from) if duck_from is not None else 0
    if dark is not None:  # làm tối đuôi từ giây `dark` (chim, côn trùng, tiếng xì ở dải cao lẫn vào đuôi; đuôi xa vốn mất dải cao)
        lp = sosfiltfilt(butter(4, 1200, "lowpass", fs=SR, output="sos"), y, axis=0)
        w = np.clip((np.arange(len(y)) / SR - dark) / 0.25, 0, 1)[:, None]  # chuyển dần 0,25 s
        y = y * (1 - w) + lp * w
    seg_hp = sosfiltfilt(sos, seg, axis=0)
    removed = float(((seg_hp - y) ** 2).sum() / ((seg_hp ** 2).sum() + 1e-12))
    n = len(y)
    fin = int(0.001 * SR)
    y[:fin] *= np.linspace(0, 1, fin)[:, None]
    fo = min(n // 2, max(int(0.15 * n), int(0.05 * SR)))
    y[n - fo :] *= (0.5 + 0.5 * np.cos(np.linspace(0, np.pi, fo)))[:, None]
    return level(y), removed, ducked


def clean(x: np.ndarray, shot: int | None, max_s: float, hp: float, floor_db: float, whole: bool = False, dark: float | None = None,
          keep: bool = False, detone: float | None = None) -> tuple[np.ndarray, dict]:
    m = x.mean(1)
    db = envelope_db(m, HOP)
    live = db > -140  # bỏ khung im tuyệt đối (bản đã bị gate sẵn) khỏi ước lượng nhiễu
    noise_db = float(np.percentile(db[live], 10)) if live.any() else -140.0
    ons = onsets(db, 0.005)
    top = db.max()
    peaks = [float(db[o : o + 6].max()) for o in ons]
    shots = [i for i in range(len(ons)) if peaks[i] > top - 12] or [int(np.argmax(peaks))]

    def span(k: int) -> tuple[int, int]:
        """Từ phát k tới tiếng kế tiếp không phải tiếng vọng: sau 0,4 s, hoặc to gần bằng phát (vọng thì nhỏ hơn ≥ 8 dB)."""
        a = ons[k]
        for j in range(k + 1, len(ons)):
            if (ons[j] - a) * 0.005 > 0.4 or peaks[j] > peaks[k] - 8:
                return a, ons[j]
        return a, len(db)

    if shot is None:
        cap = int(max_s / 0.005)
        shot_k = max(shots, key=lambda k: (peaks[k] > top - 6, min(span(k)[1] - span(k)[0], cap)))
    else:
        shot_k = shots[min(shot, len(shots) - 1)]
    if keep:  # tiếng nổ / phát bị clip: bắt đầu ở tiếng mạnh đầu tiên (trong 6 dB của đỉnh), phần rền/vọng sau đó thuộc về nó, không tách
        # Tiếng dâng chậm (sóng vỗ, đổ cây): đỉnh nằm sau mọi điểm khởi, thì lấy điểm khởi to nhất.
        shot_k = next((k for k in range(len(ons)) if peaks[k] > top - 6), int(np.argmax(peaks)))
        shots = [shot_k]
    a, b = (ons[shot_k], len(db)) if keep else span(shot_k)
    a_s = attack_start(m, a)
    end_f = min(b - 8 if b < len(db) else b, a + int(max_s / 0.005))  # dừng 40 ms trước tiếng kế: phần dâng lên của nó không lọt vào
    peak_f = a + int(np.argmax(db[a:max(end_f, a + 1)]))
    sm = uniform_filter(db, 8)
    quiet = np.nonzero(sm[peak_f:end_f] < noise_db + 4)[0]
    if len(quiet):
        end_f = peak_f + int(quiet[0]) + int(0.05 / 0.005)
    b_s = min(len(m), end_f * HOP)
    if whole:  # loạt liên thanh: không tách phát, giữ từ tiếng đầu tới tối đa max_s, nhưng không cắt ngang một phát vừa bắt đầu
        a_s = attack_start(m, ons[0])
        b_s = min(len(m), a_s + int(max_s * SR))
        near = [o * HOP for o in ons if b_s - 0.25 * SR < o * HOP < b_s + 0.1 * SR]
        if near:
            b_s = max(a_s + int(0.3 * SR), near[0] - int(0.04 * SR))

    y, removed, ducked = polish(x, a_s, b_s, noise_profile(x), hp, floor_db,
                                None if whole or keep else int(peak_f * HOP - a_s) + int(0.12 * SR), dark, detone)
    info = dict(shots=len(shots), shot=shots.index(shot_k), start=int(a_s), start_s=round(a_s / SR, 3), dur_s=round(len(y) / SR, 3),
                noise_db=round(float(noise_db - top), 1),  # nền nhiễu của tệp so với đỉnh
                removed_db=round(float(10 * np.log10(removed + 1e-12)), 1),  # năng lượng bị lọc bỏ so với đoạn cắt
                ducked_ms=ducked)  # tổng thời gian tiếng lạ trong đuôi bị dìm
    return y, info


def events(x: np.ndarray, gap: float, max_s: float) -> list[tuple[int, int, float]]:
    """Các cụm tiếng (a_s, b_s, đỉnh dB): tiếng cách nhau chưa tới `gap` s im (đường bao < nền + 6 dB) thuộc cùng cụm, trừ khi tiếng
    mới to hơn tiếng mở cụm quá 6 dB (tiếng chính sau một tiếng lặt vặt) hoặc cụm đã dài quá max_s (đi liên tục không có khoảng im)."""
    m = x.mean(1)
    db = envelope_db(m, HOP)
    live = db > -140
    noise_db = float(np.percentile(db[live], 10)) if live.any() else -140.0
    q = uniform_filter(db, 4) < noise_db + 6
    g = max(1, int(gap / 0.005))
    ons = onsets(db, 0.005)

    def quiet_run(i: int, j: int) -> int | None:
        """Khung đầu của đoạn im dài ≥ g trong [i, j), nếu có."""
        run = 0
        for k in range(i, j):
            run = run + 1 if q[k] else 0
            if run >= g:
                return k - g + 1
        return None

    pk = lambda o: float(db[o : o + 6].max())
    groups = [[ons[0]]]
    for o in ons[1:]:
        g0 = groups[-1][0]
        new = quiet_run(groups[-1][-1], o) is not None or pk(o) > pk(g0) + 6 or (o - g0) * 0.005 > max_s
        (groups.append([o]) if new else groups[-1].append(o))
    out = []
    for i, gr in enumerate(groups):
        nxt = groups[i + 1][0] if i + 1 < len(groups) else len(db)
        a_s = attack_start(m, gr[0])
        e = quiet_run(gr[-1], nxt)
        end_f = (e + int(0.04 / 0.005)) if e is not None else nxt - 8
        b_s = min(len(m), end_f * HOP, a_s + int(max_s * SR), nxt * HOP - int(0.02 * SR))
        if b_s - a_s > int(0.03 * SR):
            out.append((a_s, b_s, float(db[gr[0] : max(gr[0] + 1, end_f)].max())))
    return out


def make_loop(x: np.ndarray, dur: float, hp: float, xf: float = 0.3) -> tuple[np.ndarray, dict]:
    """Đoạn `dur` s đều nhất (độ lệch chuẩn dB của RMS 100 ms nhỏ nhất, trong 6 dB của đoạn to nhất, bỏ 0,5 s đầu/cuối), crossfade `xf` s đuôi vào đầu."""
    m = x.mean(1)
    n, k = int(dur * SR), int(xf * SR)
    db = envelope_db(m, int(0.1 * SR))
    w = int(np.ceil((dur + xf) / 0.1))  # tính cả đoạn crossfade: nó cũng phải nằm trong phần đều
    lo, hi = 5, len(db) - w - 5
    if hi <= lo:  # tệp quá ngắn: lấy từ đầu
        lo, hi = 0, max(1, len(db) - w)
    means = {i: db[i : i + w].mean() for i in range(lo, hi)}
    loud = max(means.values()) - 6  # chỉ xét đoạn trong 6 dB của đoạn to nhất: khoảng lặng giữa hai lần còi hú cũng "đều" nhưng không phải tiếng máy
    best = min((i for i in means if means[i] >= loud), key=lambda i: db[i : i + w].std())
    s = best * int(0.1 * SR)
    seg = x[s : s + n + k].astype(np.float64)
    if len(seg) < n + k:
        raise ValueError("tệp ngắn hơn vòng lặp yêu cầu")
    seg = sosfiltfilt(butter(2, hp, "highpass", fs=SR, output="sos"), seg, axis=0)
    t = np.linspace(0, np.pi / 2, k)[:, None]
    y = seg[:n].copy()
    y[:k] = seg[:k] * np.sin(t) + seg[n : n + k] * np.cos(t)  # đầu vòng = đuôi tắt dần chồng đầu hiện dần; mẫu cuối nối liền mẫu đầu
    y = level(y)
    e = lambda v: 20 * np.log10(np.sqrt((v ** 2).mean()) + 1e-9)
    return y, dict(start_s=round(s / SR, 2), dur_s=dur, steady_db=round(float(db[best : best + w].std()), 1),
                   seam_db=round(float(e(y[: int(0.05 * SR)]) - e(y[-int(0.05 * SR):])), 1))


def write(path: str, y: np.ndarray):
    wavfile.write(path, SR, (np.clip(y, -1, 1) * 32767).astype(np.int16))


def self_test():
    # Hai "phát" (xung tắt dần) + nhiễu trắng + ù 60 Hz: phải thấy 2 phát, cắt trước phát thứ hai, và bản lọc gần bản sạch hơn bản vào.
    t = np.arange(int(2.0 * SR)) / SR
    rng = np.random.default_rng(1)
    ref = np.zeros_like(t)
    for at in (0.2, 1.2):
        k = t >= at
        ref[k] += rng.standard_normal(k.sum()) * np.exp(-(t[k] - at) / 0.08)
    echo = np.roll(ref, int(0.1 * SR)) * 0.25  # tiếng vọng nhỏ hơn 12 dB: phải giữ trong đuôi
    echo[: int(0.1 * SR)] = 0
    ref = ref + echo
    ref /= np.abs(ref).max()
    ref_hp = sosfiltfilt(butter(2, 30, "highpass", fs=SR, output="sos"), ref)  # lọc cao 30 Hz là chủ ý, bản so cũng qua nó
    noisy = ref + 0.003 * rng.standard_normal(len(t)) + 0.003 * np.sin(2 * np.pi * 60 * t)
    y, info = clean(noisy[:, None].astype(np.float32), None, 2.5, 30, -30)
    assert info["shots"] == 2 and info["shot"] == 0, info
    assert 0.3 < info["dur_s"] < 1.0, info
    a = info["start"]
    assert abs(a - int(0.2 * SR)) < int(0.004 * SR), a  # bắt đầu sát mẫu đầu của phát
    n = int(0.8 * len(y))  # bỏ đoạn fade cuối khỏi phép so
    h = int(0.02 * SR)  # và 20 ms đầu: đỉnh bị nén mềm có chủ ý (level), phép so này chỉ đo bộ giảm nhiễu
    r, yy, xx = ref_hp[a + h : a + n], y[h:n, 0], noisy[a + h : a + n]
    err = lambda v: 10 * np.log10(((v * (v @ r) / (v @ v) - r) ** 2).sum() / (r @ r))
    e_in, e_out = err(xx), err(yy)
    assert e_out < e_in - 3, (e_in, e_out)
    # Phát nằm ngay mẫu đầu tệp: phải giữ trọn đầu phát (trước đây bộ dò mù 60 ms đầu và cắt mất đỉnh).
    head = noisy[int(0.2 * SR):]
    y2, info2 = clean(head[:, None].astype(np.float32), None, 2.5, 30, -30)
    assert info2["start"] == 0, info2
    # Tiếng click to hơn đuôi ~20 dB ở 0,3 s phải bị dìm, phần đuôi quanh nó giữ nguyên.
    tail = (rng.standard_normal(int(0.6 * SR)) * np.exp(-np.arange(int(0.6 * SR)) / (0.15 * SR)))[:, None]
    c0 = int(0.3 * SR)
    tail[c0 : c0 + 96, 0] += 2 * rng.standard_normal(96)  # click sắc (giàu dải cao); đuôi ở 0,3 s có RMS ~0,135
    lvl = lambda v, i: 20 * np.log10(np.sqrt((v[i : i + 240, 0] ** 2).mean()))
    before, around = lvl(tail, c0 - 48), lvl(tail, c0 - 2400)
    ms = duck_tail(tail, int(0.05 * SR))
    assert ms > 0 and lvl(tail, c0 - 48) < before - 8, (ms, before, lvl(tail, c0 - 48))
    assert abs(lvl(tail, c0 - 2400) - around) < 1.0
    # Bước chân: 4 bước (mỗi bước gót + mũi cách 60 ms) cách nhau 0,5 s -> đúng 4 cụm, mỗi cụm chứa cả gót lẫn mũi.
    st = 0.002 * rng.standard_normal(int(2.4 * SR))
    for i in range(4):
        for off, amp in ((0.0, 1.0), (0.06, 0.6)):
            p = int((0.2 + 0.5 * i + off) * SR)
            st[p : p + 2400] += amp * rng.standard_normal(2400) * np.exp(-np.arange(2400) / 300)
    ev = events(st[:, None], 0.12, 1.0)
    assert len(ev) == 4, ev
    # Tiếng lặt vặt rồi 0,2 s sau một cú va to hơn 20 dB, không có khoảng im: phải tách, cụm to nhất bắt đầu ở cú va.
    im = 0.002 * rng.standard_normal(int(1.5 * SR))
    for at, amp in ((0.3, 0.05), (0.5, 1.0)):
        p = int(at * SR)
        im[p : p + int(0.5 * SR)] += amp * rng.standard_normal(int(0.5 * SR)) * np.exp(-np.arange(int(0.5 * SR)) / (0.2 * SR))
    ev2 = events(im[:, None], 0.15, 1.0)
    assert abs(max(ev2, key=lambda e: e[2])[0] / SR - 0.5) < 0.01, ev2
    assert all(0.07 < (b - a) / SR < 0.3 for a, b, _ in ev), [(b - a) / SR for a, b, _ in ev]
    # Vòng lặp: tiếng máy giả (hài + điều biên chậm) có khúc nổ máy -> vòng tránh khúc đó, mẫu cuối nối liền mẫu đầu.
    tt = np.arange(int(8 * SR)) / SR
    eng = np.sin(2 * np.pi * 55 * tt) * (1 + 0.2 * np.sin(2 * np.pi * 3 * tt)) + 0.1 * rng.standard_normal(len(tt))
    eng[: int(1.5 * SR)] *= np.linspace(0, 3, int(1.5 * SR))  # nổ máy: to dần rồi vọt
    lp, li = make_loop(eng[:, None], 3.0, 30)
    assert li["start_s"] >= 1.5 and abs(li["seam_db"]) < 2.0, li  # điều biên 3 Hz sâu 20% làm RMS 50 ms lệch tới ±1,6 dB tuỳ pha
    # Còi: hú 3 s rồi lặng 3 s (lặng thì "đều" hơn) -> vòng phải nằm trong lúc hú.
    sw = np.sin(2 * np.pi * (400 + 200 * np.sin(2 * np.pi * 0.5 * tt)) * tt) * (np.sin(2 * np.pi * tt / 6) > 0) + 0.003 * rng.standard_normal(len(tt))
    _, si = make_loop(sw[:, None], 2.0, 30)
    assert si["start_s"] % 6 + 2.3 <= 3.05 and abs(si["seam_db"]) < 2.0, si  # tiếng quét tần: crossfade hai pha khác nhau hụt ~1,5 dB
    jump = abs(lp[0, 0] - lp[-1, 0])
    assert jump < 4 * np.abs(np.diff(lp[:, 0])).mean() + 0.05, jump
    # Nổ: tiếng chính + các đợt rền nhỏ hơn 6 dB ngay sau -> --keep giữ một đoạn dài, không cắt ở đợt rền đầu tiên.
    ex = 0.002 * rng.standard_normal(int(3 * SR))
    for at, amp in ((0.3, 1.0), (0.45, 0.5), (0.7, 0.5), (1.0, 0.45)):
        p = int(at * SR)
        ex[p : p + int(0.6 * SR)] += amp * rng.standard_normal(int(0.6 * SR)) * np.exp(-np.arange(int(0.6 * SR)) / (0.12 * SR))
    _, ik = clean(ex[:, None].astype(np.float32), None, 2.5, 30, -30, keep=True)
    _, isp = clean(ex[:, None].astype(np.float32), None, 2.5, 30, -30)
    assert ik["dur_s"] > 1.0 and abs(ik["start_s"] - 0.3) < 0.01 and isp["dur_s"] < ik["dur_s"], (ik, isp)
    # Chuẩn hoá: một gai cao hơn thân 20 dB không được kéo nhỏ thân; không mẫu nào vượt trần.
    body = 0.1 * rng.standard_normal((48000, 1))
    spiky = body.copy()
    spiky[1000:1005] = 1.0
    lb, ls = level(body.copy()), level(spiky)
    rms = lambda v: 20 * np.log10(np.sqrt((v[2000:] ** 2).mean()))
    assert abs(rms(lb) - rms(ls)) < 1.0 and np.abs(ls).max() <= 10 ** (-0.3 / 20) + 1e-9, (rms(lb), rms(ls), np.abs(ls).max())
    # Rít: nổ băng rộng + vạch 900 Hz -> --detone hạ vạch ≥ 10 dB, băng rộng quanh đó giữ trong 2 dB.
    bb = (rng.standard_normal(int(1.0 * SR)) * np.exp(-np.arange(int(1.0 * SR)) / (0.4 * SR)))
    wh = bb + 0.3 * np.sin(2 * np.pi * 900 * np.arange(len(bb)) / SR)
    yt, _, _ = polish(wh[:, None], 0, len(wh), np.zeros((NPER // 2 + 1, 1)), 30, -30, detone=15)
    y0, _, _ = polish(wh[:, None], 0, len(wh), np.zeros((NPER // 2 + 1, 1)), 30, -30)
    band_db = lambda v, lo, hi: 10 * np.log10((np.abs(np.fft.rfft(v[:, 0]))[int(lo * len(v) / SR) : int(hi * len(v) / SR)] ** 2).sum())
    assert band_db(y0, 890, 910) - band_db(yt, 890, 910) > 10, "rít chưa hạ"
    assert abs((band_db(y0, 2000, 6000) - band_db(y0, 890, 910)) - (band_db(yt, 2000, 6000) - band_db(yt, 890, 910))) > 8
    print("self-test ok", {k: info[k] for k in ("shots", "shot", "dur_s")}, f"sai số vào {e_in:.1f} dB, ra {e_out:.1f} dB", "vòng", li)


if __name__ == "__main__":
    if sys.argv[1:] == ["--test"]:
        self_test()
        sys.exit()
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--shot", type=int)
    ap.add_argument("--max", type=float, default=2.5)
    ap.add_argument("--hp", type=float, default=30)
    ap.add_argument("--floor", type=float, default=-30)
    ap.add_argument("--whole", action="store_true", help="loạt liên thanh: không tách phát")
    ap.add_argument("--dark", type=float, help="làm tối đuôi (lọc thấp 1,2 kHz) từ giây này của đoạn cắt")
    ap.add_argument("--gap", type=float, help="cắt tiếng rời: khoảng im tối thiểu giữa hai cụm (s)")
    ap.add_argument("--all", action="store_true", help="với --gap: ghi tối đa 6 cụm to nhất (trong 12 dB của cụm to nhất)")
    ap.add_argument("--keep", action="store_true", help="tiếng nổ: từ tiếng mạnh đầu tiên, không tách theo tiếng sau")
    ap.add_argument("--loop", type=float, help="cắt vòng lặp liền dài N s")
    ap.add_argument("--detone", type=float, help="hạ các vạch âm sắc (tiếng rít) bấy nhiêu dB")
    a = ap.parse_args()
    x = load(a.src)
    if a.loop:
        y, info = make_loop(x, a.loop, a.hp)
        write(a.dst, y)
    elif a.gap:
        ev = events(x, a.gap, a.max)
        ev = [e for e in ev if e[1] - e[0] >= int(0.1 * SR)] or ev  # mảnh < 0,1 s (click lẻ, vụn của tiếng trước) không dùng làm một tiếng
        top = max(p for *_, p in ev)
        pick = sorted(sorted([e for e in ev if e[2] > top - 12], key=lambda e: -e[2])[:6]) if a.all else [max(ev, key=lambda e: e[2])]
        N = noise_profile(x)
        stem, ext = os.path.splitext(a.dst)
        info = dict(events=len(ev), kept=[])
        for i, (s, e, _) in enumerate(pick, 1):
            y, removed, _ = polish(x, s, e, N, a.hp, a.floor)
            write(f"{stem}_{i}{ext}" if a.all else a.dst, y)
            info["kept"].append(dict(start_s=round(s / SR, 3), dur_s=round(len(y) / SR, 3), removed_db=round(10 * np.log10(removed + 1e-12), 1)))
    else:
        y, info = clean(x, a.shot, a.max, a.hp, a.floor, a.whole, a.dark, a.keep, a.detone)
        write(a.dst, y)
    print(json.dumps(info))
