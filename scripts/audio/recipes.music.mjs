// Nhạc nền trận Battleground (parity A10 / B-AUD-14), tổng hợp thủ tục, CC0 tự làm. Chuyển từ lớp `Music.war()` của bản web
// (apps/client/src/game/sound/Soundscape.tsx dòng ~98–350): tiếng trầm ngân + pad hợp âm, trống taiko theo `DRUMS`, dây trầm staccato
// `OSTINATO` khi vùng co, tiếng dâng, hồi âm hội trường. Bản web sinh nốt theo thời gian thực; ở đây dựng sẵn thành vòng lặp liền
// mạch (cờ `seamless` trong generate.mjs: giữ nguyên độ dài, không mờ cuối, không chặn DC) để Unity chỉ việc phát và trộn.
// Mọi vòng là chu kỳ chính xác: tần số hãm về số nguyên chu kỳ/vòng, trống gấp phần đuôi vang về đầu vòng, bộ lọc và hồi âm chạy trên
// hai bản nối nhau rồi lấy bản thứ hai (trạng thái ổn định). Mức mỗi tệp chuẩn hoá −1 dBFS; độ to tương đối nằm ở Core/Audio/MusicPlan.cs.
import { biquadInPlace, SR } from "./dsp.mjs";

const ID = (code) => 900000000 + code;
const TAU = Math.PI * 2;
/** Nốt Rê trầm ngân suốt bên dưới (WAR_ROOT, Soundscape.tsx dòng 98). */
const ROOT = 73.42;
/** Hợp âm thứ treo quanh Rê (WAR_CHORDS, dòng 100–107). */
const CHORDS = [
  [146.83, 220, 329.63, 349.23],
  [146.83, 233.08, 293.66, 329.63],
  [146.83, 196, 233.08, 293.66],
  [110, 220, 293.66, 329.63],
  [146.83, 220, 293.66, 329.63],
  [155.56, 233.08, 311.13, 349.23],
];
/** 16 móc đơn = 2 ô nhịp; 3 taiko lớn, 2 trống vừa, 1 tom nhỏ (DRUMS, dòng 112–116). */
const DRUMS = {
  lobby: [3, 0, 0, 1, 0, 0, 2, 0, 3, 0, 0, 1, 0, 0, 2, 1],
  fight: [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0],
  shrink: [3, 0, 0, 1, 0, 0, 2, 0, 3, 0, 0, 1, 0, 1, 2, 1],
};
const OSTINATO = [1, 0, 1, 1, 1, 0, 1, 2, 1, 0, 1, 1, 1, 0, 2, 1];

/** Độ dài vòng trầm ngân (s): 22 s ≈ 1/0,045 Hz nên LFO của web đúng một chu kỳ mỗi vòng. */
export const DRONE_SEC = 22;
/** Nhịp: 66 bpm (76 khi vùng co), mỗi vòng trống = 16 móc đơn. Số mẫu làm tròn để vòng khớp mẫu. */
const BPM = { lobby: 66, fight: 66, shrink: 76 };
const loopSamples = (bpm) => Math.round(((16 * 30) / bpm) * SR);
const loopSeconds = (bpm) => loopSamples(bpm) / SR;
const HALL_TAIL = 3.5;

const cents = (f, c) => f * Math.pow(2, c / 1200);
/** Số chu kỳ nguyên trong `sec` giây (hãm tần số cho vòng liền). */
const cycles = (f, sec) => Math.max(1, Math.round(f * sec));

/** Răng cưa giới hạn dải, biên độ ~1 (cùng dạng `waveSample` trong dsp.mjs). */
function saw(ph, kMax) {
  let s = 0;
  for (let k = 1; k <= kMax; k++) s += ((k & 1) ? 1 : -1) * Math.sin(k * ph) / k;
  return s * (2 / Math.PI);
}

/** Lấy bản thứ hai sau khi xử lý hai bản nối nhau: bộ lọc/hồi âm có trạng thái ổn định, kết quả vẫn tuần hoàn. */
function onLoop(x, fn) {
  const n = x.length;
  const y = new Float32Array(n * 2);
  y.set(x, 0);
  y.set(x, n);
  fn(y);
  return y.slice(n);
}

const COMBS = [1687, 1789, 1913, 2039, 2203, 2311];
const ALLPASS = [605, 480];

