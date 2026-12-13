# PERF: đo hiệu năng trong build Mac IL2CPP

Việc U6 (B-PERF-*). Đo sau wave A/B bằng build thật, không đo trong Editor.

## Kết luận

- Mục tiêu High ≥ 60 fps và Low ≥ 90 fps ở 1080p **đạt với biên rất lớn** trên máy đo (xem bảng A và B). Cảnh nặng nhất (45 bot, bão, 12 xe cháy) vẫn ≥ 233 fps ở High.
- Nước và sương trong build **rẻ hơn nhiều** so với số đo trong Editor (nước +12,9 ms, sương +25–28 ms). Trong build: nước ≤ 0,35 ms, sương ≤ 1,6 ms. Không cần giảm nửa độ phân giải sương, bỏ khúc xạ hay LOD shader nước, nên không đổi shader nào.
- Phát hiện lỗi chỉ có ở build: **Terrain không hiện** trong build IL2CPP Mac khi `drawInstanced = true`. Đã sửa bằng 1 dòng ở `Map/MapLoader.cs` (xem mục "Lỗi Terrain").
- 9 map: 0 vật liệu hồng, 0 slot vật liệu null, tỉ lệ điểm ảnh magenta 0,000%.
- Chưa tìm được nguồn rõ ràng của ≈ 20 KB GC/khung. Không sửa gì ở điểm này (xem "Việc còn lại").

## Máy và phương pháp

- Apple M5 Pro, Metal, build IL2CPP, cửa sổ 1920×1080 (`-screen-fullscreen 0`), vsync tắt, `Application.runInBackground = true`.
- Build: `unity_exec.sh $PWD TenTides.EditorTools.BuildMac.BuildMenu` (ra `apps/unity/Builds/Mac/TenTides.app` trong worktree).
- Server cục bộ riêng cổng 2677 (`PORT=2677 tsx src/index.ts` trong `apps/server`), build trỏ tới đó bằng `-tt-server ws://localhost:2677`.
- Công cụ đo nằm trong `Assets/Scripts/Bench/SmokeProbe.cs` và `SmokeScene.cs`, điều khiển bởi cờ `-tt-smoke` ở `Game/BuildSmoke.cs`:
  - `FrameTimingManager`: CPU main, CPU render, GPU (ms/khung).
  - `ProfilerRecorder`: draw calls, batches, SetPass, tris.
  - GC: recorder "GC Allocated In Frame" **không có** trong build, nên dùng chênh lệch `GC.GetTotalMemory` mỗi khung (KB/khung, thô; chỉ so sánh tương đối).
  - Audio DSP: build không có recorder nhóm Audio, nên chỉ đo gián tiếp qua công tắc A/B `audio` (`AudioListener.pause`).
- Số "steady" tính từ giây 20 đến hết cửa sổ đo. Các khung dừng > 100 ms ở giây 0,2 và 3,2 là lúc nạp cảnh; các khung ở 25–26 s và 32 s trùng với lúc chụp ảnh của harness, không phải của game.
- A/B hệ thống: cửa sổ 6 s xen kẽ base / tắt-hệ-thống (chẵn = base, lẻ = tắt). Mỗi cửa sổ tắt so với trung bình hai cửa sổ base kề nó. Lý do: tải tăng dần theo thời gian (bot đánh nhau, fps base trượt từ 196 xuống 130), nên so một base duy nhất sẽ lệch. Nhiễu còn lại khoảng ±0,7 ms ở khung ~5 ms.

### Chạy lại

```
zsh run.sh <tên> -tt-quality high|medium|low -tt-map frontier -tt-bots 20 -tt-view hill|shore|river|auto \
   -tt-measure 40 -tt-hideui [-tt-weather storm] [-tt-stress 12] [-tt-shot <tiền tố>]
   [-tt-ab fog,water,shadows,particles,lights,decals,audio,grass,post,chars,anim,ui,wrecks,ns:<namespace>] [-tt-ab-seconds 6]
   [-tt-pink] [-tt-mode war|solo|naval] [-tt-res 1920x1080] [-tt-server ws://localhost:2677]
```

