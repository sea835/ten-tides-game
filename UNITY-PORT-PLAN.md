# Kế hoạch chuyển client Ten Tides sang Unity

Mục tiêu: client native (Mac, Windows) bằng Unity, **giữ nguyên server Colyseus và các package TS**. Bản web chạy song song đến khi
bản Unity ngang tính năng; hai client cùng vào một phòng được (cùng server, cùng protocol).

## 0. Hiện trạng (đo ngày 2026-12-08)

| Phần | Quy mô | Số phận |
|---|---|---|
| `apps/client` (three.js / R3F / React HUD) | 58k dòng, 111 tệp gắn three/R3F | Viết lại bằng C# |
| `apps/server` (Colyseus 0.18, schema v5) | 17k dòng | Giữ nguyên |
| `packages/content` (bản đồ, worldgen, đạn đạo, xe, vũ khí) | 13k dòng, client import ở 113 tệp | **Xuất ra JSON / dữ liệu nướng sẵn**, không port tay |
| `packages/protocol` (schema trạng thái) | 1,5k dòng | Sinh C# tự động |
| `packages/rules` (luật chế độ Island) | 3k dòng, client import ở 15 chỗ | Port phần client cần (hiển thị), server vẫn quyết |
| Tài nguyên: glTF, KTX2, MP3, lính MakeHuman | 14 MB | Dùng lại (glTF qua glTFast hoặc Blender → FBX; KTX2 → PNG gốc) |

Máy: Unity Hub đã cài nhưng **chưa có Editor nào** → cài Unity 6 LTS. Unity Personal miễn phí dưới 200k USD doanh thu/năm.

## 1. Quyết định kiến trúc

1. **Server là nguồn sự thật.** Client Unity chỉ vẽ, dự đoán chuyển động người chơi, gửi input. Không chép logic server sang C#.
2. **Không port `packages/content` bằng tay.** Viết `pnpm export:unity` (chạy TS) xuất:
   - dữ liệu bảng (vũ khí, xe, lớp lính, skin, streak, bản đồ chiến tranh) → JSON trong `apps/unity/Assets/Data/`;
   - địa hình mỗi map → heightmap RAW 16-bit + JSON vị trí nhà, cây, cờ, điểm hồi sinh (từ `worldgen.ts`, `war*.ts`).
   Bản web và Unity luôn khớp vì cùng một nguồn; đổi content thì chạy lại lệnh.
3. **Port sang C# chỉ những thứ phải chạy mỗi khung trên client:** dự đoán di chuyển (`server/movement.ts`), đạn đạo hiển thị
   (`content/ballistics.ts`), nội suy mạng (`client/game/netInterp.ts`). Mỗi bản port có test C# đối chiếu với vector số liệu xuất từ
   bản TS (cùng input → cùng output).
4. **Render: URP (Forward+)**, chốt sau spike P0. HDRP đẹp hơn nhưng nặng; URP dễ đạt 120 FPS với 100 lính đủ mô hình.
5. **Lính vẫn vẽ đủ mô hình ở mọi khoảng cách** (quy định cũ giữ nguyên). Animator `cullingMode` cho lính ngoài khung nhìn là câu hỏi
   còn mở (giống P2.3 của RENDER-PERF-PLAN) — mặc định để `AlwaysAnimate` đến khi chủ dự án quyết.
6. **Thư mục:** `apps/unity/` trong monorepo; `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Build/` vào `.gitignore`.
   Unity tự sinh `.meta` — luôn commit `.meta` cùng tệp.

## 2. Các giai đoạn

Mỗi giai đoạn có tiêu chí xong đo được. Ước lượng thời gian là thô (một người + AI).

### P0 — Spike đi/không đi (2–3 tuần)
- [x] P0.1 Cài Unity 6 LTS, tạo `apps/unity` (URP), cấu hình `.gitignore`. — 6000.3.30f1, MCP for Unity v10.3.0.
- [x] P0.2 Mạng: cài SDK C# Colyseus (NuGet `Colyseus` 0.18.x, nói là chạy được trên Unity), vào phòng `battle` của server đang chạy.
      **Rủi ro cần kiểm:** schema dùng kiểu `schema({...})` (v5) — `schema-codegen` có sinh được C# từ kiểu này không; không được thì
      viết tay lớp C# cho các state đang dùng.
      — Xong: SDK `io.colyseus.sdk` 0.18.11 (nhánh upm, ghim commit); `pnpm schema:unity` sinh 32 lớp (codegen cần TS 6, script tự
      cài riêng; bỏ các `*Message` vì là interface JSON). `Assets/Scenes/P0_Net.unity` vào phòng battle, đọc phase/seed/người chơi/vị trí.
