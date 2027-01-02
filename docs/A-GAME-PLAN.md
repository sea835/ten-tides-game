# Ten Tides: phê bình và kế hoạch lên mức A

Ngày 25/12/2026. Nguồn: ảnh chụp trận thật và ảnh công cụ, số đo, mã nguồn, `NEXT-PLAN.md`, `NET-REAL.md`.
Người viết **chưa cầm chuột chơi** và chưa nghe âm thanh, nên phần "cảm giác tay" và "âm thanh" phải kiểm lại bằng buổi chơi thử (mục 7).
Điểm số là đánh giá chủ quan, dùng để xếp ưu tiên.

## 1. Kết luận

**Điểm hiện tại: 5/10.** Ten Tides có hệ thống của một game lớn nhưng hình ảnh và hoạt ảnh của một bản thử nghiệm.

Trong 10 giây đầu, người chơi thấy khẩu Kar98k ghép từ khối hộp, đồng đội chạy với bàn tay xoè trong khi súng trắng lơ lửng trước ngực, và một bức tường
đen phẳng dài hết màn hình. Họ sẽ thoát trước khi kịp biết game có trực thăng, tàu chiến, phá huỷ công trình và bù trễ mạng rất tốt.

**Cách lên mức A: làm hẹp lại và làm sâu hơn.** Một bản đồ, 6 khẩu súng, một chế độ đạt chất lượng phát hành trước, rồi mới nhân rộng.
Thêm tính năng lúc này gần như không tăng điểm.

"Mức A" ở đây là một game indie/AA được đánh giá khoảng 8/10 trong phạm vi hẹp. Khối lượng nội dung cỡ Battlefield hay Call of Duty không phải mục tiêu
thực tế với đội này.

## 2. Bảng điểm

| Mảng | Điểm | Bằng chứng | Mức A cần |
|---|---|---|---|
| Hệ thống chơi | 7,5 | 4 chế độ, 8 bản đồ, xe/bay/tàu, phá huỷ, gọi chi viện, killcam | Giữ, bớt rối |
| Mạng, dò trúng | 7 | Trúng 97% ở 150 ms/2% mất gói; server chỉ 20 nhịp/giây | 30 nhịp/giây, kiểm bằng người thật |
| Âm thanh | 6? | 96 kênh, nhiều lớp, có nhạc; **chưa ai nghe** | Đã nghe và chỉnh bằng tai nghe |
| Cảm giác bắn | 6? | Có giật, kéo khoá nòng, dấu trúng; tay và súng thô | Hoạt ảnh nạp đạn, súng thật |
| Hiệu năng | 6 | 91–214 fps trên M5 Pro; khựng 1,2–1,4 s lúc vào trận; chưa đo máy yếu | 60 fps trên máy phổ thông, không khựng |
| Giao diện | 5 | Đủ thông tin nhưng hơn 10 khung cùng lúc trên màn hình | HUD gọn, theo ngữ cảnh |
| Thế giới | 4 | Tường phẳng, sân trống, cây lặp lại, trời gần như đen | Vật liệu, ánh sáng, mật độ chi tiết |
| Súng (mô hình) | 3,5 | 10/18 khẩu có mô hình; 8 khẩu ghép khối | 18/18, hoặc bỏ bớt khẩu chưa có |
| Nhân vật, hoạt ảnh | 3 | Xương 16 khớp, không có clip hoạt ảnh nào, tất cả tính bằng công thức | Xương đầy đủ, clip mocap |
| Người mới | 1 | Không có hướng dẫn | Vào trận đầu biết phải làm gì |
| Vận hành | 2 | Không ghép trận, không báo crash, không số liệu, chưa chạy thử trên Windows | Đủ để mở thử nghiệm kín |

Dấu "?" là điểm đoán, vì chưa ai chơi hoặc nghe để xác nhận.

## 3. Phê bình chi tiết

### 3.1. Lỗi làm mất người chơi ngay (nặng nhất)

