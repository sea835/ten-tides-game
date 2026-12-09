// Khối dựng tiếng chạy offline (không cần trình duyệt), mô phỏng các khối Web Audio mà bản web dùng:
// tone() và noiseBurst() (apps/client/src/game/sound/engine.ts dòng 316–370), clack/slide (sound/guns.ts dòng 965–975).
// Mọi ngẫu nhiên đi qua PRNG có seed nên chạy lại ra cùng mẫu số.

export const SR = 48000;

/** PRNG mulberry32: cùng seed → cùng chuỗi số. */
export function makeRng(seed) {
  let a = seed >>> 0;
  const next = () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  next.range = (lo, hi) => lo + (hi - lo) * next();
  next.int = (lo, hi) => lo + Math.floor(next() * (hi - lo + 1));
  next.pick = (list) => list[Math.floor(next() * list.length)];
  return next;
}

/** Băm chuỗi FNV-1a 32 bit (cùng kiểu `hash` ở sound/guns.ts dòng 784–789). */
export function fnv(s) {
  let h = 2166136261;
  for (let i = 0; i < s.length; i++) h = Math.imul(h ^ s.charCodeAt(i), 16777619);
  return h >>> 0;
}

export const dbToLin = (db) => Math.pow(10, db / 20);

// ---------------------------------------------------------------------------- bộ lọc biquad (công thức của Web Audio)

/**
 * Hệ số biquad theo đặc tả Web Audio (RBJ cookbook). Lowpass/highpass hiểu Q theo dB như Web Audio,
 * bandpass hiểu Q tuyến tính. `gainDb` cho shelf/peaking.
 */
export function biquadCoefs(type, f, q, sr = SR, gainDb = 0) {
  const fc = Math.min(Math.max(f, 10), sr * 0.49);
  const w = (2 * Math.PI * fc) / sr;
  const cw = Math.cos(w);
  const sw = Math.sin(w);
  let b0, b1, b2, a0, a1, a2;
  if (type === "lowpass" || type === "highpass") {
    const alpha = sw / (2 * Math.pow(10, q / 20));
    if (type === "lowpass") {
      b0 = (1 - cw) / 2; b1 = 1 - cw; b2 = (1 - cw) / 2;
    } else {
      b0 = (1 + cw) / 2; b1 = -(1 + cw); b2 = (1 + cw) / 2;
    }
    a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha;
  } else if (type === "bandpass") {
    const alpha = sw / (2 * Math.max(q, 1e-4));
    b0 = alpha; b1 = 0; b2 = -alpha;
    a0 = 1 + alpha; a1 = -2 * cw; a2 = 1 - alpha;
  } else if (type === "peaking") {
    const A = Math.pow(10, gainDb / 40);
    const alpha = sw / (2 * Math.max(q, 1e-4));
    b0 = 1 + alpha * A; b1 = -2 * cw; b2 = 1 - alpha * A;
    a0 = 1 + alpha / A; a1 = -2 * cw; a2 = 1 - alpha / A;
  } else if (type === "lowshelf" || type === "highshelf") {
    const A = Math.pow(10, gainDb / 40);
    const alpha = (sw / 2) * Math.sqrt(2); // độ dốc S = 1
    const k = 2 * Math.sqrt(A) * alpha;
    if (type === "lowshelf") {
      b0 = A * (A + 1 - (A - 1) * cw + k); b1 = 2 * A * (A - 1 - (A + 1) * cw); b2 = A * (A + 1 - (A - 1) * cw - k);
      a0 = A + 1 + (A - 1) * cw + k; a1 = -2 * (A - 1 + (A + 1) * cw); a2 = A + 1 + (A - 1) * cw - k;
    } else {
      b0 = A * (A + 1 + (A - 1) * cw + k); b1 = -2 * A * (A - 1 + (A + 1) * cw); b2 = A * (A + 1 + (A - 1) * cw - k);
      a0 = A + 1 - (A - 1) * cw + k; a1 = 2 * (A - 1 - (A + 1) * cw); a2 = A + 1 - (A - 1) * cw - k;
    }
  } else throw new Error(`Loại lọc không hỗ trợ: ${type}`);
  return [b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0];
}

