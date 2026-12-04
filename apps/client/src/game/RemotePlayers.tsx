import { useEffect, useMemo, useRef, useState, type CSSProperties, type RefObject } from "react";
import { useFrame } from "@react-three/fiber";
import { Html } from "@react-three/drei";
import { Callbacks } from "@colyseus/sdk";
import type { Group, PerspectiveCamera } from "three";
import { GAIT, type PlayerState } from "@tentides/protocol";
import { myId, type IslandRoom } from "../net.ts";
import { currentWorld } from "./world.ts";
import { Character, type Motion } from "./Character.tsx";
import { useChat } from "./chatStore.ts";
import { useRoomSnapshot } from "./useRoomSnapshot.ts";
import { WEAPON, gadgetIn, isEmplacement, shipClass, shipToWorld, withAttachments, worldToShip } from "@tentides/content";
import { bodies } from "./battle/runtime.ts";
import { replay, replayPose } from "./battle/replay.ts";
import { physicsProbe } from "./battle/surface.ts";
import { muzzleOffset } from "./GunModel.tsx";
import { parts } from "./gpu/parts.tsx";
import { localPosition } from "./shared.ts";
import { getSettings } from "./settings.ts";
import { playFootstep, playLand } from "./sound/guns.ts";
import { groundProbe } from "./character/motionFx.ts";
import { cadence } from "./character/gait.ts";
import { FarCrowd, OUTFIT_COLOR, type CrowdPose, SHADOW_BUDGET, crowdRank, fullBudget, setCrowd, setMateMark, setRemoteRoot } from "./battle/FarCrowd.tsx";
import { playerTracks, sampleTrack, trackRoom } from "./netInterp.ts";
import { shipPose } from "./naval/navalRuntime.ts";


/** Nhãn vai trò trên đầu đồng đội. */
const ROLE_TAG: Record<string, string> = { rifle: "súng trường", sniper: "bắn tỉa", support: "súng máy", tanker: "lái tăng", antitank: "chống tăng" };

const BUBBLE_MS = 6000;

/** Câu nói gần nhất của một người, còn hiện trong vài giây. */
function useBubble(playerId: string): string | null {
  const lines = useChat();
  const [, rerender] = useState(0);
  const last = lines.findLast((l) => l.from === playerId);
  const age = last ? performance.now() - last.at : Infinity;
  useEffect(() => {
    if (age >= BUBBLE_MS) return;
    const timer = setTimeout(() => rerender((n) => n + 1), BUBBLE_MS - age);
    return () => clearTimeout(timer);
  }, [last?.id, age]);
  return age < BUBBLE_MS ? last!.text : null;
}

/** Ngồi trong xe (không thấy thân, không bắn trúng được); xạ thủ vũ khí cố định (ổ đại liên, cối) thì lộ người ra ngoài. */
function hiddenInVehicle(room: IslandRoom, player: PlayerState): boolean {
  // Hải chiến: người đứng vị trí trên tàu vẫn lộ người trên boong (bắn trúng được).
  if (!player.vehicle || player.vehicle.startsWith("ship:")) return false;
  const v = room.state.vehicles.get(player.vehicle);
  return !v || !isEmplacement(v.kind);
}

/** Tàu (theo trạng thái server, cùng gói với vị trí người) có boong dưới chân người này, hay "". */
function deckUnder(room: IslandRoom, p: { x: number; y: number; z: number }): string {
  let hit = "";
  room.state.naval?.ships.forEach((sh, id) => {
    if (hit) return;
    const cls = shipClass(sh.cls);
    const [lx, ly, lz] = worldToShip(sh, p.x, p.y, p.z);
    if (Math.abs(lx) < cls.beam / 2 + 1 && Math.abs(lz) < cls.length / 2 + 1 && ly > -1.5 && ly < cls.deck + 25) hit = id;
  });
  return hit;
}