1. **Đồng đội và địch trông hỏng.** Ảnh `~/tt-work/w24/shots/chars/before/sprint_34_front.png`: lính chạy với bàn tay xoè đưa ra trước, súng trắng dính trước
   ngực, chân bước như người mẫu. Đây là hình ảnh người chơi thấy nhiều nhất trong game bắn súng. W24 đang sửa súng trắng và tay trái, nhưng gốc rễ là
   xương quá ít khớp và không có hoạt ảnh thu từ người thật.
2. **8/18 khẩu súng là khối hộp:** kar98k, dp28, m249, s686, s1897, rpg7, igla, tow. Ảnh `wfp_hip_kar98k.png`: vân gỗ như ngựa vằn, và có băng đạn rời mà
   khẩu Kar98k thật không có. Người chơi mê súng sẽ chê ngay điểm này.
3. **Tay góc nhìn thứ nhất:** ống tay áo rách ở mép lưới (`wfp_hip_m416.png`), báng súng chiếm góc phải màn hình, ngón tay cứng.
4. **Khung cảnh trống.** Ảnh Alamein `shot_25s.png` và `shot_96s.png`, cách nhau 71 giây, gần như giống hệt: sân bê tông, tường đen, vài bao cát, không một bóng lính.
   Một "trận 50 đấu 50" mà người chơi đứng một mình là lỗi thiết kế nhịp độ, không chỉ lỗi đồ hoạ.

### 3.2. Bản sắc chưa rõ

5. **Vũ khí lệch thời đại.** Verdun 1916 và Điện Biên 1954 dùng chung kho súng M416, SCAR, AWM, minigun, TOW. Bản đồ kể chuyện lịch sử, khẩu súng lại kể
   chuyện khác. Người chơi mê lịch sử và người chơi thích súng hiện đại đều không được phục vụ trọn vẹn.
6. **Điểm khác biệt lớn nhất đang bị giấu.** Rất ít game bắn súng làm về Điện Biên Phủ và Pha Đin, lại còn do người Việt làm. Đây phải là gương mặt của game,
   nhưng Điện Biên đang là bản đồ chạy chậm nhất.

### 3.3. Nhịp độ và chiều sâu

7. **Tối đa 6 người thật mỗi phòng** (`MAX_PLAYERS = 6`), còn lại là bot. Vì vậy chất lượng bot chính là chất lượng game. Bot cần biết đi theo tổ,
   chiếm cờ có chủ đích, và tạo ra giao tranh ở nơi người chơi đang đứng.
8. **Quá nhiều thứ ngay từ trận đầu:** 7 cờ, vé, mua đồ bằng tiền, chi viện, lớp lính, khí tài, xe, tàu, bộ đàm. Không có ai giải thích.
9. **Đồng hồ hiện 0:00** suốt trận Chiến tranh. Nếu chế độ này không giới hạn giờ thì phải ẩn đồng hồ đi.
10. **Vòng quay skin (gacha)** xuất hiện khi trận đấu còn chưa đủ hay. Reviewer sẽ trừ điểm nặng nếu có tiền thật; nên chỉ dùng tiền trong game và công khai tỉ lệ.

### 3.4. Giao diện

11. Màn hình lúc đứng yên có hơn 10 khung: đội, la bàn, vé, cờ, đồng hồ, bản đồ, tin hạ gục, chi viện, tiền, máu, giáp, 6 ô đồ, khí tài, 3 ô súng, đạn.
    Chữ nhỏ, độ tương phản thấp ở cạnh trái.
12. Lẫn ngôn ngữ và viết tắt, ví dụ "Giữ L để nói · U bộ đàm", "[HS]".

### 3.5. Hình ảnh thế giới

13. **Bầu trời ban ngày xanh đen như chạng vạng** trong khi mặt đất sáng. Hai thứ không khớp làm cảnh trông giả.
14. **Thiếu ánh sáng gián tiếp:** mặt khuất nắng thành đen phẳng. Đây là khác biệt lớn nhất giữa "game Unity" và "game đẹp".
15. **Cây một kiểu:** thân thẳng, tán tròn như kẹo mút, lặp lại khắp đồi (`veg_foot_6m.png`).
16. **Tỉ lệ và mật độ chi tiết:** nhà là hộp trơn, đất ít đồ vật nhỏ, thiếu dấu vết chiến tranh (xác xe, thùng đạn, dây điện, hố bom có viền).

