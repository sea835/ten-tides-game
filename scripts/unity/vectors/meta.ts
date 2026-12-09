// Sinh vector đối chiếu cho Core/Meta (progression.ts, skins.ts): cấp bậc XP, thẻ tên/huy hiệu,
// danh mục skin, lượt quay gacha có bảo hiểm.
// Chạy: npx tsx scripts/unity/vectors/meta.ts → apps/unity/CoreTests~/Vectors/meta.json
// Ngẫu nhiên có hạt giống cố định (mulberry32), không dùng Math.random: chạy lại cho ra đúng file này.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import {
  XP_AWARD, SHIP_DAMAGE_XP_STEP, isXpKind, rankOf, rankDef, rankProgress,
  isUnlocked, unlockText, canUseCard, canUseEmblem,
  RANKS, CALLING_CARDS, EMBLEMS,
  type CallingCardDef, type EmblemDef, type UnlockRule,
} from "../../../packages/content/src/progression.ts";
import {
  SKIN_RARITIES, RARITY, rarityRank, SKINS, SKIN, SKIN_WEAPON_IDS, skinFitsWeapon,
  GACHA, gachaCost, rollSkins, type SkinDef, type PityState, type RollResult,
} from "../../../packages/content/src/skins.ts";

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
const rnd = mulberry32(20261209);
const draw = () => rnd();

const enc = (v: unknown): unknown => {
  if (typeof v === "number") return Number.isFinite(v) ? v : String(v);
  if (Array.isArray(v)) return v.map(enc);
  if (v && typeof v === "object") return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, enc(x)]));
  return v;
};

type Case = { fn: string; input: unknown; expect: unknown };
const cases: Case[] = [];

// ---------- ngưỡng quân hàm (tính riêng để kiểm tra rankOf/rankProgress) ----------
function rankThreshold(i: number): number {
  if (i <= 0) return 0;
  return Math.round((800 * i + 260 * i ** 2.1) / 100) * 100;
}
const thresholds = RANKS.map((_, i) => rankThreshold(i));

// ---------- rankOf ----------
for (let i = 0; i < RANKS.length; i++) {
  cases.push({ fn: "rankOf", input: { xp: thresholds[i] }, expect: { rank: i + 1 } });
  const below = i === 0 ? 0 : thresholds[i] - 1;
  cases.push({ fn: "rankOf", input: { xp: below }, expect: { rank: Math.max(1, i) } });
}
cases.push({ fn: "rankOf", input: { xp: 0 }, expect: { rank: 1 } });
cases.push({ fn: "rankOf", input: { xp: -500 }, expect: { rank: 1 } });
cases.push({ fn: "rankOf", input: { xp: 1e9 }, expect: { rank: RANKS.length } });

// ---------- rankProgress ----------
for (const xp of [0, 1, 500, 1099, 1100, 1101, 5000, 50000, thresholds[thresholds.length - 1], thresholds[thresholds.length - 1] + 1000]) {
  const p = rankProgress(xp);
  cases.push({
    fn: "rankProgress",
    input: { xp },
    expect: {
      rank: p.rank,
      into: Number.isFinite(p.into) ? p.into : null,
      span: Number.isFinite(p.span) ? p.span : null,
      ratio: Number.isFinite(p.ratio) ? p.ratio : null,
      nextRank: p.next ? p.next.rank : null,
    },
  });
}

// ---------- rankDef ----------
for (const r of [0, 1, 5, 14, 30, 31, -1, 100]) {
  const d = rankDef(r);
  cases.push({
    fn: "rankDef",
    input: { rank: r },
    expect: d ? { rank: d.rank, name: d.name, en: d.en, group: d.group, stars: d.stars, chevrons: d.chevrons, grade: d.grade, xp: d.xp } : null,
  });
}

// ---------- XP theo sự kiện ----------
for (const k of Object.keys(XP_AWARD) as (keyof typeof XP_AWARD)[]) {
  cases.push({ fn: "xpAward", input: { kind: k }, expect: XP_AWARD[k] });
}
cases.push({ fn: "xpAward", input: { kind: "khong-co" }, expect: null });

// ---------- isXpKind ----------
for (const name of ["kill", "headshot", "capture", "resupply", "repair", "revive", "shipDamage", "sink", "Kill", "KILL", "xxx", ""]) {
  cases.push({ fn: "isXpKind", input: { name }, expect: isXpKind(name) });
}

// ---------- skinFitsWeapon ----------
for (const skin of SKINS) {
  cases.push({ fn: "skinFitsWeapon", input: { skinId: skin.id, weapon: "p92" }, expect: !skin.weapon || skin.weapon === "p92" });
  const w2 = skin.weapon ?? "m416";
  cases.push({ fn: "skinFitsWeapon", input: { skinId: skin.id, weapon: w2 }, expect: true });
  cases.push({ fn: "skinFitsWeapon", input: { skinId: skin.id, weapon: "khong-co" }, expect: false });
}
cases.push({ fn: "skinFitsWeapon", input: { skinId: "khong-co", weapon: "p92" }, expect: false });

