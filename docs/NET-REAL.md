# NET-REAL: game có chơi được với mạng thật không (B-NET-3)

Đo ngày 10/12/2026 trên nhánh `oc/net-real`. Gồm: bộ giả lập mạng xấu trong client Unity, test EditMode cho nội suy / dò trúng có tua lại /
nhận `move` (nguồn của `correct`) dưới mạng xấu, và kịch bản headless một bot + server local chạy 60 giây mỗi mức.

## 1. Kết luận ngắn

- **`correct`/phút = 0 ở mọi mức mạng** khi đi đúng tốc độ (chạy nước rút 8,6 m/s). Server cho phép 36 m/s × max(thời gian giữa hai gói, 100 ms),
  nên gói `move` dồn cục sau một quãng nghẽn vẫn chỉ dùng ≤ 20% hạn mức. `correct` trong trận thật đến từ server tự đặt chỗ (xuất phát, hồi sinh), không phải từ mạng xấu.
- **Dò trúng là chỗ mạng xấu làm đau**: tỉ lệ phát bắn "trúng theo mắt thấy" được server nhận là 100% ở 0 và 50 ms, ~95% ở 100 ms/1%, ~83% ở 150 ms/2%,
  ~63% ở 200 ms/3%, ~37% ở 200 ms/5%. Nguyên nhân gốc là mất gói trên TCP (xem §5), không phải độ trễ thuần: ở 50 ms (không mất gói) vẫn 100%.
