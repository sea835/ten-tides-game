// Biến thể dẫn xuất từ mẫu ghi âm có sẵn (CC0, Freesound) cho các nhóm ít tệp (NEXT-PLAN B-AUD-17):
// đổi cao độ (kéo theo thời lượng, như phát nhanh/chậm), EQ (shelf/peaking), rút ngắn đuôi. Giữ id Freesound của bản gốc
// để lọc theo id (`ids`) vẫn chọn được cả biến thể, và để tra nguồn trong assets/SOUND-CREDITS.md.
import { biquadInPlace, makeRng, SR } from "./dsp.mjs";

/** Đổi tốc độ phát (rate > 1: cao hơn, ngắn hơn), nội suy Hermite bậc 3. */
export function resample(x, rate) {
  const n = Math.floor((x.length - 1) / rate);
  const out = new Float32Array(n);
  const at = (i) => x[Math.min(x.length - 1, Math.max(0, i))];
  for (let i = 0; i < n; i++) {
    const p = i * rate;
    const k = Math.floor(p);
    const f = p - k;
    const y0 = at(k - 1), y1 = at(k), y2 = at(k + 1), y3 = at(k + 2);
    const c1 = 0.5 * (y2 - y0);
    const c2 = y0 - 2.5 * y1 + 2 * y2 - 0.5 * y3;
    const c3 = 0.5 * (y3 - y0) + 1.5 * (y1 - y2);
    out[i] = ((c3 * f + c2) * f + c1) * f + y1;
  }
  return out;
}

/**
 * Áp một biến đổi: { rate, drive (bão hoà tanh, cho tiếng gắt), eq: [[loại, Hz, dB, Q]],
 * boom: { sec, level, cut } (đuôi nổ: nhiễu lọc thấp tắt dần, seed cố định), keep: phần độ dài giữ lại (mờ dần phần cuối) }.
 */
export function transform(src, { rate = 1, drive = 0, eq = [], boom = null, keep = 1 }) {
  let x = rate === 1 ? src.slice() : resample(src, rate);
  let peak = 0;
  for (const v of x) peak = Math.max(peak, Math.abs(v));
  if (drive) for (let i = 0; i < x.length; i++) x[i] = (peak * Math.tanh((drive * x[i]) / peak)) / Math.tanh(drive);
  for (const [type, f, gainDb, q = 0.9] of eq) biquadInPlace(x, type, f, q, { gainDb });
  if (boom) {
    const rng = makeRng(Math.round(boom.sec * 1000 + boom.cut));
    const tail = new Float32Array(Math.round(boom.sec * SR));
    for (let i = 0; i < tail.length; i++) tail[i] = rng() * 2 - 1;
    biquadInPlace(tail, "lowpass", boom.cut, 0.7);
    // Bắt đầu từ cú nổ (không lấp đoạn im đầu), nổi lên trong 30 ms để không chồng lên cú nổ, tắt còn −40 dB ở cuối.
    const onset = Math.max(0, x.findIndex((v) => Math.abs(v) >= 0.02 * peak));
    const out = new Float32Array(Math.max(x.length, onset + tail.length));
    out.set(x);
    for (let i = 0; i < tail.length; i++) out[onset + i] += tail[i] * peak * boom.level * Math.min(1, i / (0.03 * SR)) * Math.pow(10, (-2 * i) / tail.length);
    x = out;
  }
  if (keep < 1) {
    const end = Math.floor(x.length * keep);
    const fade = Math.floor(end * 0.35);
    x = x.slice(0, end);
    for (let i = end - fade; i < end; i++) x[i] *= Math.pow((end - i) / fade, 2);
  }
  return x;
}

/**
 * Danh sách biến thể. `from`: tệp nguồn trong Assets/Audio/Sfx; mỗi phần tử `v` là một biến thể (tên tệp ra
 * `<nhóm>_<id>_v<số>.wav`). Mức đổi cao độ giữ trong ±10% để vẫn nghe là cùng loại súng/vật.
 */
