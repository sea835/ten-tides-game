// Công thức tiếng phương tiện (B-AUD-4, B-AUD-5): vòng lặp động cơ tách idle / rev, xích xe tăng, cánh quạt trực thăng,
// va chạm, khoá nòng pháo. CC0, tự tổng hợp. Chạy bằng scripts/audio/generate-vehicles.mjs, ra apps/unity/Assets/Audio/Sfx (tên tệp <nhóm>_<id>_<n>.wav).
//
// Vòng lặp: mọi tần số hài âm được ép về SỐ NGUYÊN chu kỳ trong độ dài vòng nên đầu nối đuôi liền mạch (không cần crossfade);
// tiếng ồn được lọc "vòng" (lọc trên bản ba lần nối rồi lấy đoạn giữa). Cao độ động cơ ở Unity đổi bằng tốc độ phát
// (AudioSource.pitch), idle ghi ở "vòng tua 0", rev ở "vòng tua 1"; code trộn hai lớp theo vòng tua.
// TS (gốc tham chiếu): sound/motors.ts dòng 18–110, sound/guns.ts dòng 1920–2000 (tankEngine), sound/air.ts dòng 23–100.
import { biquadInPlace, makeRng, Render, SR } from "./dsp.mjs";

const ID = (code) => 900000000 + code;
const TAU = Math.PI * 2;
const clamp = (x, lo, hi) => Math.min(hi, Math.max(lo, x));

// ---------------------------------------------------------------------------- khối dựng vòng lặp

/** Số mẫu của `sec` giây. */
const N = (sec) => Math.round(sec * SR);

/** Ép tần số về số nguyên chu kỳ trong `sec` (bội của `mult` chu kỳ để điều biên con khớp). */
function snap(f, sec, mult = 1) {
  const cycles = Math.max(mult, Math.round((f * sec) / mult) * mult);
  return cycles / sec;
}

/** Tổng hài âm của f0 (đã ép), biên độ amp(h), pha ngẫu nhiên theo rng. */
function harmonics(n, f0, count, amp, rng) {
  const x = new Float32Array(n);
  for (let h = 1; h <= count; h++) {
    const a = amp(h);
    if (a < 1e-4 || f0 * h > SR * 0.45) continue;
    const w = (TAU * f0 * h) / SR;
    const ph = rng() * TAU;
    for (let i = 0; i < n; i++) x[i] += a * Math.sin(w * i + ph);
  }
  return x;
}

/** Điều biên có chu kỳ: 1 + depth·Σ sin(j·f0/sub·t), mô phỏng từng xi-lanh nổ không đều nhau. */
function lope(x, f0, sub, depth, rng) {
  const n = x.length;
  for (let j = 1; j < sub; j++) {
    const w = (TAU * f0 * j) / sub / SR;
    const ph = rng() * TAU;
    const a = depth * (rng() * 0.5 + 0.5) / Math.sqrt(j);
    for (let i = 0; i < n; i++) x[i] *= 1 + a * Math.sin(w * i + ph);
  }
  return x;
}

/** Lọc biquad "vòng": lọc bản ba lần nối rồi lấy đoạn giữa nên đầu và đuôi khớp nhau. */
function circular(x, type, f, q = 1) {
  const n = x.length;
  const t = new Float32Array(n * 3);
  t.set(x, 0);
  t.set(x, n);
  t.set(x, 2 * n);
  biquadInPlace(t, type, f, q);
  return t.slice(n, 2 * n);
}

/** Tiếng ồn trắng/nâu có chu kỳ (lọc vòng). */
function loopNoise(n, rng, { brown = false, type, f, q = 1 }) {
  const x = new Float32Array(n);
  let last = 0;
  for (let i = 0; i < n; i++) {
    const w = rng() * 2 - 1;
    if (brown) {
      last = (last + 0.02 * w) / 1.02;
      x[i] = last * 3.5;
    } else x[i] = w;
  }
  if (brown) {
    // Làm khớp đầu/đuôi của tiếng ồn nâu: trừ đường thẳng nối hai đầu.
    const d = x[n - 1] - x[0];
    for (let i = 0; i < n; i++) x[i] -= (d * i) / n;
  }
  return type ? circular(x, type, f, q) : x;
}