function RemotePlayer({ room, id, player, carrying, war, myTeam }: { room: IslandRoom; id: string; player: PlayerState; carrying: boolean; war: boolean; myTeam: string }) {
  const world = currentWorld(room);
  const battle = room.state.mode === "battle";
  useEffect(() => () => void bodies.delete(id), [id]);
  const root = useRef<Group>(null);
  const avatar = useRef<Group>(null);
  const [connected, setConnected] = useState(player.connected);
  const [alive, setAlive] = useState(player.alive);
  const [held, setHeld] = useState(player.held);
  // Ngồi trong lõi đám cỏ cao là đang nấp: giấu bảng tên (bản đồ nhỏ cũng giấu chấm).
  const [pose, setPose] = useState<"stand" | "sit" | "hidden">("stand");
  const bubble = useBubble(id);
  const interp = useMemo(() => ({ x: 0, y: 0, z: 0, rotY: 0 }), []);
  const deckLocal = useMemo(() => ({ ship: "", x: 0, y: 0, z: 0 }), []);

  useFrame((_, dt) => {
    const g = root.current;
    if (!g) return;
    // Killcam đang chiếu: đứng đúng chỗ, đúng tư thế trong băng ghi (xem battle/replay.ts).
    const rp = battle ? replayPose(id) : null;
    // Hải chiến: người trên boong tàu vẽ theo tàu đang vẽ (không thì trông như trượt lùi sau tàu đang chạy).
    const deck = !rp && room.state.battleMode === "naval" ? deckUnder(room, player) : "";
    const deckShip = deck ? room.state.naval.ships.get(deck) : undefined;
    const deckPose = deck ? shipPose(deck) : undefined;
    if (deckShip && deckPose) {
      // Đứng trên boong: lấy chỗ đứng theo toạ độ riêng của tàu (vị trí người và tàu cùng một gói server) rồi đặt lên
      // tàu đang vẽ, kéo mượt trong toạ độ của tàu.
      const [lx, ly, lz] = worldToShip(deckShip, player.x, player.y, player.z);
      const k = deckLocal.ship === deck ? Math.min(1, dt * 12) : 1;
      deckLocal.ship = deck;
      deckLocal.x += (lx - deckLocal.x) * k;
      deckLocal.y += (ly - deckLocal.y) * k;
      deckLocal.z += (lz - deckLocal.z) * k;
      const [wx, wy, wz] = shipToWorld(deckPose, deckLocal.x, deckLocal.y, deckLocal.z);
      g.position.set(wx, wy, wz);
      if (avatar.current) {
        const want = player.rotY - deckShip.rotY + deckPose.rotY;
        const cur = avatar.current.rotation.y;
        avatar.current.rotation.y = cur + Math.atan2(Math.sin(want - cur), Math.cos(want - cur)) * Math.min(1, dt * 12);
      }
    } else if (!rp && sampleTrack(playerTracks, id, interp)) {
      deckLocal.ship = "";
      // Nội suy Hermite giữa các gói server, vẽ lùi một chút (netInterp.ts): mượt dù mạng rung.
      g.position.set(interp.x, interp.y, interp.z);
      if (avatar.current) avatar.current.rotation.y = interp.rotY;
    } else {
      // Chưa có băng (vừa vào): kéo dần về vị trí mới nhất.
      const src = rp ?? player;
      const t = replay.snap ? 1 : Math.min(1, dt * 12);
      g.position.x += (src.x - g.position.x) * t;
      g.position.y += (src.y - g.position.y) * t;
      g.position.z += (src.z - g.position.z) * t;
      if (avatar.current) {
        const current = avatar.current.rotation.y;
        const diff = Math.atan2(Math.sin(src.rotY - current), Math.cos(src.rotY - current));
        avatar.current.rotation.y = current + diff * t;
      }
    }
    if (rp) g.visible = rp.alive;
    else if (battle && replay.snap) g.visible = player.alive && !player.vehicle;
    if (player.connected !== connected) setConnected(player.connected);
    if (player.alive !== alive) setAlive(player.alive);
    if (player.held !== held) setHeld(player.held);
    const nextPose = !player.sitting ? "stand" : world.inTallGrass(player.x, player.z) ? "hidden" : "sit";
    // Battleground: ghi chỗ thân người này đang hiện trên màn hình mình, để dò đạn trúng đúng chỗ thấy. Ngồi trong xe
    // tăng thì không có thân để bắn.
    if (battle) {
      let b = bodies.get(id);
      if (!b) {
        b = { x: 0, y: 0, z: 0, crouch: false, prone: false, rotY: 0, lean: 0, alive: false, team: "" };
        bodies.set(id, b);
      }
      b.x = g.position.x;
      b.y = g.position.y;
      b.z = g.position.z;
      b.crouch = player.crouching;
      b.prone = player.prone;
      b.lean = player.lean;
      b.rotY = avatar.current ? avatar.current.rotation.y : player.rotY;
      b.alive = player.alive && !hiddenInVehicle(room, player);
      b.team = player.team;
    }
    if (nextPose !== pose) setPose(nextPose);
  });

  if (battle) return <BattleRemote room={room} id={id} player={player} root={root} avatar={avatar} alive={alive} war={war} myTeam={myTeam} />;
  return (
    <group ref={root} position={[player.x, player.y, player.z]}>
      <Character ref={avatar} color={player.color} opacity={alive && connected ? 1 : 0.35} carrying={carrying} held={alive ? held : ""} motion={() => player} />
      {bubble && (
        <Html position={[0, 2.9, 0]} center zIndexRange={[5, 0]} className="bubble" style={{ "--c": player.color } as CSSProperties}>
          {bubble}
        </Html>
      )}
      {pose !== "hidden" && (
        <Html position={[0, pose === "sit" ? 1.75 : 2.3, 0]} center zIndexRange={[5, 0]} className="nametag" style={{ "--c": player.color } as CSSProperties}>
          {player.name}
          {!alive ? " (đã gục)" : !connected && " (mất kết nối)"}
          {carrying && " · vác rương"}
        </Html>
      )}
    </group>
  );
}