`run.sh` chỉ là `TenTides.app/Contents/MacOS/TenTides -screen-fullscreen 0 -tt-smoke -logFile <log> <cờ>`; đọc dòng `[Smoke] ... steady(20s-end)` và `ab[...]` trong log.

## Bảng A: ánh xạ A-ENV (20 bot, thời tiết mặc định, ẩn UI, 40 s)

| Cảnh | Mức | fps | p50 / p95 / p99 (ms) | CPU main | CPU render | GPU | GC KB/khung | Draw | Tris |
|---|---|---|---|---|---|---|---|---|---|
| Frontier, đồi | High | 191,6 | 3,5 / 19,3 / 21,1 | 3,49 | 2,39 | 7,04 | 20,6 | 5068 | 10,0 M |
| Frontier, đồi | Medium | 211,8 | 3,3 / 18,6 / 20,7 | 3,16 | 2,29 | 4,65 | 20,3 | 4902 | 9,7 M |
| Frontier, đồi | Low | 320,0 | 3,1 / 3,3 / 4,6 | 2,80 | 1,27 | 4,01 | 19,8 | 2334 | 4,6 M |
| Normandy, bờ biển | High | 325,1 | 1,9 / 14,5 / 17,9 | 1,80 | 0,91 | 4,12 | 18,9 | 938 | 1,0 M |
| Normandy, bờ biển | Medium | 416,3 | 2,3 / 2,6 / 3,1 | 1,70 | 0,88 | 4,01 | 18,8 | 962 | 1,1 M |
| Normandy, bờ biển | Low | 783,1 | 1,2 / 1,8 / 2,2 | 1,23 | 0,50 | 1,13 | 18,6 | 453 | 0,5 M |

Ghi chú: ở Frontier đồi High/Medium và Normandy High, p95 ≈ 14–19 ms trong khi p50 chỉ 2–3,5 ms, tức khoảng 5% khung chậm gấp 4–5 lần khung điển hình. Chưa xác định nguyên nhân (không phải các khung > 100 ms, vì chỉ có 2 khung). Ở Low p95 sát p50. Cần điều tra tiếp trong trận thật.

## Bảng B: cảnh nặng (Frontier, 45 bot, bão, 12 xe cháy, 50 s)

| Góc nhìn | Mức | fps | p50 / p95 / p99 (ms) | CPU main | CPU render | GPU | GC KB/khung | Draw | Tris |
|---|---|---|---|---|---|---|---|---|---|
| Người chơi | High | 233,0 | 4,1 / 4,9 / 5,1 | 3,46 | 1,85 | 5,78 | 28,4 | 3132 | 6,0 M |
| Đồi | High | 261,5 | 3,7 / 5,0 / 5,8 | 3,81 | 1,97 | 4,07 | 29,3 | 3418 | 6,4 M |
| Người chơi | Medium | 243,5 | 3,7 / 5,8 / 7,7 | 4,00 | 2,05 | 4,22 | 28,1 | 2765 | 5,5 M |
| Đồi | Medium | 243,4 | 3,6 / 7,0 / 9,3 | 4,09 | 2,26 | 3,45 | 29,4 | 3255 | 6,2 M |
| Người chơi | Low | 256,4 | 3,7 / 6,3 / 7,2 | 3,89 | 1,46 | 2,87 | 28,0 | 1727 | 3,3 M |
| Đồi | Low | 269,1 | 3,1 / 6,8 / 11,7 | 3,70 | 1,34 | 2,20 | 29,3 | 1631 | 2,9 M |

Khung tệ nhất 80–157 ms (1–2 khung mỗi lần chạy, vài cái lúc nạp cảnh). Ở Low, `framesOver33ms` tối đa 12 trên 8074 khung.

## Bảng C: chi phí từng hệ thống (A/B trong build, ms mỗi khung; âm = tắt thì nhanh hơn)

