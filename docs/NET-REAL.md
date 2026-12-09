# NET-REAL: game có chơi được với mạng thật không (B-NET-3)

Đo ngày 10/12/2026 trên nhánh `oc/net-real`. Gồm: bộ giả lập mạng xấu trong client Unity, test EditMode cho nội suy / dò trúng có tua lại /
nhận `move` (nguồn của `correct`) dưới mạng xấu, và kịch bản headless một bot + server local chạy 60 giây mỗi mức.

## 1. Kết luận ngắn

- **`correct`/phút = 0 ở mọi mức mạng** khi đi đúng tốc độ (chạy nước rút 8,6 m/s). Server cho phép 36 m/s × max(thời gian giữa hai gói, 100 ms),
  nên gói `move` dồn cục sau một quãng nghẽn vẫn chỉ dùng ≤ 20% hạn mức. `correct` trong trận thật đến từ server tự đặt chỗ (xuất phát, hồi sinh), không phải từ mạng xấu.
- **Dò trúng là chỗ mạng xấu làm đau.** Nguyên nhân gốc là mất gói trên TCP (xem §5), không phải độ trễ thuần: ở 50 ms (không mất gói) vẫn 100%.
  Trước SERVER-LAG (6 hạt giống × 60 s): 100% ở 0 và 50 ms, 91% ở 100 ms/1%, **79,7% ở 150 ms/2%, 63,9% ở 200 ms/3%**, 32,6% ở 200 ms/5%.
- **Sau SERVER-LAG (cùng cách đo): 98,4% ở 100 ms/1%, 97,0% ở 150 ms/2%, 95,5% ở 200 ms/3%, 90,7% ở 200 ms/5%** (đạt mục tiêu ≥ 95% / ≥ 85%), tua lại tối đa không tăng
  (≤ 519 ms, trần vẫn 600 ms). Ba chỗ sửa (§5): ước lượng rtt bền ở server, dung sai theo vận tốc người bị bắn, PatchClock của Unity bám giờ thật nhanh hơn
  (cộng nhịp bắn có xô để các phát bắn dồn cục sau nghẽn không bị bỏ).
- Nội suy người khác lệch trung bình 0,06 m (0 ms) → 0,10 m (150 ms) → 0,16 m (200 ms) sau sửa (trước: 0,07 → 0,37 → 0,58 m); khung phải ngoại suy tăng (§4) vì đồng hồ không còn chạy trước giờ thật.
- Mô hình EditMode (§4) và bot thật (§3) cho cùng xu hướng và số gần nhau (bảng cuối §4), nên test EditMode đủ tin để canh hồi quy.

## 2. Bộ giả lập mạng trong client

Mã ở `Assets/Scripts/Net/Sim/`:

| Tệp | Việc |
|---|---|
| `NetSimProfile.cs` | Một mức mạng: RTT, jitter ±, mất gói %. Preset `off, p50, p100, p150, p200, p200l5`; đọc `150/20/2` |
| `NetLinkSim.cs` | Một hướng đường truyền: trễ một chiều = RTT/2 + jitter đều; mất gói; hàng đợi giao theo giờ tới. Thuần C#, hạt giống cố định |
| `NetSimTransport.cs` | Bọc `Colyseus.Connection.Dispatch` (mọi gói tới) và `Connection.Transmit` (mọi gói đi) ở mức byte |
| `NetSimSettings.cs` | Cờ `-netsim`, `-netsim-seed`, biến môi trường `TT_NETSIM`, phím F10 |
| `NetClient.NetSim.cs` | Phần `partial` của NetClient: gắn vào phòng, bơm mỗi khung hình, nhãn debug |

Vì bọc ở mức byte, trễ/jitter/mất gói áp lên **mọi** tin (bản vá trạng thái, `correct`, `rtt`, `shot`, `hit`, tin bắn của WeaponController, ping của Colyseus)
mà không phải sửa từng chỗ nhận/gửi. `Connection.Dispatch/Transmit` là chỗ SDK Colyseus dành sẵn cho việc này.

Cách bật:

