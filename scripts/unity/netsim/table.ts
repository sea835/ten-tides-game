// In bảng Markdown từ các tệp JSON do headless.ts ghi. Chạy: npx tsx table.ts <thư-mục> <mức> [mức...]
import fs from "node:fs";
import path from "node:path";

const [dir, ...names] = process.argv.slice(2);
if (!dir || names.length === 0) {
  console.error("usage: table.ts <thư-mục> <mức...>");
  process.exit(2);
}
const f = (n: number, d = 2) => n.toFixed(d);
const rows = names.map((n) => JSON.parse(fs.readFileSync(path.join(dir, `${n}.json`), "utf8")));

console.log("| mức (RTT/jitter/mất) | `correct`/phút (snap TB m) | lệch vị trí mình TB / p95 / max (m) | nội suy người khác TB / p95 / max (m) | khung ngoại suy | bắn được nhận | server từ chối: bỏ trước dò / tua lại | rtt server TB (ms) | gói gửi lại vào / ra |");
console.log("|---|---|---|---|---|---|---|---|---|");
for (const r of rows) {
  const p = r.profile;
  console.log(
    `| ${p.name} (${p.rttMs}/${p.jitterMs}/${p.lossPercent}%) | ${f(r.correct.perMinute, 1)} (${f(r.correct.snapMeanM)}) | ${f(r.ownPositionDeviationM.mean)} / ${f(r.ownPositionDeviationM.p95)} / ${f(r.ownPositionDeviationM.max)} | ${f(r.remoteInterpErrorM.mean, 3)} / ${f(r.remoteInterpErrorM.p95, 3)} / ${f(r.remoteInterpErrorM.max)} | ${f(r.remoteInterpErrorM.starvedFraction * 100, 1)}% | ${r.shots.accepted}/${r.shots.fired} (${f(r.shots.acceptRatio * 100, 1)}%) | ${r.shots.droppedBeforeHitTest} / ${r.shots.rejectedByLagComp} | ${f(r.serverRttEstimateMs.mean, 0)} | ${r.link.inRetransmitted} / ${r.link.outRetransmitted} |`,
  );
}
