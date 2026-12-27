// Công thức tiếng tổng hợp (CC0, tự làm). Mỗi công thức: nhóm trong sample_index.json, id cố định (900 000 000 + mã),
// số biến thể, thời lượng dựng, và hàm dựng. Seed của từng biến thể = fnv("<nhóm>#<i>") nên đổi thứ tự công thức
// không làm đổi tệp. Phần lớn chuyển từ tiếng tổng hợp của bản web (ghi `// TS:` ở từng công thức).
import { pole, Render } from "./dsp.mjs";

const ID = (code) => 900000000 + code;
const clamp = (x, lo, hi) => Math.min(hi, Math.max(lo, x));

// ---------------------------------------------------------------------------- cơ khí súng (B-AUD-3a, B-AUD-9)

/** Hệ số "nặng" của bệ khoá nòng theo loại (sound/guns.ts dòng 1866). */
const CARRIER = { ar: 1, smg: 1.15, lmg: 0.85, dmr: 0.85 };

/** Lớp cơ khí của chính mình lúc bắn: tiếng "chát" kim hoả + chu trình khoá nòng theo loại. */
function mechFire(cls) {
  return (r, rng) => {
    // TS: sound/guns.ts dòng 870–877 (lớp "chát" ngay đầu, chỉ cho súng của mình).
    const m = cls === "bolt" || cls === "dmr" ? 0.8 : cls === "pistol" ? 1.1 : 1;
    r.noise(0, { type: "highpass", freq: 4200, q: 0.7, decay: 0.009, peak: 0.28 * m, attack: 0.0003 });
    r.noise(0.002, { type: "bandpass", freq: rng.range(2800, 3400), q: 4, decay: 0.012, peak: 0.16 * m, attack: 0.0005 });
    r.noise(0.012, { type: "bandpass", freq: rng.range(1000, 1300), q: 6, decay: 0.035, peak: 0.12 * m });
    r.tone(0.012, { type: "triangle", freq: rng.range(430, 520), freqEnd: 380, decay: 0.05, peak: 0.05 * m });
    // TS: sound/guns.ts dòng 1846–1878 (playShotMechanics), mức nhân lên vì ở đây là mẫu riêng đã chuẩn hoá.
    const p = rng.range(0.94, 1.06);
    const k = 1.4;
    switch (cls) {
      case "pistol":
        // Khoá trượt lùi rồi lao tới, lò xo hồi rung nhẹ.
        r.clack(0.004, 3100 * p, 0.5 * k);
        r.slide(0.01, 2600 * p, 1900 * p, 0.022, 0.18 * k);
        r.clack(0.034, 2500 * p, 0.45 * k);
        r.ring(0.036, 1450 * p, [[1, 0.05], [2.71, 0.025, 0.6]], 0.07, k);
        break;
      case "shotgun":
        r.clack(0.01, 1700 * p, 0.5 * k);
        r.ring(0.012, 820 * p, [[1, 0.06], [2.43, 0.03, 0.5]], 0.09, k);
        break;
      case "bolt":
        // Kim hoả lao tới, lò xo kim hoả ngân rất ngắn; không có chu trình khoá nòng (kéo tay riêng).
        r.clack(0, 2300 * p, 0.3 * k);
        r.ring(0.002, 5200 * p, [[1, 0.05], [1.37, 0.03]], 0.06, k);
        break;
      default: {
        const h = CARRIER[cls];
        r.noise(0, { type: "bandpass", freq: 1900 * p * h, q: 2, decay: 0.018, peak: 0.45 * k, attack: 0.001 });
        // Lò xo đệm bệ khoá nòng nén "boing" khẽ.
        r.tone(0.006, { freq: 950 * p * h, freqEnd: 720 * p * h, decay: 0.05, peak: 0.1 * k });
        r.ring(0.01, 610 * p * h, [[1, 0.035], [2.93, 0.015, 0.5]], 0.11, k);
        r.clack(0.028 / h, 2300 * p * h, 0.4 * k);
        if (cls === "lmg") {
          // Mắt xích dây đạn lách cách khi bị kéo vào.
          for (let i = 0; i < 3; i++) r.clack(0.045 + i * rng.range(0.012, 0.02), rng.range(3000, 4200), rng.range(0.12, 0.2) * k);
        }
      }
    }
    return r;
  };
}

/** Kéo tay cầm lên đạn (AR/SMG) rồi thả. TS: sound/guns.ts dòng 989–993 (charge). */
function charge(r, rng) {
  const p = rng.range(0.93, 1.07);
  r.clack(0, 2900 * p, 0.25); // ngón tay chạm tay cầm
  r.slide(0.03, 1400 * p, 2600 * p, rng.range(0.09, 0.12), 0.45);
  r.ring(0.13, 700 * p, [[1, 0.04], [2.6, 0.02]], 0.12, 1); // lò xo căng
  const t = 0.14 + rng.range(0.0, 0.03);
  r.clack(t, 2200 * p, 0.85);
  r.tone(t, { freq: 240 * p, freqEnd: 110, decay: 0.05, peak: 0.35 });
  r.clack(t + 0.012, 3300 * p, 0.25); // tay cầm về khớp
  return r;
}

/** Nhả khoá trượt súng lục sau khi lắp băng. */
function slideRelease(r, rng) {
  const p = rng.range(0.93, 1.07);
  r.clack(0, 3600 * p, 0.3); // lẫy khoá
  r.slide(0.006, 2800 * p, 2000 * p, 0.03, 0.3);
  r.clack(0.034, 2400 * p, 0.95);
  r.tone(0.034, { freq: 260 * p, freqEnd: 120, decay: 0.05, peak: 0.4 });
  r.ring(0.036, 1700 * p, [[1, 0.05], [2.76, 0.02, 0.5]], 0.08, 1);
  return r;
}

/** Nhét một viên đạn shotgun vào ống tiếp đạn. TS: sound/guns.ts dòng 1035–1040. */
function shellInsert(r, rng) {
  const p = rng.range(0.92, 1.08);
  r.slide(0, 650 * p, 1300 * p, 0.08, 0.32);
  r.clack(0.08, rng.range(1150, 1350), 0.55);
  r.tone(0.08, { type: "triangle", freq: rng.range(2300, 2700), decay: 0.04, peak: 0.12 });
  r.tone(0.082, { freq: 160 * p, freqEnd: 90, decay: 0.04, peak: 0.2 }); // ngón tay đẩy viên vào
  return r;
}

