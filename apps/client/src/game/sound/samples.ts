// Tiếng động mẫu (ghi âm thật, CC0 Freesound, dựng bằng `pnpm sfx` vào public/sfx/): nạp lười theo nhóm, giải mã một lần.
// Chưa nạp xong (hay tải lỗi) thì các hàm trả null và chỗ gọi dùng tiếng tổng hợp cũ, nên trận vẫn có tiếng ngay từ đầu.
import { audio, type Bus, type Place } from "./engine.ts";
import { SAMPLE_FILES, type SampleGroup } from "./sampleIndex.ts";
import type { VoicePriority } from "./voices.ts";

export type { SampleGroup };

const BASE = `${import.meta.env.BASE_URL ?? "/"}sfx/`;

interface Entry {
  file: string;
  /** Id Freesound trong tên tệp (để chọn biến thể theo khẩu súng). */
  id: number;
  buf: AudioBuffer | null;
}

const groups = new Map<SampleGroup, { entries: Entry[]; loading: boolean; last: number }>();
let ctxOf: BaseAudioContext | null = null;

/** Bỏ mẫu gần như im ở hai đầu: phần đệm của bộ mã MP3 (trình duyệt không bỏ thì vòng lặp có khoảng lặng, tiếng súng trễ ~30 ms). */
export function trimSilence(ch: Float32Array[], threshold = 1e-4): [number, number] {
  let a = ch[0]!.length;
  let b = 0;
  for (const c of ch) {
    let i = 0;
    while (i < c.length && Math.abs(c[i]!) < threshold) i++;
    let j = c.length;
    while (j > i && Math.abs(c[j - 1]!) < threshold) j--;
    a = Math.min(a, i);
    b = Math.max(b, j);
  }
  return b > a ? [a, b] : [0, ch[0]!.length];
}

function trimmed(ctx: BaseAudioContext, buf: AudioBuffer): AudioBuffer {
  const ch = Array.from({ length: buf.numberOfChannels }, (_, i) => buf.getChannelData(i));
  const [a, b] = trimSilence(ch);
  if (a === 0 && b === buf.length) return buf;
  const out = ctx.createBuffer(buf.numberOfChannels, b - a, buf.sampleRate);
  ch.forEach((c, i) => out.getChannelData(i).set(c.subarray(a, b)));
  return out;
}

/** Id Freesound trong tên tệp `<nhóm>_<id>[_<cụm>].mp3` (bỏ tên nhóm trước: gun_762 cũng có chữ số). */
export function sampleId(group: string, file: string): number {
  return Number(file.slice(group.length + 1).split(/[_.]/)[0]) || 0;
}

function state(group: SampleGroup) {
  const ctx = audio.ctx;
  if (ctx !== ctxOf) {
    groups.clear();
    ctxOf = ctx;
  }
  let g = groups.get(group);
  if (!g) {
    const files = (SAMPLE_FILES[group] ?? []) as readonly string[];
    g = { entries: files.map((file) => ({ file, id: sampleId(group, file), buf: null })), loading: false, last: -1 };
    groups.set(group, g);
  }
  return g;
}

/** Bắt đầu tải một nhóm (gọi lại không sao). `first`: chỉ tải tệp đầu (tiếng nền dài, khỏi tốn bộ nhớ). */
export function loadSamples(group: SampleGroup, first = false) {
  const ctx = audio.ctx;
  const g = state(group);
  if (!ctx || g.loading) return;
  g.loading = true;
  for (const e of first ? g.entries.slice(0, 1) : g.entries) {
    fetch(BASE + e.file)
      .then((r) => (r.ok ? r.arrayBuffer() : Promise.reject(new Error(String(r.status)))))
      .then((b) => ctx.decodeAudioData(b))
      .then((buf) => {
        if (audio.ctx === ctx) e.buf = trimmed(ctx, buf);
      })
      .catch(() => {
        // Không có tệp / không giải mã được: giữ tiếng tổng hợp.
      });
  }
}

/** Nạp sẵn các nhóm hay dùng ngay khi bộ máy bật (tiếng súng, trúng đích, bước chân...), nhóm khác nạp khi cần. */
export function preloadSamples(list: SampleGroup[]) {
  for (const g of list) loadSamples(g);
}

/**
 * Một mẫu của nhóm (ngẫu nhiên, tránh lặp đúng tệp vừa phát); `ids`: chỉ chọn trong các id Freesound này. Chưa có thì bắt đầu tải
 * và trả null.
 */
export function sample(group: SampleGroup, ids?: readonly number[]): AudioBuffer | null {
  if (!audio.ctx) return null;
  const g = state(group);
  if (!g.loading) loadSamples(group, group.startsWith("amb_"));
  const ready: number[] = [];
  g.entries.forEach((e, i) => {
    if (e.buf && (!ids || ids.includes(e.id))) ready.push(i);
  });
  if (!ready.length) return null;
  const choices = ready.length > 1 ? ready.filter((i) => i !== g.last) : ready;
  const i = choices[Math.floor(Math.random() * choices.length)]!;
  g.last = i;
  return g.entries[i]!.buf;
}