- Dòng lệnh: `-netsim p150` hoặc `-netsim 150/15/2` (RTT ms / jitter ms / mất %), `-netsim-seed 123`. Hoặc `TT_NETSIM=p150`.
- Lúc chạy: **F10** chuyển mức kế tiếp (Shift+F10 lùi): off → p50 → p100 → p150 → p200 → p200l5. Khi bật, góc trên trái hiện một dòng `NETSIM …` (chỉ tiếng Anh/ký hiệu, nhãn debug, không qua Localization).
- **Không ảnh hưởng bản phát hành**: toàn bộ chỉ biên dịch khi `UNITY_EDITOR || DEVELOPMENT_BUILD || TT_NETSIM`. Bản phát hành: `NetSimSettings.Available = false` (hằng), `NetSimAttach/NetSimPump` là hai hàm rỗng, cờ dòng lệnh bị bỏ qua.

Quy ước và giả định của mô hình (đã khoá bằng test):

- **RTT** là đi + về (đúng số netgraph F3 hiển thị); mỗi hướng RTT/2. **Jitter** và **mất gói** tính mỗi hướng.
- WebSocket là TCP nên mất gói = gói được gửi lại sau RTO = max(200 ms, RTT) (gấp đôi nếu mất tiếp, tối đa 4 lần) và **mọi gói sau bị giữ lại** (nghẽn đầu hàng), rồi tới dồn cục.
  Không bao giờ mất tin thật (nếu mất thì trạng thái delta của Colyseus hỏng). Chế độ `Datagram` (mất hẳn, đảo thứ tự) chỉ dùng trong test để thử độ bền của `Track`.
- Một gói = một tin Colyseus (thực tế TCP có thể gộp nhiều tin vào một đoạn): mô hình hơi bi quan về số lần nghẽn, đúng bậc độ lớn.

### Dòng gọi hook thêm vào `Net/NetClient.cs` (3 dòng, không logic)

1. `public class NetClient` → `public partial class NetClient` (để tách phần giả lập sang tệp riêng).
2. Đầu `Update()`: `NetSimPump();`
3. Trong `AttachRoom`, sau `_room = room;`: `NetSimAttach(room);`

## 3. Kịch bản headless (bot + server local, 60 s)

`scripts/unity/netsim/` (cần Node 24):

```bash
zsh scripts/unity/netsim/run.sh <thư-mục-ra> 60              # 6 mức, tuần tự, ~8 phút, in bảng (1 hạt giống: dao động ±8 điểm %)
zsh scripts/unity/netsim/multi.sh <thư-mục-ra> p150 60 1 2 3 4 5 6   # một mức × nhiều hạt giống (3 tiến trình song song), in số gộp
EXTRA="--clock legacy" zsh scripts/unity/netsim/multi.sh ...        # đồng hồ gói của bản web cũ (so trước/sau)
npx tsx scripts/unity/netsim/agg.ts --md <thư-mục-ra> off p50 p100 p150 p200 p200l5   # bảng gộp Markdown
npx tsx scripts/unity/netsim/clockSim.ts --profile p150 --seeds 30   # mô phỏng thuần (không server), chọn tham số PatchClock / rtt trong vài giây
npx tsx scripts/unity/netsim/clockVector.ts                    # sinh vector khoá PatchClock nhanh C# ↔ TS
cd apps/server && npx tsx ../../scripts/unity/netsim/headless.ts --profile p150 --secs 60 --json p150.json   # một mức
npx tsx scripts/unity/netsim/vector.ts                         # sinh lại vector đối chiếu C#
```

Thiết kế:

- Server là `BattleRoom` thật qua WebSocket thật, chạy trong cùng tiến trình (mã server hiện hành, kể cả phần sửa ở §5). Một trận solo không máy, phòng ở pha "battle".
- Bot (SDK Colyseus Node) bắt chước NetClient: `move` 15 Hz chạy vòng tròn 8,6 m/s, dội `rtt`, xử lý `correct` bằng cách đặt thẳng về chỗ server, nội suy người kia bằng
  `Track` của client web và `PatchClock` của Unity (`patchClock.ts`; `--clock legacy` = bản web cũ; cả hai đã khớp vector với bản C#), và bắn mỗi 0,25 s vào chỗ **nhìn thấy** (đã nội suy), luôn khai "trúng thân".
- Đối thủ là người chơi "dummy" chạy vòng tròn 5,6 m/s ở độ cao 260 m (không tường chắn đạn), do harness cập nhật ngay trước mỗi tick nên vị trí thật mọi lúc biết chính xác.
- Bộ giả lập cùng thuật toán với Unity (`linkSim.ts` ↔ `NetLinkSim.cs`, khớp từng bit qua `netsimVector.json`), bọc `connection.events.onmessage` và `connection.send` của SDK.
- Số liệu: `correct` nhận được (sau 5 s khởi động), độ lệch vị trí mình (chỗ bot đứng − chỗ server giữ, lấy trực tiếp từ phòng server), sai số nội suy so với vị trí thật,
  số phát bắn → server nhận → qua kiểm tra → trừ máu (đếm bằng bọc `fire`, `shootRays`, `damage`).

### 3.1 Kết quả trước / sau SERVER-LAG (60 s mỗi lần, 6 hạt giống mỗi mức lỗi, 3 hạt giống ở off/p50)

Một hạt giống 60 s dao động ±8 điểm % (CPU máy, thứ tự gói), nên so sánh dùng số gộp nhiều hạt giống (`multi.sh`). Cả hai bảng đo cùng ngày, cùng máy,
chạy bằng `multi.sh` (3 tiến trình song song): **trước** = server cũ (`git show HEAD:apps/server/src/battle/{lagComp,BattleRoom}.ts`) + `--clock legacy`;
**sau** = mã hiện tại + đồng hồ Unity mới.

Trước:

| mức (RTT/jitter/mất) | hạt giống | bắn được nhận | từng hạt | server từ chối: bỏ trước dò / tua lại | tua lại TB / p95 / max (ms) | nội suy TB / p95 (m) | `correct`/phút |
|---|---|---|---|---|---|---|---|
| off (0/0/0%) | 3 | 695/695 (**100.0%**) | 100.0% 100.0% 100.0% | 0 / 0 | 128 / 131 / 132 | 0.068 / 0.103 | 0.0 |
| p50 (50/5/0%) | 3 | 694/694 (**100.0%**) | 100.0% 100.0% 100.0% | 0 / 0 | 166 / 169 / 171 | 0.045 / 0.060 | 0.0 |
| p100 (100/10/1%) | 6 | 1265/1390 (**91.0%**) | 94.4% 95.7% 83.2% 90.9% 92.2% 89.7% | 17 / 108 | 225 / 259 / 298 | 0.197 / 0.561 | 0.0 |
| p150 (150/15/2%) | 6 | 1105/1387 (**79.7%**) | 81.0% 81.8% 77.1% 78.4% 75.8% 84.0% | 31 / 251 | 293 / 342 / 502 | 0.371 / 0.840 | 0.0 |
| p200 (200/30/3%) | 6 | 887/1388 (**63.9%**) | 53.4% 64.7% 70.9% 59.5% 69.3% 65.8% | 44 / 457 | 366 / 436 / 597 | 0.582 / 1.067 | 0.0 |
| p200l5 (200/50/5%) | 6 | 453/1388 (**32.6%**) | 40.5% 32.0% 28.6% 26.8% 28.4% 39.4% | 81 / 854 | 385 / 489 / 600 | 0.984 / 1.419 | 0.0 |

Sau:

| mức (RTT/jitter/mất) | hạt giống | bắn được nhận | từng hạt | server từ chối: bỏ trước dò / tua lại | tua lại TB / p95 / max (ms) | nội suy TB / p95 (m) | `correct`/phút |
|---|---|---|---|---|---|---|---|
| off (0/0/0%) | 3 | 693/693 (**100.0%**) | 100.0% 100.0% 100.0% | 0 / 0 | 130 / 133 / 133 | 0.057 / 0.092 | 0.0 |
| p50 (50/5/0%) | 3 | 695/695 (**100.0%**) | 100.0% 100.0% 100.0% | 0 / 0 | 166 / 168 / 170 | 0.032 / 0.048 | 0.0 |
| p100 (100/10/1%) | 6 | 1365/1387 (**98.4%**) | 97.8% 99.6% 99.1% 96.5% 99.6% 97.8% | 0 / 22 | 219 / 227 / 233 | 0.058 / 0.173 | 0.0 |
| p150 (150/15/2%) | 6 | 1348/1390 (**97.0%**) | 98.3% 97.4% 97.8% 94.8% 96.6% 97.0% | 0 / 42 | 270 / 281 / 293 | 0.101 / 0.387 | 0.0 |
| p200 (200/30/3%) | 6 | 1326/1388 (**95.5%**) | 95.2% 93.1% 96.1% 96.6% 95.7% 96.5% | 0 / 62 | 332 / 368 / 443 | 0.155 / 0.514 | 0.0 |
| p200l5 (200/50/5%) | 6 | 1261/1391 (**90.7%**) | 90.1% 88.7% 92.2% 93.5% 87.9% 91.4% | 9 / 121 | 361 / 444 / 519 | 0.321 / 0.827 | 0.0 |

Phép đo một hạt giống ban đầu (trước khi sửa, cùng kịch bản) cho p150 82,8% và 74,0% ở hai lần chạy liền nhau: đó là độ rộng nhiễu của một hạt giống.
Các cột khác (lệch vị trí mình, `correct`) không đổi theo bản sửa: `correct`/phút vẫn 0 ở mọi mức, lệch vị trí mình ≈ 0,50 / 0,65 / 0,91 / 1,16 / 1,46 / 1,65 m TB (xem §4).

Đọc bảng:

- "Lệch vị trí mình" ở mức off (0,50 m) là nền của chính harness: gói `move` 15 Hz + khung 60 Hz + một nhịp event loop; phần tăng thêm là giá của mạng.
- "rtt server" ở mức off là 29 ms vì bot dội `rtt` ở nhịp khung hình 60 Hz và đồng hồ Node, không phải trễ mạng.
- "bỏ trước dò" là phát bắn tới server nhưng không vào được bước dò trúng: trước sửa bị loại vì tới dồn cục sau nghẽn (nhịp bắn tối thiểu 0,8 × 60000/rpm = 69 ms với M416);
  sau sửa nhịp bắn có xô 0,15 s (§5) nên cột này về 0 (còn 9 ở 200 ms/5%). Gốc tia cách chỗ server biết > 4 m không xảy ra ở mức nào.
- "tua lại" là `min(0,6, rtt bền + 0,1)` thật sự dùng cho từng phát (đo ở server): trần 600 ms giữ nguyên, thực tế dùng ít hơn (p200l5: max 600 → 519 ms).
- Dữ liệu thô (JSON từng mức, log) do `run.sh` ghi vào thư mục ra bạn chọn, không vào repo.

## 4. Test EditMode (`Tests/EditMode/Net/Sim/`)

| Tệp | Kiểm |
|---|---|
| `NetLinkSimTests.cs` | RNG và giờ tới khớp bản TS (36 ca × 300 gói, tolerance 1e-9); trễ/jitter/mất gói/đảo thứ tự đúng mô hình; đọc cờ dòng lệnh; cờ lỗi không làm hỏng |
| `NetSimTransportTests.cs` | Bọc `Connection` thật của SDK (không socket): trễ cả hai hướng, giữ thứ tự khi nghẽn, sao chép dữ liệu, đóng kết nối đứng sau tin còn bay, chuyển về Off xả hàng đợi, gỡ ra trả hàm gốc, nối phòng mới bỏ gói cũ |
| `NetSimScenario.cs` | Mô hình hai đầu chạy **mã sản xuất**: `PatchClock/Track`, `NetInterp.RenderTime`, `HitBody.CheckBodyPoint`, `PlausibleMove`; phần server nhân bản `lagComp.ts`/`BattleRoom.ts` (rtt trung vị 9 mẫu, tua lại `min(0,6, rtt + LAG_INTERP)`, dung sai `LAG_SLACK` + vận tốc × 0,1 s, nhịp bắn có xô). `LegacyServer`/`LegacyClock` bật lại hành vi cũ để so trước/sau |
| `NetSimNetworkTests.cs` | Nội suy, dò trúng, `move`, vị trí mình dưới 6 mức mạng × 5 hạt giống × 60 s mô phỏng. `LAG_INTERP` đọc từ `netLag.json`. SERVER-LAG: đạt mục tiêu (≥ 95% ở p150, ≥ 85% ở p200), server+đồng hồ cũ tái hiện số cũ, mỗi bản sửa tự giúp được, tua lại tối đa không vượt 0,6 s và không lớn hơn server cũ |
| `../NetClockFastTests.cs` | `PatchClock` chế độ nhanh khớp bản TS trên 3 chuỗi gói (vector `netClockVector.json`: ca viết tay, p150, p200l5), mặc định vẫn đúng bản web, hệ số 0,5 chỉ khi gói tới sớm, sau đợt dồn cục về sát giờ thật |

Ngưỡng trong test là **ngưỡng chặn hồi quy lấy từ số đo, có biên**, không phải yêu cầu thiết kế. Các điều test khẳng định:

- Hằng khoá: lệch `LAG_INTERP` của server 50 ms làm lệch dò trúng tăng ≥ 0,2 m; lệch 200 ms thì bắn được nhận < 20% (lý do `NetInterp.INTERP_DELAY` bị khoá bằng `netLag`).
- Tỉ lệ bắn được nhận không tăng khi mạng xấu hơn (số đo sau sửa 100 / 100 / 99,1 / 97,4 / 95,2 / 89,0%); `move` hợp lệ không bao giờ bị từ chối, dư địa < 50% hạn mức; đi 60 m/s (vượt 36 m/s) thì bị từ chối gần hết, tức mô hình thấy được `correct`.
- `Track` chịu được gói mất hẳn (Datagram, 5%): không NaN, sai số tối đa < 1,5 m.

### Số của mô hình (TB 5 hạt giống) so với bot thật (6 hạt giống, §3.1)

| mức | bắn được nhận: mô hình trước → sau | bot thật trước → sau | nội suy TB (m): mô hình sau | bot thật sau | lệch vị trí mình TB (m): mô hình | bot thật |
|---|---|---|---|---|---|---|
| off | 100% → 100% | 100% → 100% | 0,012 | 0,057 | 0,22 | 0,50 |
| p50 | 100% → 100% | 100% → 100% | 0,047 | 0,032 | 0,50 | 0,65 |
| p100 | 91,2% → 99,1% | 91,0% → 98,4% | 0,047 | 0,058 | 0,76 | 0,91 |
| p150 | 78,5% → 97,4% | 79,7% → 97,0% | 0,092 | 0,101 | 1,02 | 1,15 |
| p200 | 63,6% → 95,2% | 63,9% → 95,5% | 0,139 | 0,155 | 1,32 | 1,46 |
| p200l5 | 30,7% → 89,0% | 32,6% → 90,7% | 0,297 | 0,321 | 1,49 | 1,65 |

Mô hình (trước: số của lượt NET-REAL) và bot thật cho cùng số trong vài điểm %; mô hình không có nền 0,2–0,3 m của harness ở cột vị trí mình.
"Khung ngoại suy" của mô hình tăng sau sửa (p150 4% → 6%, p200l5 5% → 12%) vì đồng hồ gói không còn chạy trước giờ thật: trong lúc nghẽn hết gói thật thì băng cạn và đi tiếp
theo vận tốc cuối tối đa 0,12 s (`Track.Extrapolate`), thay vì dùng giờ nhãn đi trước để vẽ vị trí chưa tới. Sai số nội suy TB / p95 giảm mạnh (p200l5 0,91 → 0,30 m).

## 5. Vì sao dò trúng tụt khi mất gói, và cách đã sửa (SERVER-LAG)

Cách đọc bài toán ban đầu (§ cũ): server tua lại `rtt + 0,1 s` với `rtt` là trung bình trượt, một lần nghẽn (RTO ≥ 200 ms) nâng mẫu lên 300–700 ms và để lại dư âm 3–5 s,
nên tua lùi quá xa. **Đo lại cho thấy đó không phải nguyên nhân chính.** Chẩn đoán từng phát bắn (tua lại đã dùng so với tua lại lý tưởng, tức thời điểm cho điểm khai trúng khớp nhất với
vị trí thật): ở 150 ms/2%, tua lại *thiếu* trung vị 55 ms (p75: 90 ms), không phải thừa. Hai nguồn gây thiếu:

1. **Đồng hồ gói của client chạy trước giờ thật sau mỗi đợt gói dồn cục.** Mỗi gói dồn bị đẩy thêm một nhịp 50 ms và chỉ được kéo về 10% mỗi gói, nên hình người khác được vẽ
   ở giờ nhãn sai (tuổi hình lúc bắn: trung vị 225 ms, p95 321 ms, so với 183 ms khi không mất gói). Đây là nguồn lớn nhất.
2. **Phát bắn bị nghẽn ở chiều đi** (cùng hàng đợi TCP với `move`) tới muộn hơn rtt đo được 200 ms trở lên: người chạy 5,6 m/s lệch 1,1 m, vượt dung sai 0,5 m. Không có giờ gửi trong tin `fire`
   (không đổi giao thức), nên server không biết từng phát muộn bao nhiêu.

Ngoài ra các phát bắn tới dồn cục sau nghẽn bị bỏ vì nhịp bắn tối thiểu (2–3% số phát ở 150–200 ms).

Đã sửa:

| Sửa | Ở đâu | Việc |
|---|---|---|
| rtt bền | `lagComp.ts` `noteRtt/rttOf` | Trung vị (dưới) của 9 mẫu gần nhất, mỗi mẫu chặn ở 0,5 s (`LAG_RTT_SAMPLES`, `LAG_RTT_CAP`); thay trung bình trượt 0,7/0,3. Một mẫu nghẽn không còn mang theo 3–5 s. Tua lại tối đa vẫn `LAG_MAX_REWIND` = 0,6 s (0,5 + `LAG_INTERP` 0,1 = 0,6) |
| dung sai theo vận tốc | `lagComp.ts` `slackAt`, dùng ở `BattleRoom.fire` | `LAG_SLACK` 0,5 m + vận tốc ngang của người bị bắn × 0,1 s, nới tối đa 0,8 m. Người đứng yên vẫn 0,5 m; người đi bộ 5,6 m/s: 1,06 m; nước rút 8,6 m/s: 1,3 m; tất cả vẫn chặt hơn dung sai 1,6 m của lúc không có lịch sử |
| nhịp bắn có xô | `BattleRoom.fire`, `lagComp.ts` `LAG_FIRE_BURST` | Phát tới sớm hơn nhịp tối đa 0,15 s được nhận, nợ ghi lại (GCRA), nên tốc độ trung bình không vượt rpm; thêm tối đa 2 phát bắn dồn sau một quãng nghẽn |
| đồng hồ gói | `Net/NetInterp.cs` `PatchClock(true)`, `NetClient` | Gói tới SỚM hơn dự đoán (đồng hồ đang chạy trước): kéo 50% thay vì 10%; gói muộn vẫn 10%. Chỉ NetClient dùng chế độ này; `new PatchClock()` vẫn đúng bản web (vector `netInterp.json`) |

Phần đóng góp (mô phỏng thuần `clockSim.ts`, 30 hạt giống × 60 s, rtt trung vị trong mọi dòng; "dung sai cố định" = 0,5 m như cũ):

| mức | đồng hồ cũ, dung sai cố định | đồng hồ nhanh, dung sai cố định | đồng hồ cũ, dung sai theo vận tốc | cả hai |
|---|---|---|---|---|
| p100 | 91,9% | 96,1% | 98,0% | 98,8% |
| p150 | 77,8% | 92,8% | 95,4% | 97,8% |
| p200 | 56,8% | 87,0% | 89,4% | 96,0% |
| p200l5 | 33,3% | 73,0% | 77,7% | 91,8% |

Rtt trung vị một mình không cải thiện (cột đầu ≈ số cũ 79,7% / 63,9% / 32,6%): đồng hồ client và dung sai theo vận tốc là hai đòn bẩy chính, và cần cả hai để qua 95% ở p150.
Trung vị vẫn có ích ở chỗ chặn đuôi: tua lại p95 ở p200l5 giảm 489 → 444 ms, max 600 → 519 ms, không còn kéo lùi quá xa trong vài giây sau mỗi lần nghẽn (test vitest `lagComp.test.ts`).

Giới hạn còn lại (bot thật, 6 hạt giống): phát bắn tới muộn do nghẽn chiều đi *vượt* 0,1 s × vận tốc vẫn bị từ chối (3% ở 150 ms, 4,5% ở 200 ms, 9% ở 200 ms/5%). Muốn bắt nốt cần giờ gửi
trong tin `fire` (đổi giao thức) hoặc server tự ước lượng độ muộn của gói từ nhịp `move` 15 Hz; chưa làm.

Cân nhắc gian lận: dung sai nới chỉ áp cho người bị bắn đang chạy, tối đa +0,8 m, vẫn dưới 1,6 m; trần tua lại không đổi. Nhịp bắn có xô cho thêm tối đa ~2 phát một lần sau quãng nghỉ.

## 6. Chưa làm được / cần kiểm trong trận thật

SERVER-LAG:

- Đồng hồ nhanh mới chỉ dùng ở `NetClient` (người chơi). `AirWorld` và `VehicleWorld` (ngoài vùng việc này) vẫn `new PatchClock()` bản web; đổi sang `new PatchClock(true)` là một chữ, nhưng cần kiểm xe/máy bay không giật.
- Bản web (`apps/client`, chỉ đọc) giữ `PatchClock` cũ: nó hưởng bản sửa server (rtt bền, dung sai, nhịp bắn) nhưng không hưởng đồng hồ nhanh.
- `Core/Fire/ServerHits.cs` (`LagSlack` = 0,5 cố định) là bản C# của logic dò trúng ở server; chưa có `slackAt` ở đó (ngoài vùng). Nếu Core chạy phòng cục bộ cho người chơi thật thì nên nối thêm.
- Chưa thử qua mạng thật hay Network Link Conditioner; mọi số ở trên là mô phỏng TCP (§2). Cần kiểm trong trận: bắn người chạy ngang ở 150–200 ms (`-netsim p150`, F10) ra hitmarker đều; người khác không giật khi tắt/bật nghẽn.
- Chưa có phép đo "bắn xuyên thời gian": trần tua lại 0,6 s không đổi và có test vitest cùng test EditMode giữ, nhưng chưa thử bằng khách khai trễ giả.

NET-REAL (còn nguyên):

- Chưa chạy Play mode: bọc `Connection.Dispatch/Transmit` mới được kiểm trên đối tượng `Connection` của SDK không có socket. Cần kiểm với WebSocket thật:
  build Development hoặc Editor, chạy `-netsim p150` hoặc bấm F10; xem nhãn `NETSIM`, ping F3 ≈ RTT đã chọn, người khác không giật bất thường ở 100 ms, bắn trúng vẫn ra hitmarker, rời phòng và nối lại phòng vẫn ổn (đã gỡ/bọc lại kết nối mới).
  Cần xác nhận luồng gọi `Dispatch` của SDK (nếu không phải luồng chính thì bộ đệm đã có khoá, nhưng chưa thử).
- Killcam và hitmarker "được xác nhận" thật trong trận chưa đo; bot headless dùng tin `hit`/`damage` của server thay cho hitmarker.
- Bot headless chạy trong cùng tiến trình với server, trên máy đang có nhiều tiến trình khác: số liệu thời gian (nền 0,50 m, rtt 29 ms ở mức off) có nhiễu CPU. Chạy lại khi máy rảnh nếu cần số sạch.
- Một hạt giống mỗi mức ở bot thật. Nếu cần khoảng tin cậy, chạy `run.sh` nhiều lần với `--seed` khác.
- Không đo trên Network Link Conditioner của macOS; mô hình mất gói kiểu TCP là giả định ở §2, mô phỏng đúng bậc độ lớn chứ không thay được phép đo qua mạng thật.

## 7. Giờ bắn trong tin `fire` và đồng hồ xe / máy bay (NET-FIRE)

Phần "giới hạn còn lại" của §5 (phát bắn nghẽn chiều đi tới muộn hơn `0,1 s × vận tốc`) được bắt bằng một trường tuỳ chọn trong tin `fire`.

### 7.1 Giao thức và luật server

- `FireMessage.t` (packages/protocol, `finite.optional()`): giờ server (giây, đồng hồ `Date.now()/1000` của server) mà client ước lượng lúc bóp cò. NaN, vô cực, chuỗi bị `zod` loại cả gói. Bản web không gửi trường này, server chạy như cũ.
  Mã Unity (`Messages.g.cs`, `Validate.g.cs`) sinh lại bằng `pnpm messages:unity`; vector `CoreTests~/Vectors/protocol.json` sinh lại bằng `npx tsx scripts/unity/vectors/protocol.ts`.
- Server (`lagComp.ts` `rewindTime`, `BattleRoom.fire → shootRays`): có `t` thì tua lại tới `t − LAG_INTERP`, rồi kẹp:
  1. không lệch khỏi cách cũ (`giờ nhận − rtt − LAG_INTERP`) quá `rtt + LAG_FIRE_T_TOLERANCE` (0,2 s) về cả hai phía;
  2. không cũ hơn `giờ nhận − LAG_MAX_REWIND` (0,6 s);
  3. không mới hơn giờ nhận.
  `t` giả quá xa chỉ bị kéo về mép cửa sổ (phát bắn vẫn xử lý, chỉ không hơn gì mép đó). Dung sai theo vận tốc (`slackAt`, §5) không đổi.
- Client Unity: `Net/ServerClock.cs` lấy MIN của `giờ máy lúc nhận gói rtt − giờ gửi trong gói` trên 8 gói rtt gần nhất (server gửi mỗi giây); gói nghẽn chỉ làm số này lớn lên nên bị MIN gạt đi.
  `t = giờ máy lúc bắn − MIN`. Không phụ thuộc độ lệch đồng hồ máy–server (mô phỏng dùng lệch 1234,5 s). Chưa có gói rtt nào thì không gửi `t`. Gắn vào tin ở `Weapons/WeaponController.FireTime.cs` (`StampFireTime`).

### 7.2 Số đo

Mô phỏng thuần `scripts/unity/netsim/clockSim.ts` (30 hạt giống × 60 s, cùng mô hình mạng §5; hai dòng mới `fast+t`, `legacy+t`; cột "trước" là đúng số §5):

| mức | trước: đồng hồ nhanh, không `t` | sau: đồng hồ nhanh + `t` | tua lại p95 / max sau |
|---|---|---|---|
| p100 | 98,8% | 99,8% | 226 / 533 ms |
| p150 | 97,8% | 99,6% | 371 / 600 ms |
| p200 | 96,0% | 98,6% | 478 / 600 ms |
| p200l5 | 91,8% | 95,4% | 507 / 600 ms |

Tua lại max chạm trần 0,6 s (`LAG_MAX_REWIND`): kẹp hoạt động, không dò xa hơn trần cũ. Đồng hồ bản web + `t` (`legacy+t`) KHÔNG tốt hơn (p200l5 70,6% so với 77,7% không `t`) vì hình người khác vẽ ở giờ nhãn sai
nên `t` thật cũng chỉ về giờ sai; `t` chỉ có ích cùng `PatchClock(true)`, dùng ở `NetClient`, `VehicleWorld`, `AirWorld`. Bản web không gửi `t` nên không bị ảnh hưởng.

Test vitest (`lagComp.test.ts`, giờ ảo bằng `vi.useFakeTimers`, người bị bắn chạy 9 m/s dọc tia):

- Gói trễ chiều đi thêm 0,15 / 0,2 / 0,25 s: cách cũ bỏ cả ba (máu 100); có `t` thật thì trúng cả ba. Không trễ: có/không `t` đều trúng.
- Thiếu `t`, NaN, Infinity: kết quả y hệt trước. `t` giả (quá khứ xa, `-1e12`, tương lai, 1e300): bị kẹp, không bắn được vào chỗ người ta đứng 0,5–0,7 s trước, không trúng điểm mà cách cũ cũng bỏ; quét 8 giá trị `t` giả với điểm xa cửa sổ, không giá trị nào cứu được phát bắn.
- Người mới vào (chưa có lịch sử): `t` không đổi gì, vẫn dò chỗ hiện tại, dung sai 1,6 m.

### 7.3 Core, đồng hồ xe / máy bay, test chập chờn

- `Core/Fire/ServerHits.cs`: thêm `SlackAt(speed) = 0,5 + min(0,8, speed × 0,1)` (khớp `slackAt`; tối đa 1,3 m, "0,8 m" là phần nới thêm) và tham số tuỳ chọn `speedOf` của `Resolve`. Không truyền `speedOf` thì vẫn `LagSlack` 0,5 như trước (bên gọi hiện chỉ có CoreTests; client chưa gọi `Resolve` khi chạy). Vector `netSlack.json` sinh từ `LagComp.slackAt` thật (`scripts/unity/vectors/netSlack.ts`).
- `AirWorld`, `VehicleWorld`: `new PatchClock(true)`, khoá bằng `NetClockChoiceTests` (đọc mã nguồn vì assembly test không tham chiếu `AirView`). Xe / máy bay hưởng cùng sửa đồng hồ như người chơi; cần xem trong trận xe, máy bay không giật.
- `comms.test.ts` "Lệnh lên xe tăng": nguyên nhân không phải chờ giờ thật. Máy chọn đường, chỗ đặt xe và phòng đặt hạt giống đều bốc `Math.random` / `Date.now`; chạy 150 ván liên tiếp cho 3–4 ván (~2%) máy đi vòng quanh không tới xe trong 20 s mô phỏng (chỗ đặt xe không tới được; không đo thấy liên quan tải CPU). Test nay cố định `Date` và `Math.random` bằng hạt giống (`vi.useFakeTimers({ toFake: ["Date"] })`, `vi.spyOn(Math, "random")`), vòng chờ vẫn đếm bước mô phỏng. Chạy lại 8 lần liên tiếp đều qua.
  Hành vi gốc (máy kẹt khi xe đặt ở chỗ khó tới) vẫn còn trong bot, ngoài phạm vi việc này.

Chưa làm / cần kiểm trong trận thật: `t` chỉ đo bằng mô phỏng và test đơn vị; chưa chạy qua server thật với client Unity. Cần xem hitmarker khi bắn người chạy ngang ở `-netsim p150`/`p200` (F10), và log server không có phát bắn bị bỏ bất thường khi đồng hồ máy lệch.