/** Lọc cả mảng tại chỗ; `freqAt(i)` (tuỳ chọn) cho tần số trượt, cập nhật hệ số mỗi 16 mẫu. */
export function biquadInPlace(x, type, f, q = 1, { gainDb = 0, freqAt = null, sr = SR } = {}) {
  let c = biquadCoefs(type, f, q, sr, gainDb);
  let x1 = 0, x2 = 0, y1 = 0, y2 = 0;
  for (let i = 0; i < x.length; i++) {
    if (freqAt && (i & 15) === 0) c = biquadCoefs(type, freqAt(i), q, sr, gainDb);
    const xi = x[i];
    const y = c[0] * xi + c[1] * x1 + c[2] * x2 - c[3] * y1 - c[4] * y2;
    x2 = x1; x1 = xi; y2 = y1; y1 = y;
    x[i] = y;
  }
  return x;
}

/** Hệ số bộ lọc một cực (cùng `pole` ở sound/guns.ts dòng 409). */
export const pole = (f, sr = SR) => 1 - Math.exp((-2 * Math.PI * f) / sr);

// ---------------------------------------------------------------------------- dao động có giới hạn dải

/** Mẫu dạng sóng có giới hạn dải (cộng sin tới gần Nyquist) như bảng sóng của Web Audio. */
function waveSample(type, phase, f, sr) {
  if (type === "sine") return Math.sin(phase);
  const maxK = Math.max(1, Math.floor((sr * 0.45) / Math.max(f, 1)));
  let s = 0;
  if (type === "square") {
    for (let k = 1; k <= maxK; k += 2) s += Math.sin(k * phase) / k;
    return s * (4 / Math.PI);
  }
  if (type === "sawtooth") {
    for (let k = 1; k <= maxK; k++) s += ((k & 1) ? 1 : -1) * Math.sin(k * phase) / k;
    return s * (2 / Math.PI);
  }
  if (type === "triangle") {
    for (let k = 1, sign = 1; k <= maxK; k += 2, sign = -sign) s += (sign * Math.sin(k * phase)) / (k * k);
    return s * (8 / (Math.PI * Math.PI));
  }
  throw new Error(`Dạng sóng không hỗ trợ: ${type}`);
}

// ---------------------------------------------------------------------------- bộ dựng

/**
 * Một buffer mono đang dựng. Thời gian tính bằng giây. Các hàm tone/noise giữ đúng đường bao của Web Audio:
 * 0,0001 → đỉnh theo hàm mũ trong `attack`, rồi → 0,0001 theo hàm mũ trong `decay`.
 */
export class Render {
  constructor(seconds, rng, sr = SR) {
    this.sr = sr;
    this.rng = rng;
    this.buf = new Float32Array(Math.max(1, Math.ceil(seconds * sr)));
    // Hai đoạn tiếng ồn 5 s dùng chung (như audio.white / audio.brown ở engine.ts dòng 116–129).
    const n = sr * 5;
    this.white = new Float32Array(n);
    this.brown = new Float32Array(n);
    let last = 0;
    for (let i = 0; i < n; i++) {
      const w = rng() * 2 - 1;
      this.white[i] = w;
      last = (last + 0.02 * w) / 1.02;
      this.brown[i] = last * 3.5;
    }
  }

  get seconds() {
    return this.buf.length / this.sr;
  }

  /** Buffer con cùng độ dài, cùng PRNG (để lọc riêng rồi trộn vào). */
  branch() {
    const r = Object.create(Render.prototype);
    r.sr = this.sr; r.rng = this.rng; r.white = this.white; r.brown = this.brown;
    r.buf = new Float32Array(this.buf.length);
    return r;
  }

