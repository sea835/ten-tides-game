// Sinh vector đối chiếu cho đoán sát thương phía client (Core/Fire/ServerHits.Resolve + Core/Fire/Damage.Apply) theo luật
// đạn 09/12 (docs/SERVER-RULES-1209.md): bộ phận trúng (wounds.ts hitZone), sát thương theo bộ phận và năng lượng
// (shotDamage), giáp theo bộ phận (zoneArmor), shotgun dồn nhiều viên và chọn bộ phận giáp nhận nhiều nhất.
// Chạy: npx tsx scripts/unity/vectors/shotDamage.ts  →  apps/unity/CoreTests~/Vectors/shotDamage.json
//
// BattleRoom (apps/server) là lớp Colyseus, không gọi riêng được: hàm `serverShot` dưới đây chép đúng vòng điểm trúng
// (BattleRoom.ts dòng 1362–1400), phần chọn bộ phận cho giáp (dòng 1427–1436) và `damage` (dòng 1520–1545), còn mọi
// hàm luật (checkBodyPoint, bulletAt, hitZone, shotDamage, zoneArmor, ARMOR, HELMETS, JUGGERNAUT) import từ nguồn thật.
// Phần dò tường (dòng 1325–1360) cần thế giới map nên vector cho sẵn `stops` (quãng găm, các vách đã xuyên, viên nảy).
// Ngẫu nhiên có hạt giống cố định (mulberry32): chạy lại cho ra đúng file này.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { ARMOR, HELMETS, STREAK_WEAPONS, WEAPONS, bulletAt, bulletDrop, maxRangeOf, type WeaponDef } from "../../../packages/content/src/battleItems.ts";
import { checkBodyPoint, proneParts, type BodyPose } from "../../../packages/content/src/squad.ts";
import { hitZone, shotDamage, zoneArmor, type HitZone } from "../../../packages/content/src/wounds.ts";
import { JUGGERNAUT } from "../../../packages/content/src/streaks.ts";

type V3 = [number, number, number];

function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const rnd = mulberry32(20261210);
const between = (a: number, b: number) => a + (b - a) * rnd();
const pick = <T>(xs: readonly T[]): T => xs[Math.floor(rnd() * xs.length)]!;

// Tua lại được (lag comp) thì dung sai hẹp như server (apps/server/src/battle/lagComp.ts LAG_SLACK).
const LAG_SLACK = 0.5;
const WALL_SLACK = 0.6; // HITBOX.wallSlack

interface Stop { wall: number; pens: { s: number; mult: number }[]; rico: null | { s: number; p: V3; d: V3; len: number; mult: number } }
interface Target { id: string; team: string; alive: boolean; pose: BodyPose }
interface Hit { target: string; part: "head" | "body"; d: number; ray: number }
interface Kit { hp: number; jugg: boolean; helmet: number; helmetHp: number; armor: number; armorHp: number }

/** Chép BattleRoom.shootRays dòng 1362–1400 (vòng điểm trúng) với stops cho sẵn. */
function serverShot(def: WeaponDef, o: V3, rays: V3[], hits: Hit[], stops: Stop[], shooter: string, team: string, tuned: boolean, players: Map<string, Target>) {
  const maxRange = maxRangeOf(def);
  const dirs = rays.slice(0, def.pellets).map((r) => {
    const l = Math.hypot(r[0], r[1], r[2]) || 1;
    return [r[0] / l, r[1] / l, r[2] / l] as V3;
  });
  const dealt = new Map<string, { amount: number; head: boolean; d: number; zones: Map<HitZone, number> }>();
  const hitRay = new Map<number, number>();
  for (const h of hits) {
    const d = dirs[h.ray];
    const target = players.get(h.target);
    if (!d || !target || !target.alive || h.target === shooter || hitRay.has(h.ray)) continue;
    if (team && target.team === team) continue;
    if (h.d > maxRange) continue;
    const body = target.pose;
    const slack = tuned ? LAG_SLACK : undefined;
    const rico = stops[h.ray]!.rico;
    let pt = bulletAt(o, d, def.velocity, h.d);
    let check = h.d <= stops[h.ray]!.wall + WALL_SLACK ? checkBodyPoint(pt, body, h.part === "head", slack) : null;
    let bounce = 1;
    if (!check && rico && h.d > rico.s && h.d <= rico.s + rico.len + WALL_SLACK) {
      const k = h.d - rico.s;
      pt = [rico.p[0] + rico.d[0] * k, rico.p[1] + rico.d[1] * k, rico.p[2] + rico.d[2] * k];
      check = checkBodyPoint(pt, body, h.part === "head", slack);
      bounce = rico.mult;
    }
    if (!check) continue;
    const head = check.head;
    const zone = hitZone(pt, body, head);
    hitRay.set(h.ray, bounce < 1 ? rico!.s : h.d);
    let through = bounce;
    for (const pen of stops[h.ray]!.pens) if (pen.s < h.d) through *= pen.mult;
    const amount = shotDamage(def, h.d, zone, through);
    const prev = dealt.get(h.target);
    const zones = prev?.zones ?? new Map<HitZone, number>();
    zones.set(zone, (zones.get(zone) ?? 0) + amount);
    dealt.set(h.target, { amount: (prev?.amount ?? 0) + amount, head: (prev?.head ?? false) || head, d: h.d, zones });
  }
  const ends: V3[] = dirs.map((d, i) => bulletAt(o, d, def.velocity, hitRay.get(i) ?? stops[i]!.wall));
  const out = [];
  for (const [target, hit] of dealt) {
    // Dòng 1429–1434: có viên vào đầu thì đầu; không thì bộ phận nhận nhiều nhất.
    let zone: HitZone = "chest";
    let most = -1;
    for (const [z, a] of hit.zones) if (a > most) [zone, most] = [z, a];
    if (hit.head) zone = "head";
    out.push({ target, amount: hit.amount, head: hit.head, d: hit.d, zone });
  }
  return { dealt: out, hitRay: [...hitRay.entries()], ends };
}