/** Hồi âm hội trường kiểu Schroeder (6 comb + 2 allpass), chạy vòng tròn nên đuôi vang gối sang đầu vòng. */
function hall(x, wet, fb = 0.9, damp = 0.3) {
  const n = x.length;
  const cb = COMBS.map((d) => ({ b: new Float32Array(d), i: 0, s: 0 }));
  const ap = ALLPASS.map((d) => ({ b: new Float32Array(d), i: 0 }));
  const out = new Float32Array(n);
  for (let j = 0; j < 2 * n; j++) {
    const v = x[j % n];
    let acc = 0;
    for (const c of cb) {
      const o = c.b[c.i];
      c.s = o * (1 - damp) + c.s * damp;
      c.b[c.i] = v * (1 - fb) + c.s * fb;
      if (++c.i === c.b.length) c.i = 0;
      acc += o;
    }
    acc /= cb.length;
    for (const a of ap) {
      const o = a.b[a.i];
      const inp = acc;
      acc = -inp + o;
      a.b[a.i] = inp + o * 0.5;
      if (++a.i === a.b.length) a.i = 0;
    }
    if (j >= n) out[j - n] = v + wet * acc;
  }
  return out;
}

// ---------------------------------------------------------------------------- trầm ngân + pad

/** Mỗi pha: cutoff lọc thấp trầm ngân, độ sâu LFO (Soundscape.tsx dòng 255–256), hai hợp âm pad và cutoff pad (dòng 276). */
const DRONES = {
  lobby: { cut: 185, depth: 45, chords: [0, 4], padCut: 900 },
  fight: { cut: 150, depth: 45, chords: [2, 3], padCut: 650 },
  shrink: { cut: 240, depth: 90, chords: [1, 5], padCut: 900 },
};

function drone(cfg) {
  return (r) => {
    const L = DRONE_SEC;
    const N = L * SR;
    // Hai răng cưa lệch −7/+6 cent + sin quãng tám dưới (dòng 308–320), mức 0,5 / 0,5 / 0,9.
    const ca = cycles(cents(ROOT, -7), L), cb = cycles(cents(ROOT, 6), L), cc = cycles(ROOT / 2, L);
    const ka = Math.floor(2400 / ((ca + cb) / 2 / L));
    let x = new Float32Array(N);
    for (let i = 0; i < N; i++) {
      const u = (TAU * i) / N;
      x[i] = 0.5 * saw(u * ca, ka) + 0.5 * saw(u * cb, ka) + 0.9 * Math.sin(u * cc);
    }
    // Lọc thấp Q 1,8 với LFO một chu kỳ mỗi vòng.
    x = onLoop(x, (y) => biquadInPlace(y, "lowpass", cfg.cut, 1.8, { freqAt: (i) => cfg.cut + cfg.depth * Math.sin((TAU * i) / N) }));
    for (let i = 0; i < N; i++) x[i] *= 0.14; // gain trầm ngân của web ở pha chiến đấu

    // Pad: hai hợp âm gối nhau, mỗi nốt hai răng cưa lệch −8/+7 cent, bao 0 → peak (35%) → giữ (60%) → 0; đuôi quấn vòng.
    let pad = new Float32Array(N);
    const D = 11 + 3.5;
    const Dn = Math.round(D * SR);
    cfg.chords.forEach((ci, k) => {
      const start = Math.round(((k * L) / 2) * SR);
      for (const f of CHORDS[ci]) {
        const km = Math.floor(1800 / f);
        for (const det of [-8, 7]) {
          const cy = cycles(cents(f, det), L);
          for (let s = 0; s < Dn; s++) {
            const p = s / Dn;
            const env = p < 0.35 ? p / 0.35 : p < 0.6 ? 1 : (1 - p) / 0.4;
            const i = (start + s) % N;
            pad[i] += 0.03 * env * saw((TAU * cy * i) / N, km);
          }
        }
      }
    });
    pad = onLoop(pad, (y) => biquadInPlace(y, "lowpass", cfg.padCut * 0.8, 0.8));
    for (let i = 0; i < N; i++) x[i] += pad[i];
    r.buf = hall(x, 0.5);
    return r;
  };
}

// ---------------------------------------------------------------------------- trống, dây trầm

/** Trống taiko / tom: thân sin trượt xuống + da trống (ồn nâu lọc thấp) + tiếng dùi (Soundscape.tsx dòng 336–345). */
function drumHit(r, t, kind, k = 1) {
  const big = kind === 3;
  const mid = kind === 2;
  r.tone(t, { freq: big ? 92 : mid ? 118 : 160, freqEnd: big ? 40 : mid ? 58 : 88, attack: 0.003, decay: big ? 0.95 : mid ? 0.55 : 0.32, peak: (big ? 0.55 : mid ? 0.34 : 0.2) * k });
  r.noise(t, { brown: true, type: "lowpass", freq: big ? 420 : 520, freqEnd: 110, attack: 0.002, decay: big ? 0.4 : 0.22, peak: (big ? 0.5 : 0.28) * k });
  r.noise(t, { type: "bandpass", freq: big ? 600 : 800, q: 0.9, attack: 0.001, decay: 0.025, peak: 0.07 * k });
}