export const DERIVED = [
  // gun_magnum chỉ có 1 tệp: hai bản trầm/sáng hơn và một bản đuôi ngắn (bắn liên tiếp).
  { group: "gun_magnum", from: "gun_magnum_683175.mp3", id: 683175, need: "B-AUD-17", v: [
    { rate: 0.94, eq: [["lowshelf", 180, 2], ["highshelf", 6000, -2]] },
    { rate: 1.05, eq: [["peaking", 2500, 2.5, 1.2], ["lowshelf", 150, -1.5]] },
    { rate: 0.98, eq: [["peaking", 800, -2, 1]], keep: 0.6 },
  ] },
  { group: "gun_9mm", from: "gun_9mm_427592.mp3", id: 427592, need: "B-AUD-17", v: [
    { rate: 0.95, eq: [["lowshelf", 200, 1.5]] },
    { rate: 1.06, eq: [["highshelf", 5000, 2]], keep: 0.7 },
  ] },
  { group: "gun_9mm", from: "gun_9mm_828786.mp3", id: 828786, need: "B-AUD-17", v: [
    { rate: 0.96, eq: [["peaking", 1800, 2, 1.1]] },
  ] },
  { group: "gun_45", from: "gun_45_734062.mp3", id: 734062, need: "B-AUD-17", v: [{ rate: 0.95, eq: [["lowshelf", 160, 2]] }] },
  { group: "gun_45", from: "gun_45_740897.mp3", id: 740897, need: "B-AUD-17", v: [{ rate: 1.05, eq: [["highshelf", 4500, 1.5]], keep: 0.75 }] },
  { group: "ricochet", from: "ricochet_523403.mp3", id: 523403, need: "B-AUD-17", v: [
    { rate: 0.9, eq: [["highshelf", 7000, -2]] },
    { rate: 1.1, eq: [["peaking", 3500, 2, 1.5]] },
  ] },
  { group: "impact_water", from: "impact_water_404829.mp3", id: 404829, need: "B-AUD-17", v: [
    { rate: 0.9, eq: [["lowshelf", 250, 2]] },
    { rate: 1.08, eq: [["highshelf", 4000, 2]], keep: 0.7 },
    { rate: 0.97, eq: [["peaking", 1200, -3, 0.8]], keep: 0.85 },
  ] },
  { group: "land", from: "land_572459.mp3", id: 572459, need: "B-AUD-2", v: [
    { rate: 0.92, eq: [["lowshelf", 150, 2]] },
    { rate: 1.06, eq: [["highshelf", 4000, -2]] },
  ] },
  { group: "land", from: "land_646664.mp3", id: 646664, need: "B-AUD-2", v: [
    { rate: 0.94, eq: [["peaking", 600, 2, 1]], keep: 0.7 },
    { rate: 1.05, eq: [["lowshelf", 200, -2]], keep: 0.6 },
  ] },
  { group: "step_wood", from: "step_wood_533044_2.mp3", id: 533044, need: "B-AUD-2", v: [
    { rate: 0.93, eq: [["lowshelf", 200, 2]] },
    { rate: 1.07, eq: [["highshelf", 5000, 1.5]] },
  ] },
  { group: "step_wood", from: "step_wood_533044_5.mp3", id: 533044, need: "B-AUD-2", v: [
    { rate: 0.95, eq: [["peaking", 900, 2.5, 1.2]] },
    { rate: 1.04, eq: [["lowshelf", 180, -2]] },
  ] },
  { group: "gun_distant", from: "gun_distant_201669.mp3", id: 201669, need: "B-AUD-3", v: [{ rate: 0.93, eq: [["highshelf", 3000, -3]] }] },
  { group: "gun_distant", from: "gun_distant_815476.mp3", id: 815476, need: "B-AUD-3", v: [{ rate: 1.05, eq: [["lowshelf", 200, -2]] }] },
  { group: "whistle_incoming", from: "whistle_incoming_555998.mp3", id: 555998, need: "B-AUD-5", v: [
    { rate: 0.95 },
    { rate: 1.06, eq: [["highshelf", 5000, -2]] },
  ] },
  { group: "inject", from: "inject_465495.mp3", id: 465495, need: "B-AUD-8", v: [{ rate: 0.95 }, { rate: 1.06, eq: [["highshelf", 5000, 1.5]] }] },
  // W28 1E.2: mỗi khẩu của lát cắt một nét riêng, thân (gần) và bản xa. Thêm ở CUỐI để không đổi số thứ tự tệp cũ.
  // Thân: M416 đanh sáng; AKM trầm, gắt; UMP45 đục, ngắn; SKS ngân giữa; AWM nổ lớn, đuôi dài; P92 nhỏ, cao, cụt.
  { group: "gun_556", from: "gun_556_427596.mp3", id: 427596, need: "W28", v: [
    { eq: [["lowshelf", 220, -5], ["peaking", 2600, 3, 1], ["highshelf", 5000, 3]], keep: 0.55 },
  ] },
  { group: "gun_762", from: "gun_762_156073.mp3", id: 156073, need: "W28", v: [
    { rate: 0.9, drive: 1.8, eq: [["lowshelf", 220, 6], ["peaking", 1400, 5, 1.4], ["highshelf", 6000, -2]] },
  ] },
  { group: "gun_45", from: "gun_45_740897.mp3", id: 740897, need: "W28", v: [
    { rate: 0.97, eq: [["lowpass", 1500, 0, 0.8], ["peaking", 450, 5, 1]], keep: 0.3 },
  ] },
  { group: "gun_762", from: "gun_762_812211.mp3", id: 812211, need: "W28", v: [
    { rate: 0.86, eq: [["lowshelf", 250, -3], ["peaking", 750, 7, 1.4], ["highshelf", 4000, -6]], boom: { sec: 1.7, level: 0.14, cut: 1400 } },
  ] },
  { group: "gun_bolt", from: "gun_bolt_737570.mp3", id: 737570, need: "W28", v: [
    { rate: 0.84, drive: 1.6, eq: [["lowshelf", 160, 7], ["highshelf", 6000, -3]], boom: { sec: 3.6, level: 0.22, cut: 500 } },
  ] },
  { group: "gun_9mm", from: "gun_9mm_828786.mp3", id: 828786, need: "W28", v: [
    { rate: 1.18, eq: [["highpass", 500, 0, 0.7], ["peaking", 3200, 3, 1]], keep: 0.4 },
  ] },
  // Bản xa: sau lọc thấp ~1,8 kHz chỉ còn trầm, giữa và nhịp/độ dài để phân biệt.
  { group: "gun_distant", from: "gun_distant_201669.mp3", id: 201669, need: "W28", v: [
    { eq: [["lowshelf", 250, -5], ["peaking", 1200, 4, 1]] },
    { rate: 0.84, drive: 2, eq: [["lowshelf", 250, 7]], boom: { sec: 0.9, level: 0.12, cut: 450 } },
  ] },
  { group: "gun_distant", from: "gun_distant_201671.mp3", id: 201671, need: "W28", v: [
    { rate: 0.88, eq: [["lowpass", 750, 0, 0.8], ["peaking", 350, 5, 1]] },
    { rate: 1.18, eq: [["highpass", 550, 0, 0.7]], keep: 0.5 },
  ] },
  { group: "gun_distant", from: "gun_distant_815476.mp3", id: 815476, need: "W28", v: [
    { rate: 1.06, eq: [["highpass", 250, 0, 0.7], ["peaking", 900, 4, 1]], keep: 0.55 },
    { rate: 0.78, eq: [["lowshelf", 250, 9]], boom: { sec: 2.6, level: 0.2, cut: 350 } },
  ] },
];