- Nội suy người khác lệch trung bình 0,04 m (0 ms) → 0,17 m (100 ms) → 0,36 m (150 ms) → 0,64 m (200 ms); khung phải ngoại suy 2–5%.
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
zsh scripts/unity/netsim/run.sh <thư-mục-ra> 60              # 6 mức, tuần tự, ~8 phút, in bảng
cd apps/server && npx tsx ../../scripts/unity/netsim/headless.ts --profile p150 --secs 60 --json p150.json   # một mức
npx tsx scripts/unity/netsim/vector.ts                         # sinh lại vector đối chiếu C#
```

Thiết kế:

- Server là `BattleRoom` thật qua WebSocket thật, chạy trong cùng tiến trình (`apps/server` không bị sửa). Một trận solo không máy, phòng ở pha "battle".
- Bot (SDK Colyseus Node) bắt chước NetClient: `move` 15 Hz chạy vòng tròn 8,6 m/s, dội `rtt`, xử lý `correct` bằng cách đặt thẳng về chỗ server, nội suy người kia bằng
  `PatchClock/Track` của client web (đã khớp vector với bản C#), và bắn mỗi 0,25 s vào chỗ **nhìn thấy** (đã nội suy), luôn khai "trúng thân".
- Đối thủ là người chơi "dummy" chạy vòng tròn 5,6 m/s ở độ cao 260 m (không tường chắn đạn), do harness cập nhật ngay trước mỗi tick nên vị trí thật mọi lúc biết chính xác.
- Bộ giả lập cùng thuật toán với Unity (`linkSim.ts` ↔ `NetLinkSim.cs`, khớp từng bit qua `netsimVector.json`), bọc `connection.events.onmessage` và `connection.send` của SDK.
- Số liệu: `correct` nhận được (sau 5 s khởi động), độ lệch vị trí mình (chỗ bot đứng − chỗ server giữ, lấy trực tiếp từ phòng server), sai số nội suy so với vị trí thật,
  số phát bắn → server nhận → qua kiểm tra → trừ máu (đếm bằng bọc `fire`, `shootRays`, `damage`).

### 3.1 Kết quả (60 s mỗi mức, 1 hạt giống, máy đang chạy nhiều tiến trình khác)

| mức (RTT/jitter/mất) | `correct`/phút | lệch vị trí mình TB / p95 / max (m) | nội suy người khác TB / p95 / max (m) | khung ngoại suy | bắn được nhận | server bỏ trước dò / từ chối khi tua lại | rtt server TB (ms) |
|---|---|---|---|---|---|---|---|
| off (0/0/0%) | 0 | 0,50 / 0,73 / 0,88 | 0,068 / 0,103 / 0,11 | 0,0% | 231/231 (100%) | 0 / 0 | 29 |
| p50 (50/5/0%) | 0 | 0,65 / 0,87 / 1,02 | 0,045 / 0,062 / 0,07 | 0,0% | 232/232 (100%) | 0 / 0 | 66 |
| p100 (100/10/1%) | 0 | 0,91 / 1,16 / 2,87 | 0,171 / 0,511 / 0,80 | 2,4% | 221/232 (95,3%) | 1 / 10 | 123 |
| **p150 (150/15/2%)** | **0** | **1,15 / 1,72 / 3,30** | **0,363 / 0,836 / 1,46** | **4,2%** | **192/232 (82,8%)** | **4 / 36** | **189** |
| p200 (200/30/3%) | 0 | 1,46 / 2,58 / 6,70 | 0,635 / 1,109 / 3,28 | 4,7% | 147/232 (63,4%) | 7 / 78 | 271 |
| p200l5 (200/50/5%) | 0 | 1,65 / 3,01 / 13,16 | 0,905 / 1,418 / 3,47 | 5,2% | 85/231 (36,8%) | 14 / 132 | 282 |

Đọc bảng:

- "Lệch vị trí mình" ở mức off (0,50 m) là nền của chính harness: gói `move` 15 Hz + khung 60 Hz + một nhịp event loop; phần tăng thêm là giá của mạng.
- "rtt server" ở mức off là 29 ms vì bot dội `rtt` ở nhịp khung hình 60 Hz và đồng hồ Node, không phải trễ mạng.
- "bỏ trước dò" là phát bắn tới server nhưng không vào được bước dò trúng: bị loại vì tới dồn cục sau nghẽn (nhịp bắn tối thiểu 0,8 × 60000/rpm = 69 ms với M416).
  Gốc tia cách chỗ server biết > 4 m không xảy ra ở mức nào.
- Dữ liệu thô (JSON từng mức, log) do `run.sh` ghi vào thư mục ra bạn chọn, không vào repo.

## 4. Test EditMode (`Tests/EditMode/Net/Sim/`)

| Tệp | Kiểm |
|---|---|
| `NetLinkSimTests.cs` | RNG và giờ tới khớp bản TS (36 ca × 300 gói, tolerance 1e-9); trễ/jitter/mất gói/đảo thứ tự đúng mô hình; đọc cờ dòng lệnh; cờ lỗi không làm hỏng |
| `NetSimTransportTests.cs` | Bọc `Connection` thật của SDK (không socket): trễ cả hai hướng, giữ thứ tự khi nghẽn, sao chép dữ liệu, đóng kết nối đứng sau tin còn bay, chuyển về Off xả hàng đợi, gỡ ra trả hàm gốc, nối phòng mới bỏ gói cũ |
| `NetSimScenario.cs` | Mô hình hai đầu chạy **mã sản xuất**: `PatchClock/Track`, `NetInterp.RenderTime`, `HitBody.CheckBodyPoint` + `LAG_SLACK` 0,5 m, `PlausibleMove`, tua lại `min(0,6, rtt làm mượt + LAG_INTERP)` như `lagComp.ts`/`BattleRoom.ts` |
| `NetSimNetworkTests.cs` | Nội suy, dò trúng, `move`, vị trí mình dưới 6 mức mạng × 5 hạt giống × 60 s mô phỏng. `LAG_INTERP` đọc từ `netLag.json` |

Ngưỡng trong test là **ngưỡng chặn hồi quy lấy từ số đo, có biên**, không phải yêu cầu thiết kế. Các điều test khẳng định:

- Hằng khoá: lệch `LAG_INTERP` của server 50 ms làm lệch dò trúng tăng ≥ 0,2 m; lệch 200 ms thì bắn được nhận < 20% (lý do `NetInterp.INTERP_DELAY` bị khoá bằng `netLag`).
- Tỉ lệ bắn được nhận không tăng khi mạng xấu hơn; `move` hợp lệ không bao giờ bị từ chối, dư địa < 50% hạn mức; đi 60 m/s (vượt 36 m/s) thì bị từ chối gần hết, tức mô hình thấy được `correct`.
- `Track` chịu được gói mất hẳn (Datagram, 5%): không NaN, sai số tối đa < 1,5 m.

### Số của mô hình (TB 5 hạt giống) so với bot thật

| mức | bắn được nhận: mô hình | bot thật | nội suy TB (m): mô hình | bot thật | lệch vị trí mình TB (m): mô hình | bot thật |
|---|---|---|---|---|---|---|
| off | 100% | 100% | 0,040 | 0,068 | 0,22 | 0,50 |
| p50 | 100% | 100% | 0,047 | 0,045 | 0,50 | 0,65 |
| p100 | 91,2% | 95,3% | 0,167 | 0,171 | 0,76 | 0,91 |
| p150 | 78,5% | 82,8% | 0,344 | 0,363 | 1,02 | 1,15 |
| p200 | 63,6% | 63,4% | 0,554 | 0,635 | 1,32 | 1,46 |
| p200l5 | 30,7% | 36,8% | 0,912 | 0,905 | 1,49 | 1,65 |

Bot thật là một hạt giống 60 s, nên chênh vài điểm phần trăm là nhiễu lấy mẫu; mô hình không có nền 0,2–0,3 m của harness ở cột vị trí mình.

## 5. Vì sao dò trúng tụt khi mất gói (phát hiện, chưa sửa)

Server tua lại `rtt + 0,1 s`, với `rtt` là trung bình trượt (0,7 cũ + 0,3 mới) của gói `rtt` mỗi giây. Một lần nghẽn do mất gói (RTO ≥ 200 ms, gấp đôi nếu mất tiếp)
nâng mẫu `rtt` lên 300–700 ms, và trung bình trượt còn mang số đó thêm 3–5 giây: mọi phát bắn trong lúc ấy bị tua lùi quá xa, lệch quá `LAG_SLACK` = 0,5 m
với người đang chạy ngang (0,5 m = 89 ms ở 5,6 m/s). Ngoài ra chính phát bắn bị nghẽn sẽ tới muộn so với hình mà người bắn thấy.
`PatchClock` sau một đợt gói dồn cục cũng kéo giờ về giờ thật chỉ 10% mỗi gói, nên hình vẽ lệch giờ thêm vài trăm ms trong lúc hồi phục (cột "nội suy max" 3–4 m).

Đề xuất ngoài vùng của việc này (không làm ở đây; server do agent SERVER sửa):

1. Server (`lagComp.ts`): dùng trung vị/min của vài mẫu `rtt` gần nhất thay cho trung bình trượt, hoặc bỏ mẫu lệch quá nhiều so với trung vị; cân nhắc nới `LAG_SLACK` theo `LAG_MAX_REWIND`.
2. Client (`NetInterp.cs`, PatchClock): sau gói dồn cục, bám giờ nhanh hơn (hệ số 0,1 → lớn hơn khi sai lệch > 0,1 s). Phải sửa cả bản web cho khớp.

## 6. Chưa làm được / cần kiểm trong trận thật

- Chưa chạy Play mode: bọc `Connection.Dispatch/Transmit` mới được kiểm trên đối tượng `Connection` của SDK không có socket. Cần kiểm với WebSocket thật:
  build Development hoặc Editor, chạy `-netsim p150` hoặc bấm F10; xem nhãn `NETSIM`, ping F3 ≈ RTT đã chọn, người khác không giật bất thường ở 100 ms, bắn trúng vẫn ra hitmarker, rời phòng và nối lại phòng vẫn ổn (đã gỡ/bọc lại kết nối mới).
  Cần xác nhận luồng gọi `Dispatch` của SDK (nếu không phải luồng chính thì bộ đệm đã có khoá, nhưng chưa thử).
- Killcam và hitmarker "được xác nhận" thật trong trận chưa đo; bot headless dùng tin `hit`/`damage` của server thay cho hitmarker.
- Bot headless chạy trong cùng tiến trình với server, trên máy đang có nhiều tiến trình khác: số liệu thời gian (nền 0,50 m, rtt 29 ms ở mức off) có nhiễu CPU. Chạy lại khi máy rảnh nếu cần số sạch.
- Một hạt giống mỗi mức ở bot thật. Nếu cần khoảng tin cậy, chạy `run.sh` nhiều lần với `--seed` khác.
- Không đo trên Network Link Conditioner của macOS; mô hình mất gói kiểu TCP là giả định ở §2, mô phỏng đúng bậc độ lớn chứ không thay được phép đo qua mạng thật.
