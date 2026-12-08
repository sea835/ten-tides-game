// Sinh vector đối chiếu cho Core/Weapons (C#): chạy hàm TS gốc với đầu vào cố định (PRNG hạt giống cố định) rồi ghi
// apps/unity/CoreTests~/Vectors/weapons.json. Không nằm trong package.json: chạy tay `npx tsx scripts/unity/vectors/weapons.ts`.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import {
  ATTACHMENT_IDS,
  SIGHT_IDS,
  STREAK_WEAPONS,
  WEAPON,
  WEAPONS,
  adsTime,
  attachmentFits,
  bulletAt,
  bulletDrop,
  bulletSteps,
  falloff,
  flightDistance,
  flightTime,
  hitPart,
  hitboxHeight,
  maxRangeOf,
  projectileAt,
  SIGHTS,
  sightFits,
  slotsFor,
  weaponDrop,
  withAttachments,
  zoomOf,
  type WeaponDef,
} from "../../../packages/content/src/battleItems.ts";
import { loadoutAtts, loadoutOptions, validateLoadout, LOADOUT_SLOTS, type LoadoutSlot } from "../../../packages/content/src/loadout.ts";
import { SKIN_WEAPON_IDS } from "../../../packages/content/src/skins.ts";
import { minigunRpm } from "../../../packages/content/src/streaks.ts";
import { heatShot, newHeat, shimmerLevel, smokeRate } from "../../../apps/client/src/game/battle/barrelHeat.ts";
import { landKick, newInertia, resetInertia, springTo, updateInertia, type Spring1 } from "../../../apps/client/src/game/battle/viewInertia.ts";
import { addAmmo, magSize, reloadDone, reloadStep, reloadTime, type GunSlot } from "../../../apps/server/src/battle/kit.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/weapons.json");
const SHOOTER = join(REPO_ROOT, "apps/client/src/game/battle/Shooter.tsx");

// PRNG mulberry32, hạt cố định: mọi lần chạy ra cùng một bộ vector.
function rng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const R = rng(20260612);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));
const num = (lo: number, hi: number) => lo + R() * (hi - lo);

const ALL: WeaponDef[] = [...WEAPONS, ...STREAK_WEAPONS];
const byId = (id: string): WeaponDef => {
  const d = WEAPON.get(id);
  if (!d) throw new Error(`không có súng ${id}`);
  return d;
};

// Hàm `recoilFor` nằm trong Shooter.tsx, file đó không import được ngoài trình duyệt (kéo theo net.ts, import.meta.env).
// Lấy đúng đoạn mã nguồn gốc, bỏ `export`, rồi bỏ kiểu bằng esbuild (tsx đi kèm sẵn) và chạy.
function shooterSource(): { src: string; cut: (start: string) => string } {
  const src = readFileSync(SHOOTER, "utf8");
  const cut = (start: string) => {
    const i = src.indexOf(start);
    if (i < 0) throw new Error(`không thấy "${start}" trong Shooter.tsx`);
    const end = src.indexOf("\n}\n", i);
    return src.slice(i, end + 3);
  };
  return { src, cut };
}
function transpile(body: string): string {
  const esbuild = createRequire(join(REPO_ROOT, "node_modules/tsx/package.json"))("esbuild") as typeof import("esbuild");
  return esbuild.transformSync(body.replace(/export /g, ""), { loader: "ts" }).code;
}
function extractRecoil(): { recoilFor: (def: WeaponDef, shot: number, st: object) => { up: number; side: number }; RECOIL_SCALE: number } {
  const { src, cut } = shooterSource();
  const scale = /const RECOIL_SCALE = [^;]+;/.exec(src);
  if (!scale) throw new Error("không thấy RECOIL_SCALE");
  const js = transpile([scale[0], cut("function weaponSeed("), cut("export function recoilFor(")].join("\n"));
  return new Function(`${js}\nreturn { recoilFor, RECOIL_SCALE };`)();
}
/** zeroRange (Shooter.tsx) cần SIGHTS và maxRangeOf: truyền vào qua tham số. */
function extractZeroRange(): (def: WeaponDef, sight: string) => { base: number; max: number } {
  const { cut } = shooterSource();
  const js = transpile(cut("export function zeroRange("));
  return new Function("SIGHTS", "maxRangeOf", `${js}\nreturn zeroRange;`)(SIGHTS, maxRangeOf);
}