| Hệ thống / cảnh | High | Medium | Low |
|---|---|---|---|
| Sương, Frontier đồi | -1,58 | -1,01 | -0,45 |
| Sương, Normandy bờ | -0,15 | nhiễu | -0,27 |
| Nước, Frontier | -0,34 | -0,19 | +0,14 |
| Nước, Normandy | -0,08 | nhiễu | -0,05 |

Frontier đồi, High, các hệ thống khác: bóng đổ -0,44, hạt -0,67, đèn -0,44, decal +0,67 (trong nhiễu). Hai hàng Medium/Normandy cho ±3–4 ms vô lý (base nhảy 2,3 → 6,6 ms giữa các cửa sổ, nguyên nhân chưa rõ), nên coi là nhiễu và không dùng.

So với Editor: nước 12,9 ms → ≤ 0,35 ms; sương 25–28 ms → ≤ 1,6 ms. Lý do khác biệt không được điều tra; số Editor không nên dùng làm căn cứ tối ưu.

## Lỗi Terrain chỉ có trong build (đã sửa)

Triệu chứng: build IL2CPP Mac không vẽ Terrain (ảnh chụp chỉ thấy bầu trời, nước, vật thể), Editor bình thường. Chẩn đoán bằng `-tt-terrain noinst|lit|none`:

| Thử | Kết quả |
|---|---|
| Mặc định (`drawInstanced = true`, shader `TenTidesTerrainSnow`) | Không hiện |
| Đổi sang URP `Terrain/Lit` (`-tt-terrain lit`) | Vẫn không hiện |
| Đổi `shader_feature_local` → `multi_compile_local _TERRAIN_INSTANCED_PERPIXEL_NORMAL` | Không sửa được, đã hoàn lại |
| `terrain.drawInstanced = false` (`-tt-terrain noinst`) | **Hiện đúng** |

Sửa: `Map/MapLoader.cs`: `terrain.drawInstanced = Application.isEditor;` (instancing chỉ giữ ở Editor). Mọi số đo trước khi sửa (t2 và các lần A/B trước t8) mất Terrain nên **không hợp lệ**; các bảng ở trên đều đo sau sửa. Chi phí khi tắt instancing chưa so riêng; fps vẫn rất cao.

## Quét vật liệu hồng, 9 map

`-tt-pink` quét mọi `Renderer`: shader ẩn/`InternalErrorShader`, slot null, và đếm tỉ lệ điểm ảnh magenta ở ảnh chụp.

| Map (chế độ) | Renderer | Vật liệu lỗi | Slot null | Magenta |
|---|---|---|---|---|
| frontier (war) | 4636 | 0 | 0 | 0,000% |
| dienbien (war) | 3519 | 0 | 0 | 0,000% |
| normandy (war) | 4316 | 0 | 0 | 0,000% |
| verdun (war) | 3724 | 0 | 0 | 0,000% |
| stalingrad (war) | 4755 | 0 | 0 | 0,000% |
| alamein (war) | 4012 | 0 | 0 | 0,000% |
| phadin (war) | 5085 | 0 | 0 | 0,000% |
| island (solo) | 3377 | 0 | 0 | 0,000% |
| naval (naval) | 2098 | 0 | 0 | 0,000% |

Ảnh: `scratchpad/par3/perf/pink/<map>_26s.png`.

## Việc còn lại / không làm

- **GC ≈ 18–30 KB/khung** (≈ 20 ở cảnh thường, ≈ 29 ở cảnh nặng, tức 4–15 MB/s ở 200–700 fps). A/B theo namespace (24 namespace, High, Frontier đồi) không cho thấy namespace nào chiếm phần lớn: mọi chênh lệch GC nằm trong ±5 KB/khung, trùng với nhiễu của phép đo `GC.GetTotalMemory`. Cần Unity Profiler có call-stack GC (Development Build) để xác định. Chưa sửa vì không có điểm nóng chứng minh được.
- **Khựng khi vào trận**: 1–3 khung 100–190 ms ở 0–4 s đầu (nạp cảnh). Chưa kiểm tra có phải khựng trong lúc chơi hay không.
- **Audio DSP chưa đo được** (không có recorder). Công tắc A/B cho footsteps (+2,4 ms khi tắt) nằm trong nhiễu của một cửa sổ; không kết luận.
- Chỉ đo trên một máy (M5 Pro). Máy yếu hơn chưa có số; mức Low 783 fps ở bờ biển cho thấy dư biên lớn ở phía CPU/GPU, nhưng không thay cho đo trên máy thật.
- Smoke là bot tự động, không có người chơi thật, không có mạng có độ trễ.

