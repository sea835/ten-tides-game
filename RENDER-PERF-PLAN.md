# Kế hoạch tối ưu dựng hình (render) — Battleground 50v50

Đối chiếu bài "tối ưu render cho game FPS" (culling, draw call, LOD, ánh sáng, texture, object pooling) với code hiện tại,
có số đo thật. Mục tiêu: trận 50v50 mức **Trung bình** giữ **60 FPS** trên máy dev; máy yếu hơn được hưởng tương ứng.

## 1. Số đo hiện tại (ngày 2026-12-08)

Máy: Apple M5 Pro, Chrome 158, WebGPU (Metal 3). Trận Đại Chiến 50v50, trời nắng, mức Trung bình (dpr 1,35,
canvas 2041×1161). Bản **build production** (`vite build` + `vite preview`), đọc bảng F3, 6 mẫu cách nhau 4 s:

| Chỉ số | Giá trị |
|---|---|
| FPS | 32–45 (trần 60) |
| Khung hình | 22,5–31 ms |
| CPU mỗi khung | 20–24 ms, trong đó **dựng lệnh vẽ (renderer.render) 18,5–20,5 ms** |
| Lệnh vẽ | 2,2k–3,2k |
| Tam giác | 4,3M–4,75M |
| Shader | 303 → 305 (vẫn tăng giữa trận) |

Kết luận: **nghẽn ở CPU, cụ thể là phần gửi lệnh vẽ** (~19 ms/khung). GPU theo sát phía sau: có lúc khung chậm hơn CPU
(31 ms so với 21 ms), nên sau khi gỡ nghẽn CPU sẽ đụng trần GPU.

Tách theo loại vật thể (bản dev, cùng trận; ẩn từng nhóm rồi đo lại):

| Ẩn nhóm | Lệnh vẽ bớt | CPU bớt |
|---|---|---|
| Lính (556 mesh có xương) | ~440 | **5,7 ms** |
| Mesh instanced (376) | ~430 | 1,9 ms |
| Mesh thường (2147, phần lớn đã bị cắt sẵn) | ~340 | 1,3 ms |

Đếm vật được vẽ trong một khung (hook `_renderObjectDirect`):

- `soldier_skin`: **400 lần/khung** = 100 lính × 4 phần (đầu, thân, tay chân, trang bị), không trừ ai.
  Frustum culling vẫn chạy đúng (489/557 mesh lính thật sự nằm trong khung nhìn tới 300 m), nhưng phần lớn số lính đó
  bị đồi và cây che.
- `weapon`: 79 × **2** lượt mỗi khung. Kính ngắm red dot (`GunModel.tsx:72`, `reflex`) là vật liệu trong suốt + hai mặt,
  nên three vẽ hai lượt (mặt sau rồi mặt trước), cho cả 100 lính kể cả ở 300 m.
- Lượt bóng đổ: khoảng 320 lệnh mỗi lần vẽ bóng (30 Hz), phần lớn là `parts` (trang bị lính, xe trong BatchedMesh).
- Hậu kỳ (bloom, SMAA) chỉ chừng 15 lệnh: không đáng kể.

Lưu ý khi đọc profile: Chrome trace gán 20% CPU cho `ParticleRing.flush` (`gpuParticles.ts`), nhưng bọc hàm bấm giờ thì
chỉ **0,001 ms/lần**. Đó là thời gian chờ GPU hoặc IPC bị gán nhầm, không phải việc thật. Phải đo bằng bấm giờ trực tiếp,
đừng tin số self-time của trace với WebGPU.

## 2. Đối chiếu từng mục của bài hướng dẫn