/** Xung nhịp nổ máy: (0,5 + 0,5·cos)^p có đúng `f0` chu kỳ/s (f0 đã ép). */
function pulse(n, f0, p, phase = 0) {
  const x = new Float32Array(n);
  const w = (TAU * f0) / SR;
  for (let i = 0; i < n; i++) x[i] = Math.pow(0.5 + 0.5 * Math.cos(w * i + phase), p);
  return x;
}

function addScaled(dst, src, g) {
  for (let i = 0; i < dst.length; i++) dst[i] += src[i] * g;
  return dst;
}

function mulInPlace(a, b) {
  for (let i = 0; i < a.length; i++) a[i] *= b[i];
  return a;
}

/** Bão hoà mềm tanh giữ đỉnh. */
function softClip(x, drive) {
  let max = 0;
  for (const v of x) max = Math.max(max, Math.abs(v));
  if (max <= 0) return x;
  const k = drive / max;
  const norm = max / Math.tanh(drive);
  for (let i = 0; i < x.length; i++) x[i] = Math.tanh(x[i] * k) * norm;
  return x;
}

/** Ghi một nốt ngắn vào vòng (quấn vòng ở cuối) để tiếng đập/clank không bị cắt ở đầu nối. */
function stamp(x, at, fn, len) {
  const n = x.length;
  const s = Math.round(at * SR);
  for (let i = 0; i < len; i++) x[(s + i) % n] += fn(i / SR);
}

// ---------------------------------------------------------------------------- động cơ

/**
 * Động cơ nổ: hài âm nhịp nổ + tiếng xả (ồn × xung) + rền thân.
 * p: sec, f0 nhịp nổ (Hz), sub số xi-lanh trong một chu kỳ lệch, count/slope phổ, lp lọc thấp, chuff = [ồn lọc, mức, mũ xung].
 */
function engine(rng, p) {
  const n = N(p.sec);
  const f0 = snap(p.f0, p.sec, p.sub ?? 1);
  let x = harmonics(n, f0, p.count, (h) => Math.pow(h, -p.slope) * (p.formant ? p.formant(h * f0) : 1), rng);
  if (p.sub > 1) lope(x, f0, p.sub, p.lope ?? 0.25, rng);
  let peak = 1e-9;
  for (let i = 0; i < n; i++) peak = Math.max(peak, Math.abs(x[i]));
  for (let i = 0; i < n; i++) x[i] /= peak;
  const chuff = loopNoise(n, rng, p.chuff.noise);
  mulInPlace(chuff, pulse(n, f0, p.chuff.pow, rng() * TAU));
  addScaled(x, chuff, p.chuff.gain);
  if (p.rumble) addScaled(x, loopNoise(n, rng, { brown: true, type: "lowpass", f: p.rumble[0] }), p.rumble[1]);
  if (p.whine) {
    const wf = snap(p.whine[0], p.sec);
    const w = harmonics(n, wf, 3, (h) => 1 / (h * h), rng);
    addScaled(x, w, p.whine[1]);
  }
  if (p.hiss) addScaled(x, loopNoise(n, rng, { type: "bandpass", f: p.hiss[0], q: p.hiss[2] ?? 0.7 }), p.hiss[1]);
  x = circular(x, "lowpass", p.lp, 0.7);
  if (p.hp) x = circular(x, "highpass", p.hp, 0.7);
  return softClip(x, p.drive ?? 1.6);
}

const formant = (centers) => (f) => centers.reduce((s, [c, w, g]) => s + g * Math.exp(-Math.pow((f - c) / w, 2)), 1);

const TANK_IDLE = (rng) =>
  engine(rng, {
    sec: 2.0, f0: 22, sub: 2, lope: 0.3, count: 28, slope: 0.85,
    formant: formant([[110, 50, 1.8], [240, 90, 1.5], [430, 130, 1.1]]),
    chuff: { noise: { brown: true, type: "lowpass", f: 380 }, gain: 0.9, pow: 2.2 },
    rumble: [90, 0.35], hp: 40, lp: 800, drive: 1.6,
  });

const TANK_REV = (rng) =>
  engine(rng, {
    sec: 2.0, f0: 47, sub: 2, lope: 0.18, count: 34, slope: 0.9,
    formant: formant([[140, 70, 1], [420, 140, 0.7]]),
    chuff: { noise: { type: "bandpass", f: 420, q: 0.6 }, gain: 0.7, pow: 1.5 },
    rumble: [120, 0.3], whine: [1180, 0.06], hiss: [1600, 0.05, 0.6], lp: 1500, drive: 1.7,
  });

