# W33: công trình đáng để chiếm

Trạng thái: 02/01/2027. Chủ dự án hỏi cơ chế để công trình có giá trị và để hai phe phải vào bên trong; đây là đề xuất, mở sau khi đóng W32.
Bảng lợi thế ở mục 2 còn chờ ý kiến chủ dự án.

## 1. Vấn đề

- Bảy cờ hiện cho lợi ích như nhau: điểm hồi sinh, đạn, và vé địch chảy máu khi giữ hơn 4 trên 7 cờ. Chỉ sân bay có thứ riêng (chỗ đỗ máy bay của phe giữ cờ).
- Chiếm cờ tính theo vòng tròn khoảng 15 m, nên đứng nấp ngoài tường vẫn chiếm được. Công trình chỉ là vật cản.

## 2. Mỗi công trình cho cả phe một lợi thế

| Nơi | Phe giữ được | Cách phe kia phá |
|---|---|---|
| Khu nghiên cứu (Stalingrad C) | Radar: 60 giây một lần, hiện địch trên bản đồ nhỏ trong 6 giây | Bắn hỏng máy phát (đã có từ W32) |
| Bến cảng (Alamein G) | Xe tăng có lại sau 25 giây, bình thường 45 | Phá tủ điện cần cẩu |
| Trường học (Điện Biên D) | Trạm quân y: hồi sinh 5 giây, bình thường 8; đứng trong nhà tự cầm máu | Phá kho thuốc |
| Sân bay (Điện Biên) | Máy bay cất cánh và nạp lại tại chỗ | Bắn nổ bồn nhiên liệu |

- Không tăng sát thương, máu hay giáp: người giỏi hơn vẫn phải thắng khi đấu tay đôi.
- Lợi thế chỉ chạy khi cờ thuộc phe đó, đã kích hoạt (mục 3) và thiết bị chưa bị phá.
- Một bảng dữ liệu chung `war.sites` (cờ, loại, vùng trong nhà, chỗ bảng điều khiển, thiết bị phá được). Máy phát của W32 chuyển vào bảng này, không giữ hai hệ thống.

## 3. Phải vào bên trong

- Ở bốn cờ trên, chỉ người đứng trong nhà hoặc trong sân (khối hộp `inside`) mới được tính chiếm. Các cờ khác giữ nguyên.
- Chiếm xong, giữ E 5 giây tại bảng điều khiển bên trong để bật lợi thế. Trúng đạn thì làm lại. Phe đang thua vé chỉ cần 3 giây.
- Phe kia lẻn vào phá thiết bị được mà chưa cần chiếm cờ. Phe giữ sửa bằng thao tác giữ E sẵn có.
- HUD: biểu tượng công trình cạnh chữ cái của cờ, ba trạng thái (chưa bật, đang chạy, bị phá); dòng nhắc "vào trong để chiếm" khi đứng sát ngoài tường.

## 4. Mục tiêu nóng

- Khoảng 3 phút một lần, một công trình đang mở được chọn, báo trước 30 giây cho cả hai phe.
- Phe giữ trọn 45 giây với ít nhất một người bên trong thì địch mất 15 vé. Hai phe cùng ở trong thì đồng hồ dừng.
- Hết 2 phút không ai giữ được thì thôi. Không chọn một nơi hai lần liền nếu còn nơi khác.

## 5. Bot

Bot phải hiểu: vào trong để chiếm, cử một người bật bảng điều khiển, một tổ đi phá khi địch đang hưởng lợi thế, dồn quân vừa phải tới mục tiêu nóng (trần khoảng 40% quân số). Bot nhận lệnh của người chơi vẫn giữ lệnh.

## 6. Chia việc

| Agent | Vùng tệp |
|---|---|
| W33-rules (server, content, protocol; agent duy nhất sửa server) | `packages/content/src/war*.ts`, `packages/protocol`, `apps/server/src/battle/{sites.ts mới, power.ts, war.ts, bots.ts}`, bảng xuất và vector |
| W33-perf (làm trước, không đụng luật chơi) | tìm và sửa chuỗi khung 50–90 ms trong `PostLateUpdate` (`NEXT-PLAN.md` E-0009); ghi tên việc đó vào bộ ghi khựng |
| W33-hud | `UI/HudView.Sites.cs`, bản đồ nhỏ, chuỗi vi/en |
| W33-props | mô hình bảng điều khiển, tủ điện, kho thuốc và trạng thái hỏng, trong `Map/{Lab,Harbour,School,Airfield}` |
| Người kiểm (không viết mã) | test, trận bot, ảnh bản build |

Thứ tự: hợp đồng dữ liệu và server trước; HUD và mô hình chạy song song khi hợp đồng đã chốt; bot và cân bằng sau cùng.

## 7. Nghiệm thu

- Ít nhất 30% số hạ gục diễn ra trong hoặc quanh các công trình đang mở (đo W32 trước để có mốc).
- Mỗi công trình đang mở đổi chủ ít nhất 2 lần mỗi trận (trung bình 80 trận).
- Phe giữ công trình lâu hơn thắng không quá 65% số trận. Vượt thì giảm lợi thế, không thêm lợi thế cho phe kia.
- Lệch giữa hai phía mỗi bản đồ dưới 7 vé (80 trận, hạt giống khác lúc chỉnh).
- Nhịp server và khung hình: không chậm hơn W32 quá 0,5 ms.
- Người vào trận muộn thấy đúng trạng thái công trình; kiểm với server thật.

## 8. Chưa làm trong đợt này

Công trình mới, bến cảng ở Normandy, trường học ở Pha Đin, nhiệm vụ nhiều bước, nâng cấp công trình bằng tiền.