/** Chép BattleRoom.damage dòng 1520–1545 (phần số học; người chơi trong xe không xét). */
function damage(kit: Kit, raw: number, part: HitZone) {
  let amount = kit.jugg ? raw / JUGGERNAUT.soak : raw;
  let armor = false;
  if (part === "head" && kit.helmet > 0) {
    const spec = HELMETS[kit.helmet - 1]!;
    const blocked = amount * spec.absorb;
    amount -= blocked;
    kit.helmetHp = Math.max(0, kit.helmetHp - Math.round(blocked * 1.5));
    if (kit.helmetHp <= 0) kit.helmet = 0;
    armor = true;
  } else if (zoneArmor(part) === "vest" && kit.armor > 0) {
    const spec = ARMOR[kit.armor - 1]!;
    const blocked = amount * spec.absorb;
    amount -= blocked;
    kit.armorHp = Math.max(0, kit.armorHp - Math.round(blocked * 1.5));
    if (kit.armorHp <= 0) kit.armor = 0;
    armor = true;
  }
  kit.hp = Math.max(0, kit.hp - Math.max(1, Math.round(amount)));
  return { amount, armor, killed: kit.hp <= 0 };
}

function randomPose(x: number, z: number): BodyPose {
  const prone = rnd() < 0.18;
  const crouch = !prone && rnd() < 0.3;
  const lean = prone ? 0 : pick([0, 0, -1, 1, between(-1, 1)]);
  return { x, y: between(0, 4), z, rotY: between(-Math.PI, Math.PI), crouch, prone, lean };
}

/** Điểm nhắm trên thân: đầu (cờ claim head) hoặc một chỗ ngẫu nhiên trên thân / tay / chân. */
function aimPoint(b: BodyPose): { p: V3; head: boolean } {
  if (b.prone) {
    const { head, a, c } = proneParts(b);
    if (rnd() < 0.2) return { p: [head[0] + between(-0.08, 0.08), head[1] + between(-0.08, 0.08), head[2] + between(-0.08, 0.08)], head: true };
    const u = rnd();
    return { p: [a[0] + (c[0] - a[0]) * u + between(-0.3, 0.3), a[1] + between(-0.15, 0.15), a[2] + (c[2] - a[2]) * u + between(-0.3, 0.3)], head: false };
  }
  const headY = b.crouch ? 1.12 : 1.62;
  const rx = Math.cos(b.rotY);
  const rz = -Math.sin(b.rotY);
  const lean = (b.lean ?? 0) * 0.35;
  if (rnd() < 0.15) return { p: [b.x + rx * lean + between(-0.08, 0.08), b.y + headY + between(-0.1, 0.1), b.z + rz * lean + between(-0.08, 0.08)], head: true };
  // Nửa số phát vào khoảng thân (bụng – cổ), nửa còn lại rải cả tay chân.
  const torso = rnd() < 0.5;
  const h = torso ? between(0.85, 1.5) * (headY / 1.62) : between(0.05, headY - 0.1);
  const side = torso ? between(-0.28, 0.28) : between(-0.45, 0.45);
  const k = (h / headY) * lean;
  return { p: [b.x + rx * (side + k), b.y + h, b.z + rz * (side + k)], head: false };
}

/** Hướng bắn và quãng s sao cho bulletAt(o, d, v, s) = P (bù rơi đạn). */
function aimAt(o: V3, p: V3, v: number): { d: V3; s: number } {
  let s = Math.hypot(p[0] - o[0], p[1] - o[1], p[2] - o[2]);
  for (let i = 0; i < 8; i++) {
    const dy = p[1] - o[1] + bulletDrop(v, s);
    s = Math.hypot(p[0] - o[0], dy, p[2] - o[2]);
  }
  const dy = p[1] - o[1] + bulletDrop(v, s);
  return { d: [(p[0] - o[0]) / s, dy / s, (p[2] - o[2]) / s], s };
}

const GUNS = [...WEAPONS, ...STREAK_WEAPONS].filter((w) => !w.explosive);
const cases: unknown[] = [];
const zoneCount: Record<string, number> = {};