const JEEP_IDLE = (rng) =>
  engine(rng, {
    sec: 1.5, f0: 26.7, sub: 4, lope: 0.3, count: 40, slope: 0.8,
    formant: formant([[180, 90, 1], [420, 150, 0.7]]),
    chuff: { noise: { type: "bandpass", f: 900, q: 0.8 }, gain: 0.3, pow: 3 },
    rumble: [140, 0.15], hp: 45, lp: 2400, drive: 1.6,
  });

const JEEP_REV = (rng) =>
  engine(rng, {
    sec: 1.5, f0: 96, sub: 4, lope: 0.12, count: 30, slope: 0.7,
    formant: formant([[300, 120, 1], [900, 260, 0.8]]),
    chuff: { noise: { type: "bandpass", f: 1500, q: 0.7 }, gain: 0.4, pow: 2 },
    whine: [2100, 0.03], hiss: [2600, 0.12, 0.5], lp: 4500, drive: 1.5,
  });

/** Máy đuôi tôm: nổ lục bục không đều, nước sủi bọt. */
const BOAT_IDLE = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const x = engine(rng, {
    sec, f0: 17, sub: 2, lope: 0.45, count: 22, slope: 0.85,
    formant: formant([[120, 60, 1.4], [280, 100, 1.1]]),
    chuff: { noise: { type: "bandpass", f: 500, q: 0.9 }, gain: 0.6, pow: 2 },
    rumble: [110, 0.15], hp: 38, lp: 1700, drive: 1.6,
  });
  // Bọt nước lục bục: điều biên ngẫu nhiên chậm có chu kỳ.
  const water = loopNoise(n, rng, { type: "bandpass", f: 600, q: 1.1 });
  const am = new Float32Array(n).fill(0.45);
  for (let j = 1; j <= 7; j++) {
    const w = (TAU * j) / sec / SR;
    const ph = rng() * TAU;
    for (let i = 0; i < n; i++) am[i] += (0.35 / Math.sqrt(j)) * Math.sin(w * i + ph);
  }
  for (let i = 0; i < n; i++) am[i] = Math.max(0, am[i]);
  mulInPlace(water, am);
  return addScaled(x, water, 0.35);
};

const BOAT_REV = (rng) => {
  const sec = 1.5;
  const n = N(sec);
  const x = engine(rng, {
    sec, f0: 66, sub: 3, lope: 0.15, count: 36, slope: 0.6,
    formant: formant([[220, 100, 1], [1100, 300, 0.8]]),
    chuff: { noise: { type: "bandpass", f: 1000, q: 0.8 }, gain: 0.5, pow: 1.6 },
    whine: [1500, 0.04], lp: 5000, drive: 1.5,
  });
  // Nước rẽ, bắn tung toé.
  const spray = loopNoise(n, rng, { type: "bandpass", f: 2400, q: 0.5 });
  const am = new Float32Array(n).fill(0.7);
  for (let j = 1; j <= 11; j++) {
    const w = (TAU * j) / sec / SR;
    const ph = rng() * TAU;
    for (let i = 0; i < n; i++) am[i] += (0.2 / Math.sqrt(j)) * Math.sin(w * i + ph);
  }
  mulInPlace(spray, am);
  return addScaled(x, spray, 0.5);
};

