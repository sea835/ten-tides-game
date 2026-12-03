import { it } from "vitest";
import { warMapById } from "./warMaps.ts";
import { emplacementFits, emplacementSpots } from "./emplacements.ts";
import { insideBox } from "./battle.ts";
it("probe", () => {
  const t0 = performance.now();
  const m = warMapById("phadin", 7);
  console.log("build ms", performance.now() - t0, "boxes", m.boxes.length, "trees", m.world.trees.length, "loot", m.loot.length);
  const w = m.world;
  // max slope excluding trenches
  let mx = 0, at = "";
  let over = 0, n = 0;
  for (let x = -330; x <= 330; x += 3) for (let z = -330; z <= 330; z += 3) {
    const h = w.heightAt(x, z);
    const g = Math.max(Math.abs(w.heightAt(x + 1.5, z) - w.heightAt(x - 1.5, z)), Math.abs(w.heightAt(x, z + 1.5) - w.heightAt(x, z - 1.5))) / 3;
    n++; if (g > 0.67) over++;
    if (g > mx) { mx = g; at = `${x},${z}`; }
  }
  console.log("max slope", mx, at, "over0.67 frac", over / n);
  for (const f of m.flags!) console.log(f.id, f.x, f.z, f.y);
  for (const s of emplacementSpots(m)) if (!emplacementFits(m, s.kind, s.x, s.z)) console.log("NOFIT", s.kind, s.x, s.z, w.heightAt(s.x, s.z));
  console.log("spots", emplacementSpots(m).length);
  for (const s of m.sites) {
    const tops = m.boxes.filter((b) => Math.abs(b.x - s.x) < s.rx + 1 && Math.abs(b.z - s.z) < s.rz + 1).reduce((a, b) => Math.max(a, b.y + b.h / 2), 0);
    console.log(s.id, "h", s.h, "top", tops - s.h);
  }
});
