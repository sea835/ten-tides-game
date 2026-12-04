# Kế hoạch đồ hoạ siêu thực kiểu "bodycam" (giữ nguyên gameplay)

Mục tiêu: hình ảnh trông như video quay từ máy quay gắn người (ánh sáng, vật liệu, ống kính, màu, độ nhoè/hạt),
**không đổi bất cứ thứ gì về gameplay**. Thay cho phần "chuyển sang Bodycam CQB" trong bản review ngoài (bỏ các mục đổi lối chơi).

## 0. Nguyên tắc

1. **Không đổi gameplay**: giữ HUD (tâm ngắm, dấu trúng, bản đồ nhỏ, killfeed), TTK, tốc độ chạy/trượt/lao người, hitbox,
   vị trí camera mắt (1,62 m) và góc ba, ngắm/scope, map lớn 50v50, xe, bot. Không làm: camera ngực, free-aim deadzone, zero-HUD,
   1 viên đầu là chết, phòng CQB 60 Hz, cửa bản lề, đèn pin/bắn vỡ đèn.
2. **Hình khối va chạm giữ nguyên**: mô hình mới chỉ là phần vẽ, phải khớp kích thước các khối `BattleBox`/hitbox server
   (chỗ nấp, đường đạn, xuyên tường không đổi).
3. **Thế giới động**: có ngày đêm, thời tiết, nhà sập, tường vỡ → **không nướng sẵn ánh sáng cho map chiến trường**; dùng ánh
   sáng động + hiệu ứng màn hình (SSGI/GTAO/SSR). Nướng sẵn chỉ cho những phần không bao giờ phá được, nếu có.
4. **Mọi thứ là cờ chất lượng** trong `Profile` (`graphics.ts`) + một tuỳ chọn hình ảnh "Bodycam" (ống kính, màu, hạt) bật/tắt
   trong Cài đặt; cờ đổi đồ thị shader phải có trong dịch sẵn (`shaderPrep.ts`, `ShaderWarmup.tsx`).
5. **Ngân sách**: mức Cao ≥60 fps ở 2x trên M5 Pro (hiện 62–85 fps WebGPU) — phần nào vượt thì phải bù (TRAA cho phép vẽ thấp hơn
   rồi nâng; FSR1/TAAU có sẵn trong three). WebGL2 vẫn chạy (có thể tắt bớt hiệu ứng).
6. **Đêm vẫn nhìn được** (đã nâng sáng theo yêu cầu): tông bodycam ban đêm = phơi sáng tự động + hạt nhiễu, không tối đen.

## Pha R1 · "Ống kính máy quay" — hậu kỳ (≈1 tuần, rủi ro thấp, thấy ngay)

three 0.186 có sẵn: `ChromaticAberrationNode`, `FilmNode`, `Lut3DNode`, `SharpenNode`, `MotionBlur`, `TRAANode`, `SSGINode`, `SSRNode`.

| Việc | Chỗ | Ghi chú |
|---|---|---|
| Node `cameraLens` (TSL): méo thùng nhẹ (Brown–Conrady, k1≈0,08–0,15, tuỳ chỉnh 0–1), tán sắc rìa, tối góc, hạt cảm biến mạnh ở vùng tối, làm nét nhẹ kiểu máy quay | `postFx.ts` (sau tone map, trước SMAA) | Méo **tắt khi ngắm/soi**; tâm màn hình không méo nên tâm ngắm vẫn đúng chỗ đạn |
| Tông màu máy quay: giảm bão hoà `SATURATION` 1,28 → ~0,9, cong tông tối/sáng (shoulder mềm, đen hơi nâng), LUT 3D cân màu lạnh | `postFx.ts` | Chỉ khi bật "Bodycam"; tắt thì giữ tông hiện tại |
| Phơi sáng tự động **đo độ sáng thật** của khung hình (giảm mẫu luminance → trung bình log), đuổi theo ~0,6 s; trong nhà nhìn ra nắng thì cháy sáng, vào chỗ tối thì mờ nửa giây | `postFx.ts`, `DayCycle.tsx` | Thay mô hình đoán theo giờ của đợt trước; có kẹp sàn để đêm vẫn thấy |
| Loé sáng thật: bloom có "halation" (quầng đỏ quanh điểm cháy), loé ống kính nhẹ khi nhìn mặt trời/chớp lửa | `postFx.ts` (`LensflareNode`) | |
| Đưa súng/tay (`ViewModel`) vào **trước** bloom/phơi sáng/ống kính, trong HDR | `postFx.ts`, `ViewModel.tsx` | Hiện súng vẽ sau hậu kỳ nên "dính" lên màn hình; sau sửa: chớp lửa lem lên găng, chỗ tối nuốt súng, méo ống kính áp cả súng |
| Nhoè chuyển động theo camera (motion blur ngắn, tắt khi ngắm) | `MotionBlur` | Mức Cao; cần vận tốc |
| Chữ OSD góc màn hình (REC ●, giờ, mã máy) — **tên tự đặt**, không dùng tên/nhãn sản phẩm thật | HUD | Tuỳ chọn |
| Cài đặt: "Hình ảnh máy quay" Tắt/Nhẹ/Đầy đủ + thanh độ méo | `settings.ts`, bảng Cài đặt | |

