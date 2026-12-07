# Nguồn mô hình súng CC0 (ứng viên cho R3.3)

Tra ngày 04/12/2026.
- **BlendSwap:** quét 2.031 mô hình trong mục weapons, đọc giấy phép (JSON-LD) của 443 mô hình có tên giống súng. Kết quả: 107 CC0,
  268 CC-BY, 50 CC-BY-SA, 17 cấm thương mại.
- **Sketchfab:** quét 3.326 mô hình súng cho tải, lọc giấy phép CC0 hoặc mô tả có nhắc CC0 / public domain / BlendSwap.

Tải từ BlendSwap cần tài khoản (miễn phí). Tệp là `.blend`; `pnpm assets` xuất GLB bằng Blender (`scripts/assets/blend2glb.py`).

★ = ứng viên tốt nhất theo ảnh xem trước. Phải kiểm lại giấy phép trên trang trước khi dùng.

| Súng trong game | Ứng viên CC0 (BlendSwap id: tên, tác giả, năm) | Ghi chú |
|---|---|---|
| AKM | ★ [31806](https://blendswap.com/blend/31806) Weathered AKM rifle, LonesomeDucky, 2025 | low-poly, vân PBR cũ mòn |
| | [2321](https://blendswap.com/blend/2321) High-poly AK-47, Lamoot, 2010 | gốc của bản AK Sketchfab (jeandiz); chưa có vân |
| | [6277](https://blendswap.com/blend/6277), [15187](https://blendswap.com/blend/15187), [11036](https://blendswap.com/blend/11036), [22600](https://blendswap.com/blend/22600) (jeandiz) | chất lượng vừa |
| M416 | ★ [5613](https://blendswap.com/blend/5613) / [3742](https://blendswap.com/blend/3742) / [3623](https://blendswap.com/blend/3623) HK416, Knife, 2011–12 | có vân, ~4k poly, kiểu game-ready |
| | [5331](https://blendswap.com/blend/5331) Cycles-Ready M4 Carbine; [11037](https://blendswap.com/blend/11037), [11042](https://blendswap.com/blend/11042), [5690](https://blendswap.com/blend/5690) | M4 thay thế |
| SCAR-L | [9342](https://blendswap.com/blend/9342) SCAR-L, Furnari; [2536](https://blendswap.com/blend/2536); [10077](https://blendswap.com/blend/10077) SCAR-H (chưa vân) | |
| UMP45 | [2691](https://blendswap.com/blend/2691), [20795](https://blendswap.com/blend/20795) | chất lượng thấp |
| Vector | ★ [8086](https://blendswap.com/blend/8086) Kriss V Super, cikolas | |
| P92 | ★ [2795](https://blendswap.com/blend/2795) Beretta 92FS LowPoly; [18451](https://blendswap.com/blend/18451) M9 Beretta | |
| Deagle | [8237](https://blendswap.com/blend/8237), [14495](https://blendswap.com/blend/14495) | |
| S1897 | không có. Gần nhất: ★ [30712](https://blendswap.com/blend/30712) Remington 870, Britdawgmasterfunk, 2022 (high-poly) | khác khẩu (cùng loại bơm) |
| Kar98k | ★ [7252](https://blendswap.com/blend/7252) Swedish Mauser m/96 (họ Mauser); [16951](https://blendswap.com/blend/16951) M1903 Springfield | gần giống, không phải 98k |
| AWM | ★ [8803](https://blendswap.com/blend/8803) Marui L96 AWS | L96 là đời trước của AWM |
| RPG-7 | ★ [17942](https://blendswap.com/blend/17942); [3384](https://blendswap.com/blend/3384), [14487](https://blendswap.com/blend/14487), [5345](https://blendswap.com/blend/5345) | |
| Minigun | [15177](https://blendswap.com/blend/15177), [25753](https://blendswap.com/blend/25753) | |
| M249, DP-28, S686, SKS, IGLA, TOW | không tìm thấy CC0 | giữ thủ tục |
| Phụ kiện | ★ [28872](https://blendswap.com/blend/28872) Firearms_kit_1.0, Britdawgmasterfunk, 2021 | ống ngắm, red dot, holo, giảm thanh, báng, tay cầm, băng đạn, chân chống; phần lớn chưa vân |
| | ★ [31807](https://blendswap.com/blend/31807) Weathered Rifle Scope (PBR); [19462](https://blendswap.com/blend/19462) 2x Scope | |

**Sketchfab: gốc CC0 nhưng nhãn trên Sketchfab khác**
- [AK-47 của jeandiz](https://sketchfab.com/3d-models/ak-47-c73d1429d16e4a02b48025046e20db50): gốc Lamoot CC0 (BlendSwap 2321). UV và
  vân do jeandiz làm, nhãn "Free Standard" của Sketchfab, không phải CC0. Khoảng 500k mặt.
- [Firearms_Kit_1.0](https://sketchfab.com/3d-models/firearms-kit--10-cc0-386f0582c28d4dff96da967f42ba20f7) và
  [Remington 870](https://sketchfab.com/3d-models/none-d9a309a2f57b4a87ac38cc440a3deaa7): tác giả ghi CC0, Sketchfab ép nhãn CC-BY.
  Lấy bản CC0 trên BlendSwap (28872, 30712).
- Bảo tàng (CC0 thật trên Sketchfab, không có trong game): ArmsMuseum
  [Mosin 1891](https://sketchfab.com/3d-models/none-675e53749e2b4e778b6cee446d66ffaa),
  [VSS](https://sketchfab.com/3d-models/none-4d5d8c1b7b79429abfa4816f18330089).

**Đã tải** (04/12/2026, API BlendSwap, 7 lượt miễn phí, không tốn credit), lưu ở `assets/cache/blendswap/<id>/`:
- Tệp gốc nằm cùng `meta.json` (tác giả, giấy phép). Gói zip đã giải nén vào `src/`.
- Đã tải: 31806 AKM (42,5 MB, Blender 3.0, nén zstd), 5331 M4 (4,8 MB), 5613 HK416 (1,7 MB), 28872 Firearms_kit (28,7 MB, nén gzip),
  2795 Beretta (5,4 MB), 8803 L96 (0,6 MB), 30712 Remington 870 (69 MB).
- **5331 M4 Cycles-Ready:** trang BlendSwap ghi CC0 nhưng tệp `BLENDSWAP_LICENSE.txt` trong gói ghi **CC-BY 3.0**. Coi là CC-BY
  (phải ghi công) cho tới khi xác minh được. 5613, 2795, 8803 ghi CC0 trong tệp kèm.
- Script tải: key đặt ở biến môi trường `BLENDSWAP_KEY`, không ghi vào repo.

**Đợt 2** (05/12/2026, 7 lượt miễn phí, không tốn credit). Cả 7 đều CC0: kiểm trong tệp giấy phép kèm gói hoặc trong `meta.json`.

| id | Tên, tác giả | Blender | Tệp chính | Ghi chú |
|---|---|---|---|---|
| 8086 | Kriss V Super, cikolas | 2.6x | `src/kriss vblend.blend` | cho Vector |
| 7252 | Swedish Mauser Carl Gustaf -49, izuzf | 2.6x | `src/CarlGustaf.blend` | cho Kar98k (họ Mauser) |
| 17942 | RPG-7 Launcher and Grenade, sonerdenizd | 2.7x | `src/rpgWithGrenadesOn.blend` | |
| 9342 | SCAR-L, Furnari | 2.6x | `src/SCAR.blend` | |
| 14495 | Desert Eagle Pistol - Silver, Ronikos | 2.7x | `src/Silver Desert Eagle.blend` | |
| 20795 | ump-45, sababugs112 | 2.7x | `src/rej.blend` | **trang giấy phép trong gói ghi "mp5"**: mở bằng Blender xem có đúng UMP không |
| 31807 | Weathered Rifle Scope, LonesomeDucky | 3.0x | `Weathered Rifle Scope.blend` | ống ngắm PBR; không có tệp giấy phép, `meta.json` ghi CC0 |

Đã gắn vào game (05/12/2026): 20795 → `gun_ump45` (đúng là UMP, chữ "mp5" chỉ là ghi nhầm trong trang giấy phép),
9342 → `gun_scar`, 14495 → `gun_deagle`. Chưa gắn được 8086, 7252, 17942 (lệch tư thế cầm so với số thủ tục, xem
REALISM-R3-PLAN.md); 31807 là phụ kiện.

Đã gắn vào game (07/12/2026): 15177 → `gun_minigun` (bỏ băng đạn, ổ bu-lông 101k tam giác và khung tay xách), 17778 SVT-40 → `gun_sks`
(bỏ ống ngắm liền súng; thước ngắm sau không có nên chỉ còn đầu ruồi), 8086 → `gun_vector` (hạ hai thước ngắm 0,8 / 0,6 cm cho khớp
đường ngắm, thêm khối băng đạn).

Còn lại cho lượt sau: 16951 M1903, 18451 M9 Beretta, 25753 Minigun, 19462 2x Scope, 10077 SCAR-H, 2691 UMP45.

**Đánh giá sau khi mở bằng Blender** (ảnh xem nhanh, 04/12/2026):
- 31806 AKM: tốt nhất. Low-poly 5,3k tam giác, đúng kích thước thật, vân PBR 4K đóng gói. Băng đạn và bệ khoá nòng là mảnh rời.
  **Đã đưa vào game** (`gun_akm`).
- 5613 HK416, 2795 Beretta, 8803 L96: **đã đưa vào game** (`gun_m416`, `gun_p92`, `gun_awm`), chi tiết trong REALISM-R3-PLAN.md.
- 30712 Remington 870: vân PBR (ambientCG) đẹp, nhưng ~398k tam giác và đơn vị sai (180). Phải giảm lưới mạnh.
- 5331 M4: hình tốt, ~98k tam giác, 46 mảnh, vật liệu thủ tục (không có vân). Giấy phép CC-BY.
- 5613 HK416: hình được (7,6k tam giác), không có vật liệu. Phải làm vân.
- 2795 Beretta: thô, đơn vị sai, vân kiểu cũ (diffuse/specular).
- 8803 L96: ~1,66M tam giác, thiếu tệp vân, có cả khối cảnh bao quanh.
- 28872 Firearms_kit: 139 phụ kiện rời, đa số chưa có vân.

**Lưu ý**
- Phần lớn mô hình BlendSwap làm năm 2011–2013: vật liệu kiểu Blender Internal, phải làm lại vân PBR (như jeandiz đã làm cho AK).
- Một số mô hình CC0 trên BlendSwap có thể là đồ trích từ game thương mại (tên có "COD", "Halo", "Fallout"...). Đã loại khỏi bảng.
- Mỗi khẩu phải đặt điểm gắn (`muzzle`, `eject`, `rail`, `mag`, `grip`, `support`, `stock`, `sight_line`) và khớp số đo của
  `GunModel` (REALISM-R3-PLAN.md, R3.3).