### 3.6. Kỹ thuật và vận hành

17. **Khựng 1,2–1,4 giây khi vừa vào trận,** đúng lúc người chơi đánh giá độ mượt.
18. **Chỉ đo trên M5 Pro.** Phần lớn người chơi FPS dùng Windows với card tầm trung; bản Windows chưa từng được mở trên máy thật.
19. **Lỗ hổng gian lận:** server cho di chuyển tới 36 m/s trong khi chạy nhanh nhất là 8,6 m/s. Người gian lận có thể chạy nhanh gấp 4 mà không bị chặn.
20. **Không báo crash, không số liệu.** Khi người chơi thoát sau 2 phút, hiện không có cách nào biết vì sao.

### 3.7. Điểm mạnh phải giữ

Bù trễ mạng và dò trúng; độ sâu hệ thống xe/bay/tàu; phá huỷ; bộ kiểm thử hơn 3.500 test; đủ tiếng Việt và tiếng Anh; trợ năng (mù màu, phụ đề).
Nhiều game phát hành thật không có đủ những thứ này.

## 4. Tiêu chuẩn mức A (đo được)

| Mục | Hiện tại | Mục tiêu |
|---|---|---|
| Súng có mô hình thật | 10/18 | 18/18 trong danh sách phát hành |
| Clip hoạt ảnh thật cho lính | 0 | Từ 40 clip, bàn chân không trượt quá 3 cm |
| Khựng trên 50 ms sau màn tải | 3–7 lần/phút, tệ nhất 1,4 s | 0 lần |
| Điện Biên, 99 bot, mưa, 1080p High, M5 Pro | 91 fps | 120 fps |
| Máy Windows tầm trung (cỡ GTX 1660), 1080p Medium | Chưa đo | 60 fps, 1% thấp nhất trên 45 |
| Nhịp server | 20/giây | 30/giây |
| Dò trúng ở 150 ms/2% mất gói | 97% | Giữ từ 95% |
| Thời gian từ lúc hồi sinh tới khi gặp địch | Điện Biên, 100 bot, 3 trận × 10 phút (26/12): trung vị 11,7 s, 25% chậm nhất trên 34 s, 10% trên 69 s | Trung vị dưới 25 giây, 90% dưới 45 giây |
| Cờ đang giằng co cùng lúc (trung bình) | 0,04 | Từ 1 |
| Người mới hạ được địch đầu tiên | Chưa đo | 80% trong 3 phút đầu |
| Người chơi thử muốn chơi trận thứ hai | Chưa đo | Từ 60% |
| Phiên chơi không crash | Chưa đo | Từ 99,5% |

## 5. Kế hoạch

Cỡ việc: **S** một agent một lượt; **M** một agent, sửa vài vòng; **L** cần chia nhỏ hoặc nhiều đợt.
Mỗi đợt theo quy trình hiện có: Opus 5.6 điều phối, sonnet/antigravity viết mã, haiku kiểm thử, người viết không tự kiểm.

### Giai đoạn 0. Chốt nền

Xong khi: W24 đã gộp, bạn đã chơi thử một trận và có danh sách lỗi thật.

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 0.1 | Gộp W24: lính, máu, cây, nhà, nước, công cụ đo hiệu năng | M | Cổng test xanh, ảnh trước/sau |
| 0.2 | Bạn chơi thử 2–3 trận theo mục 7, có tai nghe | — | Phiếu trả lời |
| 0.3 | Mở bản Windows trên máy thật | S | Vào trận được, có ảnh và fps |
| 0.4 | Đo khựng đầu trận, tìm đúng nguồn của khung 1,2–1,4 s | M | Tên hàm và số ms |

### Giai đoạn 1. Lát cắt hoàn chỉnh: Điện Biên

Một bản đồ, một chế độ (Chiến tranh), 6 súng, đạt chất lượng phát hành. Mọi thứ khác đứng yên.
Xong khi: quay được video 60 giây chơi thật mà không phải cắt bỏ đoạn xấu nào.