/** Trung liên: mở nắp hộp khoá, đặt dây đạn, đóng nắp. TS: sound/guns.ts dòng 1075–1080. */
function lmgCover(r, rng) {
  const p = rng.range(0.94, 1.06);
  r.clack(0, 1900 * p, 0.6);
  r.ring(0.002, 520 * p, [[1, 0.05], [2.3, 0.02]], 0.15, 1);
  r.slide(0.25, 2500 * p, 3500 * p, 0.2, 0.2);
  for (let i = 0; i < 4; i++) r.clack(0.28 + i * 0.035, rng.range(3200, 4200), 0.12);
  r.clack(0.55, 1500 * p, 1);
  r.tone(0.55, { freq: 180 * p, freqEnd: 85, decay: 0.07, peak: 0.45 });
  return r;
}

// ---------------------------------------------------------------------------- thump, đuôi (B-AUD-3b, 3c)

/** Lớp trầm "thump" khi bắn gần. TS: sound/guns.ts dòng 880–886; `heavy` 0–1 như `heavy` theo sát thương. */
function thump(heavy) {
  return (r, rng) => {
    r.tone(0, { type: "sine", freq: rng.range(95, 118) * (1.1 - 0.3 * heavy), freqEnd: 40, attack: 0.001, decay: 0.12 + heavy * 0.08, peak: 0.5 });
    r.noise(0, { type: "lowpass", freq: 240, q: 0.7, attack: 0.001, decay: 0.08, peak: 0.45 });
    // Sóng áp suất ở đầu cho cảm giác "đấm" (không có trong web, thêm để mẫu đứng một mình vẫn chắc).
    r.noise(0, { brown: true, type: "lowpass", freq: 160 + 80 * (1 - heavy), decay: 0.05 + heavy * 0.04, peak: 0.35, attack: 0.0008 });
    return r.saturate(1.2 + heavy * 0.8);
  };
}

/**
 * Đuôi vang ngoài trời (mono): lớp ồn trầm lăn dài + các cục sóng "lăn" như sấm + vài tiếng dội rời.
 * TS: sound/guns.ts dòng 586–671 (renderTail), tham số `tail` = [độ dài, lọc thấp, độ lăn, số tiếng dội].
 * `shape`: cắt cao tần, giữ/tắt theo ENV_SHAPE (sound/acoustics.ts dòng 142–152).
 */
function tail([len0, lpF, roll, slaps], shape = {}) {
  return (r, rng) => {
    const sr = r.sr;
    const len = Math.min(r.seconds, len0 * rng.range(0.92, 1.08));
    const n = Math.floor(len * sr);
    const d = r.buf;
    const white = () => rng() * 2 - 1;
    const lumps = [];
    const count = Math.round(1 + roll * 6);
    for (let i = 0; i < count; i++) lumps.push({ at: rng.range(0.18, 0.75) * len, w: rng.range(0.06, 0.28) * (0.5 + roll), h: rng.range(0.3, 1) * (0.3 + roll) });
    const tau = len * (0.15 + 0.1 * roll);
    const decay = Math.exp(-1 / (tau * sr));
    const lumpDecay = Math.exp(-1 / (len * 0.35 * sr));
    let env = 0.5, lenv = 1, lp1 = 0, lp2 = 0, k = pole(lpF, sr), norm = 1, lump = 0;
    for (let i = 0; i < n; i++) {
      const t = i / sr;
      if ((i & 31) === 0) {
        const fc = 110 + lpF * Math.exp(-t / (len * 0.3));
        k = pole(fc, sr);
        norm = Math.min(6, Math.sqrt(sr / (4 * fc)));
        lump = 0;
        for (const L of lumps) {
          const z = (t - L.at) / L.w;
          if (z > -3 && z < 3) lump += L.h * Math.exp(-z * z);
        }
      }
      lp1 += k * (white() - lp1);
      lp2 += k * (lp1 - lp2);
      d[i] += lp2 * norm * ((1 - Math.exp(-t / 0.035)) * env + lump * lenv);
      env *= decay;
      lenv *= lumpDecay;
    }
    let at = rng.range(0.05, 0.1);
    for (let s = 0; s < slaps && at < len * 0.8; s++) {
      const amp = 0.95 * Math.pow(shape.slapKeep ?? 0.7, s) * rng.range(0.65, 1.1);
      const tauE = 0.007 + s * 0.007;
      const fcE = Math.max(260, lpF * 2.4 * Math.pow(0.78, s));
      const kk = pole(fcE, sr);
      const g = Math.min(6, Math.sqrt(sr / (4 * fcE)));
      const start = Math.floor(at * sr);
      const m = Math.floor((tauE * 8 + 0.02) * sr);
      const kE = Math.exp(-1 / (tauE * sr));
      const kT = Math.exp(-1 / (0.03 * sr));
      const w85 = (2 * Math.PI * 85) / sr;
      let eE = amp * g, eT = amp * 0.35, e1 = 0, e2 = 0;
      for (let i = 0; i < m && start + i < n; i++) {
        e1 += kk * (white() - e1);
        e2 += kk * (e1 - e2);
        d[start + i] += e2 * eE + Math.sin(w85 * i) * eT;
        eE *= kE;
        eT *= kT;
      }
      at += rng.range(0.06, 0.15) * (1 + s * 0.4) * (shape.slapGap ?? 1);
    }
    if (shape.cut && shape.cut < 20000) r.filter("lowpass", shape.cut, 0);
    if (shape.hold !== undefined) r.holdFade(shape.hold, shape.fade);
    return r;
  };
}

// ---------------------------------------------------------------------------- đạn bay, nảy (B-AUD-7, B-AUD-8)

/** Đạn cận âm sượt qua trong 4 m: tiếng rít trượt xuống (Doppler). TS: sound/guns.ts dòng 1282–1288. */
function whiz(r, rng) {
  const near = rng.range(0.4, 1);
  const f = rng.range(2600, 3600) * 0.8;
  const w = 0.9 * (0.5 + 0.5 * near);
  r.noise(0.002, { type: "bandpass", freq: f, freqEnd: f * 0.35, q: 4, attack: 0.02, decay: 0.16 + 0.1 * near, peak: w });
  r.noise(0.004, { type: "bandpass", freq: f * 1.6, freqEnd: f * 0.5, q: 6, attack: 0.015, decay: 0.1, peak: w * 0.5 });
  return r;
}