/** Cánh quạt trực thăng: nhịp "phạch" 11 Hz (như LFO 11 Hz của bản web ở spin đầy), có tiếng cánh đuôi. */
const HELI_BLADE = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const rate = snap(11, sec);
  const x = new Float32Array(n);
  const slaps = Math.round(rate * sec);
  for (let k = 0; k < slaps; k++) {
    const t = k / rate;
    const a = 0.85 + rng() * 0.3;
    const wind = rng() * 0.2;
    // Cú đập trầm: sin 62→38 Hz + ồn nâu thấp + cú "chát" ngắn của đầu cánh.
    stamp(x, t, (u) => (u < 0.13 ? a * Math.sin(TAU * (62 * u - 92.3 * u * u)) * Math.exp(-u / 0.045) : 0), N(0.14));
    stamp(x, t, (u) => (u < 0.1 ? a * 0.55 * (rng() * 2 - 1) * Math.exp(-u / 0.012) : 0), N(0.1));
    stamp(x, t + 0.012, (u) => (u < 0.2 ? (0.35 + wind) * a * (rng() * 2 - 1) * Math.exp(-u / 0.05) : 0), N(0.2));
  }
  let y = circular(x, "lowpass", 900, 0.8);
  // Rền liên tục của khối khí bị cánh khuấy, nhấp nhô theo nhịp cánh.
  const whoosh = loopNoise(n, rng, { brown: true, type: "lowpass", f: 200 });
  mulInPlace(whoosh, pulse(n, rate, 1, 0));
  addScaled(y, whoosh, 0.5);
  // Cánh đuôi: nhịp 4× nhanh hơn, dải 1,6–2 kHz, nhỏ.
  const tail = loopNoise(n, rng, { type: "bandpass", f: 1800, q: 1.2 });
  mulInPlace(tail, pulse(n, snap(rate * 4, sec), 2, 0));
  addScaled(y, tail, 0.1);
  return softClip(y, 1.4);
};

/** Tua-bin rít (lớp cao của trực thăng): hài âm ~820 Hz có rung nhẹ + hơi xả. */
const HELI_TURBINE = (rng) => {
  const sec = 1.5;
  const n = N(sec);
  const f = snap(820, sec);
  const x = harmonics(n, f, 4, (h) => 1 / (h * h * 0.9), rng);
  // Rung tần số rất nhẹ: điều biên chậm.
  lope(x, 4 / sec, 5, 0.2, rng);
  addScaled(x, loopNoise(n, rng, { type: "bandpass", f: 3200, q: 0.8 }), 0.18);
  addScaled(x, loopNoise(n, rng, { brown: true, type: "lowpass", f: 220 }), 0.1);
  return circular(x, "highpass", 180, 0.7);
};

/** Xích xe tăng: lách cạch đều (16 mắt/s) + tiếng lăn; rate phát ∝ tốc độ xe. */
const TRACK_LOOP = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const rate = snap(16, sec);
  const links = Math.round(rate * sec);
  const x = new Float32Array(n);
  for (let k = 0; k < links; k++) {
    const t = (k / rate) + (rng() - 0.5) * 0.004;
    const g = 0.5 + rng() * 0.5;
    const tone = 300 + rng() * 240;
    stamp(x, t, (u) => (u < 0.06 ? g * (rng() * 2 - 1) * Math.exp(-u / 0.012) : 0), N(0.06));
    stamp(x, t, (u) => (u < 0.08 ? g * 0.35 * Math.sin(TAU * tone * u) * Math.exp(-u / 0.02) : 0), N(0.08));
    if (k % 7 === 3) stamp(x, t + 0.004, (u) => (u < 0.2 ? 0.12 * Math.sin(TAU * (2100 + rng() * 200) * u) * Math.exp(-u / 0.08) : 0), N(0.2));
  }
  let y = circular(x, "bandpass", 1100, 0.5);
  addScaled(y, loopNoise(n, rng, { brown: true, type: "lowpass", f: 170 }), 0.35);
  addScaled(y, loopNoise(n, rng, { type: "bandpass", f: 420, q: 0.6 }), 0.1);
  return softClip(y, 1.5);
};


// ---------------------------------------------------------------------------- lớp giữa (idle → MID → rev) và lớp phụ

// Lớp giữa: nhịp nổ nằm GIỮA idle và rev (trung bình nhân), để ba lớp trượt cao độ theo cùng một tần số nổ ảo mà không lộ đường nối.
const TANK_MID = (rng) =>
  engine(rng, {
    sec: 2.0, f0: 34, sub: 2, lope: 0.22, count: 32, slope: 1.0,
    formant: formant([[110, 60, 1.1], [320, 110, 0.8], [700, 200, 0.4]]),
    chuff: { noise: { type: "bandpass", f: 340, q: 0.7 }, gain: 0.8, pow: 1.8 },
    rumble: [100, 0.4], hiss: [1200, 0.04, 0.6], lp: 1150, drive: 1.7,
  });

const JEEP_MID = (rng) =>
  engine(rng, {
    sec: 1.5, f0: 50, sub: 4, lope: 0.2, count: 34, slope: 0.75,
    formant: formant([[240, 100, 1], [650, 200, 0.8]]),
    chuff: { noise: { type: "bandpass", f: 1200, q: 0.8 }, gain: 0.35, pow: 2.5 },
    lp: 3200, drive: 1.55,
  });

