// Ghi/đọc WAV PCM 16 bit. Lượng tử hoá có dither TPDF từ PRNG có seed nên tệp ra luôn giống hệt nhau.
import { spawnSync } from "node:child_process";
import { makeRng, SR } from "./dsp.mjs";

/** Mã hoá kênh (Float32Array, cùng độ dài) thành WAV 16 bit. `seed` cho dither. */
export function encodeWav(channels, { sampleRate = SR, seed = 1 } = {}) {
  const nch = channels.length;
  const n = channels[0].length;
  const dataBytes = n * nch * 2;
  const b = Buffer.alloc(44 + dataBytes);
  b.write("RIFF", 0, "ascii");
  b.writeUInt32LE(36 + dataBytes, 4);
  b.write("WAVE", 8, "ascii");
  b.write("fmt ", 12, "ascii");
  b.writeUInt32LE(16, 16);
  b.writeUInt16LE(1, 20); // PCM
  b.writeUInt16LE(nch, 22);
  b.writeUInt32LE(sampleRate, 24);
  b.writeUInt32LE(sampleRate * nch * 2, 28);
  b.writeUInt16LE(nch * 2, 32);
  b.writeUInt16LE(16, 34);
  b.write("data", 36, "ascii");
  b.writeUInt32LE(dataBytes, 40);
  const rng = makeRng(seed ^ 0x5eed);
  let o = 44;
  for (let i = 0; i < n; i++) {
    for (let c = 0; c < nch; c++) {
      const dither = (rng() - rng()) / 32768;
      const v = Math.max(-1, Math.min(1, channels[c][i] + dither));
      b.writeInt16LE(Math.round(v * 32767), o);
      o += 2;
    }
  }
  return b;
}

/**
 * Giải mã một tệp âm thanh (mp3, wav…) thành mono float 48 kHz bằng ffmpeg.
 * Chỉ dùng cho biến thể dẫn xuất từ mẫu có sẵn; tiếng tổng hợp không cần ffmpeg.
 */
export function decodeMono(path, sampleRate = SR) {
  const r = spawnSync("ffmpeg", ["-v", "error", "-nostdin", "-i", path, "-f", "f32le", "-ac", "1", "-ar", String(sampleRate), "-"], {
    maxBuffer: 1 << 28,
  });
  if (r.error) throw new Error(`Không chạy được ffmpeg (cần cho biến thể dẫn xuất): ${r.error.message}`);
  if (r.status !== 0) throw new Error(`ffmpeg lỗi với ${path}: ${r.stderr.toString()}`);
  const raw = r.stdout;
  const out = new Float32Array(raw.length / 4);
  for (let i = 0; i < out.length; i++) out[i] = raw.readFloatLE(i * 4);
  return out;
}

/** Phiên bản ffmpeg (ghi vào manifest để biết tệp dẫn xuất sinh bằng bản nào). */
export function ffmpegVersion() {
  const r = spawnSync("ffmpeg", ["-version"]);
  if (r.status !== 0) return null;
  return r.stdout.toString().split("\n")[0].trim();
}
