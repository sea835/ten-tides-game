# W30–W32: cơ thể bị thương, túi đồ, máy bay phản lực, khu quân sự

Yêu cầu của chủ dự án ngày 01/01/2027. Các việc này được ưu tiên trước giai đoạn 2 và 3 của `A-GAME-PLAN.md`.
W30 mở khi W29 đã đóng. W31 và W32 mở nối tiếp.

## 1. Ý chính

Điểm khác biệt nhắm tới: **trúng đạn để lại hậu quả thật trên cơ thể**. Người chơi nhìn vết máu là biết địch bị thương ở đâu,
mất tay thì chỉ còn bắn súng lục, mất chân thì lê đi, và đồng đội có thể kéo mình vào chỗ nấp để cầm máu.

| Đợt | Nội dung | Vì sao xếp vậy |
|---|---|---|
| **W30** | Vết thương, cụt tay chân, túi đồ + lắp phụ kiện, bản đồ nhỏ + giao diện | Ảnh hưởng mọi trận, mọi bản đồ |
| **W31** | Máy bay phản lực, sân bay quân sự | Máy bay cần đường băng, hai việc đi cùng nhau |
| **W32** | Bến cảng, khu nghiên cứu, trường học | Dựng công trình nặng, cần bộ vật liệu chung |

Không gộp thành một đợt vì cả ba đều sửa server và dữ liệu chung, mà mỗi đợt chỉ một agent được sửa vùng đó.

## 2. Đã có gì, còn thiếu gì

| Ý | Đã có | Còn thiếu |
|---|---|---|
| Trúng đâu rỉ máu đó | Server chia 6 vùng (đầu, cổ, ngực, bụng, tay, chân); máu văng lên tường và đất; rỉ giọt khi máu ≤ 35% | Vết trên chính người lính; máy khác không được báo trúng vùng nào, bên nào |
| Khập khiễng | Hoạt ảnh lê chân 8 giây | Chỉ là hình: tốc độ server không đổi |
| Cụt tay, cụt chân | Chưa có | Toàn bộ |
| Lắp phụ kiện | 14 phụ kiện, 7 ống ngắm, 4 vị trí lắp, luật lắp ở server, mô hình trên súng | Chỉ mua trong cửa hàng; không tháo, không đổi giữa hai súng, không cất đồ dư |
| Túi đồ | Chưa có | Toàn bộ |
| Bản đồ nhỏ | Cờ, vùng an toàn, đồng đội, hướng nhìn | Nhà, đường, độ cao, tiếng súng, phóng to thu nhỏ |
| Máy bay phản lực | Cách bay, pháo, bom ở chế độ hải chiến | Trên bản đồ đất liền; đường băng; bot lái |
| Sân bay, cảng | Mường Thanh, Gumrak, Cảng Mersa (bản đơn giản) | Nhà chứa máy bay, đài chỉ huy, cần cẩu, container |
| Khu nghiên cứu, trường học | Chưa có | Toàn bộ |

## 3. W30: thiết kế

### 3.1 Vết thương theo đúng chỗ trúng

- Server gửi tin nhắn mới `wound`: ai trúng, vùng nào, bên trái hay phải, điểm trúng, hướng đạn, mức nặng. Máy khách không tự đoán.
- Vết đạn hiện **trên người lính** tại điểm trúng và đi theo cơ thể khi chạy. Máu thấm loang ra vải trong 20–40 giây, chảy xuống theo trọng lực.
- Mỗi lính giữ tối đa 8 vết, vết cũ nhất bị thay. Vẽ ngay trong shader lính, không thêm lượt vẽ.
- Trúng áo giáp mà không xuyên: tia lửa, bụi vải, không chảy máu.
- Người bị thương nhỏ giọt ra đất theo mức nặng, thành **vệt máu lần theo được**. Băng bó xong thì ngừng.
- Cài đặt "Máu: Giảm" có sẵn vẫn phải tác dụng lên mọi thứ mới.

### 3.2 Hậu quả lên cơ thể (server quyết định)