**1A. Nhân vật và hoạt ảnh (tác động lớn nhất)**

| ID | Việc | Vùng tệp | Cỡ | Nghiệm thu |
|---|---|---|---|---|
| 1A.1 | Xương Humanoid đầy đủ (khoảng 50 khớp, có ngón tay) thay bộ 16 khớp | `Character/SoldierRig.cs`, prefab lính, công cụ MPFB | L | Vặn vai, cổ tay, ngón tay không vỡ lưới |
| 1A.2 | Nhập clip mocap miễn phí (CC0 hoặc Mixamo nếu bạn đồng ý): đi, chạy, nước rút, lùi, ngang, ngồi, nằm, nhảy | thư mục hoạt ảnh mới | M | Đủ 8 hướng |
| 1A.3 | Trộn clip với hệ thống hiện có: chân theo clip, giữ IK chân; thân trên ngắm theo hướng nhìn | `Character/SoldierAnimator*.cs` | L | Trượt chân dưới 3 cm, giữ ở mọi khoảng cách |
| 1A.4 | Hai tay luôn bám súng (IK tới điểm nắm từng khẩu) | `SoldierAnimator.cs`, `WeaponMetrics.cs` | M | Ảnh 6 súng × 4 tư thế, không khẩu nào rời tay |
| 1A.5 | Clip nạp đạn, ném lựu đạn, trúng đạn; chết chuyển mượt sang ragdoll | như trên | M | Video từng hành động |
| 1A.6 | Quân phục hiện đại theo phe, nhìn 100 m phân biệt được địch và ta | vật liệu lính | M | Thử nhận diện 10 ảnh, đúng cả 10 |

Giữ luật của bạn: không LOD và không giảm hoạt ảnh lính ở bất kỳ khoảng cách nào. Vì vậy 1A.3 phải đo hiệu năng với 99 lính trước khi gộp.

**1B. Súng và tay góc nhìn thứ nhất**

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 1B.1 | Chọn 6 khẩu cho lát cắt theo quyết định Q1. **Chốt 26/12:** M416, AKM, UMP45, SKS, AWM, P92 (đều đã có mô hình thật) | S | Danh sách chốt |
| 1B.2 | Mô hình có vật liệu thật; băng đạn và khoá nòng là bộ phận tách rời | L | Ảnh cận 6 khẩu, không khẩu nào là khối hộp |
| 1B.3 | Tay mới có ngón, tay áo liền mạch, găng theo phe | M | Không thấy mép lưới ở mọi FOV 70–110 |
| 1B.4 | Hoạt ảnh rút súng, nạp nhanh, nạp hết băng, kéo khoá nòng, xem súng | L | Khớp tiếng động, lệch dưới 50 ms |
| 1B.5 | Đặt lại vị trí súng: báng không che quá 15% màn hình | S | Đo trên ảnh |
| 1B.6 | Chỉnh giật và dấu trúng sau khi bạn chơi thử | S | Bạn duyệt |

**1C. Bản đồ Điện Biên**

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 1C.1 | Ánh sáng gián tiếp (Adaptive Probe Volumes) để mặt khuất nắng không đen | L | Không vùng nào đen tuyệt đối ban ngày; dưới 1 ms GPU |
| 1C.2 | Trời, mặt trời, sương và màu đất khớp nhau theo giờ | M | Bộ ảnh 6 khung giờ |
| 1C.3 | 3–4 loài cây nhiệt đới, mỗi loài 3 dáng; tre, chuối, lau | L | Không thấy cây lặp trong một khung hình |
| 1C.4 | Dấu vết chiến tranh: hố bom có viền, dây thép gai, thùng đạn, dù trắng, xác máy bay ở sân bay Mường Thanh | M | Cứ 15 m có một điểm nhấn |
| 1C.5 | Dựng kỹ 3 địa danh: đồi A1, hầm Đờ Cát, sân bay | L | Nhận ra ngay từ ảnh |
| 1C.6 | Giảm tải GPU theo số đo của W24 perf | M | 120 fps theo mục 4 |

Điện Biên là lịch sử thật. Địa danh, quân phục và lời dẫn cần đối chiếu tài liệu, và cách thể hiện cần trang trọng.

