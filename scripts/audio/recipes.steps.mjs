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
].map((r) => ({ ...r, id: ID(r.code) }));
