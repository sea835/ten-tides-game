// Sinh vector đối chiếu cho validator tài khoản Core/Account (C#): apps/unity/CoreTests~/Vectors/account.json.
// Chạy tay: `npx tsx scripts/unity/vectors/account.ts`. Chạy lại phải ra cùng tệp.
// Mỗi ca ghi thêm "message": thông báo của lỗi đầu tiên mà zod trả về (null khi hợp lệ), để C# so cả thông báo.
// Import trực tiếp zod schema từ máy chủ (apps/server/src/api/schemas.ts) để vector khớp chính xác quy ước server.
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { Username, Password, Credentials } from "../../../apps/server/src/api/schemas.ts";

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "../../..");
const OUT = join(REPO_ROOT, "apps/unity/CoreTests~/Vectors/account.json");

// PRNG mulberry32, hạt cố định (không dùng Math.random).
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
const R = rng(20261209);
const pick = <T,>(xs: readonly T[]): T => xs[Math.floor(R() * xs.length)]!;
const int = (lo: number, hi: number) => lo + Math.floor(R() * (hi - lo + 1));

const ALPHANUM = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_.-";
const randomString = (): string => {
  const n = int(1, 24);
  let s = "";
  for (let i = 0; i < n; i++) s += pick(ALPHANUM);
  return s;
};

const fixedUsernames = [
  "hero", "a", "ab", "abc", "abcdefghijklmnopqrst", "abcdefghijklmnopqrstu",
  "héro_9", "HERO", "user.name", "user-name", "user_name", "999", " a ", "ab ",
  "a b", "a/b", "a@b", "a b c", "😀", "", "   ", "x".repeat(20), "x".repeat(21),
  "abc\n", "\tabc\n", "ab\nc", "a\nbc", "\u00a0abc\u00a0", "\ufeffabc", "\u0085abc", "ab\u3000", "Việt_Nam", "ab/", "a/",
];
const fixedPasswords = [
  "123456", "12345", "abcdef", "abcdefghijklmnopqrstuvwxyz",
  "x".repeat(128), "x".repeat(129), " 123456 ", "", "   ",
];

// Thông báo của lỗi đầu tiên (null khi hợp lệ).
const firstMessage = (r: { success: boolean; error?: { issues: { message: string }[] } }): string | null =>
  r.success ? null : (r.error?.issues[0]?.message ?? null);

type Case = { input: string; valid: boolean; message: string | null };
const usernameCase = (u: string): Case => {
  const r = Username.safeParse(u);
  return { input: u, valid: r.success, message: firstMessage(r) };
};
const passwordCase = (p: string): Case => {
  const r = Password.safeParse(p);
  return { input: p, valid: r.success, message: firstMessage(r) };
};

const usernameCases = fixedUsernames.map(usernameCase);
for (let i = 0; i < 40; i++) usernameCases.push(usernameCase(randomString()));

const passwordCases = fixedPasswords.map(passwordCase);
for (let i = 0; i < 40; i++) passwordCases.push(passwordCase(randomString()));

const credentialCases: { username: string; password: string; valid: boolean; message: string | null }[] = [];
const validUsernames = usernameCases.filter((c) => c.valid).map((c) => c.input);
const invalidUsernames = usernameCases.filter((c) => !c.valid).map((c) => c.input);
const validPasswords = passwordCases.filter((c) => c.valid).map((c) => c.input);
const invalidPasswords = passwordCases.filter((c) => !c.valid).map((c) => c.input);
for (let i = 0; i < 30; i++)
{
  credentialCases.push({
    username: pick(validUsernames.length > 0 ? validUsernames : ["hero"]),
    password: pick(validPasswords.length > 0 ? validPasswords : ["123456"]),
    valid: true,
    message: null,
  });
}
for (let i = 0; i < 30; i++)
{
  const badUser = pick(invalidUsernames.length > 0 ? invalidUsernames : ["ab"]);
  const badPass = pick(invalidPasswords.length > 0 ? invalidPasswords : ["12345"]);
  const r = Credentials.safeParse({ username: badUser, password: badPass });
  credentialCases.push({ username: badUser, password: badPass, valid: r.success, message: firstMessage(r) });
}
// Chỉ một vế sai: tên sai + mật khẩu đúng, tên đúng + mật khẩu sai (thông báo phải của vế sai).
for (let i = 0; i < 10; i++) {
  const u = pick(invalidUsernames.length > 0 ? invalidUsernames : ["ab"]);
  const p = pick(validPasswords.length > 0 ? validPasswords : ["123456"]);
  const r = Credentials.safeParse({ username: u, password: p });
  credentialCases.push({ username: u, password: p, valid: r.success, message: firstMessage(r) });
}
for (let i = 0; i < 10; i++) {
  const u = pick(validUsernames.length > 0 ? validUsernames : ["hero"]);
  const p = pick(invalidPasswords.length > 0 ? invalidPasswords : ["12345"]);
  const r = Credentials.safeParse({ username: u, password: p });
  credentialCases.push({ username: u, password: p, valid: r.success, message: firstMessage(r) });
}

const doc = {
  meta: {
    generator: "scripts/unity/vectors/account.ts",
    source: "apps/server/src/api/schemas.ts (Username, Password, Credentials)",
  },
  username: usernameCases,
  password: passwordCases,
  credentials: credentialCases,
};

const total = usernameCases.length + passwordCases.length + credentialCases.length;
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, JSON.stringify(doc, null, 2));
console.log(`ghi ${OUT}: ${total} ca (username ${usernameCases.length}, password ${passwordCases.length}, credentials ${credentialCases.length})`);