## Wave L — PERF-GFX (11/12/2026): nguồn GC, khựng đầu trận, sương/ánh sáng

Đo trong Editor batchmode của worktree, không vào Play mode. Số GC là **số lần cấp phát** (Recorder "GC.Alloc" lọc luồng chính,
cùng cách `Is.Not.AllocatingGCMemory`) và byte xấp xỉ từ heap Mono. `GC.GetAllocatedBytesForCurrentThread()` luôn trả 0 trên Mono
của Unity (lần quét đầu ra 0 B cho cả 136 hàm), nên không dùng được; test cũ dùng nó (`VerboseLog_IsCompiledOut…`) vì vậy luôn qua.

Công cụ (giữ trong repo):
- `Editor/Shots/PerfGfx/GcSweep.Run`: mở P2_Battle, nạp Frontier, phòng giả 31 lính + 5 cờ + kill feed gắn vào NetClient (không kết nối),
  gọi Awake/OnEnable/Start rồi 150 khung Update/LateUpdate của mọi MonoBehaviour qua delegate, đếm cấp phát từng hàm. Thiếu: vòng UI Toolkit,
  giải mã patch Colyseus, Input System, Cinemachine (không chạy ngoài Play mode).
- `Editor/Shots/PerfGfx/LiveGcProfiler` + `~/tt-work/orch/wave-l/perf-gfx/live_gc.cs`: trong Play mode thật, đọc cây Profiler
  (HierarchyFrameDataView) và in top mục "Cha › GC.Alloc" B/khung.
- `Bench/LivePerfProbe` + `live_perf.cs`: "GC Allocated In Frame", "Main Thread", p50/p95/p99, khung tệ nhất và số khung > 50 ms ở 6 s đầu trận.
- `Editor/Shots/PerfGfx/PerfGfxShots.Run`: ảnh cùng góc máy trước/sau (`PERFGFX_TAG`), ms/khung theo mức chất lượng.

### GC: top điểm cấp phát (GcSweep, 31 lính, lần cấp phát/khung)

| # | Hàm | Trước | Sau | Ghi chú |
|---|---|---|---|---|
| 1 | `Comms/KillcamController.Update` → `CommsUtils.BuildReplayPlayers` (CommsUtils.cs:238) | 31,5 (≈ 5 KB) | 0,3 | `new ReplayPlayer` mỗi lính mỗi khung → dùng lại. 0,3 còn lại: `KillcamBuffer.Record` foreach trên `IList` (Core, 20 Hz) |
| 2 | `Character/SoldierAnimator.LateUpdate` | 30 (≈ 1,4 KB) | 30 | 1 lần/lính/khung, ngoài vùng (vis-soldier) |
| 3 | `Weapons/WeaponController.Update` + `LateUpdate` | 12 | 12 | ngoài vùng (gun-recoil-vis: khoá chuỗi WeaponViewModel) |
| 4 | `Comms/CommsController.Update` | 3 | 1 | closure + delegate trong `CommsWorld.StepMarkers` (CommsWorld.cs:148, 189) → delegate cache; 1 còn lại: `Core/Comms/Radio.cs:39` RemoveAll(lambda) |
| 5 | `Gadgets/DeployablesWorld.Update` | 3 | 3 | ngoài vùng |
| 6 | `UI/HudView.Update` (HudView.cs:1513) | 2 (≈ 100 B) | 0 | chuỗi "súng · chế độ · đạn" nối mỗi khung → chỉ dựng khi đổi |
| 7 | `Air/AirWorld.Update`, `Naval/NavalWorld.Update` | 1 + 1 | 1 + 1 | ngoài vùng |
| 8 | `Camera.Render` (URP) | 1 | 1 | nội bộ URP |
| — | **Tổng** | **85 (≈ 6,8 KB)** | **49,5 (≈ 1,6 KB)** | |