- [x] P0.3 `pnpm export:unity` bản đầu: 1 map chiến tranh → heightmap + vị trí nhà/cây; dựng Terrain trong Unity.
      — Xuất xong (frontier: height.r16 1025², 4278 khối, 1080 cây; test 4/4). Địa hình, nhà, cờ KHÔNG phụ thuộc seed → nướng sẵn
      được; cây, cỏ, vật lặt vặt, mìn đổi theo seed → xuất theo seed hoặc sinh lúc chạy. Dựng trong Unity bằng `TenTides/Import Map` (MapImporter): độ cao khớp 5/5 điểm, lệch < 1 mm.
- [x] P0.4 100 lính MakeHuman (FBX từ pipeline hiện có) chạy, bắn, chạy hoạt ảnh trên map đó, đọc vị trí từ server (bot).
      — Làm: 100 lính soldier.glb (glTFast 6.21.0) đủ mô hình, chạy vòng đi bộ thủ tục (job), mô phỏng tại chỗ. Chưa: bắn,
      vị trí từ server (đã kiểm riêng ở P0.2).
- [x] P0.5 Đo trên M5 Pro. — Bản build Mac (Mono), 1920×1080, 2 lần chạy: căn cứ 299–358 FPS, cụm lính 494–529 FPS, đồi bao
      quát 246–305 FPS; p99 4–7 ms; CPU 1,3–2,9 ms, GPU 2,8–3,3 ms; 1,4–5,3k draw. Khung tệ nhất: góc đầu 161–2018 ms (khựng lúc
      khởi động), cụm lính 15–20 ms → chưa đạt tiêu chí ≤ 12 ms. Cảnh còn thiếu hậu kỳ, cỏ, súng, hiệu ứng so với bản web.
- **Đi tiếp khi:** ≥ 120 FPS trung bình, khung tệ nhất ≤ 12 ms ở cảnh 50v50 đủ mô hình; vào phòng và đồng bộ vị trí ổn định
  10 phút. Không đạt → dừng, quay về RENDER-PERF-PLAN cho bản web.

### P1 — Nền móng (3–4 tuần)
- [x] P1.1 `export:unity` đủ mọi map + mọi bảng dữ liệu; test TS kiểm tệp xuất khớp nguồn.
      — `export:unity --all` (7 map), `export:unity-tables` (19 bảng + index sha1, số làm tròn 12 chữ số để tệp giống nhau giữa
      Node 20/24). Sông/cầu riêng mới có cho frontier.
- [x] P1.2 Lớp mạng: kết nối, vào/thoát/kết nối lại phòng, nội suy (port `netInterp`), gửi input theo nhịp server.
      — NetInterp (test vector TS), NetClient (token khách, Reconnect, "move" 15 Hz, "correct"), RemotePlayers, cảnh P1_Net.
      Chưa thử rớt mạng thật. Unity luôn dựng frontier trong khi phòng mặc định là solo/seed ngẫu nhiên → P2 phải dựng theo phòng.
- [x] P1.3 Input System (bàn phím, chuột, tay cầm), cài đặt (độ nhạy, đồ hoạ, âm lượng) lưu PlayerPrefs.
      — TenTides.inputactions theo đúng phím bản web, GameSettings (mặc định khớp settings.ts/engine.ts), 3 mức Low/Medium/High.
- [x] P1.4 Âm thanh: nạp MP3 sẵn có (`public/sfx`), AudioMixer theo bus của `sound/engine.ts`, giới hạn số tiếng như `voices.ts`.
      — 265 tệp, TenTides.mixer 4 bus, AudioEngine/SampleBank/SampleLoop, VoiceLimiter (test vector TS). Chưa nghe thử trong Play.
- [x] P1.5 Bộ đo hiệu năng trong game (FPS, CPU, GPU, draw) + bench 3 góc camera cố định.
      — PerfOverlay (F3), ghi khung > 12 ms, warmup shader, `-quality`. Mức High: 276–461 FPS, tệ nhất 5,5–9,5 ms, 0 khung
      > 12 ms (đạt tiêu chí P0). Medium: 364–710 FPS, 1 khung 12,3 ms. Ghi PSO (`-recordpso`) ra 0 trạng thái → chưa có tác dụng.