| Vùng | Bị thương | Mất chi |
|---|---|---|
| Tay | Tâm súng rung hơn 35%, thay đạn chậm hơn 25% | Chỉ dùng súng lục và dao một tay; không leo thang, không lắp phụ kiện |
| Chân | Chậm 20%, không chạy nước rút, lê chân | Chậm 55%, không nhảy, không chạy; đi khập khiễng, chống tay vào súng; trúng thêm thì ngã sấp |
| Bụng, ngực | Mất 1 máu/giây tới khi băng, tối đa 25 máu | Không có |
| Đầu, cổ | Choáng, ù tai 1,5 giây | Không có |

- **Khi nào mất chi:** chỉ khi bị nổ gần, bắn tỉa, súng máy hạng nặng hoặc shotgun dưới 8 m, và phát đó gây từ 60 máu trở lên vào tay hoặc chân.
  Súng trường thường không làm cụt người còn sống. Mỗi người mất tối đa một tay và một chân.
- Mất chi thì chảy 3 máu/giây. Garô tự buộc mất 3 giây, đồng đội buộc mất 1,5 giây.
- Hồi sinh thì cơ thể lành lại. Ở chế độ một mạng, chi đã mất thì mất tới hết trận.
- Bot chịu cùng luật: bị thương thì tìm chỗ nấp, tự cầm máu, mất tay thì đổi sang súng lục.
- **Hình:** ẩn phần dưới khớp của xương, thêm mỏm cụt và phần chi rơi ra có vật lý. Vẫn là một mô hình đầy đủ ở mọi khoảng cách, không LOD.
  Chân cụt không đặt bàn chân bằng IK, chân còn lại vẫn có IK.
- **Chống ức chế:** mất chi chỉ nên chiếm 3–8% số lần trúng đạn mà người đó còn sống. Đo bằng 80 trận bot, lệch thì chỉnh ngưỡng 60.

### 3.3 Kéo đồng đội

Giữ E cạnh đồng đội đang mất chân để nắm áo kéo đi với 50% tốc độ. Người kéo chỉ bắn được súng lục, người bị kéo vẫn bắn được.
Đây là việc đầu tiên bị cắt nếu đợt quá nặng.

### 3.4 Túi đồ và lắp phụ kiện trong trận

- Phím **J** (đang trống). Trận đấu không dừng: nhân vật hạ súng, nghiêng súng ra trước mặt, vẫn đi chậm được. Trúng đạn thì bảng tự đóng.
- Bên trái: súng thật đang cầm với 5 điểm lắp (ống ngắm, nòng, tay cầm, băng đạn, báng). Bên phải: túi đồ.
  Bấm hoặc kéo thả để lắp, tháo. Món không hợp thì mờ đi kèm lý do.
- Mỗi lần lắp mất 1,2 giây (ống ngắm 1,8 giây), có hoạt ảnh và tiếng. Di chuột vào món thì hiện thanh so sánh giật, độ chụm, số đạn.
- Túi 12 ô, server giữ: phụ kiện, ống ngắm, đồ y tế, lựu đạn. Đạn không chiếm ô.
- Mua hoặc nhặt phụ kiện khi chỗ lắp đã có đồ thì món mới vào túi. Gục thì rơi cả túi; chế độ chiến trường không rải đồ như hiện nay.
- Dùng được bằng tay cầm và bàn phím, không bắt buộc chuột.

### 3.5 Bản đồ nhỏ và giao diện

- Nền bản đồ vẽ sẵn một lần lúc nạp trận: địa hình có bóng đổ, đường, sông, nhà, hào. Trong trận chỉ vẽ biểu tượng.
- Xoay theo hướng nhìn hoặc cố định hướng bắc; ba mức phóng, tự thu nhỏ khi lên xe hoặc máy bay.
- Thêm: tiếng súng địch không giảm thanh hiện 1,5 giây, hình nón hướng nhìn của đồng đội, mũi tên cờ ngoài khung, chênh lệch độ cao, đồng đội cần garô.
- Hình người nhỏ cạnh thanh máu: vùng bị thương đổi màu **và** đổi hình, để người mù màu đọc được.
- HUD theo ngữ cảnh (mục 2.1 của kế hoạch A): đứng yên thì tối đa 5 khung. Chữ tương phản từ 4,5:1 ở 1080p và 1440p.