Các hàm còn lại (HudBinder, RemotePlayers, MatchFlow, LocalizationRuntime, AtmosphereController, GrassField…) 0 cấp phát/khung trong
phòng giả. Con số 18–30 KB/khung của build (bảng A/B) gồm cả phần GcSweep không thấy (UI Toolkit, patch Colyseus, Input); live_gc.cs
trong trận thật sẽ cho phần đó.

### Khựng đầu trận

Nguyên nhân tìm được:
1. `TenTidesMatch.graphicsstate` (ghi 10/12) thiếu shader thêm sau đó: `Hidden/TenTides/HeightFog`, `Hidden/TenTides/GodRays`,
   `Hidden/TenTides/RainGlass`, `TenTides/Surfaces/PuddleLit`, `TenTides/Water/River`, `TenTides/Weapons/BarrelHeat`,
   `TenTides/Weapons/SkinSurface`, `TenTides/ZoneLine`, `TenTides/ZoneWall` (so tên shader trong tệp với mọi .shader của project).
   Hai pass toàn màn hình (sương, tia nắng) chạy từ khung đầu tiên sau màn tải nên tạo PSO đúng lúc vào trận.
2. Việc hoãn sang Update kế tiếp sau `MapLoaded`: `GrassField.Update` dựng lưới cỏ 87–96 ms ở khung đầu (GcSweep); nếu người nghe cỏ đứng
   cuối danh sách thì việc này rơi vào khung đầu sau khi màn tải tắt.
3. Lần GC đầu sau khi dựng bản đồ (heap vừa tăng mạnh).

Sửa (`Map/MapPrewarm.cs`, gọi cuối `RoomMapLoader.LoadRoutine`, Phase vẫn Attaching nên màn tải còn che): camera tạm chép camera chính
chụp RenderTexture 256² từ căn cứ xanh, đỏ, tâm bản đồ × 4 hướng (12 khung, mỗi khung 1 lần render) kèm bàn mẫu 55 quad vật liệu
lính/súng/hiệu ứng (`MapArtLibrary.prewarm`), chờ 3 khung cho các hệ dựng trễ, rồi `GC.Collect()` một lần. Thêm ≈ 16 khung vào màn tải.
Chưa đo được trong build (không chạy trận trong worktree); `live_perf.cs` mode `start` kiểm "không khung nào > 50 ms trong 6 s đầu".

### Sương và ánh sáng (ảnh `~/tt-work/orch/wave-l/perf-gfx/shots/{before,after}_*.png`)

| Thông số | Trước | Sau |
|---|---|---|
| Sương nhìn ngang 150 m, trời quang (Frontier, mắt 1,7 m) | 58–65 % | 28 % |
| Sương 80 m (tính từ AtmosphereFog, độ cao gốc) | ≈ 43 % | ≈ 6 % |
| Sương tại tầm web FogFar 280 m | 93 % | 93 % (giữ không khí xa) |
| Khoảng trong quanh camera | 0,35 × FogNear | 0,5 × FogNear |
| Đường cong theo quãng | tuyến tính | × (quãng/FogFar)^1,2 khi quang, ^0,3 khi sương dày |
| Màu sương hoàng hôn (Frontier, vùng xa) | (202,145,109) | (180,152,146) |
| Màu nắng hoàng hôn G/R | 0,33 | ≈ 0,39 (pha cam sâu 0,5 → 0,22) |
| Ánh trời ngang lúc hoàng hôn | cam đậm của web | trung hoà 50 % về xám cùng độ sáng |

Bóng (URP asset, giữ nguyên, có test khoảng): Cao 120 m / 4096 / 4 cascade, Trung bình 90 m / 2048 / 3, Thấp 50 m / 1024 / 1.
SSAO bật ở Cao/Trung bình, tắt ở Thấp. Tonemap Neutral + LUT AgX, bloom 0,22 ngưỡng 1, vignette 0,15, saturation +4 (giữ).

