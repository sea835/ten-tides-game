# Danh sách asset còn phải tải (CC0)

Tra ngày 07/12/2026: API BlendSwap (lọc `license=cc0`, ~160 từ khoá) và API Poly Haven. Chỉ ghi nguồn CC0.

- Giấy phép BlendSwap là **người đăng tự khai**. Sau khi tải phải mở tệp giấy phép trong gói để kiểm lại. Ví dụ 5331 trang ghi CC0
  nhưng tệp trong gói ghi CC-BY.
- Số tam giác, chất lượng hình và độ khớp kích thước chỉ biết sau khi mở bằng Blender. Cột "Ghi chú" dựa trên mô tả và ảnh xem
  trước của tác giả.

## Hạn mức tải

| Nguồn | Hạn mức | Ghi chú |
|---|---|---|
| BlendSwap | **2 lượt miễn phí/ngày** (hôm nay còn 2) | Hết lượt thì mỗi lần tải tốn 10 credit. Tài khoản đang có 10 download credits, tức 1 lần tải trả phí. Không dùng nếu chưa được đồng ý. |
| Poly Haven | không giới hạn | Tải thẳng qua `pnpm assets` (nguồn `polyhaven` trong `sources.json`). |

---

## 1. Hiện trạng: thứ gì đã có hình thật, thứ gì còn dựng bằng khối

| Nhóm | Đã có mô hình / vân thật | Còn dựng thủ tục |
|---|---|---|
| Súng (18 khẩu) | AKM, M416, P92, AWM, UMP45, SCAR-L, Deagle, Minigun, SKS (lấy SVT-40), Vector | M249, DP-28, S686, S1897, Kar98k, RPG-7, IGLA, TOW |
| Ống ngắm, đầu nòng | Red dot, Holo, 2x, 4x, 8x, 15x, 20x, bù giật, che lửa | Giảm thanh, choke |
| Phụ kiện khác | — | Tay cầm dọc / nghiêng / nửa, chân chống, 4 loại băng đạn, báng chiến thuật, đệm má |
| Ném, mìn | — | Lựu đạn, bom khói, bom choáng, mìn |
| Giáp, mũ, áo | — | Áo giáp cấp 1–3, mũ cấp 1–3, 6 bộ áo nguỵ trang |
| Hồi máu, dụng cụ lớp | — | Băng gạc, hộp cứu thương, ống tiêm, M203, ống nhòm, hộp đạn, bao cát, dụng cụ sửa, mìn chống tăng |
| Xe | — | Xe tăng, jeep, thuyền, xuồng RHIB, trực thăng, ổ đại liên, cối |
| Tàu (chế độ hải chiến) | — | Thiết giáp hạm, tàu sân bay, tuần dương hạm, tàu ngầm, khu trục hạm |
| Lính, tay góc nhất | — | Toàn bộ |
| Đồ vật trên bản đồ | Thùng gỗ, thùng quân dụng, phuy, rào bê tông, hộp đạn, lốp, can xăng | Bao cát (khối có vân), nhím thép, dây thép gai, container, toa tàu, xác xe |
| Chi tiết nhà (R3.5) | — | Khung cửa sổ, khung cửa, máng xối, ống nước, cửa cuốn… (chưa làm) |
| Cây cỏ | Lá, vỏ cây, cỏ khóm, dương xỉ, tấm cây ở xa | Thân và tán cây to ở gần, bụi rậm, lá chuối |
| Vân bề mặt | 34 bộ (khối nhà, địa hình, vỏ cây) | Mái lá, mái ngói, tôn, vải bạt, gạch vỡ, mặt cắt bê tông |

---

## 2. BlendSwap: cần tải (tốn lượt)

Tổng cộng **33 mục** (A: 8, B: 9, C: 16). Mỗi ngày 2 lượt, nên nhóm A mất 4 ngày, A và B mất khoảng 9 ngày.

### Ưu tiên A: lấp nhiều chỗ trống nhất cho mỗi lượt tải

