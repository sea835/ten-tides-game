import { it } from "vitest";
import { warMapById } from "./warMaps.ts";
it("probe3", () => {
  const m = warMapById("phadin", 7);
  const w = m.world;
  const grad = (x: number, z: number) => Math.max(Math.abs(w.heightAt(x + 1.5, z) - w.heightAt(x - 1.5, z)), Math.abs(w.heightAt(x, z + 1.5) - w.heightAt(x, z - 1.5))) / 3;
  const los = (ax: number, az: number, ay: number, bx: number, bz: number) => {
    const by = w.heightAt(bx, bz) + 1.7;
    for (let t = 0.02; t < 0.98; t += 0.005) {
      const x = ax + (bx - ax) * t, z = az + (bz - az) * t;
      if (w.heightAt(x, z) > ay + (by - ay) * t) return false;
    }
    return true;
  };
  let vis = 0, tot = 0;
  for (const id of ["w1","w2","d","e","w3","w4"]) { const s = m.sites.find(q=>q.id===id)!; for (const up of [1.7, 10.7]) for (const dz of [-24,-12,0,12,24]) { tot++; if (los(s.x,s.z,w.heightAt(s.x,s.z)+up,262,dz)) { vis++; console.log("VIS", id, up, dz);} } }
  console.log("vis", vis, "/", tot);
  // slope excluding pass band and trenches
  let over = 0, n = 0, mx = 0, at = "";
  for (let x = -330; x <= 330; x += 3) for (let z = -330; z <= 330; z += 3) {
    if (Math.abs(z) < 50) continue;
    if (w.regionAt(x, z) === "Chiến hào") continue;
    const g = grad(x, z); n++; if (g > 0.67) over++; if (g > mx) { mx = g; at = `${x},${z}`; }
  }
  console.log("outside pass: over", over, "/", n, "max", mx.toFixed(2), at);
  // pass walls
  let mp = 0; for (let x = -240; x <= 240; x += 3) for (let z = -50; z <= 50; z += 2) mp = Math.max(mp, grad(x, z));
  console.log("pass max", mp.toFixed(2));
});