/** Gấp phần đuôi (sau mẫu N) về đầu vòng rồi hồi âm: vòng lặp không đứt đuôi tiếng trống. */
function foldHall(r, N, wet) {
  const b = r.buf;
  for (let i = N; i < b.length; i++) b[i - N] += b[i];
  r.buf = hall(b.slice(0, N), wet);
  return r;
}

function drums(name) {
  return (r) => {
    const N = loopSamples(BPM[name]);
    const eighth = N / 16 / SR;
    DRUMS[name].forEach((hit, s) => hit && drumHit(r, s * eighth, hit));
    return foldHall(r, N, 0.55);
  };
}

/** Dây trầm staccato khi vùng co: răng cưa Rê (quãng tám trên ở nốt 2), lọc thấp 480 Hz Q 2,5 (dòng 283–287, 99–101). */
function ostinato(r) {
  const N = loopSamples(BPM.shrink);
  const eighth = N / 16 / SR;
  OSTINATO.forEach((n, s) => n && r.tone(s * eighth, { type: "sawtooth", freq: n === 2 ? ROOT * 2 : ROOT, attack: 0.006, decay: 0.16, peak: 0.07 }));
  r.filter("lowpass", 480, 2.5);
  return foldHall(r, N, 0.3);
}

// ---------------------------------------------------------------------------- tiếng dâng

/**
 * Tiếng dâng căng thẳng (Soundscape.tsx dòng 351–398): dây nghịch tai (quãng 2 thứ) qua dải thông quét lên, hoặc kim loại cọ
 * (bồi âm không hoà âm) qua lọc thấp; bao: 0,0001 → đỉnh theo hàm mũ trong 80% rồi tắt tuyến tính.
 */
function swell(kind, freqs, dur) {
  return (r) => {
    const n = Math.round(dur * SR);
    const x = new Float32Array(r.buf.length);
    const peak = kind === "strings" ? 0.05 : 0.035;
    if (kind === "strings") {
      for (const f of freqs) {
        const km = Math.floor(3000 / f);
        for (const det of [-6, 5]) {
          const fr = cents(f, det);
          for (let i = 0; i < n; i++) x[i] += saw((TAU * fr * i) / SR, km);
        }
      }
    } else {
      [1, 2.76, 5.4, 8.93].forEach((m, k) => {
        const fr = cents(freqs[0] * m, r.rng.range(-8, 8));
        for (let i = 0; i < n; i++) x[i] += (0.6 / (k + 1)) * Math.sin((TAU * fr * i) / SR);
      });
    }
    const rise = dur * 0.8;
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      x[i] *= t < rise ? 0.0001 * Math.pow(peak / 0.0001, t / rise) : peak * (1 - (t - rise) / (dur - rise));
    }
    const a = kind === "strings" ? 500 : 2500, b = kind === "strings" ? 1800 : 1500;
    biquadInPlace(x, kind === "strings" ? "bandpass" : "lowpass", a, 0.7, { freqAt: (i) => a * Math.pow(b / a, Math.min(1, i / SR / (dur * 0.85))) });
    r.buf = hall(x, 0.8);
    return r;
  };
}

// ---------------------------------------------------------------------------- stinger thắng / thua

/** Hợp âm kéo dài: răng cưa, vào chậm `atk` s, tắt mũ `rel` s, qua lọc thấp quét từ `c0` Hz tới `c1` Hz. */
function chordBed(r, freqs, { atk, rel, peak, c0, c1, span }) {
  const x = new Float32Array(r.buf.length);
  for (const f of freqs) {
    const km = Math.floor(3000 / f);
    for (const det of [-7, 6]) {
      const fr = cents(f, det);
      for (let i = 0; i < x.length; i++) {
        const t = i / SR;
        const e = (t < atk ? t / atk : Math.exp((-(t - atk) * 6.9) / rel)) * peak;
        if (e > 1e-5) x[i] += e * saw((TAU * fr * i) / SR, km);
      }
    }
  }
  biquadInPlace(x, "lowpass", c0, 0.8, { freqAt: (i) => c0 * Math.pow(c1 / c0, Math.min(1, i / SR / span)) });
  for (let i = 0; i < x.length; i++) r.buf[i] += x[i];
}