  mix(other, gain = 1, offset = 0) {
    const o = Math.round(offset * this.sr);
    const src = other.buf ?? other;
    for (let i = 0; i < src.length && i + o < this.buf.length; i++) if (i + o >= 0) this.buf[i + o] += src[i] * gain;
    return this;
  }

  /** Đường bao kiểu Web Audio tại thời điểm `u` (giây, tính từ lúc bắt đầu nốt). */
  static env(u, attack, peak, decay) {
    const lo = 0.0001;
    const p = Math.max(0.0002, peak);
    if (u < 0) return 0;
    if (u < attack) return lo * Math.pow(p / lo, u / attack);
    const d = u - attack;
    if (d < decay) return p * Math.pow(lo / p, d / decay);
    // Web Audio giữ 0,0001 tới lúc stop (tiếng tách rất nhỏ khi dừng); ở đây cho về 0 trong 50 ms để mẫu sạch.
    return lo * Math.max(0, 1 - (d - decay) / 0.05);
  }

  /** Nốt dao động (engine.ts `tone`). */
  tone(t, { type = "sine", freq, freqEnd, attack = 0.005, peak = 1, decay, detune = 0 }) {
    const sr = this.sr;
    const start = Math.round(t * sr);
    const total = attack + decay;
    const len = Math.ceil((total + 0.05) * sr);
    const det = Math.pow(2, detune / 1200);
    let phase = 0;
    for (let i = 0; i < len; i++) {
      const j = start + i;
      if (j >= this.buf.length) break;
      const u = i / sr;
      const f = (freqEnd ? freq * Math.pow(freqEnd / freq, Math.min(1, u / total)) : freq) * det;
      if (j >= 0) this.buf[j] += waveSample(type, phase, f, sr) * Render.env(u, attack, peak, decay);
      phase += (2 * Math.PI * f) / sr;
      if (phase > 2 * Math.PI * 1000) phase -= 2 * Math.PI * 1000;
    }
    return this;
  }

  /** Đoạn tiếng ồn qua bộ lọc có đường bao (engine.ts `noiseBurst`). */
  noise(t, { brown = false, type = "bandpass", freq, freqEnd, q = 1, attack = 0.005, peak = 1, decay, rate = 1 }) {
    const sr = this.sr;
    const src = brown ? this.brown : this.white;
    const start = Math.round(t * sr);
    const total = attack + decay;
    const len = Math.ceil((total + 0.05) * sr);
    const seg = new Float32Array(len);
    let pos = Math.floor(this.rng() * 4 * sr);
    for (let i = 0; i < len; i++) {
      const k = Math.floor(pos) % src.length;
      seg[i] = src[k];
      pos += rate;
    }
    const freqAt = freqEnd ? (i) => freq * Math.pow(freqEnd / freq, Math.min(1, i / sr / total)) : null;
    biquadInPlace(seg, type, freq, q, { freqAt, sr });
    for (let i = 0; i < len; i++) {
      const j = start + i;
      if (j >= this.buf.length) break;
      if (j >= 0) this.buf[j] += seg[i] * Render.env(i / sr, attack, peak, decay);
    }
    return this;
  }

  /** Tiếng kim loại va nhau ngắn (sound/guns.ts dòng 965–969). */
  clack(t, f, peak) {
    this.noise(t, { type: "bandpass", freq: f, q: 3, decay: 0.03, peak, attack: 0.001 });
    return this.tone(t, { type: "triangle", freq: f * 0.55, freqEnd: f * 0.4, decay: 0.035, peak: peak * 0.35 });
  }

  /** Tiếng trượt kim loại: ồn băng hẹp trượt cao độ (sound/guns.ts dòng 971–975). */
  slide(t, from, to, dur, peak) {
    return this.noise(t, { type: "bandpass", freq: from, freqEnd: to, q: 2.5, attack: dur * 0.3, decay: dur * 0.7, peak });
  }