### P2 — Lõi chế độ Battle (6–8 tuần)
- [x] P2.0a Logic thuần `TenTides.Core` (Assets/Scripts/Core, không UnityEngine), test ngoài Unity `dotnet test apps/unity/CoreTests~`
      với vector sinh từ TS gốc (`npx tsx scripts/unity/vectors/<khu>.ts`): Combat (đạn đạo, hộp, xuyên, nảy), Character (gait,
      locomotion, ragdoll), Weapons (falloff, phụ kiện, loadout, nạp đạn, giật, nhiệt nòng, quán tính), Movement (luật server +
      MovementStep). 107/107. Thiếu: độ toả/bloom/áp giật nằm inline trong Shooter.tsx (cần tách module thuần bên web);
      MovementStep chưa có vector (LocalPlayer.tsx không chạy ngoài trình duyệt) → cần ghi gói `move` từ web để đối chiếu.
- [x] P2.0b Dựng map lúc chạy theo state phòng (Assets/Scripts/Map, cảnh P2_Battle, dữ liệu ở StreamingAssets/Maps): 7 war map,
      độ cao ≤ 1 cm, đủ hộp. Thiếu: battleMap (solo/squad) và naval chưa xuất; cây/cỏ/mìn chỉ có seed 1; hộp chưa gộp mesh.
- [x] P2.1 Người chơi: di chuyển + dự đoán + sửa lệch theo server, nhảy, nằm, ngồi (0 lần sửa lệch khi chạy thật).
- [x] P2.2 Góc nhìn thứ nhất: tay, súng, ngắm, giật, nạp đạn, kiểm tra súng (F), bỏ súng (G).
- [x] P2.3 Bắn: đạn đạo hiển thị, vệt đạn, lỗ đạn, máu, xác nhận trúng từ server (server bỏ sát thương trong giai đoạn prep; client Unity
      không gửi hit/không hiện dấu trúng khi chưa vào `battle`).
- [x] P2.4 Lính khác: mô hình đủ, hoạt ảnh, nội suy, ragdoll khi chết.
- [~] P2.5 HUD (UI Toolkit): máu, đạn, bản đồ nhỏ, bảng điểm, killfeed, đội hình. Đã có HudModel/HudView (Assets/UI/Hud,
      Assets/Scripts/UI) + HudDemo, chưa nối mạng/súng, chưa xem trong Play mode; thiếu bảng điểm Tab, HUD xe/tàu, ống ngắm.
- [x] P2.6 Lớp lính + gadget (Assets/Scripts/Gadgets, đã gắn cảnh; Vehicle/EnterExit = F như web): assault/recon/support/engineer; syringe, m203, binoculars, ammobox, sandbag, repair, atmine.
- **Xong khi:** chơi được trận 50v50 đủ vòng đời với bot trên 1 map, cả người chơi web và Unity trong cùng phòng.

### P3 — Battle đầy đủ (8–10 tuần)
- [~] P3.1 Xe mặt đất, xe tăng, ụ súng (emplacements). Assets/Scripts/Vehicles đã gắn vào P2_Battle; trận war thật sinh đủ 38 xe/ụ,
      0 lỗi console; chưa thử lái bằng tay.
- [~] P3.2 Trực thăng, phòng không, pháo sáng (Assets/Scripts/Air, đã gắn cảnh; Core/Air có vector TS air.json). AirStreakController
      trùng chức năng với Destruction/StreakController nên KHÔNG gắn cảnh; cần gộp/xoá.
- [~] P3.3 Hải quân: tàu, tàu sân bay, nước + sóng (Assets/Scripts/Naval, đã gắn cảnh; phòng naval thật chạy được, 0 lỗi console;
      thanh đội của BattleHud chồng lên thẻ tàu ở trên cùng).
- [~] P3.4 Phá huỷ công trình, mảnh vỡ, airdrop, killstreak, cối (Assets/Scripts/Destruction, đã gắn cảnh).
- [~] P3.5 Comms (ping, radio), killcam, spectator, replay, bảng điểm Tab (Assets/Scripts/Comms, đã gắn cảnh).
- [x] P3.6 Đủ map (nạp được cả 9 map): Normandy, Stalingrad, Verdun, Alamein, Điện Biên, Phả Đin.
- [~] P3.7 Thời tiết, ngày đêm, sương, ánh sáng (Assets/Scripts/Atmosphere, đã gắn cảnh; đọc clock/weather từ state). Thiếu: mây,
      chớp, tuyết; vòm trời Procedural xanh đậm hơn web; chưa đo ngân sách mưa bằng Profiler (60 FPS vsync vẫn giữ).