/** Thắng: taiko dồn hai nhịp, hợp âm Rê trưởng mở sáng dần, chuông ngân. */
function stingerWin(r) {
  drumHit(r, 0, 3, 1.3);
  drumHit(r, 0.5, 2, 0.9);
  drumHit(r, 0.75, 3, 1.2);
  chordBed(r, [146.83, 220, 293.66, 369.99, 440], { atk: 0.45, rel: 3.2, peak: 0.07, c0: 500, c1: 2600, span: 1.6 });
  r.ring(0.8, 587.33, [[1, 0.12], [2.76, 0.05, 0.6], [5.4, 0.03, 0.4]], 2.4, 1);
  r.ring(1.15, 880, [[1, 0.08], [2.76, 0.03, 0.6]], 2.2, 1);
  r.buf = hall(r.buf, 0.45);
  return r;
}

/** Thua: một taiko nặng rồi hai nhịp thưa dần, hợp âm Rê thứ có bậc II giáng (Mi giáng) tối đi, sin trầm sụt xuống. */
function stingerLose(r) {
  drumHit(r, 0, 3, 1.3);
  drumHit(r, 1.4, 3, 0.8);
  drumHit(r, 2.9, 2, 0.5);
  r.tone(0, { freq: 55, freqEnd: 36, attack: 0.02, decay: 4.2, peak: 0.45 });
  chordBed(r, [73.42, 110, 155.56, 233.08], { atk: 0.8, rel: 3.6, peak: 0.07, c0: 520, c1: 260, span: 4 });
  r.buf = hall(r.buf, 0.5);
  return r;
}

const SWELL_SEC = 7;

export const MUSIC_RECIPES = [
  // seamless: tệp đúng một chu kỳ (generate.mjs giữ nguyên độ dài, không mờ cuối, không chặn DC)
  { group: "music_drone_lobby", code: 1201, count: 1, dur: DRONE_SEC, seamless: true, render: drone(DRONES.lobby), desc: "Nhạc nền sảnh/chuẩn bị: trầm ngân Rê + pad hợp âm, lọc 185 Hz, vòng 22 s" },
  { group: "music_drone_fight", code: 1202, count: 1, dur: DRONE_SEC, seamless: true, render: drone(DRONES.fight), desc: "Nhạc nền giữa trận: trầm ngân Rê + pad tối, lọc 150 Hz, vòng 22 s" },
  { group: "music_drone_shrink", code: 1203, count: 1, dur: DRONE_SEC, seamless: true, render: drone(DRONES.shrink), desc: "Nhạc nền vùng co: trầm ngân sáng hơn (lọc 240 Hz, LFO sâu), vòng 22 s" },
  { group: "music_drums_lobby", code: 1204, count: 1, dur: loopSeconds(BPM.lobby) + HALL_TAIL, seamless: true, render: drums("lobby"), desc: "Trống sảnh chờ, 66 bpm, 2 ô nhịp (16 móc đơn), vòng 7,27 s" },
  { group: "music_drums_fight", code: 1205, count: 1, dur: loopSeconds(BPM.fight) + HALL_TAIL, seamless: true, render: drums("fight"), desc: "Trống giữa trận (nhịp tim thưa), 66 bpm, vòng 7,27 s" },
  { group: "music_drums_shrink", code: 1206, count: 1, dur: loopSeconds(BPM.shrink) + HALL_TAIL, seamless: true, render: drums("shrink"), desc: "Trống vùng co, 76 bpm, vòng 6,32 s (cùng độ dài với dây trầm)" },
  { group: "music_ost_shrink", code: 1207, count: 1, dur: loopSeconds(BPM.shrink) + HALL_TAIL, seamless: true, render: ostinato, desc: "Dây trầm staccato khi vùng co, 76 bpm, vòng 6,32 s" },
  // một lần phát
  { group: "music_swell", code: 1208, count: 3, dur: SWELL_SEC + HALL_TAIL, render: (r, rng, i) => [swell("strings", [440, 466.16], SWELL_SEC), swell("strings", [293.66, 311.13, 440], SWELL_SEC), swell("metal", [rng.range(170, 250)], SWELL_SEC + 1)][i](r), desc: "Tiếng dâng căng thẳng: dây nghịch tai (2 biến thể) và kim loại cọ" },
  { group: "music_stinger_win", code: 1209, count: 1, dur: 6.5, render: stingerWin, desc: "Stinger thắng trận (~5 s)" },
  { group: "music_stinger_lose", code: 1210, count: 1, dur: 7, render: stingerLose, desc: "Stinger thua trận (~6 s)" },
].map((r) => ({ ...r, id: ID(r.code), need: "B-AUD-14, A10" }));