ms/khung Frontier hoàng hôn 1600×900 trong Editor batchmode (CPU + chờ GPU, chỉ để so tương đối, khác xa build):

| Mức | Trước | Sau |
|---|---|---|
| Thấp | 36,5–57,7 | 36,7–39,2 |
| Trung bình | 226–341 | 223–224 |
| Cao | 476–763 | 514–517 |

Sai khác giữa các lần chạy lớn hơn chênh lệch trước/sau (máy dùng chung 3 Unity nền), nên chỉ kết luận được: không chậm hơn rõ rệt.

### Đề xuất ngoài vùng

- `Materials/Surfaces/*.mat`: `_BaseColor` 1,6 (≈ ×2,8 tuyến tính) đẩy albedo plaster ≈ 1,07, sandbag ≈ 1,14, stone ≈ 0,86 → khối trắng-xanh
  loá trong ảnh Normandy/Frontier. Đề xuất: plaster 1,23, sandbag 1,15, stone/stone_top 1,12, concrete 1,33, các vật liệu tối giữ 1,6.
- `Core/Comms/Radio.cs:39`: `Entries.RemoveAll(e => !(now - e.At < ms))` bắt tham số nên cấp phát closure ngay đầu hàm mỗi khung → vòng for ngược.
- `Core/Comms/ReplayBuffer.cs` `Record(double, IList<ReplayPlayer>)`: `foreach` trên IList đóng hộp enumerator → `for (int i …)`.
- `Character/SoldierAnimator.Step`, `Weapons/WeaponController`, `Gadgets/DeployablesWorld.Update`, `Air/AirWorld.Update`,
  `Naval/NavalWorld.Update`: chạy `GcSweep.Run` để thấy lại, sửa theo cùng cách (cache delegate/chuỗi, không foreach trên interface).
- `Localization/LocalizationRuntime.LateUpdate` duyệt toàn bộ cây UI mỗi khung (CPU); chỉ nên duyệt khi có chữ đổi.
- `Settings/TenTidesMatch.graphicsstate`: ghi lại bằng `-recordpso` trong một trận có mưa + vòng bo để có PSO thật của các shader mới.

## Wave M — PERF-GC2 (11/12/2026): GC mỗi khung, khựng đầu trận

Đo trong Editor batchmode của worktree (không vào Play). Mọi số "lần cấp phát" là Recorder "GC.Alloc" của luồng chính (như `Is.Not.AllocatingGCMemory`);
`GC.GetAllocatedBytesForCurrentThread` luôn trả 0 trên Mono của Unity, nên test Unity dùng `GcMeter` (Recorder) có test hiệu chuẩn, còn test Core
(`CoreTests~/PerfGc2Tests.cs`) dùng hàm đó trên .NET 8 nơi nó đúng. Byte "≈" là heap Mono, chỉ để tham khảo.

### Bảng trước/sau theo nguồn (GcSweep: Frontier, 31 lính, 7 xe, kết nối "mở" giả; lần cấp phát mỗi lần gọi / khung)

