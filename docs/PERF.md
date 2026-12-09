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