// ---------- rarityRank ----------
for (const r of SKIN_RARITIES) cases.push({ fn: "rarityRank", input: { rarity: r }, expect: rarityRank(r) });

// ---------- gachaCost ----------
cases.push({ fn: "gachaCost", input: { count: 1 }, expect: GACHA.cost1 });
cases.push({ fn: "gachaCost", input: { count: 10 }, expect: GACHA.cost10 });

// ---------- isUnlocked ----------
const ownedCommon = SKINS.filter((s) => s.rarity === "common").map((s) => s.id);
const ownedEpic = SKINS.filter((s) => s.rarity === "epic").map((s) => s.id);
const ownedLegendary = SKINS.filter((s) => s.rarity === "legendary").map((s) => s.id);
const unlockCases: { rule: UnlockRule; rank: number; owned: string[]; expect: boolean }[] = [
  { rule: { kind: "free" }, rank: 1, owned: [], expect: true },
  { rule: { kind: "rank", rank: 1 }, rank: 1, owned: [], expect: true },
  { rule: { kind: "rank", rank: 5 }, rank: 4, owned: [], expect: false },
  { rule: { kind: "rank", rank: 5 }, rank: 5, owned: [], expect: true },
  { rule: { kind: "rank", rank: 30 }, rank: 29, owned: [], expect: false },
  { rule: { kind: "rank", rank: 30 }, rank: 30, owned: [], expect: true },
  { rule: { kind: "skins", rarity: "common", count: 10 }, rank: 1, owned: ownedCommon, expect: true },
  { rule: { kind: "skins", rarity: "common", count: 11 }, rank: 1, owned: ownedCommon, expect: true },
  { rule: { kind: "skins", rarity: "common", count: 12 }, rank: 1, owned: ownedCommon, expect: false },
  { rule: { kind: "skins", rarity: "rare", count: 1 }, rank: 1, owned: [], expect: false },
  { rule: { kind: "skins", rarity: "rare", count: 1 }, rank: 1, owned: [SKINS.find((s) => s.rarity === "rare")!.id], expect: true },
  { rule: { kind: "skins", rarity: "epic", count: 3 }, rank: 1, owned: ownedEpic, expect: true },
  { rule: { kind: "skins", rarity: "legendary", count: 1 }, rank: 1, owned: [], expect: false },
  { rule: { kind: "skins", rarity: "legendary", count: 1 }, rank: 1, owned: ownedLegendary, expect: true },
  { rule: { kind: "skins", rarity: "legendary", count: 2 }, rank: 1, owned: ownedLegendary, expect: ownedLegendary.length >= 2 },
  // bản trùng không cộng
  { rule: { kind: "skins", rarity: "common", count: 2 }, rank: 1, owned: [ownedCommon[0], ownedCommon[0]], expect: false },
  { rule: { kind: "skins", rarity: "common", count: 2 }, rank: 1, owned: [ownedCommon[0], ownedCommon[1]], expect: true },
];
for (const c of unlockCases) {
  cases.push({ fn: "isUnlocked", input: { rule: c.rule, rank: c.rank, owned: c.owned }, expect: c.expect });
  cases.push({ fn: "unlockText", input: { rule: c.rule }, expect: unlockText(c.rule) });
}

// ---------- canUseCard / canUseEmblem ----------
const freeCard = CALLING_CARDS.find((c) => c.unlock.kind === "free")!;
const rankCard = CALLING_CARDS.find((c) => c.unlock.kind === "rank")!;
const skinCard = CALLING_CARDS.find((c) => c.unlock.kind === "skins")!;
const freeEmblem = EMBLEMS.find((e) => e.unlock.kind === "free")!;
const rankEmblem = EMBLEMS.find((e) => e.unlock.kind === "rank")!;
const skinEmblem = EMBLEMS.find((e) => e.unlock.kind === "skins")!;

cases.push({ fn: "canUseCard", input: { cardId: "", rank: 1, owned: [] }, expect: true });
cases.push({ fn: "canUseCard", input: { cardId: freeCard.id, rank: 1, owned: [] }, expect: true });
cases.push({ fn: "canUseCard", input: { cardId: rankCard.id, rank: 1, owned: [] }, expect: false });
cases.push({ fn: "canUseCard", input: { cardId: rankCard.id, rank: (rankCard.unlock as { kind: "rank"; rank: number }).rank, owned: [] }, expect: true });
cases.push({ fn: "canUseCard", input: { cardId: "khong-co", rank: 30, owned: [] }, expect: false });
if (skinCard) {
  const srule = skinCard.unlock as { kind: "skins"; rarity: string; count: number };
  const rarSkins = SKINS.filter((s) => s.rarity === srule.rarity).map((s) => s.id);
  cases.push({ fn: "canUseCard", input: { cardId: skinCard.id, rank: 1, owned: rarSkins.slice(0, srule.count) }, expect: true });
  cases.push({ fn: "canUseCard", input: { cardId: skinCard.id, rank: 1, owned: rarSkins.slice(0, Math.max(0, srule.count - 1)) }, expect: false });
}

