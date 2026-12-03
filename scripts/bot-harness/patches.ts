// Monkeypatches emulating candidate fixes (applied by name, in this order). Each mirrors a small repo edit.
import { Bots } from "../../apps/server/src/battle/bots.ts";
import { NavGrid } from "../../apps/server/src/battle/nav.ts";
import { insideBox, raycastBoxes, WATER_LEVEL } from "../../packages/content/src/index.ts";

export function applyPatches(names: string[]) {
  const B = Bots.prototype as any;
  for (const n of names) {
    console.log("patch:", n);
    if (n === "unstick") {
      // Fix 1: reaching the unstick spot ends unstick (bots.ts steer: d<0.9 returned null -> stepMove early-return
      // never decremented b.unstick -> frozen forever).
      const o = B.steer;
      B.steer = function (p: any, b: any, gx: number, gz: number) {
        if (b.unstick > 0 && Math.hypot(b.ux - p.x, b.uz - p.z) < 0.9) { b.unstick = 0; b.replan = true; }
        return o.call(this, p, b, gx, gz);
      };
    } else if (n === "slide") {
      // Fix 2: stepMove tries ±90° too (slide along a wall/fence instead of pushing into it).
      B.stepMove = makeStepMove([0, 0.5, -0.5, 1.0, -1.0, 1.57, -1.57]);
    } else if (n === "slide135") {
      B.stepMove = makeStepMove([0, 0.5, -0.5, 1.0, -1.0, 1.57, -1.57, 2.3, -2.3]);
    } else if (n === "clearance") {
      // Fix 3: nav clearLine also checks the body (insideBox pad 0.35 at every sample), like stepMove does.
      const N = NavGrid.prototype as any;
      const o = N.clearLine;
      N.clearLine = function (ax: number, az: number, bx: number, bz: number) {
        if (!o.call(this, ax, az, bx, bz)) return false;
        const d = Math.hypot(bx - ax, bz - az);
        const steps = Math.max(1, Math.ceil(d / 0.35));
        for (let k = 1; k <= steps; k++) {
          const x = ax + ((bx - ax) * k) / steps, z = az + ((bz - az) * k) / steps;
          if (insideBox(this.map.index, x, this.heightAt(x, z) + 0.9, z, 0.35)) return false;
        }
        return true;
      };
    } else if (n === "edgeclear") {
      // Fix 3b: nav edges also check body clearance at the edge midpoint.
      const N = NavGrid.prototype as any;
      const o = N.pass;
      N.pass = function (a: number, b: number, d: number) {
        const bits = (this.edge[a] >> (d * 2)) & 3;
        if (bits) return bits === 1;
        let ok = o.call(this, a, b, d);
        if (ok) {
          const x = (this.cx(a) + this.cx(b)) / 2, z = (this.cz(a) + this.cz(b)) / 2;
          if (!this.bare(x, z) && insideBox(this.map.index, x, this.heightAt(x, z) + 0.9, z, 0.35)) {
            ok = false;
            this.edge[a] = (this.edge[a] & ~(3 << (d * 2))) | (2 << (d * 2));
          }
        }
        return ok;
      };
    } else if (n === "lowray") {
      // Fix 5: nav wall rays at knee (0.6 m) as well as 0.9: physics blocks boxes overlapping y+0.55..1.25 (probe 0.9 ±
      // pad 0.35), so a 0.75-0.8 m sandbag / board wall is solid for bots, but the single 0.9 m nav ray flew over it.
      const N = NavGrid.prototype as any;
      const DIRS = [[1, 0, 1], [-1, 0, 1], [0, 1, 1], [0, -1, 1], [1, 1, Math.SQRT2], [1, -1, Math.SQRT2], [-1, 1, Math.SQRT2], [-1, -1, Math.SQRT2]];
      const LOW = 0.6;
      const oPass = N.pass;
      N.pass = function (a: number, b: number, d: number) {
        const bits = (this.edge[a] >> (d * 2)) & 3;
        if (bits) return bits === 1;
        let ok = oPass.call(this, a, b, d);
        if (ok && !(this.bare(this.cx(a), this.cz(a)) && this.bare(this.cx(b), this.cz(b)))) {
          const ha = this.h(a), hb = this.h(b);
          const o: [number, number, number] = [this.cx(a), ha + LOW, this.cz(a)];
          const dx = this.cx(b) - o[0], dy = hb - ha, dz = this.cz(b) - o[2];
          const l = Math.hypot(dx, dy, dz) || 1;
          if (raycastBoxes(this.map.index, o, [dx / l, dy / l, dz / l], l) < l - 0.01) {
            ok = false;
            this.edge[a] = (this.edge[a] & ~(3 << (d * 2))) | (2 << (d * 2));
          }
        }
        void DIRS;
        return ok;
      };
      const oLine = N.clearLine;
      N.clearLine = function (ax: number, az: number, bx: number, bz: number) {
        if (!oLine.call(this, ax, az, bx, bz)) return false;
        const d = Math.hypot(bx - ax, bz - az);
        const steps = Math.max(1, Math.ceil(d / 0.75));
        let py = this.heightAt(ax, az);
        for (let k = 1; k <= steps; k++) {
          const ox = ax + ((bx - ax) * (k - 1)) / steps, oz = az + ((bz - az) * (k - 1)) / steps;
          const x = ax + ((bx - ax) * k) / steps, z = az + ((bz - az) * k) / steps;
          const y = this.heightAt(x, z);
          const dx = x - ox, dy = y - py, dz = z - oz;
          const l = Math.hypot(dx, dy, dz) || 1;
          if (raycastBoxes(this.map.index, [ox, py + LOW, oz], [dx / l, dy / l, dz / l], l) < l) return false;
          py = y;
        }
        return true;
      };
    } else if (n === "snap") {
      // Fix 4: when the bot stands in a nav-blocked cell (next to a thin wall/fence), snap the path start to the
      // nearest open cell it can actually walk to (body-clear straight segment), not one across the wall.
      const N = NavGrid.prototype as any;
      const o = N.findPath;
      N.findPath = function (sx: number, sz: number, tx: number, tz: number, budget?: number) {
        if (this.walkable(sx, sz)) return o.call(this, sx, sz, tx, tz, budget);
        const c: [number, number, number][] = [];
        for (let dj = -2; dj <= 2; dj++) for (let di = -2; di <= 2; di++) {
          const id = this.idx(sx + di * 1.5, sz + dj * 1.5);
          if (id < 0 || !this.open(id)) continue;
          const x = this.cx(id), z = this.cz(id);
          c.push([Math.hypot(x - sx, z - sz), x, z]);
        }
        c.sort((a, b) => a[0] - b[0]);
        for (const [d, x, z] of c) {
          const steps = Math.max(1, Math.ceil(d / 0.25));
          let ok = true;
          for (let k = 1; k <= steps && ok; k++) {
            const px = sx + ((x - sx) * k) / steps, pz = sz + ((z - sz) * k) / steps;
            ok = !insideBox(this.map.index, px, this.heightAt(px, pz) + 0.9, pz, 0.35);
          }
          if (!ok) continue;
          const rest = o.call(this, x, z, tx, tz, budget);
          return rest ? [{ x, z }, ...rest] : [{ x, z }];
        }
        return o.call(this, sx, sz, tx, tz, budget);
      };
    } else throw new Error("unknown patch " + n);
  }
}