/** Chạy `fn` với Math.random trả lần lượt các giá trị `draws` (để so với C# đúng cùng nguồn ngẫu nhiên). */
function withDraws<T>(draws: number[], fn: () => T): T {
  const orig = Math.random;
  let i = 0;
  Math.random = () => {
    if (i >= draws.length) throw new Error("hết số ngẫu nhiên đã ghi");
    return draws[i++]!;
  };
  try {
    return fn();
  } finally {
    Math.random = orig;
  }
}

const STANCES = [
  { aiming: false, crouching: false, prone: false, moving: false, airborne: false },
  { aiming: true, crouching: false, prone: false, moving: false, airborne: false },
  { aiming: false, crouching: true, prone: false, moving: true, airborne: false },
  { aiming: true, crouching: false, prone: true, moving: false, airborne: false },
  { aiming: false, crouching: false, prone: false, moving: true, airborne: true },
];

type Kit = Record<string, unknown> & { ammo: Map<string, number> };
const SLOT_KEYS: Record<GunSlot, { w: string; mag: string; att: string; sight: string }> = {
  primary1: { w: "primary1", mag: "mag1", att: "att1", sight: "sight1" },
  primary2: { w: "primary2", mag: "mag2", att: "att2", sight: "sight2" },
  pistol: { w: "pistol", mag: "magP", att: "attP", sight: "sightP" },
};
function makeKit(slot: GunSlot, def: WeaponDef, att: string, mag: number, reserve: number, flipped: boolean): Kit {
  const k = SLOT_KEYS[slot];
  const kit: Kit = {
    primary1: "",
    primary2: "",
    pistol: "",
    mag1: 0,
    mag2: 0,
    magP: 0,
    att1: "",
    att2: "",
    attP: "",
    sight1: "",
    sight2: "",
    sightP: "",
    active: slot,
    reloading: false,
    ammo: new Map([[def.ammo, reserve]]),
  };
  kit[k.w] = def.id;
  kit[k.mag] = mag;
  kit[k.att] = att;
  if (flipped) reloadDone(kit as never, slot);
  return kit;
}
const magOfKit = (kit: Kit, slot: GunSlot) => kit[SLOT_KEYS[slot].mag] as number;
const slotFor = (def: WeaponDef): GunSlot => (def.class === "pistol" ? "pistol" : "primary1");

function randomAttList(): string {
  const ids: string[] = [];
  const n = int(0, 4);
  for (let i = 0; i < n; i++) ids.push(pick([...ATTACHMENT_IDS, "bogus"]));
  if (R() < 0.2 && ids.length) ids.push(ids[0]!); // trùng để kiểm tra
  return ids.join(",");
}