**1D. Nhịp trận và bot**

Số đo 26/12 (`pnpm --filter @tentides/server pace`, chỉ có bot): giao tranh dồn vào bãi trống giữa Đồi A1 và Hầm Đờ Cát, gần như không ở trong cờ; mỗi cờ đổi chủ 1–4 lần trong 10 phút.
Một phần tư lượt hồi sinh đã thấy địch trong 2,2 s: cần kiểm chỗ hồi sinh có quá gần địch không. Vì vậy 1D.2 và 1D.4 phải kéo giao tranh vào cờ, không chỉ rút ngắn thời gian gặp địch.

| ID | Việc | Vùng tệp | Cỡ | Nghiệm thu |
|---|---|---|---|---|
| 1D.1 | Đo thời gian hồi sinh → gặp địch, bản đồ nhiệt nơi chết và nơi đứng yên | công cụ mô phỏng server | S | Có bảng số |
| 1D.2 | Mở dần cờ: chỉ 2–3 cờ hoạt động cùng lúc, tạo mặt trận rõ ràng | `war.ts` (server) | M | Trung vị dưới 25 giây |
| 1D.3 | Hồi sinh cạnh tổ đội hoặc cờ gần mặt trận | server, giao diện chọn điểm | M | Như trên |
| 1D.4 | Bot theo tổ 4–5: yểm trợ, vòng sườn, ném khói khi qua chỗ trống | `bots.ts`, `tactics.ts`, `botTeam.ts` | L | Người chơi thử tả được bot "đang làm gì" |
| 1D.5 | Bot có sai lầm giống người: phản ứng chậm khi bất ngờ, bắn trượt phát đầu ở xa | `botSenses.ts` | M | Người chơi thử không gọi là "aimbot" |

**1E. Âm thanh**

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 1E.1 | Bạn nghe bộ mẫu bằng tai nghe và chấm từng âm | S | Phiếu chấm |
| 1E.2 | Sửa các âm bị chấm thấp; mỗi khẩu nhận ra được khi nhắm mắt | M | Đoán đúng 5/6 khẩu |
| 1E.3 | Bước chân địch nghe rõ hướng và khoảng cách | M | Chỉ đúng hướng 8/10 lần |

### Giai đoạn 2. Người mới và giao diện

Xong khi: người chưa từng chơi tự vào trận, hạ được địch và hiểu mục tiêu mà không cần ai chỉ.

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 2.1 | HUD theo ngữ cảnh: lúc bình thường chỉ còn máu, đạn, bản đồ nhỏ, mục tiêu; phần khác hiện khi cần | L | Tối đa 5 khung khi đứng yên |
| 2.2 | Cỡ chữ và tương phản đạt chuẩn ở 1080p và 1440p | M | Tương phản từ 4,5:1 |
| 2.3 | Bài tập ngắn ở bản làng: đi, bắn, nạp, ném, chiếm cờ | L | 80% người mới hoàn thành |
| 2.4 | Gợi ý theo tình huống trong 3 trận đầu, tắt được | M | Mỗi gợi ý hiện một lần |
| 2.5 | Nút "Chơi ngay" vào thẳng trận với bot | S | Từ menu vào trận dưới 3 lần bấm |
| 2.6 | Mở khoá dần khí tài, chi viện và xe theo cấp | M | Trận đầu chỉ có súng, lựu đạn, cờ |
| 2.7 | Ẩn đồng hồ khi không giới hạn giờ; sửa chữ lẫn ngôn ngữ | S | Ảnh vi và en |
| 2.8 | Tay cầm: thử trọn một trận, hỗ trợ ngắm nhẹ | M | Chơi hết trận không cần chuột |

### Giai đoạn 3. Mượt, công bằng, vận hành

Xong khi: mở được thử nghiệm kín cho người lạ.

