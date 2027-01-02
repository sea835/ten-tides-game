import { describe, expect, it } from "vitest";
import { siteNav } from "./siteNav.ts";

// Ba khu mới (W32): từ mọi hướng cách 60 m máy phải tìm được đường tới cờ. Trường (Điện Biên D), khu nghiên cứu
// (Stalingrad C), bến cảng (Alamein G, hai hướng ra biển không có chỗ đứng).
describe("đường vào ba khu", () => {
  it.each([
    ["dienbien", "D", 15],
    ["stalingrad", "C", 16],
    ["alamein", "G", 14],
  ])("%s cờ %s: tới được từ mọi hướng có chỗ đứng", (map, flag, starts) => {
    const [r] = siteNav(map, flag);
    expect(r!.stuck).toEqual([]);
    expect(r!.starts).toBeGreaterThanOrEqual(starts);
    expect(r!.reached).toBe(r!.starts);
  }, 60_000);
});