## 4. W30: chia việc

Agent sonnet viết mã, haiku kiểm thử. Người viết không tự kiểm phần của mình.

| Agent | Việc | Vùng tệp |
|---|---|---|
| **W30-rules** | Luật vết thương, mất chi, chảy máu, garô, kéo, túi đồ, lắp tháo, bot | `apps/server`, `packages/`, mã C# sinh tự động, `Core/Combat/Wounds.cs` |
| **W30-skin** | Vết đạn và máu trên người, mỏm cụt, chi rơi, vệt máu | Shader lính, `Weapons/Impacts/GoreDirector*`, tệp mới `Character/SoldierWounds*` |
| **W30-move** | Dáng đi mất chân, một tay, kéo đồng đội, tốc độ dự đoán ở máy khách | `SoldierAnimator*`, `Limp.cs`, phần di chuyển người chơi |
| **W30-bag** | Bảng túi đồ, lắp phụ kiện trên tay, tiếng lắp | Tệp mới `UI/Bag/*`, `Weapons/WeaponViewModel.Inspect.cs`, `.inputactions` |
| **W30-hud** | Bản đồ nhỏ, hình người, HUD theo ngữ cảnh | `MinimapElement.cs`, `HudView*`, `HudModel.cs` |

**Thứ tự:** W30-rules giao trước phần tin nhắn và trường dữ liệu. Bốn agent còn lại bắt đầu từ bản đó, W30-rules làm tiếp phần luật song song.

**Dữ liệu mạng:** trạng thái vết thương gói trong một số 16 bit mỗi người, túi đồ chỉ gửi cho chủ túi.
`PlayerState` đang có 51 trường; Colyseus giới hạn 64 trường mỗi lớp, nên chỉ thêm một trường. Mọi lệnh túi đồ được server kiểm lại.

## 5. W30: nghiệm thu

| Việc | Đạt khi |
|---|---|
| Vết đạn đúng chỗ | Điểm vẽ lệch dưới 5 cm so với điểm server báo, ở 6 vùng × đứng, ngồi, nằm |
| Hai máy thấy giống nhau | Cùng vùng, cùng bên, cùng chi bị mất, kể cả người vào trận sau |
| Tốc độ khi bị thương | Máy khách và server khớp, 0 lần bị kéo lùi ở 200 ms, mất gói 3% |
| Tần suất mất chi | 3–8% số lần trúng mà còn sống, 80 trận bot |
| Cân bằng | Số hạ gục mỗi trận lệch không quá 10%, tỉ lệ thắng hai phe 45–55% |
| Túi đồ | Đổi ống ngắm giữa hai súng dưới 6 giây; không nhân đôi, không mất đồ khi chết, rớt mạng hay gửi lệnh dồn dập |
| Hiệu năng | Khung hình chậm thêm không quá 0,5 ms ở hai góc đo 18 và 118, cùng hạt giống bản đồ, 99 lính |
| Giao diện | Ảnh tiếng Việt và Anh, 1080p và 1440p, ba kiểu mù màu |

Cộng toàn bộ cổng kiểm tra thường lệ. Hình ảnh chỉ duyệt từ ảnh chụp bản build.

## 6. W31: máy bay phản lực và sân bay

- Dùng lại cách bay `jetStep`, pháo và bom của hải chiến. Mỗi phe một chiếc, có lại sau 120 giây.
- Cất cánh từ đường băng thật ở Điện Biên, Stalingrad. Bản đồ không có đường băng thì bay vào từ ngoài biên.
- Bản đồ rộng khoảng 600 m, máy bay bay 80 m/giây nên băng qua trong 7–8 giây. Vùng trời phải mở rộng ra khoảng 900 m quanh bản đồ;
  ra xa hơn thì bị cảnh báo rồi tự quay đầu.
