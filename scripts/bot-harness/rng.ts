// Deterministic Math.random (mulberry32) so runs are reproducible; reseed per match.
let s = 1;
export function seedRandom(seed: number) { s = seed >>> 0 || 1; }
Math.random = () => { s = (s + 0x6d2b79f5) >>> 0; let t = s; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