/** Đạn siêu thanh sát tai (< 1 m): nứt + "bụp" áp suất + xé gió. TS: sound/guns.ts dòng 1266–1288. */
function snap(r, rng) {
  const k = rng.range(0.8, 1);
  r.noise(0, { type: "highpass", freq: 1800, q: 0.6, decay: 0.01, peak: 1.3 * k, attack: 0.0002 });
  r.noise(0.0008, { type: "bandpass", freq: rng.range(2600, 3400), q: 2.2, decay: 0.022, peak: 0.8 * k, attack: 0.0003 });
  r.tone(0, { type: "square", freq: rng.range(900, 1300), freqEnd: 400, decay: 0.012, peak: 0.12 * k, attack: 0.0002 });
  r.noise(0, { type: "highpass", freq: 5200, q: 0.7, decay: 0.012, peak: 1.1, attack: 0.0002 });
  r.tone(0, { freq: 170, freqEnd: 55, decay: 0.07, peak: 0.6, attack: 0.001 });
  const f = rng.range(2600, 3600);
  r.noise(0.002, { type: "bandpass", freq: f, freqEnd: f * 0.35, q: 4, attack: 0.02, decay: 0.24, peak: 0.35 });
  return r;
}

/** Đạn nảy khỏi kim loại/bê tông. TS: sound/guns.ts dòng 1118–1124. */
function ricochet(r, rng) {
  const f = rng.range(2400, 3400);
  r.noise(0, { type: "highpass", freq: 3200, decay: 0.015, peak: 0.9, attack: 0.0005 });
  r.tone(0, { type: "triangle", freq: f * 1.4, decay: 0.08, peak: 0.3 });
  r.noise(0.01, { type: "bandpass", freq: f * 1.6, freqEnd: f * 0.45, q: 9, attack: 0.03, decay: 0.45, peak: 0.6 });
  r.tone(0.012, { type: "sine", freq: f, freqEnd: f * 0.4, attack: 0.02, decay: 0.42, peak: 0.22 });
  return r;
}

// ---------------------------------------------------------------------------- phản hồi trúng (B-AUD-6)

/** Dấu trúng thân/đầu. TS: sound/guns.ts dòng 1142–1165. */
function hitMarker(head) {
  return (r, rng) => {
    const j = rng.range(0.985, 1.015);
    r.tone(0, { type: "triangle", freq: 2600 * j, decay: 0.03, peak: 0.6, attack: 0.001 });
    r.noise(0, { type: "highpass", freq: 5000, decay: 0.015, peak: 0.4, attack: 0.001 });
    if (head) {
      r.tone(0.005, { freq: 2350 * j, decay: 0.35, peak: 0.45 });
      r.tone(0.005, { freq: 2350 * j * 2.76, decay: 0.18, peak: 0.18 });
      r.tone(0.005, { freq: 2350 * j * 5.4, decay: 0.08, peak: 0.08 });
    }
    return r;
  };
}

/** Xác nhận hạ gục thân/đầu. TS: sound/guns.ts dòng 1167–1194. */
function killConfirm(head) {
  return (r, rng) => {
    r.tone(0, { freq: 150, freqEnd: 48, decay: 0.22, peak: 0.85 });
    r.noise(0, { brown: true, type: "lowpass", freq: 500, decay: 0.12, peak: 0.45 });
    if (head) {
      const f = 1975 * rng.range(0.99, 1.01);
      r.noise(0.004, { type: "highpass", freq: 6500, decay: 0.012, peak: 0.55, attack: 0.001 });
      r.tone(0.004, { freq: f, decay: 1.25, peak: 0.5, attack: 0.002 });
      r.tone(0.004, { freq: f + 4.5, decay: 1.05, peak: 0.28, attack: 0.002 });
      r.tone(0.004, { freq: f * 2.76, decay: 0.55, peak: 0.22, attack: 0.001 });
      r.tone(0.004, { freq: f * 5.4, decay: 0.22, peak: 0.1, attack: 0.001 });
      r.tone(0.004, { freq: f * 8.93, decay: 0.09, peak: 0.05, attack: 0.001 });
      r.tone(0.07, { freq: f * 1.5, decay: 0.6, peak: 0.16, attack: 0.002 });
    } else {
      const j = rng.range(0.99, 1.01);
      r.noise(0.004, { type: "bandpass", freq: 3200, q: 2, decay: 0.02, peak: 0.35, attack: 0.001 });
      r.tone(0.01, { type: "triangle", freq: 1046 * j, decay: 0.16, peak: 0.28 });
      r.tone(0.01, { freq: 1046 * j * 2.4, decay: 0.07, peak: 0.08 });
      r.tone(0.07, { type: "triangle", freq: 1397 * j, decay: 0.2, peak: 0.18 });
    }
    return r;
  };
}

/** Giáp đỡ đạn. TS: sound/guns.ts dòng 1231–1240. */
function armorHit(r, rng) {
  const f = rng.range(1150, 1400);
  r.tone(0, { type: "triangle", freq: f, decay: 0.12, peak: 0.6 });
  r.tone(0, { freq: f * 2.43, decay: 0.07, peak: 0.3 });
  r.noise(0, { type: "highpass", freq: 3500, decay: 0.03, peak: 0.6, attack: 0.001 });
  r.tone(0, { freq: 130, freqEnd: 60, decay: 0.08, peak: 0.5 });
  return r;
}

/** Mình trúng đạn: va đục vào người. TS: sound/guns.ts dòng 1221–1228. */
function hurt(r, rng) {
  const p = rng.range(0.92, 1.08);
  r.noise(0, { brown: true, type: "lowpass", freq: 1200 * p, freqEnd: 300, decay: 0.12, peak: 1 });
  r.noise(0, { type: "bandpass", freq: 700 * p, q: 1.5, decay: 0.05, peak: 0.6 });
  r.tone(0, { freq: 95 * p, freqEnd: 38, decay: 0.22, peak: 1 });
  return r;
}

// ---------------------------------------------------------------------------- thế giới, khí tài (B-AUD-5, B-AUD-8)

/** Lựu đạn nảy trên đất. TS: sound/guns.ts dòng 1449–1460, thêm lần nảy thứ hai nhỏ hơn. */
function grenadeBounce(r, rng) {
  const f = rng.range(900, 1300);
  const hit = (t, k) => {
    r.tone(t, { type: "triangle", freq: f, decay: 0.08, peak: 0.5 * k });
    r.tone(t, { freq: f * 2.3, decay: 0.05, peak: 0.2 * k });
    r.noise(t, { brown: true, type: "lowpass", freq: 700, decay: 0.06, peak: 0.8 * k });
  };
  hit(0, 1);
  if (rng() < 0.6) hit(rng.range(0.12, 0.2), rng.range(0.3, 0.45));
  return r;
}

/** Rút chốt + bật thìa + vút tay ném. TS: sound/guns.ts dòng 1434–1447. */
function grenadeThrow(r, rng) {
  const p = rng.range(0.95, 1.05);
  r.tone(0, { type: "triangle", freq: 2300 * p, decay: 0.12, peak: 0.45 });
  r.tone(0, { freq: 2300 * p * 2.7, decay: 0.06, peak: 0.15 });
  r.noise(0, { type: "highpass", freq: 4000, decay: 0.02, peak: 0.4 });
  r.clack(0.2, 1900 * p, 0.45);
  r.noise(0.26, { type: "bandpass", freq: 350, freqEnd: 1600, q: 1.2, attack: 0.08, decay: 0.22, peak: 0.8 });
  return r;
}

