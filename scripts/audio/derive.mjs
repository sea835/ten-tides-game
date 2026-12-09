// Biến thể dẫn xuất từ mẫu ghi âm có sẵn (CC0, Freesound) cho các nhóm ít tệp (NEXT-PLAN B-AUD-17):
// đổi cao độ (kéo theo thời lượng, như phát nhanh/chậm), EQ (shelf/peaking), rút ngắn đuôi. Giữ id Freesound của bản gốc
// để lọc theo id (`ids`) vẫn chọn được cả biến thể, và để tra nguồn trong assets/SOUND-CREDITS.md.
import { biquadInPlace } from "./dsp.mjs";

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

/** Áp một biến đổi: { rate, eq: [[loại, Hz, dB, Q]], keep: phần độ dài giữ lại (0–1, mờ dần phần cuối) }. */
export function transform(src, { rate = 1, eq = [], keep = 1 }) {
  let x = rate === 1 ? src.slice() : resample(src, rate);
  for (const [type, f, gainDb, q = 0.9] of eq) biquadInPlace(x, type, f, q, { gainDb });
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
];
