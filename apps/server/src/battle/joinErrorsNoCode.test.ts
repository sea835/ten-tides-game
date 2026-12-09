import { describe, expect, it, vi } from "vitest";
import { ServerError } from "@colyseus/core";
import { BattleRoom } from "./BattleRoom.ts";
import { JOIN_ERRORS } from "./joinErrors.ts";

// Tách tệp riêng vì phải giả matchMaker.getRoomById (mọi mã thử đều "đã có phòng") và vi.mock áp cho cả tệp.
const getRoomById = vi.hoisted(() => vi.fn(async () => ({})));
vi.mock("@colyseus/core", async (orig) => {
  const m = await orig<typeof import("@colyseus/core")>();
  return { ...m, matchMaker: { ...m.matchMaker, getRoomById } };
});

describe("BattleRoom.uniqueRoomCode", () => {
  it("20 lần đều trùng mã: ServerError mã room.noCode, message vi như cũ", async () => {
    const room = new BattleRoom() as unknown as { uniqueRoomCode(): Promise<string> };
    const e = (await room.uniqueRoomCode().catch((err: unknown) => err)) as ServerError;
    expect(e).toBeInstanceOf(ServerError);
    expect(e.code).toBe(JOIN_ERRORS.noCode.num);
    expect(e.message).toBe("Không tạo được mã phòng mới");
    expect(getRoomById).toHaveBeenCalledTimes(20);
  });
});
