type V3 = [number, number, number];

/**
 * Mô hình súng thật (R3.3) có khớp số đo thủ tục không: đầu nòng lệch ≤ 1,5 cm, đỉnh đầu ruồi (`sight`) lệch ≤ 3 mm so
 * với đường ngắm, mặt ray (`rail`, nếu mô hình có) lệch ≤ 3 mm so với chỗ đặt ống ngắm. Chớp lửa, vỏ đạn, tay trái, đường
 * ngắm, ống ngắm vẫn theo số thủ tục, nên mô hình lệch thì giữ hình thủ tục.
 */
export function anchorsFit(anchors: Record<string, V3>, muzzle: V3, sightHeight: number, railHeight: number): boolean {
  const m = anchors.muzzle;
  const s = anchors.sight;
  const r = anchors.rail;
  if (!m || !s) return false;
  if (r && Math.abs(r[1] - railHeight) > 0.003) return false;
  return Math.hypot(m[0] - muzzle[0], m[1] - muzzle[1], m[2] - muzzle[2]) <= 0.015 && Math.abs(s[1] - sightHeight) <= 0.003;
}

/**
 * Mô hình ống ngắm thật có khớp chỗ đặt thủ tục không: điểm `lens` (tâm kính / trục ống) nằm đúng độ cao tâm ống
 * (`opticHeight`, lệch ≤ 2 mm) so với mặt ray, và (kính phản xạ, `lensZ` có) đúng chỗ tâm vẽ ở ViewModel (≤ 2 mm).
 * Mắt nhìn qua đúng tâm ống nên mô hình lệch thì giữ hình thủ tục.
 */
export function sightFits(anchors: Record<string, V3>, optic: number, lensZ?: number): boolean {
  const l = anchors.lens;
  if (!l || Math.abs(l[1] - optic) > 0.002 || Math.abs(l[0]) > 0.002) return false;
  return lensZ === undefined || Math.abs(l[2] - lensZ) <= 0.002;
}

/** Mô hình đầu nòng (giảm thanh, bù giật, che lửa) thật: đầu trước (`tip`) nằm trên trục nòng, cách miệng nòng đúng độ dài thủ tục (≤ 3 mm). */
export function muzzleFits(anchors: Record<string, V3>, length: number): boolean {
  const t = anchors.tip;
  return !!t && Math.hypot(t[0], t[1]) <= 0.002 && Math.abs(t[2] - length) <= 0.003;
}