| # | id | Tên, tác giả | Dung lượng, Blender | Dùng cho | Ghi chú, rủi ro |
|---|---|---|---|---|---|
| A1 | [22989](https://blendswap.com/blend/22989) | small soviet weapon pack, lexpartizan | 3,4 MB, 2.7x | **SKS thật** (súng trường Simonov), dao găm. Có thêm AK-47, Makarov | Làm sẵn cho game: khoảng 6,5k tam giác, vân PBR (kênh R kim loại, G độ nhám, B AO). Đúng SKS hơn SVT-40 đang dùng. |
| A2 | [30667](https://blendswap.com/blend/30667) | WW2 headwear, Britdawgmasterfunk | 2,2 MB, 3.0x | **Mũ cấp 1–3** | Mũ sắt Đức (thường, dù), mũ lưỡi trai, mũ Ý, Nhật, Anh… Chưa rõ có mũ M1 của Mỹ không. 845 lượt tải. |
| A3 | [27959](https://blendswap.com/blend/27959) | military_character_kit_1.1, Britdawgmasterfunk | 104 MB, 3.0x | **Áo giáp cấp 1–3**, túi đạn, ba lô, mũ hiện đại | Bộ ghép lính hiện đại. Vân đơn giản. 2.250 lượt tải. Rất nặng, phải lọc từng mảnh. |
| A4 | [28377](https://blendswap.com/blend/28377) | military_outpost_kit_1.0, Britdawgmasterfunk | 16,8 MB, 2.9x | **Bao cát thật**, hầm, ụ súng, đồ tiền đồn | Thay khối bao cát đang dùng vân phẳng. Phải khớp đoạn ≤ 2 m với chỗ nấp hiện có. |
| A5 | [28060](https://blendswap.com/blend/28060) | military_landvehicle_kit_1.1, Britdawgmasterfunk | 52,4 MB, 3.0x | **Xe tăng, xe bọc thép, jeep** | Bộ mảnh rời (bánh, xích, nắp, súng gắn xe) để "đắp" lên thân xe hiện có. 805 lượt tải. |
| A6 | [13928](https://blendswap.com/blend/13928) | Remington 870, Mateus77 | 0,3 MB, 2.7x | **S1897** | Có báng gỗ, nòng dài (khác 30712 đã loại). Không có vân, dùng vật liệu riêng của game. Vẫn là súng khác (cùng kiểu bơm). |
| A7 | [24082](https://blendswap.com/blend/24082) | Panzer 4 H, TonyWony | 25,8 MB, 2.8x | **Xe tăng** (thân, tháp pháo, xích) | Low-poly, có xương. Phải khớp collider và ghế xe tăng hiện có (`vehicles.ts`). |
| A8 | [23113](https://blendswap.com/blend/23113) | Bell 212, StephanTitanyan | 0,2 MB, 2.7x | **Trực thăng** | Họ Huey, có vân. Rất nhẹ. Phải tách cánh quạt để quay. |

### Ưu tiên B: xe, tàu, đồ ném, dụng cụ

| # | id | Tên, tác giả | Dung lượng, Blender | Dùng cho | Ghi chú, rủi ro |
|---|---|---|---|---|---|
| B1 | [22295](https://blendswap.com/blend/22295) | Military vehicle US Army Willys Jeep, jeandiz | 8,5 MB, 2.7x | **Jeep** | Phương án khác: [16776](https://blendswap.com/blend/16776) Willys của BMF (13,2 MB). |
| B2 | [30289](https://blendswap.com/blend/30289) | M2 .50cal machinegun, Britdawgmasterfunk | 32,5 MB, 3.0x | **Ổ đại liên**, súng trên xe | Nhiều tam giác, vân thủ tục chỉ chạy trong Cycles nên phải bake hoặc dùng vật liệu game. Phương án khác: [16579](https://blendswap.com/blend/16579) MG-34. |
| B3 | [4583](https://blendswap.com/blend/4583) | Rubber Boat, monomorph | 3,4 MB, 2.6x | **Xuồng RHIB** / thuyền | Xuồng cao su vàng, phải đổi màu. |
| B4 | [12800](https://blendswap.com/blend/12800) | HMS Lion battle cruiser, canonfish | 21,7 MB, 2.7x | **Thiết giáp hạm / tuần dương hạm** (hải chiến) | Tàu Thế chiến I. Phải khớp các khoang và tháp pháo của `navalShips.ts`. |
| B5 | [16788](https://blendswap.com/blend/16788) | Hand Grenade, MarcoYolo | 8,2 MB, 2.7x | **Lựu đạn** | 456 đỉnh, có vân. Nhẹ hơn: [16365](https://blendswap.com/blend/16365) lựu đạn F1 (0,2 MB, không vân). |
| B6 | [7329](https://blendswap.com/blend/7329) | Low Poly Flashbang, xhawkeyex | 4,8 MB, 2.6x | **Bom choáng** | Có vân, 806 mặt. |
| B7 | [26241](https://blendswap.com/blend/26241) | Syringe, tomasklecer | 1,2 MB, 2.8x | **Ống tiêm** (lớp xung kích) | 507 lượt tải. |
| B8 | [4112](https://blendswap.com/blend/4112) | Bouncing Betty, Strid3r | 0,2 MB, 2.6x | **Mìn** (sát thương) | Mìn S của Thế chiến II. Không có mìn chống tăng CC0. |
| B9 | [17217](https://blendswap.com/blend/17217) | barbed wire, aleale | 7,0 MB, 2.7x | **Cuộn dây thép gai** | Thay khối dây thép hiện có, phải giữ nguyên va chạm. |

### Ưu tiên C: đẹp thêm, hoặc phải làm nhiều mới gắn được

| # | id | Tên, tác giả | Dung lượng | Dùng cho | Ghi chú, rủi ro |
|---|---|---|---|---|---|
| C1 | [29298](https://blendswap.com/blend/29298) | Buildings_kit_1.0, Britdawgmasterfunk | 103,7 MB | Khung cửa sổ, cửa, chi tiết nhà (R3.5) | Chưa có vân. 6.063 lượt tải. Kèm việc R3.5 khá lớn. |
| C2 | [27068](https://blendswap.com/blend/27068) | Lewis Gun, mark06gt | 15,2 MB | Thay cho **DP-28** | Cùng kiểu băng đĩa trên nóc nhưng là súng khác. |
| C3 | [16951](https://blendswap.com/blend/16951) | Rifle (M1903 Springfield), Geemusic | 5,1 MB | Thay cho **Kar98k** | Rủi ro: có thể vướng lỗi lệch trục nòng như Mauser 7252. |
| C4 | [22147](https://blendswap.com/blend/22147) | Industrial train (Game ready), simserg | 5,6 MB | Đầu máy (Stalingrad, Alamein) | Vân PBR (Substance). |
| C5 | [20032](https://blendswap.com/blend/20032) | Train Car, SirSpectre | 0,6 MB | **Toa tàu** | Không vật liệu. |
| C6 | [6091](https://blendswap.com/blend/6091) | Low Poly Shipping Containers, Rupsis | 9,0 MB | **Container** ở cảng | Phương án khác: [10509](https://blendswap.com/blend/10509) (17,2 MB). |
| C7 | [5204](https://blendswap.com/blend/5204) | Opel Blitz, Daniel74 | 2,7 MB | Xe tải, xác xe | Phương án khác: [29498](https://blendswap.com/blend/29498) LPMAC military truck (54 MB). |
| C8 | [31342](https://blendswap.com/blend/31342) | WW2 Panzergrenadier, Britdawgmasterfunk | 52,9 MB | **Lính** (R3.7) | Nhân vật đã retopo. R3.7 là việc lớn nhất và rủi ro nhất. |
| C9 | [2619](https://blendswap.com/blend/2619) | Low Poly Modern Soldier (rigged), erik90mx | 2,2 MB | Lính ở xa, có xương | Mẫu cũ (2011). |
| C10 | [16872](https://blendswap.com/blend/16872) | FPS Arm, kolty | 0,7 MB | **Tay góc nhất** | Tác giả tự nhận là làm vội. |
| C11 | [30660](https://blendswap.com/blend/30660) | Simple trees collection, masluch | 2,1 MB | Cây gần, nhẹ | 1.066 lượt tải. |
| C12 | [7131](https://blendswap.com/blend/7131) | Low-poly foliage, EugeneKiver | 16,5 MB | Cây, dương xỉ, dây leo low-poly | 4.525 lượt tải. |
| C13 | [14087](https://blendswap.com/blend/14087) | Tropical Bush, TheMav | 0,9 MB | **Bụi rậm nhiệt đới** | Làm bằng công cụ tạo cây. |
| C14 | [32410](https://blendswap.com/blend/32410) | PalmTree_LowPoly, ermixox | 1,5 MB | Dừa ở gần | Tàu lá dạng tấm alpha. Phải khớp độ cong thân với collider. |
| C15 | [8076](https://blendswap.com/blend/8076) | Fishtail Palm, Duion | 0,5 MB | Cọ thấp | Có bản low-poly cho game. |
| C16 | [17308](https://blendswap.com/blend/17308) | Low Poly Debris, CGFrog | 0,1 MB | Gạch vụn, mảnh vỡ | Rất nhẹ. |

Phương án dự phòng, chỉ tải khi mục trên hỏng:
- Xe tăng: [20461](https://blendswap.com/blend/20461) T-34.
- Đá: [9260](https://blendswap.com/blend/9260) Mossy Rocks, [9687](https://blendswap.com/blend/9687) Boulders, [4960](https://blendswap.com/blend/4960) Low Poly Rock Kit. Poly Haven có đá miễn phí nên ít cần.
- Tàu kéo: [22604](https://blendswap.com/blend/22604).
- Tàu ngầm: [19718](https://blendswap.com/blend/19718) Submarine lowpoly.
- Khu trục hạm hiện đại: [4896](https://blendswap.com/blend/4896) Zumwalt.
- Vân nguỵ trang thủ tục: [30181](https://blendswap.com/blend/30181) camouflage cloth materials.
- Hộp đạn kim loại: [18940](https://blendswap.com/blend/18940) Ammo Can.

---

## 3. Poly Haven: cần tải (miễn phí, không giới hạn)

### Mô hình

| Asset | Dùng cho |
|---|---|
| `binoculars`, `vintage_binocular` | **Ống nhòm** (lớp trinh sát) |
| `medical_box` | **Hộp cứu thương** |
| `medical_tape` | **Băng gạc** |
| `adjustable_wrench`, `combination_wrench`, `pipe_wrench` | **Dụng cụ sửa xe** (lớp công binh) |
| `rusted_spade_01` | Xẻng công binh, đồ trang trí hào |
| `old_gas_mask` | Mặt nạ phòng độc (phụ kiện lính, đồ trang trí) |
| `signal_flashlight`, `Megaphone_01` | Đồ trang trí sở chỉ huy |
| `modular_wooden_pier` | **Cầu tàu gỗ** (cảng Alamein, bến thuyền) |
| `rollershutter_door`, `rollershutter_window_01/02/03`, `modular_metal_gutter`, `modular_pipes` | Chi tiết nhà (R3.5) |
| `wooden_ladder_02`, `metal_toolbox`, `small_lpg_tank` | Đồ trang trí |
| `rock_face_01/02`, `namaqualand_cliff_01/02`, `namaqualand_rocks_01` | Vách đá (Omaha, Pha Đin) |
| `pine_tree_01`, `fir_tree_01`, `island_tree_01/02/03`, `tree_small_02` | Cây to | 1,7–17 triệu tam giác: chỉ chụp thành tấm thẻ hoặc impostor, không dùng thẳng |

### Vân bề mặt

| Asset | Dùng cho |
|---|---|
| `thatch_roof_angled`, `reed_roof_03/04` | **Mái lá** nhà sàn (Điện Biên, Pha Đin) |
| `clay_roof_tiles_03`, `roof_tiles`, `roof_slates_02` | Mái ngói (Normandy, Verdun) |
| `corrugated_iron`, `rusty_corrugated_iron`, `box_profile_metal_sheet` | Mái tôn, container |
| `rubble`, `broken_wall`, `rebar_reinforced_concrete`, `damaged_concrete_floor` | **Mặt cắt nhà sập**, gạch vụn (Stalingrad) |
| `peeling_painted_wall`, `rough_plaster_broken`, `damaged_plaster` | Tường đổ nát |
| `palm_bark`, `palm_tree_bark`, `pine_bark` | Vỏ dừa, vỏ thông |
| `muddy_tracks`, `mud_cracked_dry_03`, `asphalt_snow`, `road_damaged` | Vệt xích xe, sa mạc nứt, đường tuyết, đường hỏng |
| `sandstone_blocks_05`, `large_sandstone_blocks` | Pháo đài sa mạc (Alamein) |
| `fabric_pattern_05`, `denim_fabric`, `brown_leather` | Vải bạt, quần áo lính, dây da |
| `distressed_painted_planks`, `wood_peeling_paint_weathered` | Gỗ sơn tróc (nhà, toa tàu) |

---

## 4. Đã có trong cache: không cần tải, chỉ cần gắn

**BlendSwap:**

| id | Có gì | Vì sao chưa dùng |
|---|---|---|
| 28872 Firearms_kit_1.0 | 14 tay cầm, 4 tay cầm trước, 3 chân chống, 13 băng đạn, 6 đầu nòng, báng | **Gắn được ngay** cho tay cầm dọc / nghiêng / nửa, chân chống, băng mở rộng / thay nhanh, báng chiến thuật |
| 9342 SCAR-L | mảnh `barrel silenced` | Dùng làm **ống giảm thanh** (gói 28872 không có) |
| 7252 Mauser m/96 | cho Kar98k | Trục nòng lệch so với số thủ tục: phải đổi số đo súng phía client |
| 17942 RPG-7 | cho RPG-7 | Tay cầm thật ở 1/3 trước ống: cùng việc như trên |
| 9689 Shrubbery Pack | dương xỉ, bụi thấp, lau sậy | Vân định dạng DDS, phải đổi định dạng |
| 31898 Crooked Oak bush | 6 bụi | 170–270k tam giác mỗi bụi: chỉ dùng được nếu chụp thành tấm thẻ |
| 30712 Remington 870 | — | Đã loại: tay cầm súng lục, không có báng |
| 5331 M4 | — | Giấy phép thật là CC-BY |

**Poly Haven (51 mục đã tải, chưa dùng):**
- **Đồ vật:** Barrel_01/02, barrel_stove, cardboard_box_01, cement_bag, covered_car, exterior_aircon_unit, fire_hydrant,
  metal_trash_can, modular_chainlink_fence, modular_electricity_poles, plastic_crate_03, portable_generator, propane_tank,
  rusted_wheel_rim_01, security_light, steel_frame_shelves_01, street_lamp_01/02, trashbag, utility_box_01/02,
  water_manhole_cover, wooden_barrels_01, wooden_crate_01, wooden_ladder, wooden_military_crate.
- **Thiên nhiên:** boulder_01, dandelion_01, dead_tree_trunk(_02), dry_branches_medium_01, fir_sapling, grass_bermuda_01,
  grass_medium_01, jacaranda_tree, moss_01, namaqualand_boulder_02, nettle_plant, pine_sapling_small, quiver_tree_02,
  rock_07/09, rock_moss_set_01/02, shrub_02, stone_01, tree_stump_01/02, weed_plant_02, wild_rooibos_bush.
- Các mục này đang thiếu chỗ đặt: bản đồ chưa có khối nào mang nhãn tương ứng. Phần lớn có thể rải làm đồ trang trí như đợt
  hộp đạn, lốp, can xăng (`clutter.ts`).

---

## 5. Không tìm thấy nguồn CC0: giữ hình thủ tục hoặc tự dựng

- **Súng:** M249, S686 (hai nòng chồng), tên lửa vác vai IGLA, TOW. Với DP-28 và Kar98k chỉ có súng tương tự (C2, C3).
- **Đồ ném:** bom khói (bản low-poly 20890 là CC-BY). Có thể dựng ống trụ đơn giản.
- **Mìn chống tăng**, súng phóng lựu M203, **cối** 60/82 ly.
- **Máy bay** thả hàng tiếp tế (C-47 / C-130), UAV, **tàu sân bay** hợp lệ.
- **Nhím thép** chống tăng: hình đơn giản, dựng thủ tục là đủ.
- **Lá chuối**.

## 6. Đã loại (đừng đề xuất lại)

| id | Lý do |
|---|---|
| 30712 Remington 870 | Tay cầm súng lục, không có báng |
| 5331 M4 Cycles-Ready | Giấy phép thật CC-BY 3.0 |
| 9947 Basic fps rig | Tác giả nói tay lấy từ mô hình khác, không rõ nguồn |
| 28963 Oldschool AFPS Weapons | Súng kiểu game đấu trường viễn tưởng, lệch phong cách |
| Mô hình tên có COD, Halo, Fallout, Star Wars… | Có thể là đồ trích từ game hay phim thương mại |
| 21006 medpack_01 (Duion), 23680 First Aid Kit | Poly Haven `medical_box` miễn phí tương đương, khỏi tốn lượt |
