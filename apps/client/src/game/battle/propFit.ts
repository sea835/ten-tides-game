import { Matrix4 } from "three";

/** Méo tối đa khi co giãn mô hình: tỉ lệ co giãn lớn nhất / nhỏ nhất giữa các trục. */
export const MAX_SKEW = 1.25;
/** Mô hình (sau khi co giãn trong giới hạn méo) phải lấp ít nhất chừng này cỡ ô theo mỗi trục, không thì thêm bản sao. */
export const MIN_FILL = 0.85;
/** Số bản sao tối đa mỗi trục và cả khối (giữ số tam giác). */
const MAX_PER_AXIS = 3;
const MAX_COPIES = 8;

const _m = new Matrix4();

/** Các cách chia khối thành lưới nx×ny×nz, ít bản sao trước. */
const GRIDS: [number, number, number][] = [];
for (let nx = 1; nx <= MAX_PER_AXIS; nx++)
  for (let ny = 1; ny <= MAX_PER_AXIS; ny++) for (let nz = 1; nz <= MAX_PER_AXIS; nz++) if (nx * ny * nz <= MAX_COPIES) GRIDS.push([nx, ny, nz]);
GRIDS.sort((a, b) => a[0] * a[1] * a[2] - b[0] * b[1] * b[2]);

/**
 * Các ma trận đưa mô hình (toạ độ mô hình, khung bao `bounds`) vào hệ riêng của khối w×h×d (mét, gốc ở tâm khối, chưa
 * quay). Khối chia lưới nx×ny×nz (một bản sao mỗi ô, xếp chồng như đống hòm/phuy): chọn lưới ít bản sao nhất mà mô hình
 * co giãn méo ≤ `maxSkew` vẫn lấp ≥ MIN_FILL ô theo mỗi trục. Mỗi bản sao căn giữa ô theo phương ngang, đáy sát đáy ô;
 * trục ngang dài của mô hình theo trục ngang dài của ô (xoay 90° quanh Y nếu cần). Không lưới nào được thì null (giữ khối).
 */
export function fitProp(bounds: readonly [readonly number[], readonly number[]], w: number, h: number, d: number, maxSkew = MAX_SKEW): Matrix4[] | null {
  const [lo, hi] = bounds;
  const mx = hi[0]! - lo[0]!;
  const my = hi[1]! - lo[1]!;
  const mz = hi[2]! - lo[2]!;
  if (!(mx > 1e-4 && my > 1e-4 && mz > 1e-4 && w > 0 && h > 0 && d > 0)) return null;
  for (const [nx, ny, nz] of GRIDS) {
    const cw = w / nx;
    const ch = h / ny;
    const cd = d / nz;
    const turn = mx >= mz !== cw >= cd;
    // Tỉ lệ để lấp kín ô; co bớt trục nào vượt quá giới hạn méo (để hở chút trong ô).
    const rx = cw / (turn ? mz : mx);
    const ry = ch / my;
    const rz = cd / (turn ? mx : mz);
    const cap = Math.min(rx, ry, rz) * maxSkew;
    const sx = Math.min(rx, cap);
    const sy = Math.min(ry, cap);
    const sz = Math.min(rz, cap);
    if (sx / rx < MIN_FILL || sy / ry < MIN_FILL || sz / rz < MIN_FILL) continue;
    // Một bản sao ở gốc: đáy giữa mô hình về gốc → xoay quanh Y → co giãn.
    const one = new Matrix4().makeScale(sx, sy, sz);
    if (turn) one.multiply(_m.makeRotationY(Math.PI / 2));
    one.multiply(_m.makeTranslation(-(lo[0]! + hi[0]!) / 2, -lo[1]!, -(lo[2]! + hi[2]!) / 2));
    const out: Matrix4[] = [];
    for (let i = 0; i < nx; i++)
      for (let j = 0; j < ny; j++)
        for (let k = 0; k < nz; k++) out.push(new Matrix4().makeTranslation(-w / 2 + (i + 0.5) * cw, -h / 2 + j * ch, -d / 2 + (k + 0.5) * cd).multiply(one));
    return out;
  }
  return null;
}
