// Công thức tiếng bước chân bổ sung (NEXT-PLAN B-AUD-2, việc AUD-STEPS). Tệp riêng để không đụng chỗ agent khác thêm công thức;
// generate.mjs nối STEP_RECIPES vào cuối bảng. Tệp WAV ra Assets/Audio/Sfx như mọi mẫu tổng hợp
// (AudioSystemTests.SampleIndex_AllFilesHaveAudioClip tra đường dẫn phẳng Assets/Audio/Sfx/<tệp>, nên không dùng thư mục con).
// Mức ra chuẩn hoá −1 dBFS như mọi mẫu tổng hợp; độ to tương đối đặt trong code (Audio/Footsteps/FootstepPlanner.cs).

const ID = (code) => 900000000 + code;

/** Hạt lạo xạo ngắn (bụi, sạn, vải cọ nền): giống `grains` trong recipes.mjs, chép lại để tệp này đứng độc lập. */
function grit(r, rng, t0, span, count, fLo, fHi, peak) {
  for (let g = 0; g < count; g++) {
    const t = t0 + span * Math.pow(rng(), 1.4);
    r.noise(t, { type: "bandpass", freq: rng.range(fLo, fHi), q: rng.range(1.2, 3), attack: 0.001, decay: rng.range(0.004, 0.012), peak: peak * rng.range(0.3, 1) });
  }
}

/**
 * Vải quần áo sột soạt khi đi/chạy: đùi cọ vào ống quần (một nhịp dài, mềm), áo khoác phụ hoạ chậm hơn một chút.
 * Không có tiếng nhọn, dải 700–3800 Hz, để lớp này đệm dưới tiếng bước mà không tranh với nó.
 */
function foleyCloth(r, rng) {
  const p = rng.range(0.9, 1.1);
  r.noise(0, { type: "bandpass", freq: rng.range(900, 1400) * p, freqEnd: rng.range(1800, 2800) * p, q: 0.7, attack: rng.range(0.035, 0.06), decay: rng.range(0.09, 0.15), peak: 0.5 });
  r.noise(rng.range(0.03, 0.06), { type: "bandpass", freq: rng.range(1600, 2400) * p, freqEnd: rng.range(900, 1300) * p, q: 0.9, attack: 0.04, decay: rng.range(0.07, 0.12), peak: 0.32 });
  grit(r, rng, 0.01, 0.12, rng.int(6, 12), 2400, 5200, 0.12);
  r.noise(0.005, { brown: true, type: "lowpass", freq: 380, decay: 0.07, peak: 0.16 });
  return r.filter("lowpass", 6500, 0);
}

/**
 * Trườn: khuỷu và gối miết xuống đất, vải và đồ nghề kéo lê. Dài hơn một bước (nhịp trườn chậm), có hai nhịp: kéo thân rồi
 * đẩy chân. Lớp đất (cát, sạn) do lớp bề mặt ở code thêm vào, mẫu này chỉ có phần vải, đồ nghề và va khuỷu.
 */
function foleyCrawl(r, rng) {
  const p = rng.range(0.92, 1.08);
  // Khuỷu chạm đất: thịch đục.
  r.noise(0, { brown: true, type: "lowpass", freq: 320 * p, decay: 0.07, peak: 0.6, attack: 0.003 });
  r.tone(0, { freq: 95 * p, freqEnd: 55, decay: 0.06, peak: 0.28 });
  // Kéo thân: vải cọ dài.
  r.noise(0.02, { type: "bandpass", freq: 700 * p, freqEnd: 1500 * p, q: 0.8, attack: rng.range(0.07, 0.11), decay: rng.range(0.16, 0.24), peak: 0.55 });
  grit(r, rng, 0.04, 0.28, rng.int(14, 24), 1500, 4200, 0.16);
  // Đẩy chân: nhịp thứ hai ngắn hơn.
  const t2 = rng.range(0.24, 0.3);
  r.noise(t2, { type: "bandpass", freq: 1500 * p, freqEnd: 800 * p, q: 0.9, attack: 0.05, decay: rng.range(0.1, 0.16), peak: 0.38 });
  r.noise(t2, { brown: true, type: "lowpass", freq: 260, decay: 0.06, peak: 0.32 });
  // Đồ nghề: băng đạn hoặc khoá dây khẽ chạm.
  const n = rng.int(1, 3);
  for (let i = 0; i < n; i++) {
    const t = rng.range(0.03, 0.34);
    if (rng() < 0.6) r.clack(t, rng.range(1500, 2300) * p, rng.range(0.07, 0.15));
    else r.ring(t, rng.range(3400, 4600), [[1, 0.05], [2.4, 0.02, 0.5]], rng.range(0.04, 0.07), 0.8);
  }
  return r.filter("lowpass", 6000, 0);
}