const BOAT_MID = (rng) =>
  engine(rng, {
    sec: 2.0, f0: 34, sub: 2, lope: 0.3, count: 28, slope: 0.8,
    formant: formant([[170, 80, 1], [700, 220, 0.7]]),
    chuff: { noise: { type: "bandpass", f: 800, q: 0.9 }, gain: 0.5, pow: 1.8 },
    rumble: [110, 0.15], lp: 3400, drive: 1.6,
  });

/** Điều biên chậm có chu kỳ nguyên trong vòng: 1 + Σ depth/√j · sin(j·base·t). */
function slowAm(n, sec, base, parts, depth, rng) {
  const am = new Float32Array(n).fill(1);
  for (let j = 1; j <= parts; j++) {
    const w = (TAU * j * base) / sec / SR;
    const ph = rng() * TAU;
    for (let i = 0; i < n; i++) am[i] += (depth / Math.sqrt(j)) * Math.sin(w * i + ph);
  }
  for (let i = 0; i < n; i++) am[i] = Math.max(0.05, am[i]);
  return am;
}

/** Xích rít kim loại khi xe tăng quay tại chỗ: tiếng rít 1,5–2 kHz rung + cào thép (chỉ nghe khi Turn > 0). */
const TRACK_SQUEAL = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const x = harmonics(n, snap(1580, sec), 3, (h) => 0.5 / (h * h), rng);
  lope(x, 4, 4, 0.5, rng);
  addScaled(x, loopNoise(n, rng, { type: "bandpass", f: 2300, q: 3 }), 0.5);
  const grind = loopNoise(n, rng, { brown: true, type: "lowpass", f: 320 });
  mulInPlace(grind, slowAm(n, sec, 3, 5, 0.5, rng));
  addScaled(x, grind, 0.6);
  return softClip(circular(x, "highpass", 500, 0.7), 1.4);
};

/** Tiếng lốp / sỏi / gió lướt khi jeep chạy (nghe rõ ở tốc độ cao, thay cho "lạch cạch" thân xe). */
const JEEP_ROAD = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const x = loopNoise(n, rng, { type: "bandpass", f: 420, q: 0.6 });
  addScaled(x, loopNoise(n, rng, { type: "bandpass", f: 1300, q: 0.5 }), 0.5);
  addScaled(x, loopNoise(n, rng, { brown: true, type: "lowpass", f: 160 }), 0.7);
  mulInPlace(x, slowAm(n, sec, 5, 6, 0.3, rng));
  // Lạch cạch thân xe: vài cú gõ thưa.
  for (let k = 0; k < 9; k++) stamp(x, rng() * sec, (u) => (u < 0.05 ? 0.35 * (rng() * 2 - 1) * Math.exp(-u / 0.012) : 0), N(0.05));
  return softClip(x, 1.3);
};

/** Nước vỗ thân thuyền: vỗ nhịp đều dày theo tốc độ + bọt rẽ nước. */
const BOAT_WASH = (rng) => {
  const sec = 2.0;
  const n = N(sec);
  const x = loopNoise(n, rng, { type: "bandpass", f: 650, q: 0.9 });
  mulInPlace(x, slowAm(n, sec, 6, 9, 0.55, rng));
  const slap = new Float32Array(n);
  const rate = snap(5, sec);
  for (let k = 0; k < Math.round(rate * sec); k++) {
    const g = 0.6 + rng() * 0.4;
    stamp(slap, k / rate + (rng() - 0.5) * 0.03, (u) => (u < 0.16 ? g * Math.sin(TAU * (110 - 120 * u) * u) * Math.exp(-u / 0.05) : 0), N(0.16));
  }
  addScaled(x, circular(slap, "lowpass", 600, 0.7), 0.9);
  addScaled(x, loopNoise(n, rng, { type: "bandpass", f: 2200, q: 0.5 }), 0.25);
  return softClip(x, 1.3);
};

/** Nhả ga: "ục" trầm + vài tiếng nổ lép bép (xe tăng / jeep). */
function enginePop(r, rng) {
  const p = rng.range(0.9, 1.1);
  r.tone(0, { freq: 95 * p, freqEnd: 42, decay: 0.16, peak: 0.9, attack: 0.002 });
  r.noise(0, { type: "lowpass", freq: 1400, freqEnd: 300, q: 0.7, decay: 0.12, peak: 0.8, attack: 0.002 });
  for (let k = 0; k < 4; k++) r.clack(0.06 + k * rng.range(0.03, 0.07), rng.range(700, 1800), rng.range(0.15, 0.4));
  return r;
}