/** Mìn: tiếng tách gài rồi hai bíp. TS: sound/guns.ts dòng 1480–1491. */
function mineBeep(r, rng) {
  const f = 2400 * rng.range(0.99, 1.01);
  r.clack(0, 2800, 0.6);
  r.tone(0.05, { type: "square", freq: f, decay: 0.07, peak: 0.25 });
  r.tone(0.17, { type: "square", freq: f, decay: 0.07, peak: 0.25 });
  return r;
}

/** Vung dao. TS: sound/guns.ts dòng 1734–1743. */
function knifeSwing(r, rng) {
  const p = rng.range(0.9, 1.12);
  r.noise(0, { type: "bandpass", freq: 2400 * p, q: 0.7, attack: 0.02, decay: 0.08, peak: 0.25 });
  r.noise(0.02, { type: "bandpass", freq: 450 * p, freqEnd: 1900 * p, q: 1.4, attack: 0.07, decay: 0.13, peak: 0.9 });
  r.noise(0.04, { type: "highpass", freq: 3500, attack: 0.05, decay: 0.08, peak: 0.15 });
  return r;
}

/** Vỏ đạn rơi nền mềm (cỏ, đất). TS: sound/guns.ts dòng 1630–1633. */
function shellSoft(r, rng) {
  const p = rng.range(0.88, 1.14);
  r.noise(0, { brown: true, type: "lowpass", freq: 650 * p, decay: 0.035, peak: 0.8 });
  r.noise(0, { type: "bandpass", freq: 2600 * p, q: 1.2, decay: 0.02, peak: 0.2 });
  return r;
}

/** Phóng lựu 40 mm. TS: sound/gadgets.ts dòng 9–16. */
function launcherFire(r, rng) {
  const p = rng.range(0.94, 1.06);
  r.tone(0, { type: "sine", freq: 150 * p, freqEnd: 55, attack: 0.003, decay: 0.22, peak: 0.9 });
  r.noise(0, { brown: true, type: "lowpass", freq: 900 * p, freqEnd: 200, attack: 0.002, decay: 0.18, peak: 0.8 });
  r.noise(0.01, { type: "bandpass", freq: 2400 * p, q: 0.8, attack: 0.002, decay: 0.05, peak: 0.25 });
  return r;
}

/** Tên lửa rời ống. TS: sound/air.ts dòng 155–166, thêm tiếng rít động cơ như RPG (sound/guns.ts dòng 888–891). */
function missileLaunch(r, rng) {
  const p = rng.range(0.94, 1.06);
  r.noise(0, { brown: true, type: "lowpass", freq: 900 * p, decay: 0.15, peak: 0.9 });
  r.tone(0, { freq: 90 * p, freqEnd: 40, decay: 0.2, peak: 0.6, attack: 0.002 });
  r.noise(0.12, { type: "bandpass", freq: 900 * p, freqEnd: 2600 * p, q: 0.8, peak: 0.55, attack: 0.08, decay: 1.4 });
  r.noise(0.03, { type: "bandpass", freq: 2200 * p, freqEnd: 900, q: 0.8, attack: 0.03, decay: 0.9, peak: 0.35 });
  return r.saturate(1.5);
}

// ---------------------------------------------------------------------------- buồng lái (B-AUD-5)

const beep = (type, f, decay, peak = 0.25) => (r) => r.tone(0, { type, freq: f, decay, peak });

// ---------------------------------------------------------------------------- bộ đàm (B-AUD-15)

/** Lọc dải bộ đàm 300–3400 Hz + méo nhẹ. */
function radioBand(r, drive = 1.6) {
  r.filter("highpass", 300, 0).filter("highpass", 300, 0).filter("lowpass", 3400, 0).filter("lowpass", 3400, 0);
  return r.saturate(drive);
}

/** Bật máy: tiếng xè ngắn qua loa băng hẹp + nốt "chíp". TS: sound/radio.ts dòng 38–40. */
function squelchOpen(r, rng) {
  const p = rng.range(0.95, 1.05);
  r.noise(0, { type: "bandpass", freq: 2200 * p, q: 1.4, attack: 0.004, decay: rng.range(0.07, 0.12), peak: 0.6 });
  r.tone(0.02, { type: "square", freq: 1750 * p, decay: 0.05, peak: 0.12 });
  r.noise(0.06, { type: "bandpass", freq: 1500, q: 2.5, attack: 0.03, decay: 0.12, peak: 0.1 });
  return radioBand(r);
}

/** Nhả nút: hai nốt (roger beep) rồi xè tắt. TS: sound/radio.ts dòng 44–46. */
function squelchClose(r, rng) {
  const p = rng.range(0.96, 1.04);
  r.tone(0, { type: "square", freq: 1200 * p, decay: 0.04, peak: 0.1 });
  r.tone(0.05, { type: "square", freq: 900 * p, decay: 0.05, peak: 0.1 });
  r.noise(0.08, { type: "bandpass", freq: 2600, freqEnd: 900, q: 1.2, decay: rng.range(0.1, 0.15), peak: 0.5 });
  return radioBand(r);
}

/** Nhiễu nền lúc nói (vòng lặp): rì băng hẹp + lẹt xẹt thưa. TS: sound/radio.ts dòng 42. */
function radioStatic(r, rng) {
  const n = r.buf.length;
  const seg = new Float32Array(n);
  for (let i = 0; i < n; i++) seg[i] = r.white[i % r.white.length];
  r.mix(seg, 0.6);
  // Lẹt xẹt: các xung ngắn ngẫu nhiên.
  for (let t = 0; t < r.seconds - 0.05; t += rng.range(0.03, 0.18)) {
    r.noise(t, { type: "bandpass", freq: rng.range(1200, 3000), q: 3, decay: rng.range(0.003, 0.012), peak: rng.range(0.4, 1.2), attack: 0.0005 });
  }
  r.filter("bandpass", 1500, 1.2);
  return radioBand(r, 1.2);
}