| Nguồn | Trước | Sau | Nguyên nhân gốc và sửa |
|---|---|---|---|
| `NetClient.FlushMoveNow` (gửi `move`, 15 Hz) | 99 lần (≈ 5,4 KB) mỗi lần | 1 (mảng khung 145 B) | `FormattableString.Invariant` 13 đối số làm khoá so trùng + `ToWire()` Dictionary + MsgPack phản chiếu. Nay `MoveKey` (struct số nguyên) và `MoveWire.Encode` dựng khung cùng byte với `Room.Send` (test so byte 60 mẫu). Mảng mới mỗi lần vì socket gửi bất đồng bộ. |
| `NetSimTransport.Pump` (mỗi khung, Editor/Dev) | 2 List + 3 closure/delegate | 0 | Lambda bắt biến sinh closure ngay đầu hàm; dùng lại 2 danh sách + delegate dựng sẵn, thoát sớm khi hàng đợi rỗng; `NetSimQueue.Drain` không bọc lambda nữa. |
| `NetClient.OnGUI` | gọi IMGUI mỗi khung | không còn | tách `NetSimLabel` (bật chỉ khi giả lập mạng chạy). |
| `SoldierAnimator.LateUpdate` | 30 (1 lần/lính) | 0 (còn ≤ 0,05 khi lính chạy: Editor cấp phát khi không có `Camera.main`) | `Mathf.Max(_aim, prone, shoulder?1:0)` là `params float[]`. Tìm bằng các mốc `GcTrace` tạm trong `Step` (đã gỡ): mục "11. Thân, eo, đầu". |
| `WeaponController.Update` | 6 | 0 | `Fitting.WithAttachments` (List + AttachmentStats, 4 lần) gọi mỗi khung và hàm cục bộ `TryDoReload` bắt 8 biến (closure + delegate). Nay `FittedStats` nhớ kết quả, `WeaponController.Gc.cs`. |
| `WeaponController.LateUpdate` | 4 | 0 | cùng `WithAttachments`. |
| `CommsController.Update` | 1 | 0 | `Radio.Prune`: `RemoveAll(lambda bắt now, ms)` cấp phát closure ở đầu hàm kể cả khi thoát sớm → vòng for. |
| `KillcamController.Update` | 0,4 | 0 | `KillcamBuffer.Record`: `foreach` trên `IList` (đóng hộp enumerator, 20 Hz) → for; danh sách dọn băng cũ dùng lại. |
| `VehicleWorld.Update` (7 xe) | 62 | 56 | `UpdateRiders` → `GetOccupant` → `seatIndex.ToString()` (jeep/thuyền 3–4 lần): nay tra khoá dựng sẵn. 56 còn lại = 1 lần mỗi lần gọi `HeightAt` (12 bánh/xe tăng, 4 bánh/jeep, 4 điểm nghiêng/xe) từ `SiteTerrain.FlattenSites` (xem đề xuất). |
| `LocalizationRuntime.LateUpdate` | duyệt cả cây UI mỗi khung (CPU) | chỉ so chuỗi các nhãn đã biết; duyệt cả cây khi cần | xem dưới. |
| `UnitySynchronizationContext.ExecuteTasks` | 8,4 KB (live) | không sửa được trong vùng | Không có `async/await` chạy mỗi khung trong mã dự án (chỉ Start/kết nối). Đây là SDK Colyseus: `Room.ParseMessage` là `async void` (state machine mỗi gói), `"i"+type`, `new MemoryStream`, MsgPack phản chiếu, giải mã patch schema. Phần của ta nằm trong đó đã giảm (HandleStateChange 0 lần; `move` gửi đi tính ở NetClient.Update). |

Còn lại trong bảng GcSweep (ngoài vùng, ≤ 6 lần/khung mỗi cái): `HeliController.Update` 6, `VehicleController.Update` 6, `DeployablesWorld.Update` 3,
`AirWorld.Update` 1,3, `NavalWorld.Update` 1, `Camera.Render` 1; phần lớn là cấp phát chỉ-Editor của `GetComponent`/`Camera.main` khi trả null.

Tổng GcSweep: 220,8 lần/khung (≈ 7,2 KB, gồm 99 của `move` mỗi lần) → 75,5 lần/khung; không tính 56 lần của `HeightAt` thì còn ≈ 19. Mục tiêu live
< 2 KB/khung chưa kiểm được (không vào Play): xem `live_gc.cs`, ngưỡng từng nguồn trong `live_README.md`.

### LocalizationRuntime