// ---------------------------------------------------------------------------- tiếng ngắn (Render)

/** Va chạm nhẹ (jeep/thuyền đâm tường): kim loại ngân + cú đập. */
function crashLight(r, rng) {
  const p = rng.range(0.9, 1.1);
  r.noise(0, { type: "bandpass", freq: 1600 * p, q: 1.2, decay: 0.12, peak: 0.8, attack: 0.001 });
  r.tone(0, { freq: 130 * p, freqEnd: 55, decay: 0.18, peak: 0.9, attack: 0.002 });
  r.ring(0.002, 420 * p, [[1, 0.5], [1.62, 0.35, 0.8], [2.71, 0.2, 0.6]], 0.5, 1);
  for (let k = 0; k < 4; k++) r.clack(0.08 + k * rng.range(0.04, 0.09), rng.range(1800, 3600), rng.range(0.1, 0.25));
  return r;
}

/** Va chạm nặng (xe tăng, tàu): sub-bass, kim loại xé, mảnh vụn rơi. */
function crashHeavy(r, rng) {
  const p = rng.range(0.9, 1.1);
  r.tone(0, { freq: 70 * p, freqEnd: 28, decay: 0.7, peak: 1.2, attack: 0.003 });
  r.noise(0, { type: "lowpass", freq: 3000, freqEnd: 400, q: 0.7, decay: 0.55, peak: 1, attack: 0.002 });
  r.ring(0.004, 190 * p, [[1, 0.55], [1.58, 0.4, 0.9], [2.4, 0.25, 0.7], [3.9, 0.12, 0.5]], 1.0, 1);
  for (let k = 0; k < 6; k++) r.noise(0.05 + k * rng.range(0.03, 0.1), { type: "bandpass", freq: rng.range(900, 2600), q: 3, decay: 0.07, peak: rng.range(0.25, 0.5), attack: 0.001 });
  for (let k = 0; k < 7; k++) r.clack(0.25 + k * rng.range(0.05, 0.14), rng.range(1500, 4200), rng.range(0.06, 0.2));
  return r;
}

/** Khoá nòng pháo đóng sau khi nạp (TS: sound/guns.ts dòng 1900–1908 playCannonReady, thêm cú đập nặng). */
function breech(r, rng) {
  const p = rng.range(0.95, 1.05);
  r.noise(0, { type: "bandpass", freq: 2200 * p, q: 6, decay: 0.03, peak: 0.6, attack: 0.001 });
  r.tone(0.01, { type: "triangle", freq: 340 * p, freqEnd: 260 * p, decay: 0.12, peak: 0.3 });
  r.tone(0.005, { freq: 150 * p, freqEnd: 90, decay: 0.12, peak: 0.55, attack: 0.002 });
  r.ring(0.012, 900 * p, [[1, 0.2], [2.3, 0.1, 0.6]], 0.2, 1);
  return r;
}

// ---------------------------------------------------------------------------- bảng công thức

