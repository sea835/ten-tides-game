# Kế hoạch nâng cấp Ten Tides · Frontline

Tổng hợp từ đợt review tháng 12/2026 (8 agent đọc mã + mô phỏng bot thật). Chưa có thay đổi nào trong file này được áp vào mã,
trừ khi ghi "ĐÃ LÀM". Số liệu ghi "đo" là đo thật (Chrome thật trên M5 Pro hoặc harness bot); ghi "ước" là ước lượng từ đọc mã.

Công cụ: harness bot ở `scripts/bot-harness/` (chạy trận bot 50v50 không giao diện, tìm điểm kẹt, có `--patch` để thử bản vá
bằng monkeypatch). Chạy: `cd apps/server && npx tsx ../../scripts/bot-harness/harness.ts --seeds 1,2,3 --secs 180 [--maps verdun] [--patch unstick,snap,slide,lowray]`.

---

## Trạng thái (04/12/2026)
- ĐÃ LÀM: mục 1, 2, 3, 4 (trừ chỉnh TTK), 5 (pha 1–6, 5.6 một phần), 6, 7 (trừ 7.16), 8 (trừ bỏ bản địa hình thừa), 9 pha 1, 10 bước 1–8.
- CHƯA: 5.3 dọn nhà/cối/IGLA/yểm trợ, tổ trưởng gọi chi viện (chờ chốt luật), 5.6 mục 1,2,4,9,12–16,18,20,22; 9 pha 2–4; 10 bước 9–11 và tách ngực/cổ.
- Harness bot (6 map × 3 seed × 180 s, code cuối): cờ chiếm 157, stuck 42 bot-s, CPU bots.tick 74,8 s; sống kỳ vọng chưa đạt ×1,4.
- Chưa đo FPS / chưa xem bằng mắt trên Chrome thật sau đợt này.

## 0. Thứ tự làm đề xuất

| Bước | Nội dung | Công | Rủi ro |
|---|---|---|---|
| 1 | Bot kẹt (4 bản vá đã đo) + lỗi 2 viên đạn + dấu trúng — **ĐÃ LÀM** (harness mã thật: 119.196 → 96 bot-giây kẹt) | 0,5–1 ngày | thấp |
| 2 | (ĐÃ LÀM: độ nhạy chia zoom, giữ cú bấm phát một, hồi giật ngang đủ) Cảm giác bắn + scope (độ nhạy tuyến tính, sương nới khi soi, giật, phát đầu chính xác) + ống ngắm 15x/20x | 2–3 ngày | thấp–vừa |
| 3 | Bot theo vai trò: tỉ lệ spawn → bản đồ nguy hiểm → di chuyển theo chặng + áp chế → kỹ năng vai trò → phối hợp cấp đội | 8–10 ngày | vừa |
| 4 | Map bắn tỉa "Sống Núi Pha Đin" | 2–3 ngày | thấp |
| 5 | Lỗi vật thể dễ + hiệu năng rẻ | 2 ngày | thấp |
| 6 | Nhân vật bước 1 (nhịp bước chung, vung tay, giật khi trúng, thở) | 2,5 ngày | thấp |
| 7 | Đồ hoạ pha 1 | 1–2 tuần | thấp–vừa |
| 8 | Nhân vật bước 2–3, đồ hoạ pha 2–3 | nhiều tuần | vừa–cao |

Mỗi bước: test (vitest), typecheck, đo lại trên Chrome thật (bảng F3 + script đo khựng) hoặc harness bot.

---

## 1. Bot kẹt hàng loạt (đo bằng harness)

Gốc (6 map × 3 seed × 180 s): **119.196 bot-giây kẹt**; Verdun kẹt 85% thời gian di chuyển, Điện Biên 78%.