| ID | Việc | Cỡ | Nghiệm thu |
|---|---|---|---|
| 3.1 | Xoá khựng đầu trận: dời việc nặng ra sau màn tải | L | 0 khung trên 50 ms |
| 3.2 | Giảm rác bộ nhớ mỗi khung (đang 21 KB, phần lớn từ thư viện mạng) | M | Dưới 2 KB |
| 3.3 | Đo và chỉnh trên Windows tầm trung | L | Theo mục 4 |
| 3.4 | Server 30 nhịp/giây, đo CPU với 6 người và 99 bot | M | Nhịp không trễ quá 5 ms |
| 3.5 | Siết tốc độ di chuyển và nhịp bắn ở server, không phạt nhầm người mạng yếu | M | Chặn được 1,3 lần tốc độ; 0 lần kéo lùi ở 200 ms/3% |
| 3.6 | Báo crash và số liệu ẩn danh, có nút tắt và lời giải thích | M | Thấy crash thử trong 5 phút |
| 3.7 | Danh sách phòng, "Chơi ngay" tự chọn phòng, chọn khu vực | L | Hai máy khác mạng vào cùng trận |
| 3.8 | Máy chủ ổn định (Render đang tạm dừng; gói miễn phí ngủ sau 15 phút, không hợp để mở cho người lạ) | M | 24 giờ không ngắt |
| 3.9 | Build tự động, ký ứng dụng, số phiên bản, ghi chú cập nhật | M | Một lệnh ra hai bản |
| 3.10 | Chuỗi phụ thuộc và giấy phép tài nguyên: liệt kê nguồn từng mô hình và âm thanh | S | Không mục nào thiếu nguồn |

### Giai đoạn 4. Nhân rộng

Chỉ bắt đầu khi giai đoạn 1 đạt và người chơi thử muốn chơi trận thứ hai.

| ID | Việc | Cỡ |
|---|---|---|
| 4.1 | Pha Đin, rồi lần lượt từng bản đồ, theo đúng tiêu chuẩn của Điện Biên | L mỗi bản đồ |
| 4.2 | Các khẩu súng còn lại, mỗi đợt 3–4 khẩu | L |
| 4.3 | Xe, trực thăng, tàu: mô hình và khoang lái | L |
| 4.4 | Cân nhắc tăng số người thật từ 6 lên 12–16, đo băng thông trước | L |
| 4.5 | Tổ đội bạn bè, bảng xếp hạng, nhiệm vụ hằng tuần | L |
| 4.6 | Trailer, trang cửa hàng, ảnh chụp | M |

## 6. Quyết định đã chốt (25/12)

Chủ dự án giao toàn quyền theo hướng "thật nhất, hiện đại nhất có thể". Các mục dưới do người điều phối chọn theo hướng đó; chủ dự án có thể đổi bất kỳ mục nào.

| | Câu hỏi | Đã chọn |
|---|---|---|
| Q1 | Bản sắc | Chiến tranh hiện đại hư cấu trên địa danh cũ. Giữ kho súng hiện có, nâng mô hình, vật liệu và hoạt ảnh. Trang bị, quân phục và đạo cụ mới theo thời nay |
| Q2 | Nguồn mô hình và hoạt ảnh | CC0, Mixamo và CC-BY có ghi nguồn. Không chi tiền khi chưa được đồng ý |
| Q3 | Tính năng mới | Đứng yên tới hết W29. Từ W30 làm các tính năng trong `W30-PLAN.md` (chủ dự án đổi 01/01/2027) |
| Q4 | Nền tảng chính | Windows chính, Mac phụ. Cần một máy Windows để thử |
| Q5 | Vòng quay skin | Chỉ tiền trong game, công khai tỉ lệ, ẩn trong bản thử nghiệm đầu |

## 7. Buổi chơi thử

Chơi 2–3 trận, ít nhất một trận đeo tai nghe, quay màn hình nếu được. Sau đó trả lời ngắn:

1. Khoảnh khắc nào sướng nhất? Khoảnh khắc nào muốn thoát?
2. Lần chết nào thấy vô lý? Bị bắn từ đâu, có biết không?
3. Có lúc nào hơn 30 giây không có gì để làm không?
4. Khẩu nào bắn thích nhất, khẩu nào chán nhất, vì sao?
5. Phân biệt địch và ta có nhanh không?
6. Âm thanh nào khó chịu hoặc giả?
7. Phần nào trên màn hình không hiểu hoặc không bao giờ nhìn tới?
8. Có chơi trận nữa không?