/** Battleground: người khác mang súng, giáp, mũ, áo ngụy trang; gục thì biến mất (đồ rơi lại); không hiện tên. */
/**
 * Xa hơn chừng này (m) thì vẽ hình người rút gọn; gần lại dưới mức kia thì vẽ lại đầy đủ (hai mức để khỏi chập chờn).
 * Ngoài khoảng cách còn giới hạn số người vẽ đầy đủ (fullBudget, hạng gần camera).
 */
const LOD_FAR = 55;
/** Xác nằm lại bao lâu (ms) rồi mới biến mất. */
const CORPSE_MS = 6500;
const LOD_NEAR = 47;
/** Xa hơn chừng này thì thôi đổ bóng (bóng người ở xa gần như không thấy mà tốn gấp đôi lệnh vẽ). */
const SHADOW_FAR = 32;
/** Xa hơn chừng này thì ẩn chi tiết nhỏ trên mặt. */
const DETAIL_FAR = 16;

/** Bộ đồ người khác đang cầm: súng, phụ kiện, ống ngắm, đồ ném, áo, giáp, mũ (dữ liệu thường để so sánh được). */
function buildLook(room: IslandRoom, player: PlayerState) {
  const k = player.kit;
  // Khí tài lớp lính: M203 thì cầm súng trường chính; khí tài khác cầm trên tay phải như đồ ném.
  const gadget = room.state.battleMode !== "solo" && (k.active === "gadget1" || k.active === "gadget2") ? gadgetIn(player.gear.cls, k.active) : "";
  const slot = gadget === "m203" ? "primary1" : k.active;
  const weapon = slot === "primary1" || slot === "primary2" || slot === "pistol" ? k[slot] : "";
  let atts = slot === "primary1" ? k.att1 : slot === "primary2" ? k.att2 : slot === "pistol" ? k.attP : "";
  // Lính Đột Kích: ống phóng lựu M203 dưới nòng súng trường.
  if (player.gear.cls === "assault" && room.state.battleMode !== "solo" && WEAPON.get(weapon)?.class === "ar") atts = atts ? `${atts},m203` : "m203";
  return {
    weapon,
    atts,
    skin: weapon ? (player.skins.get(weapon) ?? "") : "",
    sight: slot === "primary1" ? k.sight1 : slot === "primary2" ? k.sight2 : slot === "pistol" ? k.sightP : "",
    throwable: ["frag", "smoke", "flash", "mine"].includes(slot) ? slot : gadget && gadget !== "m203" ? gadget : "",
    knife: slot === "",
    outfit: k.outfit,
    armor: player.gear.jugg ? 3 : k.armor,
    helmet: player.gear.jugg ? 3 : k.helmet,
  };
}