// Copy of Bots.stepMove (bots.ts ~line 778) with configurable probe offsets.
function makeStepMove(offs: number[]) {
  return function (this: any, p: any, b: any, mx: number, mz: number, speed: number, dt: number) {
    const room = this.room;
    if (!mx && !mz) { p.moving = false; b.progT = 0; b.progX = p.x; b.progZ = p.z; return; }
    const base = Math.atan2(mx, mz);
    let stepped = false;
    for (const off of offs) {
      const a = base + off;
      const nx = p.x + Math.sin(a) * speed * dt, nz = p.z + Math.cos(a) * speed * dt;
      const ny = this.height(nx, nz);
      if (ny < WATER_LEVEL - 0.7 || ny - p.y > 0.8 || insideBox(room.map.index, nx, ny + 0.9, nz, 0.35)) continue;
      p.x = nx; p.z = nz; p.y = ny; stepped = true; break;
    }
    p.moving = stepped;
    if (b.unstick > 0) b.unstick -= dt;
    b.progT += dt;
    if (b.progT < 1.2) return;
    const moved = Math.hypot(p.x - b.progX, p.z - b.progZ);
    b.progT = 0; b.progX = p.x; b.progZ = p.z;
    if (moved > speed * 0.25) { b.stuckN = 0; return; }
    b.stuckN++;
    b.replan = true;
    if (b.stuckN >= 2) {
      const a = Math.random() * Math.PI * 2, r = 4 + Math.random() * 5;
      const spot = this.nav().nearestWalkable(p.x + Math.sin(a) * r, p.z + Math.cos(a) * r, 4);
      if (spot) { b.ux = spot.x; b.uz = spot.z; b.unstick = 1.6; b.path = null; }
      if (!p.team) this.pickWaypoint(b);
    }
  };
}