- Vũ khí: pháo, 2 bom, 2 tên lửa không đối không, pháo sáng. Khắc chế: Igla, súng phòng không, máy bay địch.
- Nguy cơ lớn nhất là áp đảo bộ binh: mục tiêu dưới 12% tổng số hạ gục đến từ máy bay.
- Bot lái được: tuần tra, bổ nhào, rút về. Hình và tiếng: vệt khói đầu cánh, tiếng rít đến sau khi máy bay đi qua, khoang lái có đồng hồ.
- Sân bay quân sự: nhà chứa vòm, đài chỉ huy leo lên được, bồn nhiên liệu nổ được, đèn đường băng ban đêm.

| Agent | Vùng |
|---|---|
| W31-air (server) | Luật bay, hồi máy bay, bot lái, va chạm sân bay |
| W31-jet | Mô hình, khoang lái, hiệu ứng, tiếng |
| W31-airhud | HUD bay, khoá mục tiêu, điều khiển chuột và tay cầm |
| W31-field | Hình dựng sân bay ở Unity |

## 7. W32: bến cảng, khu nghiên cứu, trường học

> Chỉnh 02/01/2027: "tầng hầm" của khu nghiên cứu làm thành tầng trệt kín không cửa sổ (bot tìm đường trên mặt phẳng 2D).
> Vị trí đặt chọn theo số đo, không theo bảng dưới nếu cờ đó bot không bao giờ tới. Bến cảng làm Alamein trước.

Mỗi nơi là một điểm chiếm cờ, vào được bên trong, có lối chơi riêng. Không chỉ là cảnh nền.

| Nơi | Lối chơi | Đặt ở |
|---|---|---|
| **Bến cảng** | Mê cung container, cần cẩu cho bắn tỉa, tiếp cận bằng xuồng, nước thật của W27 | Alamein (nâng cấp Cảng Mersa), Normandy |
| **Khu nghiên cứu** | Cận chiến trong hành lang, tầng hầm, cửa điện; cắt điện thì tối, cần đèn gắn súng (phụ kiện mới, game chưa có) | Stalingrad |
| **Trường học** | Hai tầng, lớp học hai bên hành lang, sân giữa trống; tường gạch bắn thủng được | Điện Biên trước, rồi Pha Đin |

- Trường học được dựng như đã sơ tán từ lâu: không học sinh, không dân thường.
- Thay vị trí có sẵn, giữ 7 cờ mỗi bản đồ để không làm loãng giao tranh.
- Một bộ vật liệu và khối dựng chung cho cả ba. Bot phải tìm được đường trong nhà trước khi mở cờ.
- Agent: W32-sites (server và dữ liệu bản đồ), W32-harbour, W32-lab, W32-school.

Nghiệm thu: bot chiếm được cả ba cờ trong 20 trận liên tiếp mà không kẹt; khung hình trong và quanh mỗi nơi không chậm hơn góc 118 của bản đồ đó.

## 8. Rủi ro

| Rủi ro | Cách xử lý |
|---|---|
| Mất chi gây ức chế | Chỉ vũ khí nặng; garô nhanh; có ngưỡng đo được |
| 99 lính, mỗi người 8 vết, làm chậm GPU | Vẽ trong shader có sẵn; đo trước khi làm tiếp phần mỏm cụt |
| Lệch tốc độ máy khách và server | Cùng một bảng hệ số, test đối chiếu như `Wounds.cs` |
| Túi đồ bị lợi dụng nhân đôi đồ | Server giữ túi; test gửi lệnh dồn dập, chết giữa lúc lắp |
| Máy bay áp đảo | Giới hạn mỗi phe một chiếc; chỉnh theo tỉ lệ hạ gục |
| Máu me quá mức với một số người | Giữ "Máu: Giảm", thêm tắt riêng phần cụt chi |

## 9. Không làm trong ba đợt này

Chế độ chơi mới, bản đồ mới hoàn toàn, nghề lắp ráp hay chế đồ, mua bán giữa người chơi, nhiều máy bay mỗi phe.
