import { describe, expect, it } from "vitest";
import { warMapById } from "./warMaps.ts";
import { insideBox } from "./battle.ts";

// Sống núi Pha Đin: bản đồ cho xạ thủ bắn tỉa; kiểm các ràng buộc hình học riêng (ngoài bộ test chung ở warMaps.test.ts).
const map = warMapById("phadin", 7);
const w = map.world;
const site = (id: string) => map.sites!.find((s) => s.id === id)!;
const EYE = 1.7;

/** Tia từ mắt đứng ở (ax, az) tới (bx, bz): trả về true nếu địa hình không che (bỏ `skip` mét ở hai đầu). */
function clearTerrain(ax: number, az: number, bx: number, bz: number, ay = w.heightAt(ax, az) + EYE, by = w.heightAt(bx, bz) + EYE): boolean {
  for (let t = 0.01; t < 0.99; t += 0.004) {
    const x = ax + (bx - ax) * t;
    const z = az + (bz - az) * t;
    if (w.heightAt(x, z) > ay + (by - ay) * t) return false;
  }
  return true;
}

describe("Sống núi Pha Đin", () => {
  it("đỉnh sống núi (D–G) cao hơn bản C ít nhất 20 m", () => {
    const c = site("c");
    for (const id of ["d", "e", "f", "g"]) expect(site(id).h - c.h).toBeGreaterThanOrEqual(20);
  });

  it("tia bắn tỉa D→F, E→G không vướng địa hình lẫn khối dựng (xa 280 m)", () => {
    for (const [a, b] of [["d", "f"], ["e", "g"]] as const) {
      const A = site(a);
      const B = site(b);
      const ay = A.h + EYE;
      const by = B.h + EYE;
      expect(clearTerrain(A.x, A.z, B.x, B.z, ay, by)).toBe(true);
      // Khối dựng: bỏ 22 m quanh mỗi đỉnh (lô cốt, bao cát của chính cứ điểm).
      const len = Math.hypot(B.x - A.x, B.z - A.z);
      for (let d = 22; d < len - 22; d += 1) {
        const t = d / len;
        expect(insideBox(map.index, A.x + (B.x - A.x) * t, ay + (by - ay) * t, A.z + (B.z - A.z) * t, 0.1)).toBe(false);
      }
    }
  });

  it("căn cứ khuất sau sống núi: đỉnh địch không thấy tâm căn cứ", () => {
    const hq = { blue: site("hqb"), red: site("hqr") };
    for (const id of ["d", "e"]) for (const dz of [-12, 0, 12]) expect(clearTerrain(site(id).x, site(id).z, hq.red.x, hq.red.z + dz)).toBe(false);
    for (const id of ["f", "g"]) for (const dz of [-12, 0, 12]) expect(clearTerrain(site(id).x, site(id).z, hq.blue.x, hq.blue.z + dz)).toBe(false);
  });

  it("tám tổ bắn tỉa; đỉnh tháp gỗ cao hơn nền khu ít nhất 8 m", () => {
    const nests = ["w1", "w2", "w3", "w4", "e1", "e2", "e3", "e4"].map(site);
    expect(nests.length).toBe(8);
    for (const s of nests.filter((q) => /^[we][12]$/.test(q.id))) {
      const top = Math.max(...map.boxes.filter((b) => Math.abs(b.x - s.x) < 3 && Math.abs(b.z - s.z) < 3).map((b) => b.y + b.h / 2));
      expect(top - s.h).toBeGreaterThanOrEqual(8);
    }
    // Mỗi tổ bắn tỉa nhìn được tới ít nhất một cứ điểm đối diện qua thung lũng.
    for (const s of nests) {
      const other = site(s.x < 0 ? "f" : "d");
      expect(clearTerrain(s.x, s.z, other.x, other.z, s.h + 9 * (s.id.length === 2 && /[12]/.test(s.id) ? 1 : 0) + EYE)).toBe(true);
    }
  });

  it("nhà thờ tháp chuông cao ~12,8 m", () => {
    const a = site("a");
    const top = Math.max(...map.boxes.filter((b) => Math.abs(b.x - a.x) < a.rx && Math.abs(b.z - a.z) < a.rz && b.building !== undefined).map((b) => b.y + b.h / 2));
    expect(top - a.h).toBeGreaterThanOrEqual(12.8);
    expect(top - a.h).toBeLessThan(14);
  });

  it("giới hạn cây 300–400 cho hiệu năng", () => {
    expect(w.trees.length).toBeGreaterThanOrEqual(300);
    expect(w.trees.length).toBeLessThanOrEqual(400);
  });

  it("ràng buộc cho bot: không khối đặc nào mỏng hơn 0,5 m (tường đá, bao cát, bê tông ngoài nhà); dốc gỗ, cầu thang ≤ 34°", () => {
    for (const b of map.boxes) {
      const hq = Math.abs(b.x) > 225 && Math.abs(b.z) < 32; // căn cứ dùng bộ dựng chung
      if (b.pitch !== 0 && b.mat !== "roof" && !hq) expect(Math.abs(b.pitch)).toBeLessThanOrEqual((34 * Math.PI) / 180 + 1e-6);
      if (!b.solid || b.building !== undefined || (b.mat !== "stone" && b.mat !== "sandbag" && b.mat !== "concrete")) continue;
      expect(Math.min(b.w, b.h, b.d)).toBeGreaterThanOrEqual(0.5 - 1e-6);
    }
  });

  it("khe cạn thoải (dốc ≤ 0,6) và bot lội ra được; suối lội được (nước nông)", () => {
    const grad = (x: number, z: number) => Math.max(Math.abs(w.heightAt(x + 1.5, z) - w.heightAt(x - 1.5, z)), Math.abs(w.heightAt(x, z + 1.5) - w.heightAt(x, z - 1.5))) / 3;
    let deep = 0;
    for (const sx of [-1, 1])
      for (const sz of [-1, 1])
        for (let x = 30; x <= 62; x += 1.5)
          for (let z = 20; z <= 72; z += 1.5) {
            const X = sx * x;
            const Z = sz * z;
            if (w.regionAt(X, Z) === "Khe cạn") deep++;
            if (w.regionAt(X, Z) !== "Chiến hào" && w.regionAt(X, Z) !== "Bản Nước Lũng") expect(grad(X, Z)).toBeLessThanOrEqual(0.6);
          }
    expect(deep).toBeGreaterThan(40);
    // Lòng suối trũng dưới mực nước nhưng nông (≤ 1 m nước).
    const bed = Math.min(...Array.from({ length: 41 }, (_, k) => w.heightAt(14, -20 + k)));
    expect(bed).toBeLessThan(0);
    expect(bed).toBeGreaterThan(-1);
  });

  it("có khoét chiến hào ở cả hai sườn núi và quanh bản C", () => {
    for (const [x, z] of [[100, 100], [-118, -70], [-26, 26]] as const) {
      let found = false;
      for (let dx = -10; dx <= 10 && !found; dx += 1) for (let dz = -12; dz <= 12 && !found; dz += 1) found = w.regionAt(x + dx, z + dz) === "Chiến hào";
      expect(found).toBe(true);
    }
  });
});