export const STEP_RECIPES = [
  { group: "foley_cloth", code: 1004, count: 6, dur: 0.3, render: foleyCloth, need: "B-AUD-2", desc: "Quần áo sột soạt khi đi, chạy, ngồi (lớp đệm dưới tiếng bước)" },
  { group: "foley_crawl", code: 1005, count: 5, dur: 0.55, render: foleyCrawl, need: "B-AUD-2", desc: "Trườn: vải kéo lê, khuỷu chạm đất, đồ nghề khẽ chạm" },
  { group: "step_mud", code: 1006, count: 8, dur: 0.34, render: stepMud, need: "SURF", desc: "Bước chân trên bùn lầy: bẹp trầm lúc đặt chân và hút lép nhép lúc nhấc chân" },
  { group: "impact_sand", code: 1007, count: 5, dur: 0.28, render: impactSand, need: "SURF", desc: "Đạn/mảnh găm vào cát: xì mềm kèm hạt cát rải rơi" },
  { group: "impact_mud", code: 1008, count: 5, dur: 0.32, render: impactMud, need: "SURF", desc: "Đạn/mảnh găm vào bùn: bụp ướt nặng, không tiếng sạn khô" },
].map((r) => ({ ...r, id: ID(r.code) }));

/**
 * Bước trên bùn ("lép nhép"): giẫm xuống đục/sệt (lowpass nâu + tone trầm ngắn), rồi nhấc chân hút nước bùn nhão
 * (bandpass Q cao quét lên + bọt nhỏ vỡ), hoàn toàn không có tiếng sạn đá khô.
 */
function stepMud(r, rng) {
  const p = rng.range(0.88, 1.14);
  // 1) Đặt ủng vào lớp bùn sệt: trầm, nặng, không sắc cạnh.
  r.noise(0, { brown: true, type: "lowpass", freq: rng.range(220, 340) * p, attack: 0.008, decay: rng.range(0.06, 0.09), peak: 0.65 });
  r.tone(0.004, { freq: rng.range(120, 155) * p, freqEnd: 52, decay: 0.05, peak: 0.34 });
  r.noise(0.01, { type: "bandpass", freq: rng.range(650, 900) * p, freqEnd: rng.range(280, 420) * p, q: 2.2, attack: 0.012, decay: 0.075, peak: 0.42 });
  // 2) Nhấc chân hút bùn ("nhép"): bandpass hẹp trượt từ thấp lên cao 360 -> 1350 Hz + bong bóng nước vỡ.
  const tLift = rng.range(0.085, 0.145);
  r.noise(tLift, { type: "bandpass", freq: rng.range(340, 480) * p, freqEnd: rng.range(1050, 1480) * p, q: rng.range(2.8, 4.4), attack: 0.018, decay: rng.range(0.065, 0.11), peak: 0.62 });
  r.tone(tLift + 0.015, { freq: rng.range(210, 290) * p, freqEnd: rng.range(430, 580) * p, decay: 0.032, peak: 0.18 });
  // Giọt bùn rơi nhẹ ở cuối.
  const drops = rng.int(2, 4);
  for (let i = 0; i < drops; i++) {
    const td = tLift + rng.range(0.05, 0.14);
    r.tone(td, { freq: rng.range(320, 620) * p, freqEnd: rng.range(520, 880) * p, decay: 0.016, peak: rng.range(0.07, 0.14) });
  }
  return r.filter("lowpass", 4200, 0);
}

/**
 * Đạn/mảnh găm xuống cát: đệm hấp thụ trầm rất ngắn rồi luồng khí xì mềm + hạt cát mịn văng và rơi xuống.
 */
function impactSand(r, rng) {
  const p = rng.range(0.9, 1.12);
  r.noise(0, { brown: true, type: "lowpass", freq: rng.range(210, 310) * p, attack: 0.002, decay: 0.038, peak: 0.48 });
  r.noise(0.002, { type: "bandpass", freq: rng.range(2200, 3200) * p, freqEnd: rng.range(1100, 1700) * p, q: 0.85, attack: 0.004, decay: rng.range(0.08, 0.13), peak: 0.56 });
  grit(r, rng, 0.015, 0.18, rng.int(12, 22), 2600, 5800, 0.16);
  return r.filter("lowpass", 7000, 0);
}

/**
 * Đạn/mảnh găm xuống bùn: tiếng "bụp" ướt sâu và chắc, sau đó vệt bùn bắn sệt (không bụi khô rít).
 */
function impactMud(r, rng) {
  const p = rng.range(0.88, 1.12);
  r.tone(0, { freq: rng.range(135, 175) * p, freqEnd: 48, decay: 0.065, peak: 0.55 });
  r.noise(0, { brown: true, type: "lowpass", freq: rng.range(250, 360) * p, attack: 0.003, decay: 0.075, peak: 0.72 });
  r.noise(0.01, { type: "bandpass", freq: rng.range(780, 1080) * p, freqEnd: rng.range(240, 360) * p, q: rng.range(2.2, 3.6), attack: 0.006, decay: 0.095, peak: 0.58 });
  const drops = rng.int(3, 5);
  for (let i = 0; i < drops; i++) {
    r.tone(rng.range(0.04, 0.19), { freq: rng.range(280, 520) * p, freqEnd: rng.range(480, 820) * p, decay: 0.018, peak: rng.range(0.08, 0.16) });
  }
  return r.filter("lowpass", 3800, 0);
}