Trước: mỗi khung `UiTranslator.TranslateTree` đệ quy mọi phần tử của mọi UIDocument. Nay: duyệt cả cây khi (a) đổi ngôn ngữ, (b) cây mới / gắn lại panel
(`AttachToPanelEvent`), (c) rễ đổi kích thước (`GeometryChangedEvent`), (d) `MarkDirty()`, (e) lưới an toàn 0,1 s (phần tử thêm vào cây không báo sự kiện nào lên rễ;
tooltip/placeholder). Các khung khác chỉ so `ReferenceEquals(text, lần-trước)` trên danh sách nhãn đã biết và dịch riêng nhãn vừa bị mã gán chữ mới
(cùng khung, không chớp). Hành vi dịch không đổi (test Localization cũ xanh). Giới hạn: phần tử mới thêm trong cây có thể hiện chữ Việt ở en tối đa 0,1 s.

### Khựng đầu trận

- `MapPrewarm` thêm vật liệu tạm cho 6 shader giữa trận không có trong `MapArtLibrary.prewarm` (BarrelHeat, ZoneLine, ZoneWall, SkinSurface qua Resources; PuddleLit, River qua
  ShaderLibrary): lần đầu thấy chúng giữa trận trước đây biên dịch/tạo PSO ngay lúc đó. Bàn mẫu 57 → 63 vật liệu. HeightFog/GodRays đã chạy theo camera làm nóng.
  RainGlass chỉ chạy khi mưa nên chưa làm nóng được.
- `TenTidesMatch.graphicsstate`: thử ghi lại trong Edit mode (`PerfGc2/PsoRecord.Run`): `BeginTrace` = true nhưng 111 → 111 state, 0/9 shader mới, **không thay tệp**.
  Cách đúng: build Player (TenTides/Build Bench), chạy một trận có mưa + vòng bo hẹp với `-recordpso`, chép tệp sinh ra (PsoWarmup in sẵn đường dẫn) vào `Assets/Settings/TenTidesMatch.graphicsstate`.
- Mục tiêu ≤ 1 khung > 50 ms, không khung > 100 ms trong 6 s đầu: chưa đo được ngoài Play. `live_start.cs` (cài ở sảnh) in PASS/FAIL và danh sách khung khựng kèm KB GC.

### Cách đo

| Việc | Lệnh |
|---|---|
| GC theo hàm (Edit mode) | `PERFGFX_DIR=… PERFGFX_TAG=x unity_exec.sh <worktree> TenTides.EditorTools.Shots.PerfGfx.GcSweep.Run` (nay có xe, kết nối mở giả, gói patch và `FlushMoveNow`) |
| GC theo mảnh (xe, lính, trực thăng) | `…Shots.PerfGc2.Gc2Micro.Vehicles` / `.Soldier` / `.Air` |
| GC trong trận thật | `probe/live_gc.cs` (begin → ≥ 3 s → report), ngưỡng trong `live_README.md` |
| Khựng đầu trận | `probe/live_start.cs` (install ở sảnh → report sau ≥ 10 s) |
| Test | `Assets/Tests/EditMode/PerfGc2/` (≥ 28 test), `CoreTests~/PerfGc2Tests.cs` (6 test) |

### Đề xuất ngoài vùng

- `Core/MapGen/WarTerrain.cs:57` `SiteTerrain.FlattenSites`: `foreach (var raw in sites)` trên `IReadOnlyList<Site>` đóng hộp enumerator mỗi lần `HeightAt` (mọi truy vấn độ cao: xe, cỏ, bước chân...).
  Đổi thành `for (int i = 0; i < sites.Count; i++) { var raw = sites[i]; ... }`. Đây là toàn bộ 56 lần/khung còn lại của `VehicleWorld`.
- `Core/Comms/ReplayBuffer.cs` nằm ngoài danh sách vùng (đề nói `Killcam.cs`) nhưng đã sửa vì đề nêu đích danh `ReplayBuffer.Record`; báo để orchestrator biết.
- SDK Colyseus (`Library/PackageCache`, không sửa được): `Room.ParseMessage` là `async void`; nếu muốn đạt < 2 KB cần gói nhúng (embedded package) với bản vá không async/MsgPack theo kiểu.
- `Vehicles/VehicleUtils.GetOccupant`: `seatIndex.ToString()` → bảng khoá dựng sẵn (VehicleWorld đã có bản riêng `OccupantOf`).