| # | Nguyên nhân | Chỗ | Sửa | Đo (cộng dồn) |
|---|---|---|---|---|
| 1 | Gỡ kẹt: bot lùi tới chỗ trống thì `stepMove` thoát sớm trước dòng đếm `unstick` → **đứng im vĩnh viễn** | `bots.ts` ~762–769, 814–837 | đầu `steer`: tới chỗ (≤0,9 m) thì `unstick=0; replan=true` (hoặc đếm `unstick` trước lệnh return) | 119.196 → 4.573 |
| 2 | Đứng sát rào mỏng, ô nav bị chặn → `nearestWalkable` gắn điểm đầu sang **phía bên kia rào** | `nav.ts:262` `findPath` | chọn ô trống gần nhất mà thân đi thẳng tới được (kiểm `insideBox` mỗi 0,25 m), đặt đầu đường | → 368 |
| 3 | Tia dò nav ở 0,9 m bay qua bao cát 0,8 m / ván chiến hào 0,75 m | `nav.ts:12` `PROBE_Y` | `pass()`/`clearLine()` thêm tia ở +0,6 m (chỉ dùng cùng #2) | (cùng #4) |
| 4 | Bot chỉ thử né ±57°, không trượt dọc tường | `bots.ts:823` | góc thử `[0, ±0.5, ±1.0, ±1.57]` | **→ 90 (−99,9%)** |

Không làm: kiểm tra bề rộng thân trên cạnh nav (ô 1,5 m quá thô, đóng mất cửa): làm tệ hơn (5.098).
Mã vá mẫu: `scripts/bot-harness/patches.ts` (`unstick`, `snap`, `lowray`, `slide`). Chưa kiểm: xe tăng, trực thăng AI, chế độ squad/solo.

---

## 2. Lỗi nhả 2 viên đạn và cảm giác bắn

### 2.1 Hai viên đạn (đã loại trừ: server không gửi lại phát của mình, không rò listener, không bắn đôi do input/dt)
1. **Vệt đạn nảy chỉ máy mình thấy**: bắn xiên kim loại/container (≤15°) hay bê tông/đường (≤8°) → vẽ vệt thứ hai giống hệt bay
   tiếp 25 m (`Shooter.tsx:822-851`, dòng `:843`; `ballistics.ts:62-68`). Sửa: tia lửa ngắn màu cam (`trail:"spark"` ở `Effects.tsx:730`).
2. **Mặt nước phản chiếu vệt đạn** (mức Cao): thêm lưới vệt đạn vào `reflectionHidden`.
3. **Vệt đạn khi ngắm/soi** xuất phát lệch chỗ chớp lửa (gun vẽ bằng `viewCamera` FOV gốc, vệt bằng FOV phóng; soi scope thì vệt
   bắt đầu 0,4 m trước mắt → nêm to). Sửa: khi ngắm, vệt bắt đầu 8–10 m dọc tia.
4. Chớp lửa đôi: RPG ngôi thứ ba (`Shooter.tsx:875` + `Effects.tsx:856`), súng máy trên xe (`Carriers.tsx:678` + `Vehicles.tsx:200`),
   killcam vẽ chồng. Phòng thủ: `Effects.tsx` bỏ qua `shot` của chính mình cho súng thường.

### 2.2 Cảm giác bắn
| Vấn đề | Chỗ | Sửa | Công |
|---|---|---|---|
| Cú giật camera cộng thật vào hướng đạn → giật thực ~2× | `LocalPlayer.tsx:1088-1092`, `Shooter.tsx:560` | hướng đạn từ `view.yaw/pitch` (không punch) hoặc punch ×0,3 | S |
| Độ toả tăng không có tác dụng; phát đầu lệch ngẫu nhiên | `Shooter.tsx:545, 940` | phát đầu ×0,2 spread; bloom hồi 0,03/s; dựa vào mẫu giật học được | S |
| Ngắm vào chính xác tức thì (hình mất 150–200 ms) | `Shooter.tsx:523-547` | thời gian ngắm `ads` theo súng, trộn spread/zoom theo tiến độ | M |
| Độ nhạy khi soi chia `1/sqrt(zoom)` → 20x nhanh 2,5× | `input.ts:84` | chia theo `tan(fov/2)` (≈1/zoom) × hệ số người chơi | S |
| Dấu trúng 2 lần, hiện số "0" | `Shooter.tsx:360, 919`, `BattleHud.tsx:259-260` | giữ `at` cũ khi server xác nhận; ẩn số khi 0 | S |
| Dấu trúng trước khi đạn tới (0,4 s ở 300 m) | `Shooter.tsx:911-921` | hiện lúc đạn tới | S |
| Bắn phát một bị nuốt cú bấm | `Shooter.tsx:588, 636` | giữ cú bấm trong cửa sổ `BUFFER_INPUT` | S |
| TTK rất ngắn (M416 3 viên/171 ms) | `battleItems.ts` | chỉnh cân bằng sau khi sửa giật | S |
| Hồi giật ngang chỉ một nửa → loạt trôi ngang | `Shooter.tsx:671` | hồi đủ | S |
| Chấm trúng không tua lại theo trễ mạng (dung sai 1,6 m) | `squad.ts:230`, `BattleRoom.ts` | ring buffer 1 s vị trí, thử ở `now - rtt/2 - 0.1`, dung sai 0,5 m | L |
| Thêm lớp âm trầm "thump" khi bắn gần | `sound/guns.ts:661-664, 792-858` | thêm biến thể | S |

## 3. Bắn tỉa bằng scope

Vì sao khó (xếp theo mức nặng):
1. **Sương**: tuyến tính 70→280 m (đêm 200, mưa ~162, sương mù ~67), `camera.far = fog.far + 15` (`DayCycle.tsx:153-163`). 200 m đã mờ 62%,
   trong khi chỉnh nòng tới 1000 m. → khi soi, nhân fog near/far × `min(3, 1 + 0.25·(zoom−1))`.
2. **Người xa thành khối thô từ 55 m** kể cả khi soi 8x (`RemotePlayers.tsx:175, 292`; bóng từ 32 m, chi tiết 16 m) → chọn độ chi tiết
   theo khoảng cách hiệu dụng `d·tan(fov/2)/tan(base/2)`.
3. Vệt đạn người khác bị cắt ngoài 260 m, va chạm ngoài 160 m (`Effects.tsx:897, 809`) → nhân theo zoom.
4. Độ nhạy vọt (mục 2.2). 5. Giật/rung hất mục tiêu ra khỏi ống (≈85% chiều cao khung 8x) → giảm khi soi.
6. Phạt sau chạy nhanh 220 ms (×1,35 + 0,004), di chuyển khi ngắm ×1,6. 7. FOV 70 mặc định là FOV dọc dù cài đặt ghi ngang
   (`settings.ts:16`) → ~102° ngang, mục tiêu tí hon. 8. Vạch bù đạn sai lúc đang zoom vào (`BattleHud.tsx:135`).

Bổ sung: thước đo khoảng cách (raycast `physicsProbe.cast`) trong `.b-scope-zero`; vạch bù đạn tới tầm tối đa; chặn chỉnh nòng ở `maxRange`;
tuỳ chọn rung nhẹ + Shift nín thở; tuỳ chọn ánh loé ống ngắm.

## 4. Ống ngắm 15x và 20x

1. `battleItems.ts:241` thêm `"x15" | "x20"` vào `SightId`; `:254-260` thêm `x15 {zoom 15, scope, giá 2500, reticle "mil"}`, `x20 {…, 3500}`.
2. `sightFits` (`:264-269`): DMR tối đa 15x, súng bắn tỉa 20x, súng trường/súng máy giữ 8x.
3. Cửa hàng tự liệt kê (`BattleHud.tsx:786-788`), sửa dòng ghi chú `:790`. Server mua/kiểm (`kit.ts:174-186, 235, 319`) theo bảng, protocol là chuỗi.
4. **Đồ rơi**: `BattleRoom.ts:1653` chọn ống theo chỉ số (`SIGHT_IDS.slice(2)`) → đổi sang danh sách rõ ràng, không thì 15x/20x rơi ở loot cấp 3.
5. Mô hình: `GunModel.tsx:1012` `opticHeight` (+~0,044 / 0,048), `sightParts` (`:1020-1074`) thêm mô hình; icon tự chụp từ mô hình.
6. HUD scope (`BattleHud.tsx:131-180`): ô mắt ≥15 → ~28vmin, vạch bù đạn tới tầm chỉnh nòng tối đa, tuỳ chọn reticle mil (`battle.css`).
7. Tầm: `zeroRange` (`Shooter.tsx:48-53`); `maxRange = min(600, range·3)` ở `Shooter.tsx:699` và `BattleRoom.ts:1283` (sửa cả hai).
8. Tầm nhìn khi soi: xem mục 3 (sương, LOD, cắt vệt đạn, `Vegetation.tsx:379`, far plane dịch sẵn `shaderPrep.ts`).
9. Nội dung: `classes.ts:70-74` ("4x–8x"), `squad.ts:251`, `airdrop.ts:66` (tuỳ chọn AWM kèm 15x), `war.ts:218`.
10. Test: `sightFits` (AWM nhận 20x, SKS nhận 15x không nhận 20x, M416 từ chối 15x), `kit.test.ts` giá, `progression.test.ts`, `airdrop.test.ts`.
11. Gunsmith tự hiện ống mới (`api/schemas.ts:40`, `loadout.ts:32`): quyết định có cho không.

---

## 5. Bot theo vai trò và hành vi có chủ đích

### 5.1 Hiện trạng
- 4 lớp: đột kích (rifle), trinh sát/bắn tỉa (sniper), súng máy (support), công binh/chống tăng (antitank). **Không có quân y**, không có
  trạng thái gục chờ cứu (`awardXp("revive")` có nhưng không ai gọi).
- Spawn: vòng cố định `BOT_ROLES` (`war.ts:35`): 5 rifle, 2 antitank, 2 support, 1 sniper; 3 bot đầu mỗi phe lái tăng. Vai trò không đổi.
- **Bot không bao giờ dùng gadget** (hòm đạn, bao cát, mìn, ống nhòm, M203, cờ lê sửa xe, ống tiêm) và không gọi chi viện.
- Có sẵn: sniper chọn `overwatch` 55–135 m, nằm, dời chỗ sau 4 phát; support ngồi ở >20 m, áp chế 2,5 s sau khi mất dấu; antitank bắn RPG
  vào xe ≤150 m, một nửa mang IGLA; rifle ném lựu đạn; mọi bot thả khói và rút khi <40 máu; ngồi ổ HMG nếu đi ngang (50%).
- Vì sao lao lên chết: đường đi = đường thẳng ngắn nhất (không có chi phí nguy hiểm); chạy thẳng người 7,8 m/s không dừng; chỉ phòng thủ mới
  chọn chỗ nấp; gặp địch thì đứng/né ngang ngoài trống; mất dấu thì đi thẳng lại chỗ vừa bị bắn; hồi sinh lẻ tẻ ở tuyến đầu; tiếng súng
  (`onShot`) kéo mọi bot rảnh 90–250 m; không nhớ chỗ chết; cờ vừa chiếm bị bỏ với xác suất 75% (`bots.ts:661`); độ chính xác thưởng người
  thấy trước nhưng bot không tìm chỗ để thấy trước.
- CPU còn dư nhiều: 100 bot ~0,5–1 ms mỗi tick 20 Hz (ngân sách 50 ms).

### 5.2 Tỉ lệ spawn (hạn mức theo số còn sống, thay vòng cố định)
| Vai trò | Tỉ lệ | Ghi chú |
|---|---|---|
| Đột kích | 35% | |
| Súng máy | 15% | |
| Quân y | 10% | nếu làm (mục 5.7) |
| Công binh/chống tăng | 15% | ½ IGLA, ½ RPG, ¼ mang mìn; địch còn ≥2 tăng → 25% |
| Bắn tỉa | 10% | tối đa 12% |
| Tổ trưởng | 1/tổ 5 người | + một vai trò khác |
Tổ 5: 1 tổ trưởng, 2 đột kích, 1 súng máy hoặc quân y, 1 công binh. Bắn tỉa và chống tăng chuyên trách đi đôi, không theo tổ.

### 5.3 Kỹ năng theo vai trò

**Đột kích**
1. Tiến chiếm cờ theo tổ (nhảy cóc, mục 5.4), không lao lẻ.
2. Tầm đánh 15–45 m; địch >45 m mà không có chỗ nấp trong 6 m thì áp sát qua chỗ nấp trước; <8 m thì né và bắn.
3. M203 vào địch đang nấp (ngồi, nằm, sau tường) ở 25–55 m hoặc cụm địch, 1 phát/12 s (`gadgets.launch`, quỹ đạo như `lob`).
4. Ống tiêm khi chạy >30 m qua bãi trống mà 5 s qua có thấy địch, hoặc máu <50%.
5. Dọn nhà: dừng ở cửa, ném lựu đạn vào trong, đợi nổ, vào theo cặp.
6. <40 máu: lùi về chỗ nấp cuối, băng bó, rồi theo tổ.

**Súng máy**
1. Chọn chỗ bắn cố định (`mgSpot` mới trong `tactics.ts`): cách cờ 40–80 m, sau tường/bao cát/cửa sổ, có khoảng bắn 60° về hướng địch tiến
   (`threatYaw`), ưu tiên chỗ cao. Nằm hoặc ngồi, đứng yên.
2. Biết địch trong khoảng bắn (thấy hoặc mất dấu <4 s) → sấy loạt 10 viên áp chế vào vị trí đó (`suppress()` kích theo tiếp xúc).
3. Đạn sượt ≤3 m làm bot địch rơi vào trạng thái bị áp chế (mục 5.4).
4. Đặt hòm đạn ở chỗ bắn; không có tường thì đặt bao cát phía trước.
5. Bị trúng từ ngoài khoảng bắn ≥3 lần → dời sang chỗ khác cách ≥25 m.
6. Bắn yểm trợ khi tổ di chuyển (bắn và vận động: đột kích chỉ băng qua khi súng máy đang sấy).

**Bắn tỉa**
1. Chỗ cao cách cờ 90–200 m, có đường rút (ô đi được trong 12 m phía sau), cao hơn cờ ≥6 m nếu địa hình cho phép, cách chỗ bắn tỉa khác ≥50 m;
   nhớ sẵn 2 chỗ mỗi cờ.
2. Tới chỗ bằng các chặng ngắn qua chỗ nấp, giữ cách đất địch ≥120 m tới khi nằm.
3. Chỉ nổ súng khi mục tiêu ≥60 m, trừ khi bị bắn; 1 phát/1,2 s (lên đạn).
4. Ống nhòm đánh dấu địch đầu tiên thấy ở ≥80 m, 1 lần/8 s; dấu kéo dài 15 s, ghi vào bản đồ nguy hiểm của đội.
5. Dời chỗ: sau 3 phát, sau 2 lần trúng, hoặc 25 s không có mục tiêu → về chỗ thứ hai lùi 30–60 m.
6. Áo ngụy trang: nằm im, không né.
7. Địch <25 m: súng lục, ngồi, lùi về phía đồng đội.
8. **Đấu bắn tỉa**: bị trúng từ xa → biết hướng → nằm thấp, đổi chỗ, ưu tiên săn bắn tỉa địch.

**Công binh / chống tăng**
1. Biết xe tăng địch trong 220 m (đội thấy trong 10 s qua) → chọn chỗ phục kích trên đường xe, ưu tiên sườn/sau, bắn RPG ở 60–120 m.
2. Cài 1–3 mìn chống tăng ở điểm nghẽn đường xe/khúc cạn trong 40 m quanh cờ phe mình.
3. Sửa xe phe mình máu <70% trong 60 m khi không có địch trong 40 m (tối đa 6 s, `REPAIR.rate 70/s`).
4. IGLA giữ chỗ trống trời trong 100 m quanh cờ.
5. Không có xe để đánh: như đột kích (tiểu liên, giữ cờ, tầm 30–40 m).
6. Dùng cối (`emplacements`) bắn vào cụm địch đã được đánh dấu khi đứng gần ổ cối.

**Quân y** (chờ chốt phương án, mục 5.7)
1. Theo tổ, sau đột kích 6–10 m, trong chỗ nấp.
2. Hồi máu cho đồng đội ≤4 m khi ngoài giao tranh 2 s: +10 HP/s cho người <70% (gadget mới, người chơi dùng được).
3. (Nếu có gục) chạy tới đồng đội gục ngoài đường đạn, quỳ 3 s, ném khói nếu đang bị bắn.
4. <40 máu: rút cùng tổ.

**Tổ trưởng**
1. Chọn chặng, giữ đội hình, quyết định lúc tiến (khi ≥60% tổ đã tập hợp trong 25 m, tối đa chờ 10 s).
2. Mang khói: ném khói che trước khi tổ băng qua bãi trống >40 m.
3. Gọi chi viện theo điểm chuỗi hạ gục (UAV khi mất dấu địch quanh cờ; pháo khi địch dồn ≥4 người).

### 5.4 Di chuyển có chủ đích (chung)
1. **Bản đồ nguy hiểm mỗi đội** (`danger.ts` mới): lưới 6 m (~112×112, Float32Array). +1 ở chỗ chết; +0,5 dọc đường từ nạn nhân tới kẻ bắn;
   +0,3 mỗi lần thấy địch/đánh dấu ống nhòm; phai ×0,97 mỗi giây (nửa đời ~23 s). Đội nào chỉ đọc bản đồ của đội đó (không "xuyên tường").
2. **Chi phí đường đi**: `NavGrid` nhận hàm `cost` theo từng truy vấn và từng đội: `base·(1 + k·danger)` (k≈3; người vu hồi/tổ trưởng
   đột kích k≈1). Thêm lưới "bãi trống" tĩnh tính lười (xa vật che >25 m, nhiều hướng nhìn trống): ×1,4; sát tường/rừng/chỗ trũng ×0,8.
3. **Đi theo chặng 15–30 m**: cuối chặng chọn chỗ nấp gần (`coverNear`: 8 điểm trong 8 m, chấm bằng tia `body/head` sẵn có), ngồi quan
   sát 0,8–2,5 s (lâu hơn nếu chặng sau nguy hiểm). Nửa tổ đi, nửa tổ che (`slot % 2`, đổi mỗi chặng). Nâng `tacLeft` 4 → 10/tick.
4. **Trạng thái bị áp chế** (`suppressed` giây): trúng đạn hay đạn sượt ≤2 m → 1,5–3 s: có chỗ nấp trong 8 m thì chạy vào, ngồi/nằm;
   độ chính xác ×0,6; thôi chạy nhanh.
5. **Tầm ưa thích theo súng**: tiểu liên 8–30 m, súng trường 20–60 m, súng máy 40–90 m, DMR 60–140 m, súng bắn tỉa 90–250 m. Có lợi
   thế tầm thì giữ chỗ; bất lợi thì áp sát qua chỗ nấp hoặc lùi. Thay nhánh "né ngang ngoài trống" (`bots.ts:977`).
6. **Tinh thần** = 1 − máu mất − 0,1 × đồng đội chết trong 15 s − nguy hiểm tại chỗ. <0,35 → rút về điểm tập kết theo đường ít nguy
   hiểm, hồi máu, quay lại. Súng máy/bắn tỉa giữ chỗ trừ khi bị tràn.
7. **Khói và độ cao**: khói trước khi băng bãi trống rộng (đường đi qua khói ×0,6); thêm điểm thưởng độ cao (tối đa 8 m) cho `coverSpot`, `mgSpot`.
8. **Mất dấu địch**: không đi thẳng về chỗ vừa bị bắn; ném lựu đạn/bắn áp chế vào chỗ cuối, rồi vòng qua chỗ nấp.

### 5.5 Phối hợp cấp đội (`botTeam.ts` mới, chạy mỗi 2–3 s)
1. Mỗi cờ mục tiêu: ~60% tấn công, ~25% phòng thủ, ~15% vu hồi.
2. Giữ cờ vừa chiếm bằng 2–4 bot (súng máy, công binh, bắn tỉa) tới khi chiếm cờ kế, bỏ kiểu bỏ cờ 75%.
3. Phòng thủ tỉ lệ theo mối đe doạ (số địch biết quanh cờ); rải quanh cờ, canh lối vào, không đứng giữa cờ.
4. Vu hồi: một làn mỗi cờ tấn công (A* có chi phí nguy hiểm, lệch 40–80 m khỏi đường thẳng); đi sau khi đội chính đã giao tranh trong
   60 m, tới trong 20 s.
5. Hồi sinh theo đợt 8–12 s để tới cùng nhau.
6. `onShot` chỉ kéo bot rảnh cùng làn trong 60 m.
7. Chia sẻ vị trí địch trong tổ (qua "bộ đàm"): thấy địch → cả tổ biết vị trí cuối trong 6 s.

### 5.6 Hành vi bổ sung (đề xuất thêm để duyệt)
**Chiến đấu**
1. Ló ra bắn từ chỗ nấp: dùng nghiêng người (`LEAN` sẵn có, hitbox đã khớp) thay vì đứng hẳn ra; bắn 1 loạt rồi thụt vào.
2. Ngắm trước góc khuất/cửa khi đi qua (giảm thời gian phản ứng khi địch ở đúng hướng đang ngắm).
3. Nạp đạn trong chỗ nấp; hết đạn khi địch rất gần (<10 m) thì rút súng lục thay vì nạp.
4. Ném lựu đạn có canh giờ (rút chốt sớm) vào địch nấp cố định; lựu đạn nảy tường vào phòng.
5. Đáp lại lựu đạn rơi gần: chạy ra khỏi bán kính nổ hoặc nằm xuống sau vật che.
6. Mắt chạm mắt ở cự ly gần: né chéo về phía chỗ nấp gần nhất thay vì né ngang ngẫu nhiên.
7. Ngắm bắt mục tiêu hội tụ dần (phát đầu lệch, sau 0,3–0,6 s chính xác hơn; mục tiêu chạy ngang khó bắt hơn) để giống người hơn.
8. Không bắn khi đồng đội nằm trên đường đạn; không chạy cắt ngang hướng bắn của đồng đội.

**Nhận biết**
9. Nghe tiếng bước chân/tiếng súng có hướng: quay về hướng đó, cảnh giác, nhưng chỉ đi điều tra nếu gần và đang rảnh.
10. Đêm, mưa, sương: tầm nhìn bot giảm theo thời tiết (khớp sương của client); bắn tỉa dời gần hơn; ném khói ít hơn vào ban đêm.
11. Phát hiện bị đánh vu hồi (trúng đạn từ sau lưng/sườn): xoay hướng phòng thủ, báo tổ.
12. Nhận ra ánh loé ống ngắm của bắn tỉa địch (nếu thêm tính năng loé): nấp hoặc đánh dấu.

**Hậu cần**
13. Hết đạn dự trữ: tìm hòm đạn của súng máy/HQ gần nhất hoặc nhặt súng tốt hơn ở đất (đổi nếu tốt hơn rõ).
14. Dùng medkit khi máu thấp và an toàn (hiện chỉ băng bó tức thì +15).
15. Mua đồ ở chế độ có cửa hàng (giáp, mũ, ống ngắm hợp vai trò) theo tiền có.

**Phương tiện**
16. Xe jeep chở tổ tới cờ xa (tài xế + 3 người), xuống xe trước cờ 60–80 m chứ không lái thẳng vào.
17. Tổ lái tăng: tăng đi sau bộ binh, dừng ở chỗ khuất thân (hull-down), lùi khi bị RPG nhắm; lính bộ binh đi kèm canh lính chống tăng địch.
18. Chủ động vào ổ súng máy/cối ở chỗ có lợi (không phải chỉ khi đi ngang).
19. Trực thăng: phi công bot bay vòng cao, hạ thấp khi có xạ thủ, tránh khu có IGLA đã biết.

**Độ khó và cá tính**
20. Độ khó (dễ/thường/khó/cựu binh): thời gian phản ứng, độ chính xác, mức dùng chiến thuật (dễ: ít dùng chặng, ít khói).
21. Cá tính mỗi bot (liều/thận trọng/thiện xạ) để đa dạng: hệ số tốc độ tiến, ngưỡng tinh thần, tầm ưa thích.
22. Lời thoại/ping: bot báo "địch!", "lựu đạn!", "cần hỗ trợ" qua hệ thống comms sẵn có (`comms.ts`) cho người chơi cùng đội.

### 5.7 Cần chốt
1. Quân y: (a) gộp hồi máu vào súng máy (không thêm lớp, khuyên làm trước); (b) thêm lớp quân y; (c) thêm trạng thái gục + cứu (đổi luật cho cả người).
2. Gadget của bot: qua `gadgets.use` như người chơi (nhất quán, phải đổi món đang cầm) hay đường tắt riêng (đơn giản, dễ lệch).
3. Tỉ lệ vai trò cố định hay thích ứng theo đội địch.
4. Thêm/bớt hành vi ở 5.3–5.6.

### 5.8 Kế hoạch thực hiện và đo
| Pha | Nội dung | Công |
|---|---|---|
| 0 | Gộp 4 bản vá kẹt (mục 1) trước, làm mốc | 0,5 ngày |
| 1 | Harness: K/D theo vai trò, thời gian sống, chết ngoài bãi trống, cờ chiếm, số vai trò trên sân, CPU | 0,5 ngày |
| 2 | Tỉ lệ spawn theo hạn mức + hồi sinh theo đợt (`war.ts`) | 0,5 ngày |
| 3 | Bản đồ nguy hiểm + chi phí đường đi + lưới bãi trống | 1–1,5 ngày |
| 4 | Chặng nấp, áp chế, tầm ưa thích, tinh thần (`tickSoldier`) | 2 ngày |
| 5 | Kỹ năng vai trò: súng máy → bắn tỉa → chống tăng → đột kích → quân y | 2–3 ngày |
| 6 | Phối hợp cấp đội | 1,5–2 ngày |
| 7 | Hành vi bổ sung 5.6 theo thứ tự được duyệt | 3–5 ngày |
Tiêu chí: thời gian sống trung bình ×1,5; chết khi chạy ngoài bãi trống giảm một nửa; số cờ chiếm không giảm; K/D súng máy và bắn tỉa ≥1;
CPU server ≤ +30%. Test thêm: hàm hạn mức, phai bản đồ nguy hiểm, `mgSpot`/`coverNear` trên map cố định, đường đi né ô nguy hiểm.
Rủi ro: bot quá thận trọng làm chậm nhịp chiếm cờ (giữ thời hạn chờ); bot đổi món cầm khi dùng gadget dễ kẹt cầm bao cát giữa trận;
thay đổi độ chính xác ảnh hưởng cân bằng với người chơi (gom hằng số một chỗ).

---

## 6. Map bắn tỉa "Sống Núi Pha Đin" (`phadin`)

- Bối cảnh: đèo Pha Đin, Tây Bắc, hư cấu 1954. `HALF 336`, `biome "temperate"`.
- Địa hình (`raw(x,z)`): nền 3 m + nhiễu nhẹ; hai sống núi ở |x|≈150 cao +24 m (dốc ≤0,5, xe tăng đi được), cắt đèo ở z≈0 cho đường xe;
  gò A/B (0, ±130) r48 h9; mỏm đá vôi leo được (h≤6, r≈18) ở chỗ tổ bắn tỉa; khe cạn sâu 2,6 m thành thoải (dốc ≤0,6, bot leo ra được),
  hai khe chéo mỗi bên; suối uốn ở x≈10·sin(z/45) sâu ~1,2 m (lội được); nâng mép bản đồ +10 m.

```
 z=+300   . . . . . . . . . . . . . . . . . . . . .
 z=+175   [W3]                          [E3]            tổ đá bên sườn xa
 z=+130            ( A  Gò Nhà Thờ )                    A (0,+130) tháp chuông
 z=+110  (D)~~sống núi~~      ~~sống núi~~(F)           D (-150,+110) F (+150,+110)
 z=+45   [W1]                          [E1]            tháp gỗ vai đèo
 z=0   [HQb]=====đèo   (C Bản Nước Lũng)   đèo=====[HQr]  C (0,0), suối, tháp nước
 z=-45   [W2]                          [E2]
 z=-110  (E)~~sống núi~~      ~~sống núi~~(G)           E (-150,-110) G (+150,-110)
 z=-130            ( B  Trạm Phát Sóng )                B (0,-130) cột ăng-ten
 z=-175   [W4]                          [E4]
      x=-262  -150      -90   0   +90     +150   +262
```
- Đỉnh tới đỉnh ~300 m, đỉnh tới đáy ~150 m, chéo dài nhất ~400 m. HQ (±262, 0) khuất sau sống núi phe mình (ngoài tầm bắn tỉa địch).
- Cờ: A nhà thờ tháp chuông 4 tầng (~12,8 m); B trạm phát sóng; C bản nhà sàn + tháp nước (vùng trũng tranh chấp); D–G mỏm đá có hào vòng
  và `heavyLoot`. A/B/C cờ cột, D–G vòng bao cát/lô cốt.
- 8 tổ bắn tỉa (site nhỏ rx=rz≈7, không cờ): W1/W2 và E1/E2 tháp gỗ H9 ở vai đèo; W3/W4 và E3/E4 tổ đá.
- Không chỉ bắn tỉa: hai dải hào chữ chi ở |x| 100 và 118 có khe hở, hào bao cát quanh C, tường đá thấp 0,9 m theo bậc ruộng (khe hở mỗi 20 m),
  khe cạn áp sát, dây thép ở |x| 88 có làn hở, rừng thông ở lưng núi, đáy thung lũng trống với cỏ cao (nằm nấp). Cối sau mỗi đỉnh.
- Loot: cấp 3 trên tháp vai đèo và mái A/B; `heavyLoot` ở D–G; `ammoCrates` ở chân núi và C.
- Bot: không vật nào mỏng hơn 0,5 m; cầu thang/dốc ≤34° (dưới `MAX_STEP`). Bot không leo tháp (đấu súng xuyên sống núi chủ yếu giữa người).

Thực hiện:
- File mới `packages/content/src/warPhaDin.ts` (theo mẫu `warVerdun.ts`); builder mới nhỏ: `rockNest`, `radioMast`, `stoneWall`, nhà thờ
  (tower 4 tầng + gian 1 tầng + thánh giá), nhà sàn (tower 1 tầng mái dốc trên cột).
- Đăng ký: `warMaps.ts` (import, `WAR_MAP_LIST`, `DEFS`); `Game.tsx:262` `viewReach.scale = … warMapId === "phadin" ? 1.6 : 1` (sương
  ~112/448 m, camera far ~470); `BattleRoom.ts:1099` bảng thời tiết riêng (nắng 6, mây 2, sương 0,4; bỏ mưa bão); `CommandCenter.tsx:49` "Bảy chiến trường".
- Test: `warMaps.test.ts` tự kiểm (cờ A–G, HQ phẳng, xe tăng vừa, ≥10 cối, ≥8 ổ HMG, có "Chiến hào", có bao cát + bê tông/đá); thêm test riêng:
  đỉnh cao hơn C ≥20 m, tia D→F không vướng khối, HQ không thấy đỉnh địch, đỉnh tháp cao hơn site ≥8 m.
- Rủi ro: nhìn xa hơn → nhiều lệnh vẽ/tam giác hơn (giới hạn cây 300–400, mức Thấp kẹp `viewReach` 1,3); dốc bãi xe tăng HQ; bắn tỉa áp đảo
  thung lũng trống (giữ C, tường đá, hào, cỏ cao làm vật che).

---

## 7. Lỗi vật thể (từ đọc mã, chưa tái hiện)
1. Đồ nhặt lơ lửng sau khi nhà sập (`destruction.ts` `collapse()`, `BattleRoom.ts` `putItem`): cuối `collapse()` đặt lại `g.y = floorBelow(...)` cho đồ trong khuôn nhà.
2. Mìn cài khi nhảy/trượt nằm lơ lửng, không nổ (`BattleRoom.ts:1856, 1863`, `gadgets.ts:187`): `y = floorBelow(...)` hoặc từ chối khi đang bay.
3. Thân dừa cong nhưng hitbox thẳng (`Trees.tsx:263, 489`, `battle.ts:1139`): dời collider/`trunkIndex` theo độ cong hoặc capsule nghiêng.
4. Bao cát quanh ổ súng máy xoay lệch 90° (`Emplacements.tsx:91`): `rotation-y={b.ry}`.
5. Đồ rơi kẹt trong tường/thùng (`BattleRoom.ts:1660-1669`, `floorBelow`): kiểm `insideBox` khi lệch vị trí; `floorBelow` trả mặt đất khi gốc nằm trong khối.
6. Jeep nghiêng theo lòng sông khi trên cầu (`Carriers.tsx:296-299`): dùng `tankGround` như xe tăng.
7. Bãi đỗ xe tăng HQ nằm ngoài nền phẳng (`warKit.ts:445-446`).
8. Bao cát/dây thép trên dốc phẳng lì (`warKit.ts:245-246, 264`): nghiêng theo độ cao hai đầu hoặc chia đoạn 2 m.
9. Cây mọc trên hào, dây thép, đường, cả trong biển (Normandy hàng rào cây không kiểm `ok`): kiểm khối đã dựng trong `ok`.
10. Gốc cây, cây dừa đang đổ không dùng `rootDepth` (`Trees.tsx:504, 482, 268`).
11. Người vào sau nghe đổ nát của mọi khối đã vỡ (`Wreckage.tsx` ~236-262): khung đầu áp `broken` im lặng.
12. Vết nứt núi lửa (`SurvivalWorld.tsx:234`) thiếu `frustumCulled={false}`.
13. Bao cát người chơi đặt trên dốc (`gadgets.ts:313-317`, `Deployables.tsx`).
14. Người ngồi jeep chìm trong thân xe (`Carriers.tsx` `Rider`, `vehicles.ts:118-124`).
15. Vòng chiếm cờ phẳng chìm/nổi trên đồi (`WarFlags.tsx:47`).
16. Mặt đất vẽ/va chạm lưới 2 m lệch `heightAt` liên tục ở mép hào/hố bom (tới ~0,3 m).
17. Đất đá nổ rơi xuyên sàn (`Debris.tsx:60-65`); vỏ đạn trượt khỏi mép vẫn lơ lửng (`Casings.tsx:63-68`).
18. Tấm giáp trước xe tăng nghiêng ngược (`Vehicles.tsx:100`); collider xe tăng không nghiêng theo dốc (`Vehicles.tsx:206-209`).
19. Hòm thính không có collider, đồ quanh hòm chồng nhau (`Airdrops.tsx`, `airdrops.ts:105-112`).

## 8. Hiệu năng còn lại
| Mục | Chỗ | Sửa | Ước lợi |
|---|---|---|---|
| SMAA thừa khi vẽ 2x | `postFx.ts:122` | bỏ khi pixelRatio ≥1,75 | 5–12% GPU |
| Cỏ nhận bóng (100k lá × 2 lần tra bóng) | `Grass.tsx` | tắt nhận bóng hoặc chỉ trong 12 m; giảm `CLEARINGS` 32 về số dùng thật | 10–20% GPU cảnh dày |
| Cây không LOD (~2.300 tam giác/cây, tới 500 m) | `Trees.tsx:88-89` | lõi tán detail 1, ẩn lõi ngoài ~90 m; sau: bộ lá xa thưa hơn | 30–40% tam giác cây |
| Bóng động mức Cao 60 Hz | `graphics.ts:57` | 30–40 Hz | 0,5–1 ms CPU |
| Bóng tĩnh vẽ lại mỗi 2,5 s | `staticShadow.ts:124` | 15–20 s (kiểm nhà sập có gọi `refreshSoon`) | hết khựng định kỳ |
| Lính xa đọc chuỗi màu mỗi khung, không cắt sau lưng | `FarCrowd.tsx:233, ~143` | cache `Color`, chỉ ghi màu khi đổi, bỏ người sau lưng | 0,2–0,5 ms |
| Lớp súng ngôi thứ nhất vẽ full 2x | `ViewModel.tsx:~126-140` | `resolutionScale` 0,75 | nhỏ–vừa |
| Mìn so với mọi người mỗi tick, cấp phát mỗi tick (server) | `BattleRoom.ts:1873-1925` | cache danh sách mìn sống, lưới thô | 3–8 ms/s server |
| `visible()` cấp phát Set mỗi tia; `shoot` raycast mỗi phát | `bots.ts:1316, 1357`, `battle.ts:1171` | mảng tem; dùng lại kết quả quét trong 0,15 s | vài ms/s |
| Đồng hồ hồi sinh gửi mỗi tick | `war.ts:349` | giữ phần lẻ ở server, ghi `ceil` khi đổi | ~20 gói/s mỗi người chết |
| 3 selector mỗi lính từ xa | `RemotePlayers.tsx:193-210` | đưa `war/mate` lên cha, cache `look` | 0,3–1 ms/s |
| Bản đồ nhỏ dựng lại SVG 8 lần/s | `BattleHud.tsx:358` | tách lớp tĩnh / động hoặc 4 Hz | 0,3–1 ms mỗi lần |
| Địa hình giữ hai bản trên CPU | `Island.tsx:328-360` | bỏ bản từng ô sau khi nướng cỏ (chụp heap trước) | chưa định lượng |

## 9. Nâng cấp đồ hoạ (three 0.186 có sẵn TRAA, SSR, SSS, DoF, CSM, ClusteredLights, LUT)
**Pha 1 (1–2 tuần, chủ yếu shader, mọi mức):** che ánh sáng môi trường ở khe (cavity AO + specular occlusion, `textures.ts`, `Sky.tsx`);
gạch dựng trong shader, mài mép + vát cạnh giả cho khối hộp + sơn tróc mép, `metalnessNode` cho kim loại và súng (`Structures.tsx`);
đất pha theo độ cao + biến thiên vĩ mô cho đá (`textures.ts`, `Island.tsx`); màu sương theo hướng nhìn + tán xạ mặt trời (`atmosphere.ts`);
nâng sáng đêm + tự chỉnh phơi sáng + sắc xanh đêm (`DayCycle.tsx`, `postFx.ts`); khói mờ dần khi chạm mặt (`gpuParticles.ts`, `Effects.tsx`).
**Pha 2 (vật liệu mới, mức Vừa/Cao):** vũng nước + gợn mưa, kim loại ướt, tuyết lấp lánh và nhám, bùn/cát, lá cây trong suốt có nhận bóng
và gió từng đợt, kính xe (Fresnel, không transmission), kind `rubber` cho lốp, bao cát gồ ghề, đổ bóng không gian màn hình (SSS), nhoè hậu cảnh khi ngắm.
**Pha 3 (mức Cao, rủi ro nhất):** TRAA (cần vận tốc cho vật lay gió/cỏ/hạt/khối gộp; kiểm WebGL2), SSR trên đất ướt, CSM giữ tầng tĩnh
(`staticShadow.ts` móc `Mesh.prototype.castShadow`), LOD + impostor cho cây/đá, IBL 128² chụp chia hai khung.
**Pha 4 (tuỳ chọn):** ánh sáng nền theo nhà, đèn theo cụm cho chớp nổ, LUT, motion blur, PCSS, loé ống kính.
Mỗi mục gắn cờ trong `Profile` (`graphics.ts`); cờ đổi đồ thị shader phải có trong dịch sẵn (`ShaderWarmup.tsx`).

## 10. Nhân vật và chuyển động
Hiện trạng: tỉ lệ gần đúng người 1,78 m (bắp tay ngắn ~4 cm, ngực hơi rộng); thân dựng bằng loft có cơ bắp; có IK hai đoạn cho chân (dốc)
và tay (tay cầm súng); nhảy/tiếp đất tốt.
Lỗi chính:
- **Chân đập ~8 bước/giây** (thật: 2,7–3 bước/giây khi chạy) vì sải bị chặn ~1 m mà tốc độ game 5,6–8,6 m/s (`Character.tsx:535-538`);
  nhịp nhảy khi người từ xa vượt 6,9 m/s (`RemotePlayers.tsx:263`).
- **Bốn nhịp không khớp**: thân, bước chân + nhún camera (`LocalPlayer.tsx:1033`), lính xa (`FarCrowd.tsx:152`), súng (`ViewModel.tsx:315`)
  → đổi gần/xa nhịp nhảy ~3×.
- **Tay chân cùng bên vung cùng chiều** khi không cầm súng (đùi `+sin(pha)`, tay `+sin(pha)·0.9`, cùng quay quanh x): ĐÃ KIỂM BẰNG TOÁN.
- Chân trượt (bàn chân trụ không ghim); IK dùng ma trận khung trước; nhún hông sai pha khi chạy; khớp pha khi dừng giật chân.
- Đi ngang/lùi chạy chu kỳ tiến (không có vectơ vận tốc so với hướng mặt); quay tại chỗ không bước chân.
- Một khớp eo (không ngực, cổ); súng gắn cứng (không lắc, không quán tính); cổ tay cố định; nạp đạn sơ sài; chết thì biến mất; ngồi xe bị ẩn.
Lộ trình:
| # | Việc | Công | Test |
|---|---|---|---|
| 1 | `character/gait.ts` chung: nhịp và sải theo tốc độ (đi 1,4 m/s 115 bước/phút sải 0,73 m; chạy 5,5 m/s 175/1,9 m; nước rút 8,6 m/s 195/2,65 m), dùng cho thân, lính xa, âm thanh, súng | 1 ngày | sải × nhịp = v (±2%) |
| 2 | Đảo chiều vung tay, khuỷu theo pha, sửa giật khi dừng | 0,5 ngày | dấu |
| 3 | Đi ngang/lùi theo hướng (cần vectơ vận tốc người từ xa) | 1–1,5 ngày | hàm `moveAngle` |
| 4 | Ghim bàn chân trụ + cung bước + hông theo chiều dài chân | 2–3 ngày | chân trụ <5 cm/s |
| 5 | Tách hông–thắt lưng–ngực–cổ, phân bổ ngẩng/xoay, nghiêng chạy, nhún hông đảo pha khi chạy | 1–2 ngày | khớp hitbox `LEAN` |
| 6 | Giật người khi trúng đạn, thở và dồn trọng tâm khi đứng | 1 ngày | lò xo phai |
| 7 | Ngã khi chết (verlet ~12 điểm, kẹp đất), xác tồn 5–8 s | 2–3 ngày | ràng buộc |
| 8 | Quay tại chỗ có bước (vùng chết ±50°) | 1–2 ngày | máy trạng thái |
| 9 | Nạp đạn 5 khoá (băng đạn theo tay), ném, vượt rào có tay bám, cổ tay theo báng súng | 2–3 ngày | tuỳ |
| 10 | Giới hạn khớp, chỉnh tỉ lệ (bắp tay 0,32, ống chân 0,43) | 1 ngày | `shapes.test.ts` |
| 11 | Lính xa có gối, tư thế ngồi xe, gờ cơ, giáp | 3–4 ngày | không |
Rủi ro: đổi chiều cao tư thế phải khớp hitbox server (`squad.ts`: `BodyPose`, `LEAN`, `PRONE`).

---

## 11. Còn treo từ đợt trước
- 5 tệp chưa commit (mặt nước bỏ biến thể hai mặt; `copyChronicle` khi không có clipboard; dịch sẵn theo hàng đợi; vân 8-bit 1024;
  mã đóng "bị mời ra" 4021) + xoá mục submodule worktree thừa đã staged.
- Ban đêm rất tối (bản WebGL cũ còn tối hơn): chờ quyết định, hoặc làm trong đồ hoạ pha 1.