Nên cho 3–5 người chưa từng thấy game chơi cùng câu hỏi này. Ngồi xem và không giải thích gì.

## 8. Những việc không nên làm lúc này

- Thêm bản đồ, chế độ, phương tiện hoặc loại chi viện mới. *(Ngoại lệ theo yêu cầu chủ dự án 01/01/2027: máy bay phản lực và các khu trong `W30-PLAN.md`.)*
- Tiếp tục vá hoạt ảnh bằng công thức. Mỗi lần sửa một tư thế lại hỏng tư thế khác.
- Tinh chỉnh đồ hoạ rải đều 8 bản đồ. Mỗi bản đồ nhích một chút thì không bản đồ nào đạt.
- Mở cho người lạ trước khi có báo crash và chặn gian lận cơ bản.

## 9. Rủi ro

| Rủi ro | Dấu hiệu sớm | Cách xử lý |
|---|---|---|
| 99 lính hoạt ảnh đầy đủ, không LOD, làm tụt fps | Đo ngay sau 1A.1 | Skinning trên GPU, gộp vật liệu; nếu vẫn thiếu thì hỏi bạn về số bot |
| Không tìm được mô hình súng miễn phí đủ tốt | Sau 1B.2 còn thiếu quá 2 khẩu | Giảm danh sách súng, không dùng khối hộp |
| Gốc nhịp độ là bản đồ quá rộng | 1D.2 và 1D.3 xong mà vẫn trên 25 giây | Thu nhỏ vùng chơi của bản đồ |
| Kiểm thử tự động xanh nhưng chơi vẫn dở | Có, đang xảy ra | Mỗi giai đoạn bắt buộc có người chơi thử |

## 10. Thứ tự các đợt

1. **W24** (xong 26/12): lính, máu, cây, nhà, nước, đo hiệu năng.
2. **W25** (xong 26/12): 0.4, 1A.1, 1A.2, 1B.1, 1D.1, 2.7. Chạy song song được, vùng tệp không chồng nhau.
3. **W26** (xong 26/12): 1A.3, 1B.2, 1C.1, 1D.2, 3.5, cộng tối ưu Điện Biên và chuỗi vi/en.
4. **W27** (xong 27/12): 1A.4, 1A.5, 1B.3, 1B.5, 1C.2, 1C.3, 1D.4, cộng **nước thật** (chủ dự án yêu cầu 26/12: mặt nước có khối, môi trường dưới nước, bom đạn làm văng nước) và giảm tải luồng chính CPU.
5. **W28** (xong 28/12): 1A.6, 1B.4, 1C.4, 1C.5, 1D.3, 1E.2, cộng mô hình cho các khẩu còn mượn hình và thước ngắm/kính chấm đỏ.
6. **W29** (xong 01/01/2027): 1C.6, 1D.5, 1E.3, 3.1. Còn 1B.6 và buổi chơi thử để quyết định lát cắt đạt hay chưa.
7. **W30** (xong 02/01/2027, chi tiết ở `W30-PLAN.md`): vết thương đúng chỗ trúng, mất tay chân, túi đồ và lắp phụ kiện trong trận, bản đồ nhỏ, 2.1. 2.2 mới đo tương phản ở ô món đồ (1080p).
8. **W31** (xong 02/01/2027, chi tiết ở `NEXT-PLAN.md` E-0008): máy bay phản lực trên bản đồ đất liền, sân bay quân sự, khói rẻ hơn. Lái máy bay qua mạng thật chưa kiểm.
9. **W32** (xong 02/01/2027, chi tiết ở `NEXT-PLAN.md` E-0009): bến cảng, khu nghiên cứu, trường học, đèn pin gắn súng, cắt điện.
10. **W33** (`W33-PLAN.md`): công trình đáng để chiếm: lợi thế cho cả phe, phải vào bên trong, mục tiêu nóng.
11. **W34 trở đi**: phần còn lại của giai đoạn 2 và 3, sau đó mới tới giai đoạn 4.