/** Bíp đánh dấu. TS: sound/radio.ts dòng 8–24; ống nhòm: sound/gadgets.ts dòng 63–69. */
const PINGS = {
  spot: (r) => r.tone(0, { freq: 880, decay: 0.08, peak: 0.5 }).tone(0.06, { freq: 1320, decay: 0.16, peak: 0.45 }),
  enemy: (r) => r.tone(0, { type: "square", freq: 1320, decay: 0.07, peak: 0.25 }).tone(0.08, { type: "square", freq: 1320, decay: 0.09, peak: 0.25 }),
  danger: (r) => {
    for (let k = 0; k < 3; k++) r.tone(k * 0.07, { type: "sawtooth", freq: 980, freqEnd: 700, decay: 0.06, peak: 0.18 });
    return r;
  },
  order: (r) => r.tone(0, { type: "triangle", freq: 520, decay: 0.08, peak: 0.4 }).tone(0.07, { type: "triangle", freq: 780, decay: 0.12, peak: 0.4 }),
  spotted: (r) => r.tone(0, { type: "square", freq: 2100, decay: 0.05, peak: 0.18 }).tone(0.07, { type: "square", freq: 2600, decay: 0.08, peak: 0.18 }),
};

// ---------------------------------------------------------------------------- giao diện (B-AUD-19)

/** Công thức giao diện. TS: sound/ui.ts dòng 10–68; `j` lệch cao độ rất nhỏ giữa các biến thể. */
const UI = {
  tick: (r, j) => r.tone(0, { type: "triangle", freq: 4200 * j, freqEnd: 3600 * j, decay: 0.014, peak: 0.07 }).noise(0, { type: "highpass", freq: 6500, decay: 0.008, peak: 0.05 }),
  click: (r, j) => r.tone(0, { type: "triangle", freq: 1500 * j, freqEnd: 1150 * j, decay: 0.04, peak: 0.26 }).noise(0, { type: "bandpass", freq: 3200, q: 2, decay: 0.018, peak: 0.12 }),
  clack: (r, j, t = 0) => {
    r.noise(t, { type: "highpass", freq: 3000, decay: 0.025, peak: 0.35 });
    r.tone(t, { type: "triangle", freq: 2350 * j, decay: 0.07, peak: 0.12 });
    r.tone(t, { type: "triangle", freq: 3530 * j, decay: 0.05, peak: 0.07 });
    r.noise(t + 0.045, { type: "bandpass", freq: 950, q: 1.6, decay: 0.06, peak: 0.45 });
    return r.tone(t + 0.045, { freq: 190 * j, freqEnd: 95, decay: 0.1, peak: 0.55 });
  },
  pulse: (r, k, t = 0) => {
    r.tone(t, { freq: 48 + k * 26, freqEnd: 38 + k * 18, decay: 0.32, peak: 0.55 + k * 0.35 });
    r.tone(t, { type: "triangle", freq: 96 + k * 52, freqEnd: 70 + k * 30, decay: 0.12, peak: 0.18 });
    return r.noise(t, { type: "lowpass", freq: 260 + k * 200, decay: 0.08, peak: 0.35 });
  },
  flip: (r, j) => r.noise(0, { type: "bandpass", freq: 1400 * j, freqEnd: 3200 * j, q: 1.2, attack: 0.01, decay: 0.07, peak: 0.25 }).tone(0.02, { type: "sine", freq: 880 * j, decay: 0.12, peak: 0.12 }),
  epic: (r) => {
    [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => r.tone(i * 0.035, { type: "triangle", freq: f, attack: 0.01, decay: 1.1, peak: 0.16 }));
    return r.noise(0, { type: "highpass", freq: 5000, attack: 0.02, decay: 0.6, peak: 0.06 });
  },
  legendary: (r) => {
    r.tone(0, { freq: 70, freqEnd: 34, decay: 0.9, peak: 0.9 });
    r.noise(0, { brown: true, type: "lowpass", freq: 700, decay: 0.6, peak: 0.5 });
    const chord = [220, 277.18, 329.63, 440, 493.88, 554.37, 659.25, 880, 1108.73, 1318.5];
    chord.forEach((f, i) => {
      r.tone(0.02 + i * 0.03, { type: "triangle", freq: f, attack: 0.03, decay: 2.4, peak: 0.12 });
      r.tone(0.02 + i * 0.03, { type: "sine", freq: f * 2, detune: 7, attack: 0.05, decay: 1.6, peak: 0.04 });
    });
    for (let i = 0; i < 8; i++) r.tone(0.25 + i * 0.09, { type: "sine", freq: 1760 * Math.pow(2, (i % 5) / 5), decay: 0.5, peak: 0.05 });
    return r.noise(0.05, { type: "highpass", freq: 6000, attack: 0.08, decay: 1.6, peak: 0.1 });
  },
  count: (r) => r.tone(0, { type: "square", freq: 2600, decay: 0.012, peak: 0.035 }),
  medal: (r) => {
    r.tone(0, { type: "triangle", freq: 1318.5, decay: 0.9, peak: 0.16 });
    r.tone(0.06, { type: "triangle", freq: 1975.5, decay: 0.7, peak: 0.1 });
    r.tone(0, { freq: 160, freqEnd: 80, decay: 0.15, peak: 0.4 });
    return r.noise(0.03, { type: "highpass", freq: 5500, decay: 0.4, peak: 0.08 });
  },
};

/** Nhịp bass dồn trước khi lật thẻ, `best` 0–3. TS: sound/ui.ts dòng 84–92; độ dài như GachaScreen.tsx dòng 174. */
function gachaBuildUp(best) {
  return (r) => {
    const seconds = 0.6 + best * 0.22;
    const n = 3 + best;
    for (let i = 0; i < n; i++) {
      const u = i / Math.max(1, n - 1);
      UI.pulse(r, u, seconds * (1 - Math.pow(1 - u, 1.6)) * 0.92);
    }
    return r;
  };
}

/** Chuỗi hạ (DOUBLE KILL…), `tier` 1–5. TS: sound/guns.ts dòng 1196–1218 (bỏ trễ 0,16 s, để code tự trễ). */
function streak(tier) {
  return (r) => {
    const scale = [523.25, 587.33, 659.25, 783.99, 880, 1046.5, 1174.66, 1318.5];
    const notes = clamp(tier + 1, 2, 6);
    const base = clamp(tier - 1, 0, 2);
    for (let i = 0; i < notes; i++) {
      const f = scale[base + i];
      r.tone(i * 0.065, { type: "triangle", freq: f, decay: 0.28, peak: 0.3 });
      r.tone(i * 0.065, { freq: f * 2.76, decay: 0.12, peak: 0.07 });
    }
    const end = notes * 0.065;
    if (tier >= 4) {
      r.tone(0, { freq: 110, freqEnd: 42, decay: 0.45, peak: 0.9 });
      r.noise(0, { brown: true, type: "lowpass", freq: 380, decay: 0.3, peak: 0.5 });
      const top = scale[base + notes - 1];
      for (const k of [1, 1.26, 1.5]) r.tone(end, { type: "triangle", freq: top * k, decay: 0.9, peak: 0.12 });
    }
    return r;
  };
}

// ---------------------------------------------------------------------------- bước chân (B-AUD-2)

