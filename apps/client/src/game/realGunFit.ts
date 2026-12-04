type V3 = [number, number, number];

/**
 * Mô hình súng thật (R3.3) có khớp số đo thủ tục không: đầu nòng lệch ≤ 1,5 cm, đỉnh đầu ruồi (`sight`) lệch ≤ 3 mm so
 * với đường ngắm. Chớp lửa, vỏ đạn, tay trái, đường ngắm vẫn theo số thủ tục, nên mô hình lệch thì giữ hình thủ tục.
 */
export function anchorsFit(anchors: Record<string, V3>, muzzle: V3, sightHeight: number): boolean {
  const m = anchors.muzzle;
  const s = anchors.sight;
  if (!m || !s) return false;
  return Math.hypot(m[0] - muzzle[0], m[1] - muzzle[1], m[2] - muzzle[2]) <= 0.015 && Math.abs(s[1] - sightHeight) <= 0.003;
}