### ~~P4 — Chế độ Island~~ — BỎ (chủ dự án quyết 08/12/2026)
Bản Unity chỉ giữ các chế độ bắn súng (phòng `battle`: solo, squad, war, naval). Không port phòng `island`/`story`
(IslandRoom, packages/rules, packages/story, sinh tồn). Map "island" trong Unity là đảo `battleMap` của chế độ solo/squad, không
liên quan chế độ Island.

### P5 — Meta (3–4 tuần)
- [~] P5.1 Tài khoản qua API server hiện có (token lưu an toàn trên máy), sảnh, mã phòng, chat. Đã có: màn vào game, tạo/vào phòng
      bằng mã, sảnh trong phòng (chủ phòng chỉnh chế độ/bản đồ/bot/thời tiết/giờ/vé/xe, phe, lớp lính, Bắt đầu) — Assets/Scripts/Lobby.
      Thiếu: tài khoản, chat; chưa thử vào phòng bằng mã với client thứ hai.
- [ ] P5.2 Tạo nhân vật, gacha, skin, cấp bậc, phần thưởng sau trận.

### P6 — Phát hành (3–4 tuần)
- [ ] P6.1 Build Mac (ký + notarize) và Windows (ký), tự cập nhật hoặc Steam.
- [ ] P6.2 Rà ngang tính năng với bản web theo checklist; quyết định có ngừng bản web không.
- [ ] P6.3 Đợt hiệu năng cuối: 120 FPS ở cảnh 50v50 trên M5 Pro; đo thêm một máy Windows tầm trung.

Tổng thô: **33–43 tuần**. P0 là cổng chặn — chỉ cam kết phần sau khi P0 đạt.

## 3. Quy tắc chung (cho mọi agent làm dự án này)

- Server và `packages/*` là nguồn sự thật. Đổi protocol → sinh lại C# và chạy test của cả hai client.
- Mọi bản port logic từ TS sang C# phải có test đối chiếu số liệu với bản TS.
- Không tắt hay bỏ qua test cho xanh. Trước khi báo xong: `pnpm typecheck`, `pnpm test`, và test Unity (EditMode/PlayMode, chạy
  batchmode) nếu có đụng `apps/unity`.
- Không LOD nhân vật. Không dùng tài nguyên trả phí hay không phải CC0 khi chưa hỏi.
- Không commit bí mật (BLENDSWAP_KEY, mật khẩu Supabase, token). Không push, không tạo pull request khi chưa hỏi chủ dự án.
- Mỗi agent làm trên nhánh hoặc worktree riêng, mỗi việc một ID trong tệp này (vd. `P2.3`), đánh dấu `[x]` khi xong kèm số đo.
- Cảnh Unity (`.unity`) và prefab là YAML dễ xung đột: mỗi lúc chỉ một agent sửa một cảnh.

## 4. Phối hợp Claude Code và Antigravity

Đã kiểm trên máy: lệnh `agy` (Antigravity CLI) có chế độ chạy một lệnh rồi trả kết quả (`agy -p`), có quản lý MCP (`agy mcp add`).

Cách đề xuất — **Claude Code điều phối, Antigravity thực thi:**
1. Claude Code chia việc theo ID trong tệp này, viết đề bài cụ thể (tệp nào, tiêu chí xong).
2. Claude Code gọi Antigravity trong một worktree riêng:
   `agy -p "<đề bài>" --mode accept-edits --print-timeout 30m --output-format json`
3. Claude Code đọc diff, chạy test, sửa hoặc trả lại đề bài kèm lỗi; đạt thì báo chủ dự án để commit.

Cách khác:
- **Antigravity gọi Claude Code:** `agy mcp add` với lệnh `claude mcp serve` (Antigravity dùng được công cụ của Claude Code), hoặc
  Antigravity chạy `claude -p "<đề bài>"` trong terminal.
- **Thủ công qua tệp:** hai bên cùng đọc tệp này + mục 3, mỗi bên nhận ID riêng.
- **Điều khiển Unity Editor:** cần thêm một Unity MCP server (có dự án mã nguồn mở, cần kiểm lại trước khi cài) để agent mở cảnh,
  tạo prefab, đọc log console. Không có thì agent chỉ sửa được C# và chạy test batchmode; dựng cảnh phải làm tay hoặc bằng script Editor.