/** Hạt ồn ngắn rải theo thời gian: lớp "lạo xạo" của tuyết, sỏi. */
function grains(r, rng, t0, span, count, fLo, fHi, peak) {
  for (let g = 0; g < count; g++) {
    const t = t0 + span * Math.pow(rng(), 1.6);
    r.noise(t, { type: "bandpass", freq: rng.range(fLo, fHi), q: rng.range(1.5, 4), attack: 0.0008, decay: rng.range(0.004, 0.014), peak: peak * rng.range(0.3, 1) });
  }
}

/** Tuyết: gót rồi mũi chân, mỗi lần nén tuyết là chuỗi hạt "kẹt kẹt" dày, đáy trầm mềm. */
function stepSnow(r, rng) {
  const toe = rng.range(0.06, 0.1);
  r.noise(0, { brown: true, type: "lowpass", freq: 320, decay: 0.06, peak: 0.6 });
  grains(r, rng, 0.002, rng.range(0.07, 0.11), rng.int(28, 40), 1400, 5200, 0.5);
  r.noise(toe, { brown: true, type: "lowpass", freq: 280, decay: 0.05, peak: 0.35 });
  grains(r, rng, toe, rng.range(0.05, 0.08), rng.int(16, 26), 1800, 6000, 0.35);
  return r.filter("lowpass", 7500, 0);
}

/** Đất nện: gót dậm đục, sạn lạo xạo, mũi chân miết. */
function stepDirt(r, rng) {
  const p = rng.range(0.9, 1.1);
  r.noise(0, { brown: true, type: "lowpass", freq: 600 * p, decay: 0.06, peak: 0.9, attack: 0.002 });
  r.tone(0, { freq: 110 * p, freqEnd: 60, decay: 0.05, peak: 0.45 });
  grains(r, rng, 0.004, 0.05, rng.int(8, 14), 1800, 4200, 0.25);
  const toe = rng.range(0.06, 0.09);
  r.noise(toe, { type: "bandpass", freq: 1300 * p, freqEnd: 800 * p, q: 1, attack: 0.015, decay: 0.06, peak: 0.3 });
  r.noise(toe, { brown: true, type: "lowpass", freq: 500, decay: 0.04, peak: 0.35 });
  return r;
}

/** Đồ nghề trên người khi chạy: vải sột soạt, băng đạn lách cách trong túi, khoá dây súng leng keng. */
function foleyGear(r, rng) {
  const p = rng.range(0.92, 1.08);
  r.noise(0, { type: "bandpass", freq: rng.range(1800, 2600), freqEnd: rng.range(2800, 3600), q: 0.8, attack: rng.range(0.03, 0.06), decay: rng.range(0.08, 0.14), peak: 0.45 });
  const n = rng.int(2, 4);
  for (let i = 0; i < n; i++) {
    const t = rng.range(0.02, 0.14);
    if (rng() < 0.6) r.clack(t, rng.range(1600, 2600) * p, rng.range(0.15, 0.3)); // băng đạn va nhau (nhựa/kim loại)
    else r.ring(t, rng.range(3600, 4800), [[1, 0.06], [2.4, 0.025, 0.5]], rng.range(0.05, 0.09), 1); // khoá dây súng
  }
  r.noise(0.01, { brown: true, type: "lowpass", freq: 400, decay: 0.05, peak: 0.25 }); // báng súng chạm người
  return r;
}

// ---------------------------------------------------------------------------- bảng công thức

/**
 * group: nhóm trong sample_index.json; code: mã id (id = 900 000 000 + code); count: số biến thể;
 * dur: thời lượng dựng (s, cắt im lặng cuối sau); loop: số giây trộn đầu–cuối cho vòng lặp; need: mục NEXT-PLAN.
 */