cases.push({ fn: "canUseEmblem", input: { emblemId: "", rank: 1, owned: [] }, expect: true });
cases.push({ fn: "canUseEmblem", input: { emblemId: freeEmblem.id, rank: 1, owned: [] }, expect: true });
cases.push({ fn: "canUseEmblem", input: { emblemId: rankEmblem.id, rank: 1, owned: [] }, expect: false });
cases.push({ fn: "canUseEmblem", input: { emblemId: rankEmblem.id, rank: (rankEmblem.unlock as { kind: "rank"; rank: number }).rank, owned: [] }, expect: true });
cases.push({ fn: "canUseEmblem", input: { emblemId: "khong-co", rank: 30, owned: [] }, expect: false });
if (skinEmblem) {
  const srule = skinEmblem.unlock as { kind: "skins"; rarity: string; count: number };
  const rarSkins = SKINS.filter((s) => s.rarity === srule.rarity).map((s) => s.id);
  cases.push({ fn: "canUseEmblem", input: { emblemId: skinEmblem.id, rank: 1, owned: rarSkins.slice(0, srule.count) }, expect: true });
  cases.push({ fn: "canUseEmblem", input: { emblemId: skinEmblem.id, rank: 1, owned: rarSkins.slice(0, Math.max(0, srule.count - 1)) }, expect: false });
}

// ---------- gacha (luật quay, PRNG có seed, luồng vần chung) ----------
const drawSeq: number[] = [];
for (let i = 0; i < 200; i++) drawSeq.push(draw());
let consumed = 0;
const rng = () => drawSeq[consumed++];

type RollCall = { count: number; pityIn: PityState; results: RollResult[]; pityOut: PityState };
const rollCalls: RollCall[] = [];
let pity: PityState = { sinceEpic: 0, sinceLegendary: 0 };
function pushCall(count: number) {
  const pIn = { sinceEpic: pity.sinceEpic, sinceLegendary: pity.sinceLegendary };
  const out = rollSkins(count, pIn, rng);
  rollCalls.push({ count, pityIn: pIn, results: out.results, pityOut: { sinceEpic: out.pity.sinceEpic, sinceLegendary: out.pity.sinceLegendary } });
  pity = out.pity;
}
pushCall(1);
pushCall(10);
pity = { sinceEpic: 9, sinceLegendary: 0 }; pushCall(1); // lượt kế tiếp chắc ra sử thi trở lên
pity = { sinceEpic: 0, sinceLegendary: 59 }; pushCall(1); // lượt kế tiếp chắc ra huyền thoại
pushCall(10);
if (consumed > drawSeq.length) throw new Error("hết lượt ngẫu nhiên");

const here = path.dirname(fileURLToPath(import.meta.url));
const outPath = path.resolve(here, "../../../apps/unity/CoreTests~/Vectors/meta.json");
fs.mkdirSync(path.dirname(outPath), { recursive: true });

const payload = {
  note: "Sinh bởi scripts/unity/vectors/meta.ts. Không sửa tay.",
  constants: enc({
    xpAward: XP_AWARD,
    shipDamageXpStep: SHIP_DAMAGE_XP_STEP,
    maxRank: RANKS.length,
    gacha: { cost1: GACHA.cost1, cost10: GACHA.cost10, epicPity: GACHA.epicPity, legendaryPity: GACHA.legendaryPity },
    rarity: enc(RARITY),
    skinWeaponIds: SKIN_WEAPON_IDS,
  }),
  ranks: enc(RANKS.map((r) => ({ rank: r.rank, name: r.name, en: r.en, group: r.group, stars: r.stars, chevrons: r.chevrons, grade: r.grade, xp: r.xp }))),
  callingCards: enc(CALLING_CARDS.map((c) => ({ id: c.id, name: c.name, unlock: c.unlock, from: c.from, to: c.to, pattern: c.pattern, accent: c.accent }))),
  emblems: enc(EMBLEMS.map((e) => ({ id: e.id, name: e.name, unlock: e.unlock, shape: e.shape, color: e.color, back: e.back }))),
  skins: enc(SKINS.map((s) => ({ id: s.id, name: s.name, rarity: s.rarity, weapon: s.weapon, finish: s.finish }))),
  draws: drawSeq,
  rollCalls: enc(rollCalls),
  cases: enc(cases),
};
fs.writeFileSync(outPath, JSON.stringify(payload));

const byFn: Record<string, number> = {};
for (const c of cases) byFn[c.fn] = (byFn[c.fn] ?? 0) + 1;
console.error(`wrote ${cases.length} cases + ${rollCalls.length} roll calls to ${outPath}`);
console.error(JSON.stringify(byFn));
console.error(`gacha draws consumed=${consumed} / ${drawSeq.length}`);
