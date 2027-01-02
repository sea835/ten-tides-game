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

Máy: Unity 6000.3.30f1 (URP, Forward+, Render Graph) + Unity MCP (CoplayDev, http://127.0.0.1:8080/mcp). Unity Personal miễn phí
dưới 200k USD doanh thu/năm. Cập nhật 08/12/2026: chỉ port các chế độ bắn súng; bản web đóng băng (chỉ đọc để tham khảo).

## 1. Quyết định kiến trúc

1. **Server là nguồn sự thật.** Client Unity vẽ, dự đoán, gửi input; server Colyseus quyết. Logic server có port sang
   `TenTides.Core` (C# thuần) CHỈ để dự đoán phía client và để test đối chiếu — không bao giờ để client tự quyết thay server.
2. **Dữ liệu tĩnh xuất từ TS, logic thì port có vector.** `pnpm export:unity` (chạy TS) xuất:
   - dữ liệu bảng (vũ khí, xe, lớp lính, skin, streak, bản đồ chiến tranh) → JSON trong `apps/unity/Assets/Data/`;
   - địa hình mỗi map → heightmap RAW 16-bit + JSON vị trí nhà, cây, cờ, điểm hồi sinh (từ `worldgen.ts`, `war*.ts`).
   Bản web và Unity luôn khớp vì cùng một nguồn; đổi content thì chạy lại lệnh.
3. **Logic chạy mỗi khung trên client** (di chuyển, đạn đạo, nội suy, xe, trực thăng, tàu, gadget, phá huỷ, comms…) port vào
   `TenTides.Core`; mỗi khu có vector sinh từ TS gốc (`scripts/unity/vectors/<khu>.ts`) và test `dotnet test apps/unity/CoreTests~`
   (cùng input → cùng output, dùng `JsMath` ở chỗ TS dùng Math.hypot/Math.round). Thông điệp mạng sinh tự động
   (`Core/Protocol/*.g.cs`) và luôn qua `MessageValidator.Validate` trước khi gửi (gói sai → server ngắt kết nối).
4. **Render: URP 6 (Forward+, Render Graph).** Chủ dự án (08/12/2026): "chỉ có tốt hơn, không nhất thiết giống bản web; áp dụng
   công nghệ tốt nhất" → dùng hết tính năng URP 6 hợp với map sinh lúc chạy (xem P3.8, P6.4). HDRP vẫn không dùng (nặng, 120 FPS).
5. **Lính vẫn vẽ đủ mô hình ở mọi khoảng cách** (quy định cũ giữ nguyên). Animator `cullingMode` cho lính ngoài khung nhìn là câu hỏi
   còn mở (giống P2.3 của RENDER-PERF-PLAN) — mặc định để `AlwaysAnimate` đến khi chủ dự án quyết.
6. **Thư mục:** `apps/unity/` trong monorepo, làm thẳng trong `~/ten-tides-game` (nhánh `feat/realism`, không dùng worktree riêng);
   `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Build/` vào `.gitignore`. Unity tự sinh `.meta` — luôn commit `.meta` cùng tệp.
   Ảnh/mô hình (`png`, `jpg`, `glb`, `fbx`…) qua Git LFS.
7. **Mỗi tính năng là một module riêng** (asmdef `TenTides.<Khu>View`: Vehicles, Air, Naval, Gadgets, Destruction, Comms, Atmosphere,
   Lobby, Terrain, Grass…), tự đăng ký vào NetClient/RoomMapLoader (`OnRoomReady`, `MapLoaded`), có HUD UXML riêng và test EditMode
   riêng; cảnh P2_Battle chỉ ghép các module.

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
- [~] P2.5 HUD (UI Toolkit): máu, đạn, bản đồ nhỏ, killfeed, đội hình, bảng điểm Tab, HUD xe/trực thăng/tàu/gadget/chi viện —
      đã nối mạng và chạy trong trận thật. Thiếu: ống ngắm (scope) khi ngắm, sửa chồng thanh đội lên thẻ tàu ở chế độ naval.
- [x] P2.6 Lớp lính + gadget (Assets/Scripts/Gadgets, đã gắn cảnh; Vehicle/EnterExit = F như web): assault/recon/support/engineer; syringe, m203, binoculars, ammobox, sandbag, repair, atmine.
- **Xong khi:** chơi được trận 50v50 đủ vòng đời với bot trên 1 map, cả người chơi web và Unity trong cùng phòng.
  — Đã: trận war 40 người đủ vòng đời trên Unity. CHƯA kiểm: web + Unity cùng phòng, 50v50 đủ người.

### P3 — Battle đầy đủ (8–10 tuần)
- [~] P3.1 Xe mặt đất, xe tăng, ụ súng (emplacements). Assets/Scripts/Vehicles đã gắn vào P2_Battle; trận war thật sinh đủ 38 xe/ụ,
      0 lỗi console; chưa thử lái bằng tay.
- [~] P3.2 Trực thăng, phòng không, pháo sáng (Assets/Scripts/Air, đã gắn cảnh; Core/Air có vector TS air.json). Đã xoá
      AirStreakController + khung chi viện trong AirHud (09/12): chi viện chỉ còn Destruction/StreakController + StreakHud.
- [~] P3.3 Hải quân: tàu, tàu sân bay, nước + sóng (Assets/Scripts/Naval, đã gắn cảnh; phòng naval thật chạy được, 0 lỗi console;
      thanh đội của BattleHud chồng lên thẻ tàu ở trên cùng).
- [~] P3.4 Phá huỷ công trình, mảnh vỡ, airdrop, killstreak, cối (Assets/Scripts/Destruction, đã gắn cảnh).
- [~] P3.5 Comms (ping, radio), killcam, spectator, replay, bảng điểm Tab (Assets/Scripts/Comms, đã gắn cảnh).
- [x] P3.6 Đủ map (nạp được cả 9 map): Normandy, Stalingrad, Verdun, Alamein, Điện Biên, Phả Đin.
- [~] P3.7 Thời tiết, ngày đêm, sương, ánh sáng (Assets/Scripts/Atmosphere, đã gắn cảnh; đọc clock/weather từ state). ĐÃ LÀM (09/12, G1): shader
      bầu trời có mây/mặt trời/sao, ánh môi trường SH theo trời + reflection probe realtime, chỉnh màu AgX (LUT), 4 tầng bóng 120 m.
      ĐÃ LÀM (09/12, G6): chớp/bão (tia sét, loé trời, sấm trễ theo khoảng cách), tuyết phủ đất, hơi thở lạnh, đêm sáng hơn,
      chi tiết nhà (BuildingDetails). CÒN: đo ngân sách mưa bằng Profiler; người thật nghe tiếng sấm.

- [ ] P3.8 Tài nguyên đồ hoạ bản Unity (chủ dự án yêu cầu 08/12/2026: "chỉ có tốt hơn, không nhất thiết giống cái cũ"; tính năng
      Unity hay hơn thì dùng). Nguồn: ảnh gốc CC0 Poly Haven trong `assets/cache/<tên>/2k` (diff .jpg, arm .jpg = AO/nhám/kim loại,
      nor_gl .png), KHÔNG dùng bản KTX2 đã nén cho web; Unity tự nén theo nền tảng. Ảnh đi qua Git LFS (.gitattributes đã có).
  - [~] P3.8a Vật liệu PBR cho nhà/hộp/công sự: 1 material URP Lit mỗi BoxMat (màu + normal + AO/smoothness/metallic đổi kênh từ
        arm), UV theo mét trên từng mặt hộp (không méo khi hộp dài), submesh theo vật liệu trong chunk; detail map nhỏ chống lặp vân
        khi nhìn gần. Đồ vật thật (thùng phuy, thùng gỗ/quân sự, thùng đạn, can xăng, lốp, rào chắn, dương xỉ) thay khối hộp.
        ĐÃ LÀM (09/12): 16 material Surfaces, UV theo mét, submesh, detail noise; đồ vật: barrel, barrier, crate, crate_military
        (BoxProps, khớp cỡ như propFit.ts). Bản build: MapArtLibrary (Assets/Settings/MapArtLibrary.asset) gắn trên RoomMapLoader
        giữ tham chiếu material + prefab (AssetDatabase chỉ còn là dự phòng trong Editor). CÒN: thùng đạn, can xăng, lốp, dương xỉ.
  - [x] P3.8b Mặt đất: Unity Terrain nhiều TerrainLayer (18 vân đất) trộn theo biome/độ dốc/độ cao/đường đi như web, BẬT trộn theo
        độ cao (height-based blend của URP Terrain Lit) để đá/sỏi lộ giữa cỏ tự nhiên hơn web; vân xa/gần khác tỉ lệ chống lặp.
        ĐÃ LÀM (09/12): 18 TerrainLayer, 4 lớp mỗi biome (giới hạn height blend), TerrainTexturer cắm vào RoomMapLoader.MapLoaded.
        Bờ nước tốt hơn web: biển/hồ rộng giữ bãi cát 12 m, sông/kênh hẹp (phép mở hình thái, kể cả khi đổ ra biển) chỉ có bờ
        cát lẫn bùn ~3–5 m.
  - [~] P3.8c Thảm cỏ GPU: cỏ dày vẽ bằng Graphics.RenderMeshIndirect (compute sinh theo ô quanh người chơi), gió, mờ dần theo
        khoảng cách, cỏ rạp khi lính/xe đi qua; thực vật được giảm chi tiết theo khoảng cách (lính thì KHÔNG). Cây: vân vỏ + lá alpha.
        ĐÃ LÀM (09/12): GrassField 2 vòng (gần 54k, xa 86k khóm, mờ dither), vị trí tính trên GPU từ SV_InstanceID, mặt nạ mật độ nướng
        1 lần/map (cấm trong khối/nước/dốc/đường); GrassTrampler gắn lính (prefab Soldier + LocalPlayer) và xe, chọn 64 điểm gần camera.
        Cây: vân vỏ bark_brown_02 1k + thẻ lá atlas, VegetationArt.asset giữ tham chiếu cho bản build. CÒN: đo GPU (mục tiêu ≤ 1 ms),
        tán cây còn hơi tối (lá tự che bóng + màu lá đậm), lá chưa có normal map.
  - [~] P3.8d Render URP 6: GPU Resident Drawer + GPU occlusion culling (nhà/đồ vật/cây nhiều draw), STP upscaling (tuỳ chọn chất
        lượng), SSAO chỉnh lại, URP Decal Projector cho lỗ đạn/máu/vết cháy/vết bánh xích (thay quad), Lens Flare (SRP) cho mặt trời,
        mipmap streaming. Không dùng Adaptive Probe Volumes vì map sinh lúc chạy (không bake được).
        ĐÃ LÀM (09/12): DecalPool (DecalProjector, pivot 0 — mặc định URP đẩy hộp 0.5 m vào trong tường nên không hiện), DecalLibrary
        6 vật liệu, vết đạn chọn theo BoxMat (gỗ/kim loại/đất/bê tông); decal + SSAO trên 3 renderer; lens flare mặt trời; mipmap
        streaming Medium/High; STP + renderScale trong GameSettings. GPU Resident Drawer ĐÃ THỬ: +0.8 ms CPU, không giảm GPU → TẮT.
        Ánh môi trường AmbientGain 0.6 → 1.2 (web có IBL cộng thêm; 0.6 làm mặt khuất nắng gần đen). Màu xanh lơ ở mức High trong
        Editor là shader đang biên dịch bất đồng bộ (dựng lại với biên dịch đồng bộ thì đúng), bản build không bị.
        CÒN: các loại vết đạn đang dùng chung một texture (cần vân riêng), vết bánh xích, đo STP. (UI chọn STP/render scale: có
        trong màn Cài đặt G5.)
  - [~] P3.8e Súng và hiệu ứng (09/12): G3 — súng thật GLB + PBR (Materials/Guns, WeaponDatabase/GunSpecs), lá cây sáng hơn có normal,
        cỏ nhuộm theo màu đất; G4 — hiệu ứng bằng ParticleSystem: lửa đầu nòng, vết trúng theo vật liệu, nổ có loé sáng, khói, mảnh vỡ,
        pháo sáng (Assets/VFX, Textures/Fx, Materials/Fx). CÒN: 8 súng chưa có GLB (m249, dp28, s686, s1897, kar98k, rpg7, igla, tow),
        tay trái hở trên súng lục, ảnh xác xe cháy chưa chụp. Cỏ xuyên sàn bê tông đã sửa (G6).
  - [~] P3.8f Xe và trực thăng (09/12, G7): dựng lại bằng mesh code có vát/xích/kính + atlas PBR (Vehicles/Models, Air/Models),
        2–5 draw call mỗi xe (trước 15–33). CÒN: UAV, thùng thả dù, TOW vẫn đơn giản.
- [~] P3.9 Âm thanh 3D chất lượng cao (265 tệp của web đã có): HRTF (nghe hướng trên/dưới/sau qua tai nghe), che tiếng sau tường
      (raycast tới nguồn → lọc thấp + giảm âm), vang theo không gian (trong nhà / ngoài trời / hầm), tiếng súng xa có độ trễ theo
      khoảng cách (âm thanh đi 343 m/s) và tiếng vọng đuôi, mixer snapshot khi ngắm / bị choáng / dưới nước. Chủ dự án quyết
      (08/12/2026): TỰ LÀM bằng AudioMixer + raycast + bộ lọc của Unity, không dùng Steam Audio (HRTF tự làm bằng lọc theo hướng).
      ĐÃ LÀM (09/12, G2): lọc theo hướng + lệch thời gian hai tai, che tiếng bằng raycast có ngân sách (PhysicsAudioWorldProbe),
      AudioDirector, TenTides.mixer 8 snapshot, tiếng súng xa trễ 343 m/s; tiếng trúng đạn và đạn sượt (G4). CÒN: người thật nghe
      thử bằng tai nghe, vang theo phòng (trong nhà/hầm).
- [~] P3.10 Camera: Cinemachine 3 (gói Unity, miễn phí) cho camera xe/trực thăng/tàu, killcam, spectator — bám mượt, tránh xuyên
      tường, rung theo nổ (Impulse); góc nhìn thứ nhất của lính giữ code hiện tại. ĐÃ LÀM (09/12, G8): CameraDirector + Impulse theo
      khoảng cách, tôn trọng tắt rung/nhún camera; thử trong trận: jeep, killcam, spectator. CÒN: killcam bị xe tăng giết camera nằm
      trong thân xe; chưa thử tay camera xe tăng/trực thăng/tàu.
- [ ] P3.11 Hoàn thiện P3.1–P3.5: thử tay lái xe/bay/tàu, mây/chớp/tuyết. (Đã xong 09/12: gộp chi viện; hải chiến ẩn thanh trên của BattleHud như web
      nên không còn đè thẻ tàu.)

### ~~P4 — Chế độ Island~~ — BỎ (chủ dự án quyết 08/12/2026)
Bản Unity chỉ giữ các chế độ bắn súng (phòng `battle`: solo, squad, war, naval). Không port phòng `island`/`story`
(IslandRoom, packages/rules, packages/story, sinh tồn). Map "island" trong Unity là đảo `battleMap` của chế độ solo/squad, không
liên quan chế độ Island.

### P5 — Meta (3–4 tuần)
- [~] P5.1 Tài khoản qua API server hiện có (token lưu an toàn trên máy), sảnh, mã phòng, chat. Đã có: màn vào game, tạo/vào phòng
      bằng mã, sảnh trong phòng (chủ phòng chỉnh chế độ/bản đồ/bot/thời tiết/giờ/vé/xe, phe, lớp lính, Bắt đầu) — Assets/Scripts/Lobby.
      Thiếu: tài khoản, chat; chưa thử vào phòng bằng mã với client thứ hai.
- [~] P5.2 Tạo nhân vật, gacha, skin, cấp bậc, phần thưởng sau trận. Luật thuần (XP, 30 quân hàm, thẻ tên/huy hiệu, skin, gacha có
      bảo hiểm) đã port sang Core/Meta (09/12, commit e620234, vector meta.json 277 ca, CoreTests 472/472). CÒN: UI, nối API.
- [~] P5.3 Cài đặt đầy đủ: đổi phím trong game (Input System rebinding), tay cầm, độ nhạy ngắm riêng từng ống, chế độ mù màu,
      phụ đề/chỉ báo âm thanh trên HUD, tiếng Việt + tiếng Anh (Unity Localization).
      ĐÃ LÀM (09/12, G5): màn Cài đặt 5 tab (Điều khiển, Đồ hoạ, Âm thanh, Phím, Trợ năng) mở từ sảnh và menu tạm dừng, đổi phím có
      báo trùng (InputRebindStore), âm lượng nối mixer, chế độ mù màu (lớp USS), lưu PlayerPrefs; "tắt rung"/"nhún camera" đã nối (G8).
      CÒN: mù màu chưa áp lên minimap/hitmarker vẽ bằng code, phụ đề/chỉ báo âm thanh, song ngữ, thử tay cầm thật.

### P6 — Phát hành (3–4 tuần)
- [~] P6.1 Build Mac và Windows bằng **IL2CPP** (Mac xong 09/12, U1: Editor/Build/BuildMac.cs, cờ -tt-smoke; Windows chưa) (nhanh hơn Mono), Build Profiles của Unity 6. Giai đoạn test: build không cần tài
      khoản Apple Developer (Unity tự ký ad-hoc, chạy được trên máy mình; máy Mac khác phải bỏ cờ quarantine) và không cần chứng chỉ
      ký Windows (chỉ bị SmartScreen cảnh báo). Phát hành sau: ký + notarize Mac (Apple Developer 99 USD/năm), ký Windows (chứng
      chỉ code signing hoặc Azure Trusted Signing), Steam (chủ dự án đã có tài khoản; cần Steamworks + phí Steam Direct 100 USD/game
      để có App ID; Steamworks.NET, MIT).
- [~] P6.2 Rà ngang tính năng với bản web theo checklist; quyết định có ngừng bản web không. Checklist docs/PARITY-CHECKLIST.md
      (09/12, 179 dòng): 134 xong, 13 thiếu (tài khoản/gacha/kho skin/gunsmith/thẻ tên), 1 dở (cửa hàng B), 31 chưa xác minh.
- [ ] P6.3 Đợt hiệu năng cuối: 120 FPS ở cảnh 50v50 trên M5 Pro; đo thêm một máy Windows tầm trung.
- [ ] P6.4 Công nghệ hiệu năng: Burst + Job System cho phần nặng mỗi khung (hoạt ảnh thủ tục 100 lính, nội suy, ragdoll, cắt cỏ),
      GraphicsStateCollection (Unity 6) ghi và làm nóng shader/PSO trước trận để hết khựng lúc vào map (P0.5 khựng 2 s; ghi PSO cũ
      ra 0 trạng thái), Mesh LOD tự động của Unity 6 cho nhà/đồ vật (KHÔNG cho lính), GC tăng dần, Memory Profiler + Project
      Auditor trước khi phát hành.
- [ ] P6.5 CI: test Unity tự động (GameCI trên GitHub Actions; chủ dự án ĐỒNG Ý 08/12/2026). Chủ dự án tự thêm secrets
      UNITY_EMAIL / UNITY_PASSWORD / UNITY_LICENSE vào GitHub (không đưa mật khẩu cho agent, không ghi vào repo). Workflow chạy Core
      `dotnet test`, EditMode, `pnpm typecheck`, `pnpm test`. Push workflow lên cần hỏi trước.
      Workflow: `.github/workflows/unity-ci.yml` (09/12, K2; chỉ `workflow_dispatch`, job core / web / unity-editmode). Secrets cần thêm:
      UNITY_EMAIL, UNITY_PASSWORD, UNITY_LICENSE. Thiếu secret thì job unity-editmode bỏ qua bước Unity và in cảnh báo.
- [ ] P6.6 Báo crash (Sentry hoặc tương đương) — TẠM HOÃN theo chủ dự án (08/12/2026); làm sau khi có bản phát hành.

Ước lượng ban đầu 33–43 tuần đã lỗi thời (P0–P3 phần lớn xong trong một ngày nhờ agent song song). Còn lại chủ yếu: P3.8–P3.11,
P5, P6 và kiểm thử trong trận thật.

## 2b. Lộ trình hoàn tất (lập 09/12/2026)

> 02/01: W23 (a818c8c), W24 (19065ce), W25 (af21740), W26 (9b20089), W27 (29c8945), W28 (698fe7a), W29 (98c6e5f), W30 (0a34a1c), W31 (581775d) và W32 ghi ở `docs/NEXT-PLAN.md` §E; lộ trình tiếp theo ở `docs/A-GAME-PLAN.md`.

Đã có trên nhánh feat/unity (0406932): toàn bộ P0–P2, map, xe/trực thăng/tàu, phá huỷ, comms, thời tiết + sét/tuyết, đồ hoạ PBR,
cỏ GPU, súng GLB, hiệu ứng hạt, âm thanh 3D, màn cài đặt, camera Cinemachine, luật meta (XP/quân hàm/skin/gacha), checklist parity.

Người làm: Kiro (agent `tentides`, đăng nhập) > Gemini (agy) > OpenCode. Việc Unity chạy lần lượt (một Editor); việc Core/doc chạy
song song trong worktree `oc/<tên>`. Claude Code nghiệm thu từng việc rồi chủ dự án nói "commit đi".
Trạng thái 10/12 ~03:00: wave C (6 agent Kiro sonnet-5.5, Kiro orchestrator gộp, đã commit `488852e`) — server-lag (lagComp rtt trung vị 9 mẫu + dung sai theo vận tốc, PatchClock nhanh; mô phỏng 150 ms/2% 79,7→97,0%, 200 ms/3% 63,9→95,5%), vis-sky (B-VIS-6 god rays + trời bình minh/hoàng hôn, cây lắc theo `_TT_Wind`, tuyết cho FootFx), perf (U6 đo build IL2CPP: nước ≤0,35 ms, sương ≤1,6 ms, 191–325 fps High, 0 vật liệu hồng 9 map — docs/PERF.md; sửa terrain không hiện trong build), skins (skin trong trận góc 1+3, bảng tổng kết MVP, thẻ kẻ hạ, nút Kho Quân Nhu), loc (U4 phần đổi ngôn ngữ vi/en lúc chạy, tab Chung), glue (các nối dây ngoài vùng của wave B). Cổng: EditMode 1270/1270, Core 577, pnpm 763/1 skip, chuỗi 862 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-c.md`.
Trạng thái 10/12 ~04:00: wave D (5 agent Kiro: 4 sonnet-5.5 + 1 haiku-5.5, Kiro orchestrator gộp, CHƯA COMMIT — chờ Claude nghiệm thu) — net-fire (giờ bắn `t` tuỳ chọn trong tin `fire`, server tua theo `t` có kẹp; PatchClock nhanh cho xe/máy bay; `ServerHits.SlackAt`; sửa test chập chờn comms "Lệnh lên xe tăng"), loc-core + loc-meta (chuỗi động trong trận và ngoài trận ra tiếng Anh, 234 khoá mới), smoke (B-VIS-10: khói/bụi mép mềm, atlas 4×4, billboard thay khối cầu ở DebrisPool/NavalFxPool), docs (đánh dấu trạng thái §A/§B NEXT-PLAN + PARITY-CHECKLIST có bằng chứng). Cổng: EditMode 1310/1310, Core 580, pnpm 779/1 skip, chuỗi 1096 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-d.md`.

Trạng thái 10/12 ~04:50: wave E đã commit `7edfc73`. Wave F (1 agent Kiro sonnet-5.5, Kiro orchestrator gộp, CHƯA COMMIT — chờ Claude nghiệm thu) — join-err (lỗi vào phòng có mã: server `joinErrors.ts` ném `ServerError` 4230 `room.kicked`/4231 `room.full`/4232 `room.noCode`, message vi giữ cho web; client `Net/JoinErrorText.cs` đọc `MatchMakeException.Code` → khoá `server.<code>`, `LobbyRules.ErrorText` dịch message vi còn lại qua `Loc.Tr`). Cổng: EditMode 1347/1347, Core 580, pnpm 791/1 skip, chuỗi 1121 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-f.md`.
Trạng thái 11/12 ~13:10: wave J đã commit `ed01808`. Wave K (5 agent Kiro: 2 sonnet-5.5 + 3 opus-5.5, Kiro orchestrator gộp, CHƯA COMMIT — chờ Claude nghiệm thu) — aud-fix (P0 âm thanh mất tiếng: lỗi cướp voice tắt luôn tiếng mới, súng mình tự chiếm hết voice, LoudnessWindow bỏ tiếng Combat, occlusion hết tia coi là hở, mẫu m249/minigun là cả loạt, độ to mẫu lệch 7,8 dB; 128 voice thật, priority theo mức), gun-recoil (giật súng trên tay ×3–6, aim kick ×1,35–1,6 ở tầng Unity, cú ngóc camera khi bắn, rung khi đạn sượt, nín thở giảm lắc thật), ui-game-hud (HUD/bảng điểm/menu B/màn cuối kiểu tactical: khung vát, biến màu `--tt-*`, HudPalette, huy hiệu rankup, XP trận), u4-access (U4: phụ đề + chỉ báo hướng âm thanh, 3 chế độ mù màu Okabe–Ito, minimap/hitmarker phân biệt bằng hình), vis-puddles (B-VIS-4: vũng nước + gợn mưa, mái che mưa, shader PuddleLit). Cổng: EditMode 1572/1572, Core 580, pnpm 791/1 skip, chuỗi 1150 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-k.md`.
Trạng thái 11/12 ~18:20: wave L đã commit `cfe115c`. Wave M (6 agent Kiro sonnet-5.5, Kiro orchestrator opus gộp, CHƯA COMMIT — chờ Claude nghiệm thu; đo trong trận thật) — aud-p0-fix (súng mình "bịt bịt bịt": kênh riêng 6 thân/4 đuôi/4 dội không qua SetActive/limiter/ngân sách, cắt sẵn im đầu thay seek timeSamples, GunLayerFx không khoá, thump chỉ là lớp của thân, compressor Master −2 dB/15/60 ms, pháo/cối/súng nặng vào nhóm có trần thay Other; trận thật sấy 30/30 phát có peak, cướp tiếng nghe được 0), fx-black-fix (khối đen = đồ vặt MapVegetation bị đổi sRGB→linear hai lần; ma trận cây không gửi cho ViewModelCamera, vết xích chỉ đẩy dải đổi, trần hạt/maxParticleSize, khói mờ gần camera 0,8–3 m, bỏ 3 quad lửa cũ), vis-wet-terrain (đêm bão hết xanh gương: NightTone + lớp ướt tối/bớt bóng, albedo Surfaces ≤ 1, sông hấp thụ theo kênh, cỏ khóm 3–5 lá mép dither), perf-gc2 (GC NetClient move/SoldierAnimator/WeaponController/Radio/ReplayBuffer/LocalizationRuntime ≈ 0; orchestrator sửa WarTerrain.FlattenSites → VehicleWorld 5,9 KB→9 B), ui-game-meta (UI ngoài trận tactical, 1 bảng Tab, cờ "B" không còn thành "N", theme mọi PanelSettings, bỏ :last-child), aud-heli (trực thăng: >6 kHz −18 dB, nhịp cánh 18,4 Hz điều biến ≥ 75%, Doppler, lọc xa/buồng lái). Cổng: EditMode 1823/1823, Core 586, pnpm 791/1 skip, chuỗi 1155 khoá. Còn mở: 1 cảnh báo ring buffer khi stress Alamein, khựng đầu trận, GC ExecuteTasks (SDK Colyseus). Báo cáo: `~/tt-work/orch/REPORT-wave-m.md`.
Trạng thái 11/12 ~15:15: wave K đã commit `a197813`. Wave L (6 agent Kiro opus-5.5, Kiro orchestrator gộp, CHƯA COMMIT — chờ Claude nghiệm thu; mọi việc có số đo trong trận thật qua snippet `live_*.cs`) — aud-overhaul (cướp tiếng: nổ xa ×2 bản 6 s giữ voice, voice mờ vẫn tính trần; ngân sách voice theo nhóm, thu hồi voice < −50 dBFS; MỖI KHẨU 1 MẪU thân/xa/đuôi, pitch ±1,8%; trực thăng tổng hợp thời gian thực HeliRotorSynth; bảng cân bằng MixBalance), gun-recoil-vis (nguyên nhân không thấy giật: biên độ AR 10 mm/1,4° + camera punch xoá 50% chuyển động; RecoilFeel mới AR 45 mm/5,6°, LateSync gốc súng sau CameraDirector; SoldierRecoilKick giật thân góc 3; bỏ GC chuỗi key viewmodel), vis-fx-combat (ô vuông khói do premultiply+preserve specular; lửa nòng nhiều lớp layer viewmodel, vỏ đạn cỡ thật, tracer theo pixel, hệ nổ chung CombatFx, khói xác xe), vis-water-grass (nước theo độ sâu/Fresnel/bọt bờ, vũng phủ ~20%, chặn phản chiếu đêm, cỏ khóm nhiều lá + AO gốc + bão rạp), vis-soldier (trang bị chiến thuật SoldierGear 1 draw/≤ 4,3k tam giác, camo theo phe ΔE 38, không LOD), perf-gfx (GC KillcamController/Comms/HudView, MapPrewarm che màn tải, sương gần trong hơn). Cổng: EditMode 1674/1674, Core 580, pnpm 791/1 skip, chuỗi 1150 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-l.md`.
Trạng thái 11/12 ~11:20: wave I đã commit `76b2882` (+ `4aa85b3`). Wave J (5 agent Kiro: 4 sonnet-5.5 + 1 opus-5.5, Kiro orchestrator gộp, CHƯA COMMIT — chờ Claude nghiệm thu) — hitstop (U3a: súng trên tay ×0,15 trong 40 ms khi hạ bằng awm/kar98k), xp-feed (dòng "+N XP" và "Lên quân hàm" từ message `xp`), loop-duck (B-GUN-7: SampleLoop cũng bị giảm khi đạn sượt, HUD áp chế chỉ khi còn sống), rain-glass (A17: giọt mưa trên kính, pass URP + asmdef `TenTides.RainGlass`), scope-b6 (B-GUN-6: bóng mép ống, nín thở ở HUD, chớp kính địch < 10°). Cổng: EditMode 1451/1451, Core 580, pnpm 791/1 skip, chuỗi 1122 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-j.md`.
Trạng thái 10/12 ~06:15: wave H đã commit `d4b6165`. Wave I (1 agent Kiro haiku-5.5, 2 lượt, Kiro orchestrator gộp, đã commit `76b2882`) — sup-duck (B-GUN-7: giảm âm thế giới khi đạn sượt < 1 m và còn sống, port `playSuppressed(0.8)` = duck 0,36 trong 0,7 s qua `Acoustics.DuckAt`, gain `1−depth·0,985`, áp live lên voice Sfx/Weapons/Ambience; tệp mới `AudioEngine.Suppression.cs`, 3 dòng hook AudioEngine.cs, 1 dòng WeaponController.Audio.cs). Cổng: EditMode 1372/1372, Core 580, pnpm 791/1 skip, chuỗi 1121 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-i.md`.
Trước đó, wave E (2 agent Kiro sonnet-5.5) — loc-3 (gợi ý/ghế trực thăng, chữ nổi tàu ra tiếng Anh; server gửi `code`/`args` tuỳ chọn trong tin `rejected`, 13 mã, client `Net/RejectedText.cs` dịch `server.<code>`, thiếu thì `Loc.Tr(reason)`), smoke-2 (khói xác xe/máy bay từ 11 khối cầu thành ParticleSystem billboard Mat_Fx_SmokeLit; FxAssetGenerator không ghi đè khói mềm). Cổng: EditMode 1335/1335, Core 580, pnpm 785/1 skip, chuỗi 1118 khoá. Báo cáo: `~/tt-work/orch/REPORT-wave-e.md`.

Trạng thái 10/12 rạng sáng: wave A Kiro đã gộp vào cây làm việc (chưa commit) — U9 (âm thanh nền 96 voice/DSP 512, AudioLab, tiếng trúng, SMAA/FXAA/TAA, netgraph F3), K6 acoustics, A-NET (Shader.Find 9 chỗ, ShaderLibrary), A-SFX (226 mẫu tự sinh), A-WAR (bản đồ chỉ huy, tường vùng), A-ACC (đăng nhập/đăng ký/hồ sơ, âm UI; client gửi session khi vào phòng), A-SERVER (6 bộ phận, lực cản, xuyên vật liệu — docs/SERVER-RULES-1209.md), A-U5 (UAV/TOW/thùng dù), A-FX (decal atlas, đống vụn, khói lit, khói bom khói), A-HUD (menu B, ống ngắm, áp chế, màn tải, killcam xe). Cổng: CoreTests 540, EditMode 591, pnpm 748/1 skip, typecheck, strings 463. Còn chạy: A-VEH, A-ENV, A-MOV. Wave B (13 agent, docs/NEXT-PLAN.md): AUD-GUNS, AUD-VEH, AUD-WORLD, AUD-MIX, AUD-STEPS, AUD-DETAIL, GUN-IMPACT, GUN-FEEL, HYGIENE, META-UI (U2b), FIXES, VOICE (U8), NET-REAL (B-NET-3). Để sau wave B: U4 localization (đụng mọi UXML), U6 perf 50v50, B-VIS-6, B-REL-1 (cần cài module Windows), nhạc (B-AUD-14).

Trạng thái 09/12 khuya: K1 (account, CoreTests 522), K2 (CI), K3 (parity: 152 xong, 6 dở, 21 thiếu), K4 (461 chuỗi vi/en), U1 (build Mac
IL2CPP chạy vào trận, 751 MB; warmup PSO 82 biến thể, khựng còn lại do CPU → U6) ĐẠT, đã gộp vào working tree, chờ commit.
Kế hoạch chi tiết tiếp theo (K5, Kiro Opus): docs/NEXT-PLAN.md — U9, U10–U16, K6–K10 thêm vào hàng đợi. Đang chạy: U9, K6, K8.

| Đợt | ID | Việc | Người/model | Chạy |
|---|---|---|---|---|
| 1 | K1 | P5.1 sửa Core/Account (camelCase đúng server, async, thông báo zod) | Kiro sonnet-5.5 | worktree oc/account |
| 1 | K2 | P6.5 workflow CI (Core dotnet test, pnpm typecheck/test, EditMode GameCI chờ secrets) | Kiro haiku-5.5 | worktree oc/ci |
| 1 | U1 | P6.1 build Mac IL2CPP + làm nóng shader (GraphicsStateCollection) | Kiro sonnet-5.5 | Unity |
| 2 | U2 | P5.1/P5.2 UI: đăng nhập/đăng ký/khách, lưu token, hồ sơ, gacha 1/10 có lật thẻ + pity, kho skin/lắp skin, thẻ tên/huy hiệu, gunsmith, dòng XP sau trận | Kiro sonnet-5.5 | Unity |
| 2 | K3 | Xác minh 31 dòng "unverified" trong checklist bằng bằng chứng mã | Kiro haiku-5.5 | worktree oc/parity3 |
| 3 | U3a | Cửa hàng B (gửi `buy`), băng bó/túi y tế 8–9 (gửi `heal`), HUD Adrenaline, mũi tên hướng bị bắn, hitstop khi trúng, ống ngắm (P2.5), killcam khi bị xe giết | Kiro sonnet-5.5 | Unity |
| 3 | U3b | Bản đồ chỉ huy war (M, WarCommand + clearOrders), tường vùng an toàn + vòng kế tiếp trong thế giới (solo/squad) | Kiro sonnet-5.5 | Unity |
| 3 | U3c | Âm thanh: gió/mưa theo thời tiết, bộ đàm (radio.ts), máy tàu/máy bay (naval.ts, air.ts) | Kiro sonnet-5.5 | Unity |
| 3 | K4 | Bảng chuỗi vi/en `apps/unity/Localization/strings.csv` + script kiểm (chuẩn bị U4) | Kiro haiku-5.5 | worktree oc/strings |
| 3 | U4 | P5.3 song ngữ vi/en, phụ đề + chỉ báo âm thanh, mù màu cho minimap/hitmarker | Kiro sonnet-5.5 | Unity |
| 3 | U5 | UAV, thùng thả dù, TOW đẹp như G7 | Kiro opus-5.5 | Unity |
| 4 | U6 | P6.3/P6.4 hiệu năng: Burst/Jobs, Mesh LOD nhà (không lính), đo 50v50 ≥120 FPS | Kiro sonnet-5.5 | Unity |
| 4 | U7 | P6.2 chốt parity, thử web + Unity cùng phòng | Kiro sonnet-5.5 | Unity |
| 4 | U8 | Voice chat (VoiceChat.tsx, tin `voiceSignal`/`voiceTalk`) bằng gói com.unity.webrtc (miễn phí của Unity) — hỏi chủ dự án trước khi thêm gói | Kiro sonnet-5.5 | Unity |

Tiến độ sau 2b (cập nhật 18/12/2026): wave C–M đã commit (lịch sử chi tiết + hàng đợi: `docs/NEXT-PLAN.md` §E). 14–18/12: sửa sọc đen màn hình
(`492c9ec`), khói thật CC0 (`c33a83b`), nâng cấp sương + GC bước chân (gộp, chờ commit). Còn lại để coi là "migrate xong": hàng §E-4 (khựng đầu trận,
ring buffer trong build, thân góc 3/tay theo phe, nghe-đo âm, theme UI còn thiếu, PSO `-recordpso`), trận thật đủ thời tiết, CI có secrets, build Mac ký.
Từ 18/12: mã do agy/Gemini viết (`AGY_REPO` worktree), haiku chạy Unity/test/đo, Claude viết đề bài + duyệt.

Cần chủ dự án: thử tay lái xe/bay/tàu và nghe sấm bằng tai nghe (P3.11, P3.9); BLENDSWAP_KEY trong env cho 8 súng còn thiếu GLB;
secrets UNITY_* trên GitHub cho CI; máy Windows để đo; quyết định ngừng bản web (P6.2).

## 3. Quy tắc chung (cho mọi agent làm dự án này)

- Server và `packages/*` là nguồn sự thật. Đổi protocol → sinh lại C# và chạy test của cả hai client.
- Mọi bản port logic từ TS sang C# phải có test đối chiếu số liệu với bản TS.
- Không tắt hay bỏ qua test cho xanh. Trước khi báo xong: `pnpm typecheck`, `pnpm test`, và test Unity (EditMode/PlayMode, chạy
  batchmode) nếu có đụng `apps/unity`.
- Không LOD nhân vật. Không dùng tài nguyên trả phí hay không phải CC0 khi chưa hỏi.
- Không commit bí mật (BLENDSWAP_KEY, mật khẩu Supabase, token). Không push, không tạo pull request khi chưa hỏi chủ dự án.
- Làm thẳng trong `~/ten-tides-game` (không worktree riêng); nhiều agent song song thì mỗi agent một vùng tệp riêng ghi rõ trong đề
  bài. Mỗi việc một ID trong tệp này (vd. `P2.3`), đánh dấu `[x]` khi xong kèm số đo.
- Cảnh Unity (`.unity`) và prefab là YAML dễ xung đột: mỗi lúc chỉ một agent sửa một cảnh; mở cảnh mới nhất, sửa, lưu ngay.
- Chỉ một agent được vào Play mode tại một thời điểm. Không commit/push khi chủ dự án chưa đồng ý.

## 4. Phối hợp Claude Code và Antigravity

Đã kiểm trên máy: lệnh `agy` (Antigravity CLI) có chế độ chạy một lệnh rồi trả kết quả (`agy -p`), có quản lý MCP (`agy mcp add`).

Cách đang dùng — **Claude Code điều phối, Antigravity (Gemini, không dùng Claude trong agy) + subagent Haiku thực thi:**
1. Claude Code chia việc theo ID trong tệp này, viết đề bài cụ thể (vùng tệp, tiêu chí xong, test, ảnh kiểm tra).
2. Claude Code gọi Antigravity ngay trong repo chính:
   `agy -p "<đề bài>" --mode accept-edits --model gemini-4-hydrogen-high --print-timeout 120m`
   Đề bài phải nói rõ: chỉ chạy MỘT chương trình mỗi lệnh (không `|` `;` `&&` `>`) — lệnh ghép làm agy chết phiên.
3. Claude Code đọc diff, chạy test (Core, EditMode, `pnpm typecheck`, `pnpm test`), chạy thử trận thật, sửa hoặc trả lại đề bài;
   đạt thì báo chủ dự án để commit. Khi quota Claude ≥ 90% thì chỉ giao cho Gemini.

Cách khác:
- **Antigravity gọi Claude Code:** `agy mcp add` với lệnh `claude mcp serve` (Antigravity dùng được công cụ của Claude Code), hoặc
  Antigravity chạy `claude -p "<đề bài>"` trong terminal.
- **Thủ công qua tệp:** hai bên cùng đọc tệp này + mục 3, mỗi bên nhận ID riêng.
- **Điều khiển Unity Editor:** Unity MCP (CoplayDev v10.3.0) đã cài, tự kết nối khi mở Unity (`MCPForUnity.AutoStartOnLoad`):
  execute_code, run_tests/get_test_job, read_console, manage_editor (play/stop), manage_scene… Lệnh xoá asset bị MCP chặn có chủ ý.