/** loop: true → độ dài đúng bằng `sec` của hàm dựng (không crossfade). */
export const VEHICLE_RECIPES = [
  { group: "eng_tank_idle", code: 2101, count: 1, loop: true, build: TANK_IDLE, need: "B-AUD-4", desc: "Xe tăng nổ máy không tải: diesel rền, xả chuff 22 Hz (vòng 2 s)" },
  { group: "eng_tank_rev", code: 2102, count: 1, loop: true, build: TANK_REV, need: "B-AUD-4", desc: "Xe tăng ga lớn: nhịp nổ 47 Hz, tua-bin rít (vòng 2 s)" },
  { group: "eng_track", code: 2103, count: 1, loop: true, build: TRACK_LOOP, need: "B-AUD-4", desc: "Xích xe tăng lách cạch 16 mắt/s (vòng 2 s); rate phát ∝ tốc độ" },
  { group: "eng_jeep_idle", code: 2104, count: 1, loop: true, build: JEEP_IDLE, need: "B-AUD-4", desc: "Jeep không tải: 4 xi-lanh ~800 vòng/phút (vòng 1,5 s)" },
  { group: "eng_jeep_rev", code: 2105, count: 1, loop: true, build: JEEP_REV, need: "B-AUD-4", desc: "Jeep rồ ga: ~2900 vòng/phút, rít nạp (vòng 1,5 s)" },
  { group: "eng_boat_idle", code: 2106, count: 1, loop: true, build: BOAT_IDLE, need: "B-AUD-4", desc: "Máy đuôi tôm không tải: lục bục, bọt nước (vòng 2 s)" },
  { group: "eng_boat_rev", code: 2107, count: 1, loop: true, build: BOAT_REV, need: "B-AUD-4", desc: "Máy đuôi tôm lướt nhanh: rít cao, nước rẽ (vòng 1,5 s)" },
  { group: "eng_heli_blade", code: 2108, count: 1, loop: true, build: HELI_BLADE, need: "B-AUD-4", desc: "Cánh quạt trực thăng: nhịp phạch 11 Hz + cánh đuôi (vòng 2 s)" },
  { group: "eng_heli_turbine", code: 2109, count: 1, loop: true, build: HELI_TURBINE, need: "B-AUD-4", desc: "Tua-bin rít trực thăng ~820 Hz (vòng 1,5 s)" },
  { group: "eng_tank_mid", code: 2121, count: 1, loop: true, build: TANK_MID, need: "W23-VAUDIO", desc: "Xe tăng vòng tua trung: nhịp nổ 34 Hz (vòng 2 s), lớp giữa idle–rev" },
  { group: "eng_jeep_mid", code: 2122, count: 1, loop: true, build: JEEP_MID, need: "W23-VAUDIO", desc: "Jeep vòng tua trung: ~50 Hz nhịp nổ (vòng 1,5 s), lớp giữa idle–rev" },
  { group: "eng_boat_mid", code: 2123, count: 1, loop: true, build: BOAT_MID, need: "W23-VAUDIO", desc: "Máy đuôi tôm vòng tua trung: 34 Hz (vòng 2 s), lớp giữa idle–rev" },
  { group: "eng_track_squeal", code: 2124, count: 1, loop: true, build: TRACK_SQUEAL, need: "W23-VAUDIO", desc: "Xích rít kim loại khi xe tăng quay tại chỗ (vòng 2 s)" },
  { group: "eng_jeep_road", code: 2125, count: 1, loop: true, build: JEEP_ROAD, need: "W23-VAUDIO", desc: "Lốp/sỏi/gió lướt + lạch cạch thân xe jeep (vòng 2 s); mức ∝ tốc độ" },
  { group: "eng_boat_wash", code: 2126, count: 1, loop: true, build: BOAT_WASH, need: "W23-VAUDIO", desc: "Nước vỗ thân thuyền + bọt rẽ nước (vòng 2 s); mức ∝ tốc độ" },
  { group: "eng_pop", code: 2127, count: 3, dur: 0.45, render: enginePop, need: "W23-VAUDIO", desc: "Nhả ga: ục trầm + lép bép (xe tăng/jeep)" },
  { group: "veh_crash_light", code: 2111, count: 3, dur: 0.9, render: crashLight, need: "B-AUD-4 (B-VEH-5)", desc: "Xe nhẹ/thuyền đâm vật cứng" },
  { group: "veh_crash_heavy", code: 2112, count: 3, dur: 1.9, render: crashHeavy, need: "B-AUD-4 (B-VEH-5)", desc: "Xe tăng/tàu đâm vật cứng" },
  { group: "veh_cannon_breech", code: 2113, count: 2, dur: 0.5, render: breech, need: "B-AUD-5", desc: "Khoá nòng pháo xe tăng đóng sau khi nạp" },
].map((r) => ({ ...r, id: ID(r.code) }));

/** Nhóm do generate-vehicles.mjs sở hữu (generate.mjs giữ nguyên mục index của các nhóm này). */
export const VEHICLE_GROUPS = new Set(VEHICLE_RECIPES.map((r) => r.group));

/** Dựng một biến thể: trả về Float32Array. */
export function renderVehicle(R, rng, i, seed) {
  void seed;
  if (R.build) return R.build(rng, i, R.count);
  const r = new Render(R.dur, rng);
  R.render(r, rng, i, R.count);
  return r.buf;
}

export { makeRng, clamp };