for (let n = 0; n < 400; n++) {
  const def = n < GUNS.length ? GUNS[n]! : pick(GUNS);
  const o: V3 = [between(-5, 5), between(1, 3), between(-5, 5)];
  const team = pick(["", "red", "blue"]);
  const tuned = rnd() < 0.5;
  const maxRange = maxRangeOf(def);
  const near = def.class === "shotgun" ? between(2, 25) : between(3, Math.min(maxRange, 420));
  const players = new Map<string, Target>();
  const nTargets = rnd() < 0.2 ? 2 : 1;
  for (let t = 0; t < nTargets; t++) {
    const ang = between(-Math.PI, Math.PI);
    const r = near * between(0.85, 1.15);
    const enemyTeam = team && rnd() < 0.08 ? team : team === "red" ? "blue" : "red";
    players.set("p" + t, { id: "p" + t, team: enemyTeam, alive: rnd() > 0.04, pose: randomPose(o[0] + Math.sin(ang) * r, o[2] + Math.cos(ang) * r) });
  }
  const ids = [...players.keys()];
  const rays: V3[] = [];
  const hits: Hit[] = [];
  const stops: Stop[] = [];
  for (let k = 0; k < def.pellets; k++) {
    const tid = pick(ids);
    const tg = players.get(tid)!;
    const aim = aimPoint(tg.pose);
    const { d, s } = aimAt(o, aim.p, def.velocity);
    const scale = between(0.5, 3);
    rays.push([d[0] * scale, d[1] * scale, d[2] * scale]);
    const st: Stop = { wall: maxRange, pens: [], rico: null };
    const kind = rnd();
    let claimD = s + between(-0.04, 0.04);
    if (kind < 0.12) st.wall = s * between(0.3, 1.1); // tường trước người (thường bị loại)
    else if (kind < 0.4) st.pens.push({ s: s * between(0.2, 0.95), mult: between(0.3, 0.97) });
    else if (kind < 0.5) {
      // Viên nảy: găm ở 60% quãng, nảy từ một điểm lệch về phía người.
      st.wall = s * 0.6;
      const q: V3 = [aim.p[0] + between(-4, 4), aim.p[1] + between(-0.5, 1.5), aim.p[2] + between(-4, 4)];
      const l = Math.hypot(aim.p[0] - q[0], aim.p[1] - q[1], aim.p[2] - q[2]) || 1;
      st.rico = { s: st.wall, p: q, d: [(aim.p[0] - q[0]) / l, (aim.p[1] - q[1]) / l, (aim.p[2] - q[2]) / l], len: l + between(-0.5, 3), mult: 0.6 };
      claimD = st.wall + l;
    }
    stops.push(st);
    const r = rnd();
    if (r < 0.05) continue; // không báo trúng tia này
    const part = r < 0.1 ? (aim.head ? "body" : "head") : aim.head ? "head" : "body";
    hits.push({ target: rnd() < 0.03 ? "me" : tid, part, d: r > 0.97 ? maxRange + 1 : claimD, ray: k });
    if (rnd() < 0.03) hits.push({ target: tid, part, d: claimD, ray: k }); // báo trùng tia
  }
  const out = serverShot(def, o, rays, hits, stops, "me", team, tuned, players);
  const kits: Record<string, Kit> = {};
  const after = [];
  for (const dl of out.dealt) {
    const helmet = Math.floor(rnd() * 4);
    const armor = Math.floor(rnd() * 4);
    const kit: Kit = {
      hp: Math.round(between(1, 100)),
      jugg: rnd() < 0.1,
      helmet,
      helmetHp: helmet ? Math.round(between(1, HELMETS[helmet - 1]!.durability)) : 0,
      armor,
      armorHp: armor ? Math.round(between(1, ARMOR[armor - 1]!.durability)) : 0,
    };
    kits[dl.target] = { ...kit };
    const res = damage(kit, dl.amount, dl.zone);
    zoneCount[dl.zone] = (zoneCount[dl.zone] ?? 0) + 1;
    after.push({ target: dl.target, result: res, kit, hitKind: res.killed ? "kill" : dl.head ? "head" : "body", hitAmount: Math.round(res.amount) });
  }
  cases.push({
    weapon: { id: def.id, class: def.class, ammo: def.ammo, damage: def.damage, pellets: def.pellets, range: def.range, velocity: def.velocity, headshot: def.headshot },
    o,
    rays,
    hits,
    stops,
    team,
    tuned,
    players: [...players.values()],
    expect: { ...out, kits, after },
  });
}

const here = path.dirname(fileURLToPath(import.meta.url));
const outPath = path.resolve(here, "../../../apps/unity/CoreTests~/Vectors/shotDamage.json");
fs.writeFileSync(outPath, JSON.stringify({ note: "Sinh bởi scripts/unity/vectors/shotDamage.ts. Không sửa tay.", cases }));
const dealtN = cases.reduce((a: number, c) => a + (c as { expect: { dealt: unknown[] } }).expect.dealt.length, 0);
console.error(`wrote ${cases.length} cases (${dealtN} dealt) to ${outPath}`);
console.error("zones:", JSON.stringify(zoneCount));