Tiêu chí: ảnh chụp so sánh trước/sau ở 4 cảnh (ngày, đêm, trong nhà, khói); chi phí GPU ≤ 0,8 ms ở 2x.

## Pha R2 · Ánh sáng thật (1–2 tuần)

| Việc | Chỗ | Ghi chú |
|---|---|---|
| Bỏ ánh sáng "hoạt hình": `RIM` 0,22 → 0–0,05 ở chế độ Bodycam | `character/rim.ts` | Nhân vật vẫn dễ thấy nhờ phơi sáng + tương phản; kiểm khả năng nhìn ra địch |
| Trong nhà tối thật: hệ số che trời theo khối nhà (đã có `localEnv.indoor` + hộp nhà) giảm `HemisphereLight`/môi trường tới ~85% trong phòng kín, ánh sáng vào qua cửa | `DayCycle.tsx`, `Sky.tsx`, vật liệu | Không đổi gameplay: chỉ độ sáng |
| Ánh sáng dội màn hình **SSGI** (+ `TemporalReprojectNode` khử nhiễu): tường nắng hắt màu lên trần, đất đỏ hắt lên lính | `postFx.ts` | Mức Cao, đo kỹ; thay cho nướng sáng vì nhà sập được |
| Bóng tiếp xúc màn hình (`SSSNode`) cho chân, súng, khe cửa | `postFx.ts` | Bóng shadow map 2 m không bắt được chi tiết nhỏ |
| Phản chiếu **SSR** trên nền ướt, kính, vũng nước, kim loại | `postFx.ts` | Cùng pha 2 vật liệu ướt |
| Ảnh môi trường (IBL) chụp từ bầu trời thật theo giờ/thời tiết (PMREM 128², cập nhật chia nhiều khung) | `Sky.tsx` | Kim loại, kính phản đúng trời |
| Chớp lửa đầu nòng thành đèn điểm có bóng ngắn (1–2 cái gần nhất), nổ có đèn | `MuzzleLights.tsx` | Đêm: chớp lửa soi sáng phòng — hình ảnh bodycam đặc trưng |
| Khí quyển: bụi lơ lửng trong tia nắng trong nhà (god rays cục bộ), sương mặt đất buổi sáng | `GodRays.tsx`, `atmosphere.ts` | |
| TRAA (khử răng cưa theo thời gian) thay SMAA ở mức Cao — cần vận tốc cho vật lay gió/cỏ/hạt/khối gộp | `postFx.ts` | Rủi ro nhất pha này; làm sau cùng, có cờ |

## Pha R3 · Vật liệu và mô hình thật (lớn nhất — phụ thuộc nguồn đồ hoạ)

Kế hoạch chi tiết: [REALISM-R3-PLAN.md](REALISM-R3-PLAN.md) (làm pha này trước).

### R3.1 Hệ thống nạp tài nguyên (2–3 ngày)
- `gpu/assets.ts`: `GLTFLoader` + `MeshoptDecoder` + `KTX2Loader` (BasisU: UASTC cho normal/roughness, ETC1S cho màu); tải lười theo
  map, ba mức 1K/2K/4K theo `Profile`, bộ nhớ đệm trình duyệt (Cache API), thanh tải.
- Giữ toàn bộ mô hình thủ tục hiện có làm **dự phòng và LOD xa** (nạp lỗi hoặc máy yếu vẫn chơi được).
- Ngân sách tải: mục tiêu ≤150 MB cho một map ở mức Cao, ≤40 MB mức Thấp (cần chốt).

### R3.2 Vân PBR thật (1 tuần) — nguồn CC0 (Poly Haven, ambientCG), không vướng bản quyền
- Thay vân nhiễu 256px (`textures.ts`) bằng bộ PBR 2K (màu, normal, roughness, AO): đất/cỏ/cát/tuyết/bùn (trộn triplanar theo độ dốc
  + độ cao như hiện tại), bê tông, gạch, thạch cao, gỗ, tôn, đá, bao cát, vải bạt.
- Giữ các lớp shader đợt trước (mài mép, tróc sơn, vệt nước, cavity) chồng lên vân thật; giảm lặp vân bằng trộn hai tỉ lệ + nhiễu vĩ mô.