export const RECIPES = [
  // Cơ khí súng lúc bắn, theo loại khoá nòng.
  { group: "mech_fire_ar", code: 101, count: 4, dur: 0.35, render: mechFire("ar"), need: "B-AUD-3a", desc: "Cơ khí AR lúc bắn: kim hoả, bệ khoá nòng, lò xo đệm" },
  { group: "mech_fire_smg", code: 102, count: 4, dur: 0.35, render: mechFire("smg"), need: "B-AUD-3a", desc: "Cơ khí SMG lúc bắn: bệ khoá nhẹ, nhanh" },
  { group: "mech_fire_lmg", code: 103, count: 4, dur: 0.4, render: mechFire("lmg"), need: "B-AUD-3a", desc: "Cơ khí LMG lúc bắn: bệ khoá nặng, mắt xích dây đạn" },
  { group: "mech_fire_dmr", code: 104, count: 4, dur: 0.35, render: mechFire("dmr"), need: "B-AUD-3a", desc: "Cơ khí DMR lúc bắn" },
  { group: "mech_fire_pistol", code: 105, count: 4, dur: 0.3, render: mechFire("pistol"), need: "B-AUD-3a", desc: "Cơ khí súng lục lúc bắn: khoá trượt lùi/tới" },
  { group: "mech_fire_shotgun", code: 106, count: 3, dur: 0.3, render: mechFire("shotgun"), need: "B-AUD-3a", desc: "Cơ khí shotgun lúc bắn (bơm là mech_pump)" },
  { group: "mech_fire_bolt", code: 107, count: 3, dur: 0.25, render: mechFire("bolt"), need: "B-AUD-3a", desc: "Kim hoả súng khoá nòng trượt (kéo khoá là mech_bolt)" },
  { group: "mech_charge", code: 111, count: 4, dur: 0.4, render: charge, need: "B-AUD-9", desc: "Kéo tay cầm lên đạn AR/SMG rồi thả" },
  { group: "mech_slide_release", code: 112, count: 3, dur: 0.25, render: slideRelease, need: "B-AUD-9", desc: "Nhả khoá trượt súng lục sau khi lắp băng" },
  { group: "mech_shell_insert", code: 113, count: 6, dur: 0.25, render: shellInsert, need: "B-AUD-9", desc: "Nhét một viên vào ống tiếp đạn shotgun" },
  { group: "mech_lmg_cover", code: 114, count: 2, dur: 0.8, render: lmgCover, need: "B-AUD-9", desc: "Trung liên: mở nắp, đặt dây đạn, đóng nắp" },
  // Lớp thump trong 40 m.
  { group: "gun_thump_light", code: 201, count: 4, dur: 0.35, render: thump(0.1), need: "B-AUD-3b", desc: "Thump gần cho súng lục/SMG" },
  { group: "gun_thump_mid", code: 202, count: 4, dur: 0.4, render: thump(0.45), need: "B-AUD-3b", desc: "Thump gần cho AR" },
  { group: "gun_thump_heavy", code: 203, count: 4, dur: 0.5, render: thump(0.9), need: "B-AUD-3b", desc: "Thump gần cho LMG/DMR/sniper/shotgun/launcher" },
  // Đuôi theo 5 môi trường (ENV_SHAPE).
  { group: "gun_tail_open", code: 301, count: 4, dur: 2.4, render: tail([2.1, 1500, 0.35, 6]), need: "B-AUD-3c", desc: "Đuôi ngoài trời trống, súng trường" },
  { group: "gun_tail_open_heavy", code: 302, count: 3, dur: 4.9, render: tail([4.4, 950, 1, 8]), need: "B-AUD-3c,f", desc: "Đuôi ngoài trời súng lớn, lăn như sấm" },
  { group: "gun_tail_forest", code: 303, count: 3, dur: 2.8, render: tail([2.5, 1300, 0.5, 4], { cut: 2600, slapKeep: 0.6 }), need: "B-AUD-3c", desc: "Đuôi trong rừng: lá nuốt cao tần, khuếch tán" },
  { group: "gun_tail_urban", code: 304, count: 3, dur: 2.4, render: tail([2.0, 1800, 0.3, 10], { slapKeep: 0.8, slapGap: 0.6 }), need: "B-AUD-3c,e", desc: "Đuôi phố: nhiều tiếng dội vách rời" },
  { group: "gun_tail_hilltop", code: 305, count: 3, dur: 1.0, render: tail([2.1, 1500, 0.35, 3], { cut: 6000, hold: 0.3, fade: 0.45 }), need: "B-AUD-3c", desc: "Đuôi đỉnh đồi: khô, tan nhanh (hold 0,3 + fade 0,45)" },
  { group: "gun_tail_valley", code: 307, count: 1, dur: 4.2, render: tail([3.6, 1200, 0.6, 4], { slapKeep: 1, slapGap: 1.8 }), need: "W28 1E.2", desc: "Đuôi thung lũng: dài, sườn núi dội lại từng nhịp thưa" },
  { group: "gun_tail_indoor", code: 306, count: 3, dur: 0.7, render: tail([0.9, 1100, 0.1, 6], { cut: 2200, hold: 0.22, fade: 0.3, slapGap: 0.3 }), need: "B-AUD-3c,d", desc: "Đuôi trong nhà: ùng, ngắn (hold 0,22 + fade 0,3)" },
  // Đạn bay, nảy.
  { group: "bullet_whiz", code: 401, count: 6, dur: 0.4, render: whiz, need: "B-AUD-7", desc: "Đạn cận âm sượt trong 4 m" },
  { group: "bullet_snap", code: 402, count: 4, dur: 0.35, render: snap, need: "B-AUD-7", desc: "Đạn siêu thanh sát tai < 1 m" },
  { group: "ricochet", code: 403, count: 4, dur: 0.6, render: ricochet, need: "B-AUD-8, B-AUD-17", desc: "Đạn nảy (tổng hợp, thêm vào nhóm có 1 tệp)" },
  // Phản hồi trúng.
  { group: "hit_body", code: 501, count: 3, dur: 0.1, render: hitMarker(false), need: "B-AUD-6", desc: "Dấu trúng thân" },
  { group: "hit_head", code: 502, count: 3, dur: 0.45, render: hitMarker(true), need: "B-AUD-6", desc: "Dấu trúng đầu (keng kim loại)" },
  { group: "kill_body", code: 503, count: 2, dur: 0.35, render: killConfirm(false), need: "B-AUD-6", desc: "Xác nhận hạ (thân)" },
  { group: "kill_head", code: 504, count: 2, dur: 1.4, render: killConfirm(true), need: "B-AUD-6", desc: "Xác nhận hạ bằng đầu (chuông ngân)" },
  { group: "hit_armor", code: 505, count: 3, dur: 0.2, render: armorHit, need: "B-AUD-6", desc: "Giáp đỡ đạn" },
  { group: "hurt", code: 506, count: 3, dur: 0.3, render: hurt, need: "B-AUD-6", desc: "Mình trúng đạn (va đục)" },
  // Thế giới, khí tài.
  { group: "grenade_bounce", code: 601, count: 4, dur: 0.35, render: grenadeBounce, need: "B-AUD-8", desc: "Lựu đạn nảy trên đất" },
  { group: "grenade_throw", code: 602, count: 3, dur: 0.6, render: grenadeThrow, need: "B-AUD-8", desc: "Rút chốt, bật thìa, vút tay ném" },
  { group: "mine_beep", code: 603, count: 2, dur: 0.3, render: mineBeep, need: "B-AUD-8", desc: "Mìn gài: tách + hai bíp" },
  { group: "knife_swing", code: 604, count: 4, dur: 0.3, render: knifeSwing, need: "B-AUD-8", desc: "Vung dao" },
  { group: "shell_soft", code: 605, count: 3, dur: 0.1, render: shellSoft, need: "B-AUD-8", desc: "Vỏ đạn rơi nền mềm" },
  { group: "launcher_fire", code: 606, count: 3, dur: 0.35, render: launcherFire, need: "B-AUD-5", desc: "Phóng lựu 40 mm" },
  { group: "missile_launch", code: 607, count: 3, dur: 1.7, render: missileLaunch, need: "B-AUD-5", desc: "Tên lửa/rocket rời ống" },
  // Buồng lái, khoá mục tiêu (TS: sound/air.ts dòng 114–137).
  { group: "lock_seek", code: 701, count: 1, dur: 0.1, render: beep("square", 1180, 0.06), need: "B-AUD-5", desc: "IGLA đang khoá (bíp ngắt quãng, code tự lặp)" },
  { group: "lock_locked", code: 702, count: 1, dur: 0.15, render: beep("square", 1760, 0.09), need: "B-AUD-5", desc: "IGLA đã khoá (bíp cao)" },
  { group: "cockpit_warn_aimed", code: 703, count: 1, dur: 0.18, render: beep("triangle", 900, 0.12, 0.28), need: "B-AUD-5", desc: "Buồng lái: đang bị ngắm" },
  { group: "cockpit_warn_locked", code: 704, count: 1, dur: 0.12, render: beep("triangle", 1250, 0.07, 0.28), need: "B-AUD-5", desc: "Buồng lái: đã bị khoá" },
  { group: "cockpit_warn_missile", code: 705, count: 1, dur: 0.25, render: (r) => r.tone(0, { type: "square", freq: 1400, peak: 0.3, decay: 0.08 }).tone(0.1, { type: "square", freq: 1000, peak: 0.3, decay: 0.08 }), need: "B-AUD-5", desc: "Buồng lái: tên lửa bay tới (hai tông)" },
  // Bộ đàm.
  { group: "radio_squelch_open", code: 801, count: 4, dur: 0.25, render: squelchOpen, need: "B-AUD-15", desc: "Bộ đàm bật máy (xè + chíp), đã lọc 300–3400 Hz" },
  { group: "radio_squelch_close", code: 802, count: 4, dur: 0.3, render: squelchClose, need: "B-AUD-15", desc: "Bộ đàm nhả nút (roger beep + xè tắt)" },
  { group: "radio_static", code: 803, count: 1, dur: 2.25, loop: 0.25, render: radioStatic, need: "B-AUD-15", desc: "Nhiễu nền bộ đàm lúc nói, vòng lặp 2 s" },
  { group: "ping_spot", code: 811, count: 1, dur: 0.3, render: PINGS.spot, need: "B-AUD-15", desc: "Đánh dấu chỗ" },
  { group: "ping_enemy", code: 812, count: 1, dur: 0.25, render: PINGS.enemy, need: "B-AUD-15", desc: "Đánh dấu địch" },
  { group: "ping_danger", code: 813, count: 1, dur: 0.25, render: PINGS.danger, need: "B-AUD-15", desc: "Đánh dấu nguy hiểm" },
  { group: "ping_order", code: 814, count: 1, dur: 0.25, render: PINGS.order, need: "B-AUD-15", desc: "Lệnh đội" },
  { group: "ping_spotted", code: 815, count: 1, dur: 0.2, render: PINGS.spotted, need: "B-AUD-15", desc: "Ống nhòm đánh dấu được mục tiêu" },
  // Giao diện, HUD.
  { group: "ui_tick", code: 901, count: 3, dur: 0.05, render: (r, rng) => UI.tick(r, rng.range(0.98, 1.02)), need: "B-AUD-19", desc: "Rê chuột qua nút" },
  { group: "ui_click", code: 902, count: 3, dur: 0.08, render: (r, rng) => UI.click(r, rng.range(0.98, 1.02)), need: "B-AUD-19", desc: "Bấm nút" },
  { group: "ui_clack", code: 903, count: 3, dur: 0.2, render: (r, rng) => UI.clack(r, rng.range(0.98, 1.02)), need: "B-AUD-19", desc: "Chọn trang bị / lắp phụ kiện" },
  { group: "ui_pulse", code: 904, count: 5, dur: 0.4, render: (r, _rng, i, n) => UI.pulse(r, i / (n - 1)), need: "B-AUD-19", desc: "Nhịp bass gacha; biến thể thứ i có độ dồn k = i/4 (theo thứ tự)" },
  { group: "ui_flip", code: 905, count: 3, dur: 0.18, render: (r, rng) => UI.flip(r, rng.range(0.97, 1.03)), need: "B-AUD-19", desc: "Lật thẻ thường" },
  { group: "ui_epic", code: 906, count: 1, dur: 1.3, render: UI.epic, need: "B-AUD-19", desc: "Ra thẻ Sử thi" },
  { group: "ui_legendary", code: 907, count: 1, dur: 2.8, render: UI.legendary, need: "B-AUD-19", desc: "Ra thẻ Huyền thoại" },
  { group: "ui_count", code: 908, count: 1, dur: 0.03, render: UI.count, need: "B-AUD-19", desc: "Số đếm nhảy ở bảng tổng kết" },
  { group: "ui_medal", code: 909, count: 1, dur: 1.0, render: UI.medal, need: "B-AUD-19", desc: "Huân chương mở khoá" },
  { group: "ui_gacha_buildup", code: 910, count: 4, dur: 1.7, render: (r, _rng, i) => gachaBuildUp(i)(r), need: "B-AUD-19", desc: "Dồn nhịp trước khi lật; biến thể thứ i ứng với độ hiếm cao nhất i (0–3), dài 0,6 + 0,22·i s" },
  { group: "ui_streak", code: 911, count: 5, dur: 1.5, render: (r, _rng, i) => streak(i + 1)(r), need: "B-AUD-6, B-AUD-14", desc: "Stinger chuỗi hạ; biến thể thứ i là bậc i+1 (1–5)" },
  { group: "ui_buy", code: 912, count: 1, dur: 0.55, render: (r) => r.noise(0, { type: "bandpass", freq: 2200, q: 3, decay: 0.03, peak: 0.6 }).tone(0, { freq: 200, freqEnd: 110, decay: 0.06, peak: 0.4 }).tone(0.06, { type: "triangle", freq: 1568, decay: 0.35, peak: 0.45 }).tone(0.06, { type: "triangle", freq: 2093, decay: 0.45, peak: 0.4 }).tone(0.06, { freq: 2093 * 2.7, decay: 0.15, peak: 0.1 }), need: "B-AUD-8", desc: "Mua đồ (ka-ching). TS: sound/guns.ts dòng 1606–1617" },
  { group: "ui_zone_tick", code: 913, count: 1, dur: 0.25, render: (r) => r.tone(0, { type: "square", freq: 110, decay: 0.14, peak: 0.25 }).tone(0, { freq: 55, decay: 0.2, peak: 0.7 }).noise(0, { type: "bandpass", freq: 1800, q: 1, decay: 0.08, peak: 0.3 }), need: "B-AUD-8", desc: "Trừ máu ngoài vùng an toàn. TS: sound/guns.ts dòng 1547–1555" },
  { group: "ui_countdown", code: 914, count: 1, dur: 0.22, render: (r) => r.tone(0, { type: "triangle", freq: 880, decay: 0.18, peak: 0.6 }).tone(0, { freq: 1760, decay: 0.1, peak: 0.15 }), need: "B-AUD-8", desc: "Đếm ngược. TS: sound/guns.ts dòng 1557–1570" },
  { group: "ui_countdown_go", code: 915, count: 1, dur: 0.9, render: (r) => r.tone(0, { type: "triangle", freq: 1320, decay: 0.7, peak: 0.6 }).tone(0, { freq: 660, decay: 0.8, peak: 0.5 }).tone(0, { freq: 1980, decay: 0.4, peak: 0.15 }), need: "B-AUD-8", desc: "BẮT ĐẦU" },
  // Bước chân bề mặt còn thiếu, đồ nghề.
  { group: "step_snow", code: 1001, count: 8, dur: 0.25, render: stepSnow, need: "B-AUD-2", desc: "Bước chân trên tuyết (tổng hợp)" },
  { group: "step_dirt", code: 1002, count: 8, dur: 0.22, render: stepDirt, need: "B-AUD-2", desc: "Bước chân trên đất nện (tổng hợp)" },
  { group: "foley_gear", code: 1003, count: 6, dur: 0.3, render: foleyGear, need: "B-AUD-2", desc: "Đồ nghề lách cách khi chạy" },
].map((r) => ({ ...r, id: ID(r.code) }));