function BattleRemote({ room, id, player, root, avatar, alive, war, myTeam }: { room: IslandRoom; id: string; player: PlayerState; root: RefObject<Group | null>; avatar: RefObject<Group | null>; alive: boolean; war: boolean; myTeam: string }) {
  // Ở xa: hình người rút gọn; ngồi trong xe tăng: không vẽ người. Mới vào thì vẽ trong đám đông trước, được xếp hạng
  // gần camera mới dựng nhân vật đầy đủ (khỏi dựng cả trăm nhân vật cùng lúc khi vào trận).
  const [far, setFar] = useState(true);
  const [inTank, setInTank] = useState(hiddenInVehicle(room, player));
  const [pose, setPose] = useState<CrowdPose>("stand");
  // Xác nằm lại trên đất chừng CORPSE_MS sau khi gục (chỉ khi thấy người này gục, không phải vào trận đã gục sẵn).
  const [corpse, setCorpse] = useState(false);
  const wasAlive = useRef(alive);
  useEffect(() => {
    const died = wasAlive.current && !alive;
    wasAlive.current = alive;
    if (!died) {
      if (alive) setCorpse(false);
      return;
    }
    setCorpse(true);
    const t = setTimeout(() => setCorpse(false), CORPSE_MS);
    return () => clearTimeout(t);
  }, [alive]);
  const shadow = useRef({ on: true, detail: true, at: 0 });
  // Nhân vật đầy đủ dựng mới thì mọi khối mặc định đổ bóng, hiện chi tiết: tính lại từ đầu.
  useEffect(() => {
    shadow.current = { on: true, detail: true, at: 0 };
  }, [far]);
  // `war`, `myTeam` đọc một lần ở RemotePlayers (cha) rồi truyền xuống: trước đây mỗi lính từ xa tự đăng ký hai selector nữa
  // chạy mỗi gói state (trận 100 người là 200 lần gọi mỗi gói).
  const mate = !!myTeam && myTeam === player.team;
  // Bộ đồ đang cầm chỉ dựng lại khi một trường nguồn đổi (khoá chuỗi rẻ hơn dựng object + so sánh sâu mỗi gói state).
  const lookMemo = useRef<{ key: string; value: ReturnType<typeof buildLook> | null }>({ key: "", value: null });
  const look = useRoomSnapshot(room, () => {
    const k = player.kit;
    const key = `${k.active}|${k.primary1}|${k.primary2}|${k.pistol}|${k.att1}|${k.att2}|${k.attP}|${k.sight1}|${k.sight2}|${k.sightP}|${k.outfit}|${k.armor}|${k.helmet}|${player.gear.cls}|${player.gear.jugg}|${room.state.battleMode}|${player.skins.get((k as unknown as Record<string, string>)[k.active] ?? "") ?? ""}`;
    if (lookMemo.current.key !== key || !lookMemo.current.value) lookMemo.current = { key, value: buildLook(room, player) };
    return lookMemo.current.value!;
  });
  // Súng người khác chạm tường: dò tia từ ngực theo hướng họ ngắm (vài lần mỗi giây, chỉ khi ở gần).
  const wall = useRef({ value: 0, at: 0 });
  // Thay đạn, rút súng của người khác: server chỉ báo cờ đang thay đạn và món đang cầm, máy mình tự đếm thời gian.
  const anim = useRef({ reloadAt: 0, reloading: false, weapon: "", swapAt: 0 });
  // Nhảy, rơi của người khác: server báo cờ đang trên không (gait), vận tốc đứng đo từ vị trí đang vẽ.
  const jump = useRef({ air: false, jumps: 0, pending: 0, vy: 0, minVy: 0, y: player.y });
  const ground = useMemo(() => groundProbe(currentWorld(room)), [room]);
  const motion = useMemo(() => {
    const m: Motion = { moving: false };
    return () => {
      const w = wall.current;
      const now = performance.now();
      if (now - w.at > 120) {
        w.at = now;
        w.value = 0;
        const def = WEAPON.get(look.weapon);
        if (def && player.alive && physicsProbe.cast && Math.hypot(player.x - localPosition.x, player.z - localPosition.z) < 60) {
          const reach = def.class === "pistol" ? 0.62 : 0.4 + muzzleOffset(def.id)[2];
          const yaw = player.rotY;
          const cp = Math.cos(player.aimPitch);
          const hit = physicsProbe.cast(player.x, player.y + (player.crouching ? 1.05 : 1.42), player.z, Math.sin(yaw) * cp, Math.sin(player.aimPitch), Math.cos(yaw) * cp, reach + 0.15);
          if (hit && hit.t > 0.2 && Math.abs(hit.ny) < 0.6) w.value = Math.min(1, Math.max(0, (reach + 0.15 - hit.t) / (reach * 0.55)));
        }
      }
      m.wall = w.value;
      m.speed = speedNow.current;
      const src = replayPose(id) ?? player;
      const an = anim.current;
      const k = player.kit;
      const def = WEAPON.get(look.weapon);
      if (k.reloading && !an.reloading) an.reloadAt = now;
      an.reloading = k.reloading;
      const reloadDur = def ? withAttachments(def, k.active === "primary1" ? k.att1 : k.active === "primary2" ? k.att2 : k.attP).reload : 1;
      m.reload = k.reloading && def ? Math.min(0.99, (now - an.reloadAt) / (reloadDur * 1000)) : undefined;
      const current = `${k.active}|${look.weapon}`;
      if (current !== an.weapon) {
        if (an.weapon) an.swapAt = now;
        an.weapon = current;
      }
      const sk = Math.min(1, (now - an.swapAt) / 500);
      m.swap = 1 - sk * sk * (3 - 2 * sk);
      m.moving = src.moving;
      // Trượt, lao người, nhảy (chỉ có khi xem trực tiếp; killcam không ghi dáng này).
      const gait = src === player ? player.gait : 0;
      m.sliding = (gait & GAIT.kind) === GAIT.slide;
      m.diving = (gait & GAIT.kind) === GAIT.dive;
      m.airborne = (gait & GAIT.air) !== 0;
      m.vy = jump.current.vy;
      m.jumps = jump.current.jumps;
      // Chạy nước rút: không có cờ riêng, đoán theo tốc độ thật (đi bộ 5,6 m/s, chạy 7,3–8,6 m/s tuỳ súng).
      m.running = (speedNow.current > 6.9 && !src.crouching && !src.prone && !src.aiming) || m.sliding;
      m.swimming = player.swimming;
      m.crouching = src.crouching;
      m.prone = src.prone;
      m.aiming = src.aiming;
      m.aimPitch = src.aimPitch;
      m.lean = src.lean;
      m.firing = src.shots;
      m.hp = player.hp;
      m.dead = !src.alive;
      m.act = player.act;
      m.actN = player.actN;
      return m;
    };
  }, [player, look.weapon, id]);
  // Tiếng bước chân: nhịp theo tốc độ đi thật (đo từ vị trí), mặt đất bê tông hay cỏ; ngồi xổm thì rón rén.
  const steps = useRef({ acc: 0 });
  // Tốc độ thật (đo từ vị trí đang vẽ, làm mượt) để chân bước khớp tốc độ, không lướt.
  const speedNow = useRef(0);
  const lastPos = useRef<{ x: number; z: number } | null>(null);
  useFrame(({ camera }, dt) => {
    const r = root.current;
    // Mức chi tiết theo khoảng cách tới camera.
    if (r) {
      // Khoảng cách hiệu dụng: qua ống phóng đại người ở xa choán khung như người ở gần, nên chọn độ chi tiết theo
      // d·tan(fov/2)/tan(fov gốc/2) (không bao giờ lớn hơn khoảng cách thật) thay vì khoảng cách thẳng.
      const zoomK = Math.min(1, Math.tan((camera as PerspectiveCamera).fov * Math.PI / 360) / Math.tan((getSettings().fov * Math.PI) / 360));
      const d = camera.position.distanceTo(r.position) * Math.max(0.05, zoomK);
      // Trận đông (chiến trường 100 người): vẽ đầy đủ ở gần hơn. Dù gần, chỉ vài người gần camera nhất (theo mức đồ
      // hoạ) được vẽ nhân vật đầy đủ; còn lại vẽ chung trong đám đông instanced (FarCrowd): lúc xuất phát vài chục đồng
      // đội đứng quanh căn cứ không còn thành hàng nghìn lệnh vẽ.
      const crowd = room.state.players.size > 60 ? 0.65 : 1;
      const rank = crowdRank(id);
      const budget = fullBudget();
      if (!far && (d > LOD_FAR * crowd || rank >= budget + 2)) setFar(true);
      else if (far && d < LOD_NEAR * crowd && rank < budget) setFar(false);
      const now = performance.now();
      const sh = shadow.current;
      if (!far && avatar.current && now - sh.at > 400) {
        sh.at = now;
        // Bóng đổ riêng chỉ cho vài người gần nhất (bóng của đám đông vẽ chung một lệnh).
        const want = d < SHADOW_FAR && rank < SHADOW_BUDGET;
        const detail = d < DETAIL_FAR;
        if (want !== sh.on || detail !== sh.detail) {
          sh.on = want;
          sh.detail = detail;
          avatar.current.traverse((o) => {
            // Khối vẽ gộp (gpu/parts.tsx) không phải Mesh: bật tắt bóng qua bảng gộp, chi tiết nhỏ thì ẩn chỗ giữ chỗ.
            if (parts.current?.has(o)) {
              if (o.userData.tiny) o.visible = detail;
              else parts.current.setCast(o, want);
              return;
            }
            if (!(o as { isMesh?: boolean }).isMesh) return;
            // Chi tiết nhỏ trên mặt: ở xa thì ẩn hẳn (không thấy được mà mỗi cái một lệnh vẽ).
            if (o.userData.tiny) o.visible = detail;
            else o.castShadow = want;
          });
        }
      }
    }
    const hidden = hiddenInVehicle(room, player);
    if (hidden !== inTank) setInTank(hidden);
    const nextPose = !player.alive ? "dead" : player.prone ? "prone" : player.crouching ? "crouch" : "stand";
    if (nextPose !== pose) setPose(nextPose);
    if (r && dt > 0) {
      const lp = lastPos.current;
      if (lp) {
        const v = Math.hypot(r.position.x - lp.x, r.position.z - lp.z) / dt;
        speedNow.current += (Math.min(15, v) - speedNow.current) * Math.min(1, dt * 8);
      }
      lastPos.current = { x: r.position.x, z: r.position.z };
      // Vận tốc đứng (làm mượt) và cú nhảy: vừa lên không mà đang đi lên là nhảy (diễn nhún lấy đà); vừa chạm đất
      // sau cú rơi mạnh thì tiếng dậm chân.
      const j = jump.current;
      j.vy += ((r.position.y - j.y) / dt - j.vy) * Math.min(1, dt * 12);
      j.y = r.position.y;
      const air = (player.gait & GAIT.air) !== 0 && player.alive;
      if (air && !j.air) {
        j.pending = 0.25;
        j.minVy = 0;
      }
      if (j.pending > 0) {
        j.pending -= dt;
        if (j.vy > 1.2) {
          j.jumps++;
          j.pending = 0;
        }
      }
      if (air) j.minVy = Math.min(j.minVy, j.vy);
      else if (j.air && j.minVy < -6 && Math.hypot(player.x - localPosition.x, player.z - localPosition.z) < 50) playLand({ x: r.position.x, y: r.position.y, z: r.position.z }, Math.min(1, (-j.minVy - 3.5) / 9));
      j.air = air;
    }
    const st = steps.current;
    // Tốc độ đo từ vị trí đang vẽ (mượt), không đo từ gói server (giật bậc thang theo nhịp gói).
    const speed = speedNow.current;
    if (!player.alive || !player.moving || speed < 0.5 || player.swimming || player.vehicle) return;
    const run = speed > 6;
    st.acc += dt;
    // Một tiếng mỗi bước, nhịp chung với chân nhân vật (character/gait.ts).
    const interval = 1 / cadence(speed, player.prone ? "prone" : player.crouching ? "crouch" : "stand");
    if (st.acc < interval) return;
    st.acc = 0;
    if (Math.hypot(player.x - localPosition.x, player.z - localPosition.z) > 60) return;
    const ground = currentWorld(room).surface(player.x, player.z).ground;
    const onDeck = player.y > currentWorld(room).heightAt(player.x, player.z) + 0.8;
    playFootstep({ x: player.x, y: player.y, z: player.z }, onDeck ? "metal" : ground && ground !== "dirt" ? "concrete" : "grass", run && !player.crouching && !player.prone);
  });
  // Đăng ký nhóm gốc để xếp hạng ai gần camera nhất.
  useEffect(() => {
    if (!root.current) return;
    setRemoteRoot(id, root.current);
    return () => setRemoteRoot(id, null);
  }, [id, root]);
  // Ở xa: vẽ chung trong đám đông instanced (FarCrowd), ở đây chỉ còn nhóm rỗng giữ vị trí, hướng nhìn.
  const band = player.team === "blue" || player.team === "red" ? player.color : undefined;
  useEffect(() => {
    if (!far || !root.current || !avatar.current) return;
    setCrowd(id, { root: root.current, yaw: avatar.current, pose, cloth: OUTFIT_COLOR[look.outfit] ?? OUTFIT_COLOR.woodland!, band, gun: !!look.weapon });
    return () => setCrowd(id, null);
  }, [far, id, pose, look.outfit, look.weapon, band, root, avatar]);
  // Dấu đồng đội (chiến trường, 49 đồng đội): vẽ chung một lệnh trong FarCrowd.
  const markMate = mate && alive && !inTank && war;
  const markY = pose === "prone" ? 1.0 : 2.3;
  useEffect(() => {
    if (!markMate || !root.current) return;
    setMateMark(id, { root: root.current, y: markY });
    return () => setMateMark(id, null);
  }, [markMate, markY, id, root]);
  return (
    <group ref={root} position={[player.x, player.y, player.z]} visible={(alive || corpse) && !inTank}>
      {far ? (
        <group ref={avatar} />
      ) : (
        <Character ref={avatar} color={player.color} weapon={look.weapon} sight={look.sight} atts={look.atts} gunSkin={look.skin} throwable={look.throwable} knife={look.knife} outfit={look.outfit} armor={look.armor} helmet={look.helmet} ground={ground} motion={motion} />
      )}
      {/* Đồng đội: dấu tên trên đầu (luôn thấy, để biết ai là người mình). */}
      {/* Chiến trường (49 đồng đội): dấu hình thoi trên đầu vẽ bằng một khối nhỏ, nhẹ hơn nhãn chữ. */}
      {mate && alive && !inTank && !war && (
        <Html position={[0, pose === "prone" ? 1.1 : 2.25, 0]} center zIndexRange={[4, 0]} className="b-mate">
          <i />
          {player.name.replace("🤖 ", "")}
          {player.role && player.role !== "leader" ? <em>{ROLE_TAG[player.role] ?? ""}</em> : null}
        </Html>
      )}
    </group>
  );
}