/** Phát một mẫu vào `out` lúc `when` (mặc định ngay), tốc độ `rate`, độ to `gain`. Trả về nguồn (để dừng sớm) hoặc null. */
export function playBuffer(out: AudioNode, buf: AudioBuffer, opts: { when?: number; rate?: number; gain?: number; offset?: number } = {}): AudioBufferSourceNode {
  const ctx = audio.ctx!;
  const src = ctx.createBufferSource();
  src.buffer = buf;
  src.playbackRate.value = opts.rate ?? 1;
  let head: AudioNode = src;
  if (opts.gain !== undefined && opts.gain !== 1) {
    const g = ctx.createGain();
    g.gain.value = opts.gain;
    head = src.connect(g);
  }
  head.connect(out);
  src.start(opts.when ?? ctx.currentTime, opts.offset ?? 0);
  return src;
}

/**
 * Phát một mẫu của nhóm qua bộ máy (độ to theo khoảng cách, lệch trái phải, giới hạn tiếng): như `audio.output` rồi phát.
 * Trả về false khi chưa có mẫu (chỗ gọi dùng tiếng tổng hợp), true khi đã phát hoặc tiếng quá xa / bị giới hạn bỏ.
 */
export function playSample(
  group: SampleGroup,
  opts: { at?: Place; volume?: number; bus?: Bus; delay?: number; hearing?: number; rate?: number; ids?: readonly number[]; prio?: VoicePriority } = {},
): boolean {
  const buf = sample(group, opts.ids);
  if (!buf) return false;
  const rate = opts.rate ?? 0.96 + Math.random() * 0.08;
  const out = audio.output(opts.bus ?? "sfx", opts.volume ?? 1, opts.at, opts.hearing, opts.prio, buf.duration / rate);
  if (out) playBuffer(out, buf, { when: audio.ctx!.currentTime + (opts.delay ?? 0), rate });
  return true;
}

/**
 * Vòng lặp mẫu (động cơ, còi, tiếng nền): một nguồn lặp mãi → độ to → lọc thấp → lệch trái phải → bus. `set` đổi độ to, tốc độ
 * (cao độ động cơ) và vị trí mỗi khung hình. Null khi chưa có mẫu.
 */
export interface SampleLoop {
  set(level: number, rate?: number, at?: Place | null, hearing?: number): void;
  stop(): void;
}

export function sampleLoop(group: SampleGroup, bus: Bus = "sfx", ids?: readonly number[]): SampleLoop | null {
  const ctx = audio.ctx;
  const buf = sample(group, ids);
  if (!ctx || !buf) return null;
  const src = ctx.createBufferSource();
  src.buffer = buf;
  src.loop = true;
  const gain = ctx.createGain();
  gain.gain.value = 0;
  const lp = ctx.createBiquadFilter();
  lp.type = "lowpass";
  lp.frequency.value = 20000;
  const pan = ctx.createStereoPanner();
  src.connect(gain).connect(lp).connect(pan).connect(audio.bus(bus));
  src.start(ctx.currentTime, Math.random() * buf.duration);
  let stopped = false;
  return {
    set(level, rate, at, hearing = 120) {
      if (stopped) return;
      const t = ctx.currentTime;
      let g = Math.max(0, level);
      if (at) {
        const L = audio.listener;
        const dx = at.x - L.x;
        const dz = at.z - L.z;
        const d = Math.hypot(dx, dz, (at.y - L.y) * 0.5);
        g *= d >= hearing ? 0 : Math.pow(1 - d / hearing, 1.7);
        pan.pan.setTargetAtTime(d > 0.5 ? Math.max(-0.85, Math.min(0.85, ((dx * Math.cos(L.yaw) - dz * Math.sin(L.yaw)) / d) * 0.85)) : 0, t, 0.05);
        lp.frequency.setTargetAtTime(Math.max(500, 17000 * Math.exp(-d / 60)), t, 0.1);
      } else if (at === null) {
        pan.pan.setTargetAtTime(0, t, 0.05);
        lp.frequency.setTargetAtTime(20000, t, 0.1);
      }
      gain.gain.setTargetAtTime(g, t, 0.08);
      if (rate !== undefined) src.playbackRate.setTargetAtTime(Math.max(0.25, Math.min(4, rate)), t, 0.08);
    },
    stop() {
      if (stopped) return;
      stopped = true;
      const t = ctx.currentTime;
      gain.gain.cancelScheduledValues(t);
      gain.gain.setTargetAtTime(0, t, 0.08);
      try {
        src.stop(t + 0.5);
      } catch {
        // Đã dừng.
      }
      setTimeout(() => {
        src.disconnect();
        gain.disconnect();
        lp.disconnect();
        pan.disconnect();
      }, 700);
    },
  };
}
