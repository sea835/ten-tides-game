// Đặt khối thẳng (không nghiêng được) lên đất dốc: chân khối chìm tới chỗ đất thấp nhất dưới nó, khỏi lơ lửng ở bên thấp.

/** Độ cao đất thấp nhất dưới khối w × d quay `rot` (cách quay như BattleBox) tâm (x, z): bốn góc, bốn giữa cạnh và tâm. */
export function footLow(ground: (x: number, z: number) => number, x: number, z: number, w: number, d: number, rot: number): number {
  const c = Math.cos(rot);
  const s = Math.sin(rot);
  let low = ground(x, z);
  for (const su of [-1, 0, 1])
    for (const sv of [-1, 0, 1]) {
      const u = (su * w) / 2;
      const v = (sv * d) / 2;
      low = Math.min(low, ground(x + c * u + s * v, z + c * v - s * u));
    }
  return low;
}