  /** Cộng hưởng kim loại tắt dần (nhiều mode không hoà âm), dùng cho lò xo, vỏ súng, chuông. */
  ring(t, f, ratios, decay, peak, type = "sine") {
    ratios.forEach(([r, a, dk], i) => this.tone(t, { type: i === 0 ? type : "sine", freq: f * r, decay: decay * (dk ?? 1), peak: peak * a, attack: 0.001 }));
    return this;
  }

  // -------------------------------------------------------------------------- xử lý sau

  filter(type, f, q = 1, gainDb = 0) {
    biquadInPlace(this.buf, type, f, q, { gainDb, sr: this.sr });
    return this;
  }

  /** Bão hoà mềm tanh, giữ mức đỉnh gần như cũ. */
  saturate(drive) {
    let max = 0;
    for (const v of this.buf) max = Math.max(max, Math.abs(v));
    if (max <= 0) return this;
    const k = drive / max;
    const norm = 1 / Math.tanh(drive);
    for (let i = 0; i < this.buf.length; i++) this.buf[i] = Math.tanh(this.buf[i] * k) * norm * max;
    return this;
  }

  /** Giữ nguyên tới `hold` giây rồi tắt dần theo hàm mũ trong `fade` giây (ENV_SHAPE hold/fade, sound/acoustics.ts dòng 142–152). */
  holdFade(hold, fade) {
    const sr = this.sr;
    for (let i = Math.floor(hold * sr); i < this.buf.length; i++) {
      const u = (i / sr - hold) / fade;
      this.buf[i] *= u >= 1 ? 0 : Math.pow(0.001, u);
    }
    return this;
  }
}

// ---------------------------------------------------------------------------- hoàn thiện mẫu

/** Chặn DC bằng lọc cao một cực. */
export function dcBlock(x, f = 20, sr = SR) {
  const r = 1 - pole(f, sr);
  let px = 0, py = 0;
  for (let i = 0; i < x.length; i++) {
    const y = r * (py + x[i] - px);
    px = x[i];
    py = y;
    x[i] = y;
  }
  return x;
}

/**
 * Hoàn thiện: chặn DC, cắt im lặng cuối (dưới `floorDb` so với đỉnh), làm mờ `fadeMs` cuối, chuẩn hoá đỉnh về `peakDb`.
 * Trả về mảng mới (có thể ngắn hơn).
 */
export function finish(x, { peakDb = -1, floorDb = -60, fadeMs = 8, keepLength = false, dc = true, sr = SR } = {}) {
  if (dc) dcBlock(x, 20, sr);
  let max = 0;
  for (const v of x) max = Math.max(max, Math.abs(v));
  if (max <= 0) throw new Error("Mẫu im lặng");
  let end = x.length;
  if (!keepLength) {
    const floor = max * dbToLin(floorDb);
    end = x.length - 1;
    while (end > 0 && Math.abs(x[end]) < floor) end--;
    end = Math.min(x.length, end + Math.round(0.01 * sr));
  }
  const out = x.slice(0, end);
  const k = dbToLin(peakDb) / max;
  const fade = Math.min(out.length, Math.round((fadeMs / 1000) * sr));
  for (let i = 0; i < out.length; i++) {
    const r = out.length - i;
    const f = r <= fade ? Math.pow(r / fade, 2) : 1;
    out[i] *= k * f;
  }
  return out;
}

/** Nối đầu–cuối cho vòng lặp liền: trộn `xfade` giây cuối vào đầu rồi cắt bỏ phần cuối. */
export function makeLoop(x, xfade, sr = SR) {
  const n = Math.round(xfade * sr);
  const len = x.length - n;
  const out = x.slice(0, len);
  for (let i = 0; i < n; i++) {
    const a = Math.sqrt(i / n);
    const b = Math.sqrt(1 - i / n);
    out[i] = x[i] * a + x[len + i] * b;
  }
  return out;
}