### R3.3 Mô hình (theo thứ tự lợi ích thấy được)
| # | Nhóm | Ghi chú kỹ thuật |
|---|---|---|
| 1 | **Súng góc nhất + tay đeo găng** (5–6 khẩu chủ lực) | Thấy liên tục; điểm gắn phụ kiện/đầu nòng/ống ngắm lấy từ mô hình mới (`muzzleOffset`, `railMount`, `opticHeight`); hoạt ảnh nạp đạn có thể giữ thủ tục rồi nâng dần |
| 2 | Đạo cụ nhỏ: bao cát, thùng gỗ, phuy, hàng rào, dây thép, xác xe | Khớp kích thước khối va chạm; có bản vỡ hoặc dùng mảnh vỡ thủ tục sẵn có |
| 3 | Cây và cỏ quét ảnh (thẻ lá + impostor xa) | Thay `Trees.tsx`/`Grass.tsx` phần vẽ; giữ collider thân cây |
| 4 | **Lính** (2–4 mẫu có xương: mũ, giáp, túi đạn) | Hoạt ảnh hiện là **góc khớp thủ tục** (`Character.tsx`, `gait.ts`, IK) → ánh xạ sang xương (retarget), giữ nguyên chiều cao tư thế/hitbox; lính xa vẫn dùng `FarCrowd` |
| 5 | Nhà/công trình | Bộ mảnh mô-đun (tường, cửa, cửa sổ, mái) ráp theo khối hiện có của map → không phải dựng lại map; nhà sập dùng mảnh vỡ |
| 6 | Xe tăng, jeep, trực thăng | Khớp collider hiện có |

**Nguồn mô hình — cần chốt trước khi làm R3.3**: mua bộ tài nguyên (kiểm giấy phép dùng cho game web/thương mại), đặt người làm,
hay chỉ dùng CC0. Đây là việc của người làm đồ hoạ; phần mã chỉ nối vào.

## Pha R4 · Chuyển động camera kiểu máy quay (tuỳ chọn, chỉ hình ảnh)
- Rung tay cầm rất nhẹ + lắc theo bước mạnh hơn một chút **khi không ngắm**, tắt khi ngắm/soi; có thanh chỉnh (đã có `headBob`).
- Không đổi vị trí camera, không tách hướng súng khỏi tâm ngắm.

(Âm thanh "micro ngực" — rè khi súng nổ gần, nén tụt môi trường, HRTF, vang phòng — không phải đồ hoạ; để tuỳ chọn sau nếu muốn.)

## Ngoài phạm vi đồ hoạ nhưng nên làm trước: vá lỗ hổng (2–3 ngày)
Đã đối chiếu với mã, có thật: người chơi bay được (`movement.ts` không chặn trần `y`, không kiểm xuyên tường); gốc đạn cách chân 4 m
không dò từ mắt (`BattleRoom.ts:1261`, thò nòng qua tường); hướng viên shotgun không kiểm độ toả (`:1296`); RTT tin mốc client
gửi lại (`:525`, giả tua 0,6 s); trạng thái toàn cục `ROOMS`/`ROUTE` (`streaks.ts`, `xp.ts`) lẫn điểm giữa các phòng; cache bản đồ
không giới hạn (`battle.ts:1341`, `war.ts:593`, `naval.ts:628`); độ lệch đạn bot dùng `sin(a)` cho cả hai trục (`bots.ts:1984`,
`emplacements.ts:320`); `relief.ts` gọi `data()` 4 lần; `Suppression.tsx` bật `backdropFilter` cứng; `OutsideZone` kêu 4 lần/giây.

## Thứ tự và công
| Bước | Nội dung | Công | Rủi ro |
|---|---|---|---|
| 0 | Vá lỗ hổng ở trên | 2–3 ngày | thấp |
| 1 | R1 ống kính + màu + phơi sáng thật + súng vào HDR | ~1 tuần | thấp |
| 2 | R2 ánh sáng (rim, trong nhà, SSGI, SSS, SSR, IBL, chớp lửa có đèn) | 1–2 tuần | vừa (FPS) |
| 3 | R3.1 nạp tài nguyên + R3.2 vân PBR CC0 | ~1,5 tuần | vừa (dung lượng tải) |
| 4 | R3.3 súng + tay → đạo cụ → cây → lính → nhà → xe | nhiều tuần, theo nguồn đồ hoạ | cao (retarget, khớp hitbox) |
| 5 | R2 TRAA, R4 camera | 3–5 ngày | vừa |

Mỗi bước: test + typecheck, ảnh chụp so sánh cố định (4 cảnh × WebGPU/WebGL2), đo fps và thời gian khựng khi vào trận trên Chrome thật.

## Cần chốt
1. Chế độ "Bodycam" mặc định bật hay tắt (người chơi tự bật).
2. Mức méo ống kính mặc định.
3. Nguồn mô hình (mua / đặt làm / chỉ CC0) và ngân sách dung lượng tải mỗi map.
4. Góc ba người vẫn giữ (khuyên giữ: gameplay); ống kính máy quay chỉ áp góc nhất hay cả góc ba.