export function RemotePlayers({ room }: { room: IslandRoom }) {
  const [others, setOthers] = useState<[string, PlayerState][]>([]);
  const carrier = useRoomSnapshot(room, (s) => (s.treasureSafe ? "" : s.treasureCarrier));
  // Đọc một lần cho mọi lính từ xa (BattleRemote nhận qua props thay vì tự đăng ký selector).
  const war = useRoomSnapshot(room, (s) => s.battleMode === "war");
  const myTeam = useRoomSnapshot(room, (s) => s.players.get(myId(room))?.team ?? "");

  // Ghi băng vị trí từng gói server để nội suy (netInterp.ts).
  useEffect(() => trackRoom(room), [room]);
  useEffect(() => {
    const callbacks = Callbacks.get(room);
    const refresh = () =>
      setOthers([...room.state.players.entries()].filter(([id]) => id !== myId(room)));
    const offAdd = callbacks.onAdd("players", refresh);
    const offRemove = callbacks.onRemove("players", refresh);
    refresh();
    return () => {
      offAdd();
      offRemove();
    };
  }, [room]);

  const battle = room.state.mode === "battle";
  return (
    <>
      {battle && <FarCrowd />}
      {others.map(([id, player]) => (
        <RemotePlayer key={id} room={room} id={id} player={player} carrying={id === carrier} war={war} myTeam={myTeam} />
      ))}
    </>
  );
}