| Mục | Trạng thái trong game | Việc cần làm |
|---|---|---|
| Frustum culling | Có, chạy đúng. 110 vật tắt `frustumCulled` (hạt, nước, trời, cỏ: có lý do). | Chỉ rà vài nhóm hạt có thể tính bounds. Ít lợi. |
| **Occlusion culling** | **Chưa có.** | **Làm (P2).** Lợi lớn nhất cho lính ở xa sau đồi, nhà. |
| Backface culling | Có, nhưng 535 vật liệu hai mặt. Vật trong suốt + hai mặt thì vẽ hai lượt. | Kính red dot của lính khác (P1). Rà các vật liệu hai mặt không phải lá. |
| Static batching | Có: công trình gộp `mergeGeometries` (`Structures.tsx`), địa hình gộp. | Giữ. |
| Dynamic batching | Không có trong three; thay bằng `BatchedMesh` cho khối lính/xe (`gpu/parts.tsx`). | Giữ. |
| GPU instancing | Có: 373 InstancedMesh (cây, cỏ, đạo cụ, hạt, vỏ đạn). | Giữ. |
| LOD | **Không dùng cho nhân vật** (quy định: lính luôn đủ mô hình ở mọi khoảng cách). Cây cỏ có tầm vẽ theo mức đồ hoạ. | Không thêm LOD nhân vật. Tối ưu chính mô hình (gộp mesh, ít lệnh vẽ). |
| Baked lighting | Không hợp: có chu kỳ ngày đêm và thời tiết. Đã có **bóng tĩnh chụp sẵn** (`StaticShadows.tsx`), chỉ vẽ lại khi cần. | Giữ. |
| Light probes | Đã có IBL lấy từ bầu trời. | Giữ. |
| Shadow cascades | Một bản đồ bóng động quanh người chơi + một bản bóng tĩnh rộng gấp rưỡi. | Không cần CSM. Bớt vật đổ bóng theo khoảng cách (P1), được phép với lính. |
| Mipmap | Có (KTX2, sinh sẵn mipmap). | Giữ. |
| Texture atlas | Một phần (mảng vân theo kế hoạch R3). | Atlas cho 4 phần của lính để gộp mesh (P2). |
| Đơn giản shader | 303 chương trình, **vẫn dịch thêm giữa trận**. | Tìm vật liệu dịch muộn, dồn biến thể (P1). |
| Object pooling | Có: vòng đệm cho đạn, vỏ đạn, vết đạn, hạt (trần cố định). | Giữ. |

Bài hướng dẫn không nhắc hai thứ riêng của WebGPU mà three 0.186 (bản đang dùng) đã hỗ trợ sẵn:
- **`BundleGroup`** (render bundle): ghi sẵn lệnh vẽ của cảnh tĩnh một lần, mỗi khung chỉ phát lại. Đúng chỗ nghẽn 19 ms.
- **Occlusion query** (`object.occlusionTest = true` + `renderer.isOccluded(object)`): GPU báo vật có bị che không, trễ một khung.

## 3. Kế hoạch

Thứ tự theo lợi ích đo được và độ rủi ro. Mỗi bước: đo trước/sau bằng công cụ P0 trên bản build production, typecheck +
`pnpm test` (Node ≥ 22.12), so ảnh cố định để chắc hình không đổi.

### P0 — Công cụ đo (làm trước, ~nửa ngày)

1. Đưa script đo vào repo (`scripts/perf/`). Script gồm:
   - mở Chrome qua CDP;
   - vào trận 50v50 với seed, bản đồ và thời tiết cố định;
   - đặt 3 góc camera cố định (nhìn ra chiến trường, giữa thị trấn, trong rừng);
   - đọc `perfStats` (FPS, CPU, thời gian vẽ, lệnh vẽ, tam giác, shader) rồi in bảng.
2. Bảng dev (F3 mở rộng, chỉ bản dev):
   - lệnh vẽ theo lượt (cảnh, bóng động, bóng tĩnh, hậu kỳ);
   - top 15 nhóm vật theo số lần vẽ (như phép đếm ở mục 1);
   - số shader dịch thêm sau khi vào trận.
3. Thời gian GPU thật bằng timestamp query (`trackTimestamp` của WebGPURenderer), để biết lúc nào chuyển sang nghẽn GPU.

Tiêu chí xong: chạy một lệnh ra bảng số, hai lần chạy liền nhau lệch không quá 10%.

### P1 — Việc nhỏ, lợi rõ (~1 ngày)

1. **Kính red dot trên súng lính khác**: vật liệu một mặt, hoặc chỉ hiện trong ~15 m (kính 2 cm, ở xa không thấy được).
   Dự kiến bớt 100–200 lệnh vẽ. Súng của mình (góc nhìn thứ nhất) giữ nguyên.
2. **Bóng đổ của lính và trang bị theo khoảng cách**: ngoài vùng bóng động thì không đổ bóng (quy định cho phép giảm
   bóng theo khoảng cách). Bớt phần lớn ~320 lệnh của lượt bóng.
3. **Shader dịch giữa trận**: ghi lại vật liệu nào dịch sau khi vào trận (303 → 305), thêm vào bước làm nóng
   (`shaderPrep.ts`) hoặc dồn về vật liệu sẵn có. Hết khựng khi lần đầu thấy hiệu ứng mới.
4. Rà 535 vật liệu hai mặt: cái nào không phải lá, cỏ, vải mỏng thì đổi về một mặt.

