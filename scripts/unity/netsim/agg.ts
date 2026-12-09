// Gộp nhiều hạt giống của cùng một mức (tệp <mức>_s<hạt>.json do multi.sh ghi): tổng phát bắn được nhận / đã bắn, trung bình các số còn lại.
//   agg.ts <thư-mục> <mức>            một dòng văn bản
//   agg.ts --md <thư-mục> <mức...>    bảng Markdown (dán vào docs/NET-REAL.md)
import fs from "node:fs";
import path from "node:path";

const args = process.argv.slice(2).filter((a) => a !== "--");
const md = args[0] === "--md";
const [dir, ...names] = md ? args.slice(1) : args;
if (!dir || names.length === 0) {
  console.error("usage: agg.ts [--md] <thư-mục> <mức...>");
  process.exit(2);
}
const f = (n: number, d = 1) => n.toFixed(d);

function load(name: string) {
  const files = fs.readdirSync(dir!).filter((x) => x.startsWith(`${name}_s`) && x.endsWith(".json")).sort();
  const rs = files.map((x) => JSON.parse(fs.readFileSync(path.join(dir!, x), "utf8")));
  const sum = (g: (r: any) => number) => rs.reduce((a, r) => a + g(r), 0);
  const avg = (g: (r: any) => number) => (rs.length ? sum(g) / rs.length : 0);
  const fired = sum((r) => r.shots.fired);
  const acc = sum((r) => r.shots.accepted);
  const p = rs[0]?.profile;
  return {
    name,
    label: p ? `${p.name} (${p.rttMs}/${p.jitterMs}/${p.lossPercent}%)` : name,
    seeds: rs.length,
    fired,
    acc,
    per: rs.map((r) => `${f(r.shots.acceptRatio * 100)}%`).join(" "),
    dropped: sum((r) => r.shots.droppedBeforeHitTest),
    rejected: sum((r) => r.shots.rejectedByLagComp),
    rtt: avg((r) => r.serverRttEstimateMs.mean),
    rwMean: avg((r) => r.serverRewindMs?.mean ?? 0),
    rwP95: avg((r) => r.serverRewindMs?.p95 ?? 0),
    rwMax: Math.max(...rs.map((r) => r.serverRewindMs?.max ?? 0)),
    interp: avg((r) => r.remoteInterpErrorM.mean),
    interpP95: avg((r) => r.remoteInterpErrorM.p95),
    own: avg((r) => r.ownPositionDeviationM.mean),
    correct: avg((r) => r.correct.perMinute),
  };
}

const rows = names.map(load);
if (md) {
  console.log("| mức (RTT/jitter/mất) | hạt giống | bắn được nhận | từng hạt | server từ chối: bỏ trước dò / tua lại | tua lại TB / p95 / max (ms) | nội suy TB / p95 (m) | `correct`/phút |");
  console.log("|---|---|---|---|---|---|---|---|");
  for (const r of rows)
    console.log(
      `| ${r.label} | ${r.seeds} | ${r.acc}/${r.fired} (**${f((r.acc / r.fired) * 100)}%**) | ${r.per} | ${r.dropped} / ${r.rejected} | ${f(r.rwMean, 0)} / ${f(r.rwP95, 0)} / ${f(r.rwMax, 0)} | ${f(r.interp, 3)} / ${f(r.interpP95, 3)} | ${f(r.correct)} |`,
    );
} else {
  for (const r of rows)
    console.log(
      `${r.name}: ${r.seeds} hạt giống, bắn được nhận ${r.acc}/${r.fired} = ${f((r.acc / r.fired) * 100)}% (từng hạt: ${r.per}); bỏ trước dò ${r.dropped}, tua lại từ chối ${r.rejected}; ` +
        `rtt server TB ${f(r.rtt, 0)} ms; tua lại TB/p95/max ${f(r.rwMean, 0)}/${f(r.rwP95, 0)}/${f(r.rwMax, 0)} ms; nội suy TB ${f(r.interp, 3)} m; correct/phút ${f(r.correct)}`,
    );
}