function main() {
  const { recoilFor, RECOIL_SCALE } = extractRecoil();
  const zeroRange = extractZeroRange();
  const vectors: Record<string, unknown[]> = {};

  // --- súng, tầm bắn, giảm sát thương ---
  vectors.adsTime = ALL.map((d) => ({ weapon: d.id, out: adsTime(d) }));
  vectors.maxRange = ALL.map((d) => ({ weapon: d.id, out: maxRangeOf(d) }));
  vectors.falloff = ALL.flatMap((d) =>
    [0.5, 1.5, 2.5].map((k) => {
      const distance = d.range * k;
      return { weapon: d.id, distance, out: falloff(d, distance) };
    }),
  );

  // --- đường đạn ---
  vectors.bulletSteps = ALL.map((d) => {
    const max = maxRangeOf(d);
    return { velocity: d.velocity, max, out: bulletSteps(d.velocity, max) };
  });
  vectors.bulletAt = Array.from({ length: 10 }, () => {
    const o = [num(-50, 50), num(0, 30), num(-50, 50)];
    const dir = [num(-1, 1), num(-1, 1), num(-1, 1)];
    const l = Math.hypot(dir[0]!, dir[1]!, dir[2]!) || 1;
    const d = dir.map((v) => v / l);
    const velocity = num(60, 950);
    const s = num(0, 500);
    return { o, d, velocity, s, out: bulletAt(o as [number, number, number], d as [number, number, number], velocity, s) };
  });
  vectors.bulletDrop = Array.from({ length: 6 }, () => {
    const velocity = num(60, 950);
    const s = num(0, 500);
    return { velocity, s, out: bulletDrop(velocity, s) };
  });
  vectors.flight = ALL.flatMap((d) =>
    [0.3, 1].map((k) => {
      const s = maxRangeOf(d) * k;
      const t = flightTime(d.velocity, s, d.boost);
      const o = [0, 1.5, 0];
      const dir = [0.6, 0.0, 0.8];
      return {
        weapon: d.id,
        s,
        o,
        d: dir,
        flightTime: t,
        flightDistance: flightDistance(d.velocity, t, d.boost),
        weaponDrop: weaponDrop(d, s),
        point: projectileAt(o as [number, number, number], dir as [number, number, number], d.velocity, s, d.boost),
      };
    }),
  );

  // --- trúng vùng đầu / thân ---
  vectors.hitPart = Array.from({ length: 20 }, (_, i) => {
    const claim = i % 3 === 0 ? "body" : "head";
    const crouch = R() < 0.5;
    const targetY = num(0, 2);
    const headBottom = targetY + (crouch ? 1.12 : 1.62) - 0.15;
    // Nửa số ca nằm đúng ngưỡng đáy cầu đầu (biên trên / dưới một chút).
    const py = i % 2 === 0 ? headBottom : headBottom + pick([-1e-9, 1e-9, -0.2, 0.2]);
    return { claim, py, targetY, crouch, out: hitPart(claim, py, targetY, crouch) };
  });
  vectors.zeroRange = ALL.flatMap((d) => ["", "reddot", "x4"].map((sight) => ({ weapon: d.id, sight, out: zeroRange(d, sight) })));
  vectors.hitboxHeight = [false, true].map((crouch) => ({ crouch, out: hitboxHeight(crouch) }));

  // --- lắp ráp: phụ kiện, ống ngắm, ô đeo ---
  vectors.fit = ALL.map((d) => ({
    weapon: d.id,
    attachments: Object.fromEntries(ATTACHMENT_IDS.map((a) => [a, attachmentFits(a, d)])),
    sights: Object.fromEntries(SIGHT_IDS.map((s) => [s, sightFits(s, d)])),
    zoom: Object.fromEntries([...SIGHT_IDS, "", "bogus"].map((s) => [s, zoomOf(d, s)])),
    slots: slotsFor(d),
  }));
  vectors.withAttachments = ALL.map((d, i) => {
    const list = i % 3 === 0 ? ATTACHMENT_IDS.join(",") : randomAttList();
    const r = withAttachments(d, list);
    return {
      weapon: d.id,
      list,
      out: { mag: r.mag, reload: r.reload, recoilV: r.recoilV, recoilH: r.recoilH, spread: r.spread, suppressed: r.suppressed, flashless: r.flashless, proneRecoil: r.proneRecoil, dualMag: r.dualMag, atts: r.atts.map((a) => a.id) },
    };
  });

  // Băng mở rộng khi súng KHÔNG có extMag: round(mag × (1 + magBonus)) theo kiểu Math.round của JS (nửa lên).
  vectors.withAttachmentsNoExtMag = [7, 10, 13, 30, 47, 60].flatMap((mag) =>
    ["extmag", "extmag,extquick", "quickmag,extmag"].map((list) => {
      const d: WeaponDef = { ...byId("ump45"), mag, extMag: undefined } as WeaponDef;
      const r = withAttachments(d, list);
      return { weapon: "ump45", mag, list, out: { mag: r.mag, reload: r.reload, dualMag: r.dualMag, atts: r.atts.map((a) => a.id) } };
    }),
  );

  // --- thay đạn (kit.ts gốc, dùng chính các hàm xuất của module) ---
  vectors.reloadTime = ALL.flatMap((d) =>
    [false, true].map((flipped) => {
      const slot = slotFor(d);
      const att = randomAttList();
      const kit = makeKit(slot, d, att, 0, 0, flipped);
      return { weapon: d.id, atts: att, flipped, out: reloadTime(kit as never, slot) };
    }),
  );
  vectors.reloadStep = ALL.map((d) => {
    const slot = slotFor(d);
    const att = randomAttList();
    const cap = withAttachments(d, att).mag;
    const mag = int(0, cap);
    const reserve = int(0, 60);
    const flipped = R() < 0.5;
    const kit = makeKit(slot, d, att, mag, reserve, flipped);
    const steps = [] as { delay: number; mag: number; reserve: number; timeAfter: number }[];
    for (let s = 0; s < 4; s++) {
      const delay = reloadStep(kit as never, slot);
      steps.push({ delay, mag: magOfKit(kit, slot), reserve: kit.ammo.get(d.ammo) ?? 0, timeAfter: reloadTime(kit as never, slot) });
    }
    return { weapon: d.id, atts: att, mag, reserve, flipped, capacity: magSize(makeKit(slot, d, att, 0, 0, false) as never, slot), steps };
  });
  vectors.addAmmo = Array.from({ length: 6 }, (_, i) => {
    const current = i === 0 ? 0 : int(0, 999);
    const n = int(0, 500);
    const kit = makeKit("primary1", byId("p92"), "", 0, current, false);
    addAmmo(kit as never, "9mm", n);
    return { current, n, out: kit.ammo.get("9mm") };
  });

  // --- Minigun quay nòng, rồi bắn ---
  vectors.minigunRpm = [0, 50, 150, 300, 350, 450, 700, 900, 1200, 2000].flatMap((ms) => [
    { rpm: 1500, ms, out: minigunRpm(1500, ms) },
    { rpm: 1500, ms: ms + 0.5, out: minigunRpm(1500, ms + 0.5) },
  ]);

  // --- nhiệt nòng: chuỗi bắn rồi truy vấn khí nóng / khói ---
  vectors.heat = Array.from({ length: 10 }, () => {
    const h = newHeat();
    let t = 0;
    const ops: object[] = [];
    for (let i = 0; i < 40; i++) {
      if (R() < 0.7) {
        t += R() < 0.15 ? num(0.5, 1.2) : num(0.05, 0.4);
        const n = int(1, 3);
        const heavy = R() < 0.3;
        heatShot(h, t, n, heavy);
        ops.push({ t: "shot", at: t, n, heavy });
      } else {
        const at = t + num(0, 3);
        ops.push({ t: "query", at, out: { shimmer: shimmerLevel(h, at), smoke: smokeRate(h, at) } });
      }
    }
    return { ops };
  });

  // --- quán tính súng trước mặt ---
  vectors.springTo = Array.from({ length: 16 }, () => {
    const sp: Spring1 = { x: num(-1, 1), v: num(-3, 3) };
    const target = num(-0.5, 0.5);
    const dt = pick([1 / 240, 1 / 60, 1 / 30, num(0.001, 0.1)]);
    const w = num(5, 20);
    const zeta = pick([0.3, 0.5, 0.8, 0.999, num(0, 1)]);
    const input = { sp: { ...sp }, target, dt, w, zeta };
    springTo(sp, target, dt, w, zeta);
    return { ...input, out: { x: sp.x, v: sp.v } };
  });
  vectors.inertia = Array.from({ length: 10 }, () => {
    const s = newInertia();
    let yaw = num(0, 6);
    let pitch = num(-0.5, 0.5);
    const ops: object[] = [];
    for (let i = 0; i < 60; i++) {
      const r = R();
      if (i === 0 || r < 0.02) {
        yaw = num(0, 6);
        pitch = num(-0.5, 0.5);
        resetInertia(s, yaw, pitch);
        ops.push({ op: "reset", yaw, pitch, out: snap(s) });
      } else if (r < 0.08) {
        const power = num(0, 1);
        const rnd = R();
        withDraws([rnd], () => landKick(s, power));
        ops.push({ op: "land", power, rnd, out: snap(s) });
      } else {
        const dt = pick([1 / 240, 1 / 60, 1 / 30, num(0.002, 0.05)]);
        yaw += num(-0.4, 0.4);
        pitch += num(-0.2, 0.2);
        const vx = num(-8, 8);
        const vy = num(-6, 6);
        const vz = num(-8, 8);
        const aim = pick([0, 1, num(0, 1)]);
        const airborne = R() < 0.3;
        updateInertia(s, dt, yaw, pitch, vx, vy, vz, aim, airborne);
        ops.push({ op: "update", dt, yaw, pitch, vx, vy, vz, aim, airborne, out: snap(s) });
      }
    }
    return { ops };
  });

  // --- giật: một loạt bắn, mỗi phát một tư thế và hai số ngẫu nhiên gốc ---
  vectors.recoil = ALL.flatMap((d, i) =>
    [0, 1, 4, 9].map((shot) => {
      const st = STANCES[(i + shot) % STANCES.length]!;
      const draws = [R(), R()];
      const out = withDraws(draws, () => recoilFor(d, shot, st));
      return { weapon: d.id, shot, stance: st, draws, out };
    }),
  );
  vectors.recoilScale = [{ out: RECOIL_SCALE }];

  // --- Gunsmith: lựa chọn và kiểm tra bộ lắp ráp ---
  vectors.loadoutOptions = ALL.map((d) =>
    ({
      weapon: d.id,
      out: Object.fromEntries(LOADOUT_SLOTS.map((slot: LoadoutSlot) => [slot, loadoutOptions(d.id, slot)])),
    }),
  );
  const validCases: { weapon: string; raw: Record<string, string> }[] = [
    { weapon: "m416", raw: { muzzle: "comp", grip: "vgrip", mag: "extmag", stock: "tacstock", sight: "x4" } },
    { weapon: "m416", raw: { muzzle: "choke" } },
    { weapon: "minigun", raw: {} },
    { weapon: "zzz", raw: {} },
    { weapon: "p92", raw: { sight: "x4" } },
    { weapon: "p92", raw: { muzzle: "suppressor", mag: "extmag" } },
    { weapon: "kar98k", raw: { mag: "extmag" } },
    { weapon: "deagle", raw: { mag: "dualmag" } },
    { weapon: "akm", raw: {} },
    { weapon: "akm", raw: { foo: "bar", grip: "" } },
    { weapon: "awm", raw: { grip: "bipod", stock: "cheekpad", sight: "x20" } },
    { weapon: "s686", raw: { muzzle: "choke", grip: "vgrip" } },
  ];
  vectors.validateLoadout = validCases.map(({ weapon, raw }) => {
    const r = validateLoadout(weapon, raw);
    return r.ok ? { weapon, raw, out: { ok: true, loadout: r.loadout } } : { weapon, raw, out: { ok: false, reason: r.reason } };
  });
  vectors.loadoutAtts = [
    { muzzle: "comp", grip: "vgrip", mag: "extmag", stock: "tacstock", sight: "x4" },
    { muzzle: "", grip: "", mag: "", stock: "", sight: "x8" },
    { muzzle: "suppressor", grip: "", mag: "quickmag", stock: "", sight: "" },
    { muzzle: "", grip: "bipod", mag: "", stock: "cheekpad", sight: "" },
  ].map((loadout) => ({ loadout, out: loadoutAtts(loadout) }));

  // --- ghi file ---
  const count = Object.values(vectors).reduce((n, xs) => n + xs.length, 0);
  const doc = {
    generator: "scripts/unity/vectors/weapons.ts",
    seed: 20260612,
    count,
    gunsmithIds: SKIN_WEAPON_IDS,
    attachmentIds: ATTACHMENT_IDS,
    sightIds: SIGHT_IDS,
    weapons: ALL.map((d) => d.id),
    ...vectors,
  };
  // Không để NaN / Infinity lọt vào JSON (JSON.stringify sẽ biến thành null một cách im lặng).
  const bad = JSON.stringify(doc).match(/null/);
  if (bad) throw new Error("vector có giá trị null (NaN/Infinity?)");
  mkdirSync(dirname(OUT), { recursive: true });
  writeFileSync(OUT, JSON.stringify(doc, null, 1) + "\n");
  console.log(`ghi ${count} vector vào ${OUT}`);
}

function snap(s: { x: number; y: number; z: number; rx: number; ry: number; rz: number }) {
  return { x: s.x, y: s.y, z: s.z, rx: s.rx, ry: s.ry, rz: s.rz };
}

main();