Mục tiêu P1: còn ≤ 2k lệnh vẽ, CPU vẽ ≤ 15 ms.

### P2 — Lính: nhẹ hơn mà vẫn đủ mô hình (~2–3 ngày)

1. **Gộp 4 phần da của mỗi lính thành 1 SkinnedMesh** (cùng bộ xương; ghép vân vào atlas ở bước dựng `soldier.sh` hoặc
   `build.ts`). Hình và số tam giác không đổi; 400 → 100 lệnh vẽ. Theo phép đo ẩn lính (5,7 ms cho ~440 lệnh), dự kiến
   bớt 3–4 ms CPU.
2. **Che khuất bằng địa hình (occlusion culling phía CPU)**:
   - Mỗi lính khác bắn 2–3 tia từ mắt camera tới đầu, ngực, chân, thử với heightfield địa hình (đã có cho vật lý)
     và các khối nhà lớn.
   - Lính bị che hết thì ẩn. Chạy 10 Hz, rải đều qua các khung.
   - Có độ trễ khi hiện lại (vừa lộ ra là hiện ngay; phải bị che liên tục 0,2 s mới ẩn) để không nhấp nháy.
   - Lính vẫn đổ bóng nếu nằm trong vùng bóng động, để không mất bóng ở mép đồi.

   Ẩn lính bị che hoàn toàn không phải LOD: người chơi không thấy họ trong cả hai trường hợp.
3. **Cập nhật xương cho lính đang bị ẩn** (bị che hoặc ngoài khung nhìn): bỏ qua hoặc giãn nhịp. Không đổi gì người
   chơi nhìn thấy. Cần bạn duyệt vì liên quan quy định "không giảm chi tiết nhân vật": mình hiểu là chỉ áp cho lính
   đang ẩn, lính đang thấy giữ đủ nhịp.

Mục tiêu P2: góc "nhìn ra chiến trường" còn ≤ 150 lần vẽ da lính, CPU vẽ ≤ 10 ms.

### P3 — Cảnh tĩnh bằng render bundle (spike 1 ngày, làm tiếp nếu đạt)

1. Thử `BundleGroup` cho cảnh tĩnh: công trình gộp, đạo cụ instanced, địa hình, cây cỏ tĩnh. Chỉ ghi lại khi nhóm đổi
   (nhà bị phá, đổi mức đồ hoạ).
2. Đo trên bản production. Đạt khi CPU vẽ giảm ≥ 25% mà hình không đổi (so ảnh), và nền WebGL 2 dự phòng vẫn vẽ đúng.
3. Rủi ro: vật trong bundle không tự frustum cull theo từng vật, và vật bị phá phải ra khỏi bundle. Nên chia bundle theo
   ô bản đồ như cách công trình đang gộp theo ô.

### P4 — Phía GPU (sau P1–P3, dựa trên số timestamp ở P0)

1. Ngân sách tam giác: hiện 4,3–4,75M. Tìm nhóm nặng nhất (lính, cây, địa hình, cỏ) bằng bảng dev P0.
2. Vẽ đè (overdraw) từ 206 vật liệu trong suốt (khói, lá, hạt), nhất là khi có khói dày.
3. Occlusion query của GPU cho các khối nhà lớn ở thị trấn, nếu P2 (che bằng địa hình) chưa đủ. Cần có độ trễ để không
   nhấp nháy.

## 4. Không làm, và lý do

- **LOD hay mô hình thấp cho nhân vật**: trái quy định đã chốt.
- **Lightmap nướng sẵn**: game có chu kỳ ngày đêm, thời tiết và nhà bị phá; bóng tĩnh chụp sẵn đã làm đúng vai trò này.
- **Dynamic batching kiểu Unity**: three không có; BatchedMesh và instancing đã thay.
- **Shadow cascades**: một vùng bóng động nhỏ + bản bóng tĩnh rộng đã đủ; thêm cascade chỉ tăng lệnh vẽ bóng.

## 5. Tiêu chí hoàn thành chung

Đo trên máy dev, mức Trung bình, 50v50, 3 góc camera cố định, bản production:

- FPS chạm trần 60 ở cả 3 góc. Khung chậm nhất (ngoài lúc vào trận) ≤ 25 ms.
- CPU vẽ ≤ 10 ms/khung, lệnh vẽ ≤ 1,5k.
- Không thêm shader nào dịch sau khi đã vào trận 10 s.
- Ảnh so sánh cố định không đổi; nhân vật vẫn đủ mô hình ở mọi khoảng cách.
