import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { defineRoom, defineServer, matchMaker, ServerError, type Server } from "@colyseus/core";
import { WebSocketTransport } from "@colyseus/ws-transport";
import { Client, type Room } from "@colyseus/sdk";
import { BATTLE_ROOM_NAME, IslandState, KICKED_CLOSE_CODE, MAX_PLAYERS, PlayerState } from "@tentides/protocol";
import { playerIdFromToken } from "../identity.ts";
import { BattleRoom } from "./BattleRoom.ts";
import { JOIN_ERRORS, joinError } from "./joinErrors.ts";

// Lỗi vào phòng có mã số ổn định (`ServerError.code`) để client Unity tra khoá `server.<code>`; message tiếng Việt giữ nguyên cho client web.

const token = (n: number) => `${n}`.padStart(32, "0");
const opts = (n: number) => ({ name: `P${n}`, token: token(n) });

/** Bắt lỗi của một lời hứa; ném nếu nó lại thành công. */
async function failure(p: Promise<unknown>): Promise<ServerError> {
  try {
    await p;
  } catch (e) {
    return e as ServerError;
  }
  throw new Error("đáng lẽ phải lỗi");
}

describe("bảng mã lỗi vào phòng", () => {
  it("mã số và mã chuỗi không trùng nhau, nằm ngoài các mã đang dùng", () => {
    const defs = Object.values(JOIN_ERRORS);
    expect(new Set(defs.map((d) => d.num)).size).toBe(defs.length);
    expect(new Set(defs.map((d) => d.code)).size).toBe(defs.length);
    // Mã Colyseus: 520–526 (ErrorCode), 4217 (INVALID_PAYLOAD), 4000–4010 (CloseCode); 4021 là KICKED_CLOSE_CODE của protocol.
    const taken = [520, 521, 522, 523, 524, 525, 526, 4217, 4000, 4001, 4002, 4003, 4010, KICKED_CLOSE_CODE];
    for (const d of defs) {
      expect(d.num).toBeGreaterThanOrEqual(4200);
      expect(d.num).toBeLessThanOrEqual(4299);
      expect(taken).not.toContain(d.num);
      expect(d.code).toMatch(/^room\.[a-z][a-zA-Z]+$/);
    }
    expect(defs.map((d) => d.code).sort()).toEqual(["room.full", "room.kicked", "room.noCode"]);
  });

  it("joinError giữ message tiếng Việt như cũ và mang mã số", () => {
    const e = joinError(JOIN_ERRORS.kicked);
    expect(e).toBeInstanceOf(ServerError);
    expect(e.code).toBe(4230);
    expect(e.message).toBe("Chủ phòng đã mời bạn ra khỏi phòng này.");
    expect(joinError(JOIN_ERRORS.full).message).toBe("Phòng đã đủ người.");
    expect(joinError(JOIN_ERRORS.noCode).message).toBe("Không tạo được mã phòng mới");
  });
});

describe("BattleRoom.onAuth", () => {
  it("người bị chủ phòng mời ra: ServerError mã room.kicked, message vi như cũ", async () => {
    const room = new BattleRoom();
    (room as unknown as { kicked: Set<string> }).kicked.add(playerIdFromToken(token(1)));
    const e = await failure(room.onAuth({} as never, opts(1)));
    expect(e).toBeInstanceOf(ServerError);
    expect(e.code).toBe(JOIN_ERRORS.kicked.num);
    expect(e.message).toBe("Chủ phòng đã mời bạn ra khỏi phòng này.");
  });

  it("phòng đủ người: ServerError mã room.full, message vi như cũ; người đã ở trong phòng vẫn vào lại được", async () => {
    const room = new BattleRoom();
    for (let i = 0; i < MAX_PLAYERS; i++) room.state.players.set(playerIdFromToken(token(100 + i)), new PlayerState());
    const e = await failure(room.onAuth({} as never, opts(1)));
    expect(e).toBeInstanceOf(ServerError);
    expect(e.code).toBe(JOIN_ERRORS.full.num);
    expect(e.message).toBe("Phòng đã đủ người.");
    const back = await room.onAuth({} as never, opts(100));
    expect(back.playerId).toBe(playerIdFromToken(token(100)));
  });
});

describe("mã lỗi tới client qua mạng", () => {
  let server: Server;
  const port = 33_000 + Math.floor(Math.random() * 2000);
  beforeAll(async () => {
    server = defineServer({ transport: new WebSocketTransport(), rooms: { [BATTLE_ROOM_NAME]: defineRoom(BattleRoom) } });
    await server.listen(port);
  });
  afterAll(async () => {
    await server?.gracefullyShutdown(false);
  });

  it("vào lại phòng sau khi bị mời ra: client SDK nhận code 4230 và message vi", async () => {
    const host = new Client(`ws://localhost:${port}`);
    const room: Room<any, IslandState> = await host.create(BATTLE_ROOM_NAME, opts(1), IslandState);
    const roomId = room.roomId;
    const sr = matchMaker.getLocalRoomById(roomId) as unknown as BattleRoom;
    (sr as unknown as { kicked: Set<string> }).kicked.add(playerIdFromToken(token(2)));
    const guest = new Client(`ws://localhost:${port}`);
    const e = await failure(guest.joinById(roomId, opts(2), IslandState));
    expect((e as unknown as { code: number }).code).toBe(JOIN_ERRORS.kicked.num);
    expect(e.message).toBe("Chủ phòng đã mời bạn ra khỏi phòng này.");
    await room.leave();
  });
});
