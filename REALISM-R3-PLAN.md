# Pha R3 · Vật liệu và mô hình thật — kế hoạch chi tiết

Thuộc [REALISM-PLAN.md](REALISM-PLAN.md). Gameplay giữ nguyên: mọi tài nguyên mới **chỉ là phần vẽ**; khối va chạm, hitbox, đường
đạn, chỗ nấp, kích thước bản đồ không đổi. Số công là ước lượng từ đọc mã, chưa đo.

## Trạng thái
- **Bước 1 (R3.0 + R3.1) ĐÃ LÀM** (04/12/2026):
  - `pnpm assets` → `scripts/assets/build.ts` đọc `assets/sources.json`, tải CC0 từ Poly Haven về `assets/cache/`, nén ra `assets/out/`
    (KTX2: màu ETC1S sRGB, normal UASTC+RDO+zstd, ORM ETC1S; GLB: dedup/weld/giản lược + vân KTX2 + meshopt), sinh `manifest.json`
    (tên tệp có hash), `_headers` (CORS + cache) và `assets/CREDITS.md`. `assets/cache`, `assets/out` không vào git.
  - Client: `gpu/assetManifest.ts` (kiểu + kiểm hình dạng + chọn mức, có test), `gpu/assets.ts` (KTX2Loader + GLTFLoader + meshopt,
    `assetTexture()` thay ảnh tại chỗ, `loadModel()`, `preloadAssets()`, `releaseAssets()`, `assetStats()`), `Profile.assets`
    (Cao 2k, Vừa 1k, Thấp off), Vite dev phát `assets/out` ở `/assets/`.
  - Mẫu thử: vân bê tông (1K 752 KB, 2K 2,9 MB) + thùng gỗ quân dụng (4.354 tam giác, 1,4 MB).
  - Đã kiểm trên Chrome headless (WebGPU và WebGL2): vân và mô hình hiện đúng; giả mạng chậm 1,2–2,5 s cho thấy **đổi ảnh không
    làm dịch lại shader** trên cả hai backend. Dev: `__tentides.assets.probe(scene, x, y, z)`, `__tentides.assets.stats()`.
- **Bước 2 (R3.2, phần khối hộp) ĐÃ LÀM** (04/12/2026):
  - 12 bộ vân Poly Haven CC0 cho concrete, plaster, brick, metal, container, wood, stone, sandbag, road, hull, rust, roof
    (`assets/sources.json`). Tổng 1K ≈ 16 MB (mức Vừa), 2K ≈ 64 MB (mức Cao). sign và fence giữ như cũ.
  - Manifest có thêm `meters` (cỡ thật của ảnh, lấy từ số đo Poly Haven): shader lặp ảnh đúng cỡ thật.
  - `battle/Structures.tsx`, hàm `boxPbr`: lấy mẫu theo mặt khối trong hệ đã quay của khối (các khối cùng hướng nối liền ảnh).
    - Màu: giữ màu chất liệu / màu riêng từng khối, ảnh góp chi tiết quanh màu trung bình (mip 1×1). Gạch dùng màu thật của ảnh;
      đường nhân lên ảnh vạch sơn.
    - Độ nhám tương đối, AO nhân vào màu, normal map ghép với vát cạnh giả.
    - Mọi lớp trộn theo uniform `ready` (0 → 1 khi ảnh về): không dịch lại shader. Gạch/tôn thủ tục (màu + gân nổi) nhạt đi
      khi có ảnh thật. Mức Thấp không đổi.
  - Build: ảnh nguồn cạnh không phải lũy thừa 2 (rough_linen 1K là 1024×1026) được co về lũy thừa 2. Client bỏ ảnh có cạnh
    không chia hết cho 4 (GPU từ chối cả lượt vẽ).
  - Đo trên Chrome headless (Stalingrad, mức Vừa, tắt vsync): không dịch lại shader khi 12 bộ vân về.
    - WebGPU: thời gian khung trung vị có vân / thủ tục = 8,0/8,1; 8,3/10,2; 9,8/11,7 ms.
    - WebGL2 (sau lượt làm nóng): 10,2/10,2; 9,8/10,2; 12,4/11,7 ms.
- **Bước 3 (R3.2, phần địa hình) ĐÃ LÀM** (04/12/2026):
  - 8 bộ vân CC0: terrain_sand (sand_03), terrain_grass (sparse_grass), terrain_rock (rock_face_03), terrain_dirt (dirt),
    terrain_sandstone (sandstone_cracks), terrain_snow (snow_02), terrain_mud (brown_mud_03),
    terrain_mud_leaves (brown_mud_leaves_01).
  - `Island.tsx`, hàm `terrainPbr`: mỗi kênh splat [cát, cỏ, vách đá, đất] một bộ vân, đổi theo biome (`TERRAIN_SETS`).
    - Màu đỉnh vẫn quyết định màu vùng; ảnh góp chi tiết quanh màu trung bình và normal map.
    - Chiếu theo trục trội của pháp tuyến: vách dựng không bị kéo giãn.
  - **Không dùng ORM cho địa hình:** 4 lớp × 3 ảnh + ảnh sẵn có = 19 ảnh, quá giới hạn 16 ảnh/shader (WebGPU mặc định, WebGL2
    trên Mac). Lỗi này đã gặp thật trên Chrome; bản hiện tại dùng 15 ảnh.
  - Loader chỉ tải kênh có chỗ dùng (`wanted`): địa hình không tải ORM.
  - Build lưu sẵn bản KTX2 đã nén trong `assets/cache` theo hash (nguồn + tuỳ chọn + `ENCODE_VERSION`): thêm bộ mới không phải
    nén lại cả kho.
  - Kho tổng (mọi bộ, cả hai mức) 144 MB. Mỗi trận chỉ tải chất liệu có trên bản đồ + 3–4 bộ địa hình: mức Vừa khoảng 20 MB, mức
    Cao khoảng 80 MB.
  - Đo trên Chrome headless (mức Vừa, tắt vsync), thời gian khung trung vị có vân / thủ tục:
    - WebGPU: Omaha 10,1/11,0; Stalingrad 12,3/12,6; Alamein 9,4/9,7; Verdun 7,8/8,4 ms. Không thấy tốn thêm.
    - WebGL2 Verdun, 3 lần chạy: +14%, +20%, −11%. Nhiễu lớn, chưa kết luận được; cần đo trên máy thật.
    - Không dịch lại shader khi ảnh về, không lỗi console.
  - Còn tồn:
    - Nền căn cứ "concrete"/"stone" dùng kênh vách đá nên giờ trông như đá tảng.
    - Nền 3D của sảnh chờ (biome mặc định) cũng tải 4 bộ địa hình.
    - Chưa có chống lặp hai tầng / xoay ngẫu nhiên, chưa dùng texture array.
    - Chưa đổi được mức vân 1K/2K giữa trận.
  - Thêm (05/12/2026), vân Poly Haven CC0:
    - Địa hình theo biome (`TERRAIN_SETS`, Island.tsx). temperate: đất → `forest_ground_04`. jungle: cỏ → `forest_leaves_02`,
      đất → `brown_mud_rocks_01`. mud: mảng cỏ → `burned_ground_01` (đất cháy). desert: đất → `dry_ground_rocks`.
      `terrain_mud_leaves` không còn biome nào dùng (vẫn build).
    - Vỏ cây `bark` (`bark_brown_02`): `barkPbr` (nature.ts) nhân chi tiết ảnh lên màu thân cây rừng (Trees, Vegetation; dừa giữ
      thủ tục), chiếu theo trục ngang trội của pháp tuyến, không cần UV.
    - Kiểm (Chrome headless, WebGPU, 4 map): vân nạp đủ, không lỗi console. Thảm lá ở Điện Biên chỉ thấy nhẹ vì màu đỉnh xanh
      quyết định màu vùng. Chưa kiểm WebGL2, chưa đo thời gian khung riêng.
    - Lỗi "Buffer used in submit while destroyed" khi gọi `assets.release()` giữa trận: có cả trước thay đổi này.
    - Đợt sau (05/12/2026), dùng nốt 8 bộ đã tải:
      - Địa hình. default: đất → `grass_path_2` (lối mòn). temperate: cỏ → `aerial_grass_rock`, đất → `forest_floor`.
        jungle: cỏ → `dry_decay_leaves`. snow: đất → `gravel`.
      - Khối: mặt ngửa lên của bê tông → `cracked_concrete`, của đá → `cobblestone_floor_08` (`PBR.top`, Structures.tsx).
      - Thân dừa, thân chuối: `bark_willow` (`barkPbr(m, id)`).
      - Không thêm được bộ thứ 5 cho địa hình: 4 bộ × 2 ảnh + 7 ảnh sẵn có = 15/16 ảnh mỗi shader.
      - Giờ không biome nào dùng: terrain_dirt, terrain_forest_ground, terrain_forest_leaves, terrain_mud_leaves (vẫn build).
      - Kiểm (Chrome headless, WebGPU, Stalingrad, Pha Đin, Điện Biên): vân nạp đủ, không lỗi console. Đồng cỏ và thảm lá
        bị cỏ 3D che gần hết.
    - Bản build mặc định đọc CDN `https://tentides-assets.pages.dev/` (bộ đầy đủ); `VITE_ASSET_BASE=/real/` về bộ chỉ có súng.
    - `_headers` của CDN: cache vĩnh viễn chỉ cho `tex/`, `models/`. Bản cũ đặt ở `/*`, Pages nối thêm vào luật của manifest
      (`! Cache-Control` không gỡ được), manifest bị cache một năm.
- **Bước 4 (R3.4 đồ vật) ĐÃ LÀM** (04/12/2026, hai subagent song song):
  - Content: `BattleBox.prop?: PropId` (`PROP_IDS`). Đã gắn `crate`, `crate_military`, `barrel`, `barrier` trên 8 map.
    - Không đổi bản đồ: hash khối / loot / mìn trùng nhau trên 16 tổ hợp map × seed. Có test `props.test.ts`.
  - Mô hình CC0 (Poly Haven): wooden_crate_02, old_military_crate, barrel_03, concrete_road_barrier_02, cùng ammo_box, old_tyre,
    metal_jerrycan_green. Ba mô hình sau chưa dùng vì chưa có khối nào mang các nhãn đó.
    - Build gộp mảnh cùng vật liệu (một lệnh vẽ mỗi loại × ô); có tuỳ chọn `maxError` khi giản lược.
  - Client:
    - `battle/propFit.ts` (có test): khớp mô hình vào khối, xếp lưới bản sao, giới hạn méo 1,25.
    - `battle/Props.tsx`: InstancedMesh theo loại × ô 128 m. Dịch shader khi còn ẩn rồi mới hiện và ẩn khối.
    - `wreck.prop`: khối vỡ thì ẩn mô hình, lành thì hiện lại.
  - Đo (Chrome headless, mức Vừa):
    - Program không tăng sau khi mô hình hiện.
    - Thời gian khung khối → mô hình: WebGPU +0,2 đến +1,8 ms tuỳ góc, WebGL2 +0,1 đến +0,6 ms.
    - Vài khung 25–35 ms trong lúc tải và phân tích GLB.
  - Còn tồn:
    - Mô hình bỏ qua màu riêng của khối (phuy Alamein ra xanh dương).
    - Thùng gỗ xếp 4 cái mỗi khối (~3k tam giác mỗi cái), chưa có LOD.
    - Shader bóng đổ của mô hình chưa được dịch trước.
    - Chưa kiểm mức Cao.
- **Bước 5 (R3.3 súng) ĐANG LÀM** (04/12/2026). Có AKM, M416, P92, AWM, chỉ ở góc thứ nhất:
  - Nguồn: BlendSwap 31806 "Weathered AKM rifle" (LonesomeDucky, người đăng khai CC0), vân PBR 4K. Danh sách ứng viên khác ở
    `assets/GUN-SOURCES.md`.
  - Build:
    - `scripts/assets/blend2glb.py` (Blender 5.3, mở tệp với `--disable-autoexec`): tách mảnh rời theo khung bao thành các lưới
      `body` / `mag` / `action`, dời gốc về tay cầm, xoay về nòng +Z, thu vân về 1K, thêm node `anchor_muzzle` / `anchor_sight`.
    - `build.ts`: nhận nguồn `blendswap` trong `sources.json`, cache bản xuất theo hash; súng không gộp lưới. Thiếu tệp `.blend` thì
      bỏ qua kèm cảnh báo, không làm hỏng build.
    - Đã sửa: trước đây điểm gắn được đọc sau `prune`, mà `prune` xoá node rỗng nên điểm gắn bị mất.
    - Kết quả: `gun_akm` 1,4 MB, 5.322 tam giác.
  - Khớp số đo, không đổi API: đặt mô hình theo số thủ tục có sẵn.
    - Đầu nòng: (0; 0,094; 0,675), số thủ tục (0; 0,09; 0,68).
    - Đỉnh đầu ruồi: 0,145, đúng bằng `sight`.
    - Client chỉ dùng mô hình khi lệch nằm trong ngưỡng (≤ 1,5 cm, ≤ 3 mm), có test `realGun.test.ts`.
  - Client (`GunModel.tsx`):
    - `view` và không có skin → dùng mô hình. Dịch shader trước khi hiện, rồi thay hình thủ tục.
    - Băng rời trên tay khi thay đạn (`MagModel`) cũng dùng mô hình.
  - Kiểm bằng mắt (Chrome headless, WebGPU + WebGL2): mô hình hiện, tay trái nằm đúng ốp lót tay. Khi ngắm, đầu ruồi gần tâm như
    bản thủ tục; red dot gắn trên nắp hộp khoá nòng.
  - Chưa kiểm / còn tồn:
    - Hoạt ảnh thay đạn và lên đạn với mô hình chưa xem.
    - Chưa đo thời gian khung.
    - Báng mô hình ngắn hơn số thủ tục (0,30 m so với 0,41 m). Góc thứ ba vẫn vẽ thủ tục nên không ảnh hưởng.
    - Có skin thì vẫn vẽ thủ tục (chưa có kênh mặt nạ để phủ skin).
    - Tay vẫn là khối thủ tục.
    - Vân 1K; mức Cao chưa có bản 2K.
  - Đợt 2 (cùng ngày): M416 ← HK416 (BlendSwap 5613), P92 ← Beretta 92FS (2795), AWM ← Marui L96 (8803). Đều CC0.
    - `blend2glb.py` mở rộng:
      - chọn mảnh theo tên vật thể; áp dụng modifier, giới hạn mức subsurf; co giãn đơn vị (`scale`);
      - dời mảnh (`shift`), thêm khối (`boxes`), nối lại vân chưa gắn node (`pbr`);
      - gán vật liệu thủ tục của game (`materials` → vật liệu `gear:<khoá>`).
    - Khớp số đo, vẫn không đổi API:
      - Mặt ray mô hình đặt đúng `railMount` để ống ngắm ngồi sát. Client kiểm thêm điểm gắn `rail` (≤ 3 mm).
      - HK416: thước ngắm thật cao hơn ray 2,85 cm, số thủ tục chỉ 1,2 cm. Đã hạ thước trước / sau 1,65 cm cho khớp
        đường ngắm. Đầu nòng lệch 1,1 cm.
      - L96: ray thật chỉ cao hơn nòng 2 cm (thủ tục 4,8 cm). Đã nâng ray, chêm khối đế cao 2,8 cm; bỏ ống ngắm liền súng
        và các tấm nền; subsurf 1 (20k tam giác).
      - Beretta: vân diffuse / normal có trong tệp nhưng chưa nối; đã nối lại. Không có băng rời → client dùng băng thủ tục.
    - HK416, L96 không có vân: dùng vật liệu thủ tục (kim loại, polymer, olive). Bỏ nén meshopt cho các tệp này, vì lượng
      tử hoá vị trí làm sai thang mét của nhiễu mòn kim loại (thấy lốm đốm).
    - Bản phát kèm game: `pnpm assets` tự chép các mô hình `gun_*` vào `apps/client/public/real` (khoảng 3,1 MB, tải theo khẩu).
    - Kiểm bằng mắt (Chrome headless, WebGPU): cả ba hiện đúng, khi ngắm khớp đường ngắm, red dot / 8x ngồi đúng ray.
      Chưa kiểm WebGL2 cho đợt này; chưa xem hoạt ảnh thay đạn.
    - Không làm:
      - M4 5331: giấy phép thật CC-BY.
      - Remington 870 cho S1897: bản tay cầm súng lục, không báng, có tay cầm đứng, nên khác hẳn S1897.
      - Firearms_kit: phụ kiện, cần nối vào hệ phụ kiện / ống ngắm riêng.
  - Đợt 3 (05/12/2026): UMP45 ← BlendSwap 20795, SCAR-L ← 9342, Deagle ← 14495. Đều CC0, không có vân (vật liệu thủ tục).
    - `blend2glb.py`: `shift` nhận `{"verts": hộp}` (kéo cao một khối đúc liền thân); `boxes` giờ tính theo toạ độ sau `rotate`.
    - **Sửa lỗi build:** `dedup` gộp các vật liệu `gear:*` (chỉ khác tên) về một. Hệ quả: M416, AWM đợt 2 ra toàn kim loại, ốp
      nhựa / báng olive bị mất. Giờ súng dùng `dedup({ keepUniqueNames })`; đồ vật Poly Haven giữ như cũ.
    - UMP45: đầu ruồi thật chỉ cao hơn nòng 5 cm (thủ tục 7 cm). Đã nâng cụm đầu ruồi 2,8 cm (chêm khối dưới), kéo cao thước
      sau, thêm đế ray trên nóc. Gốc đặt cao hơn trục nòng thật cho tay nắm giữa tay cầm: đầu nòng lệch 0,8 cm. 15k tam giác
      (đã giản lược từ 51k).
    - SCAR-L: thước ngắm gập. Đã nâng đầu ruồi, thêm đế ray cho ống ngắm; bỏ 20 con ốc (26k tam giác), còn 5,7k.
    - Deagle: subsurf 1, giản lược còn 15k. Khối trượt + thước sau là `action`. Không có băng rời, mà tay cầm thật ngắn hơn
      thủ tục 2 cm nên băng thủ tục sẽ lòi đáy: thêm tấm đế băng mỏng làm `mag`.
    - Kiểm bằng mắt (Chrome headless, WebGPU): cả ba hiện, ngắm khớp đầu ruồi, red dot / 4x ngồi đúng đế ray. Chưa kiểm WebGL2,
      chưa xem hoạt ảnh thay đạn.
    - **Chưa gắn được** (số thủ tục đặt trục nòng cao hơn tay cầm ~9,5 cm; súng thật thấp hơn nhiều):
      - Vector (8086): trục nòng thật gần ngang tay cầm, lệch ~5 cm.
      - Kar98k ← Mauser m/96 (7252): cổ báng chỉ thấp hơn nòng ~4 cm; súng dài hơn, phải thu 24%. Vân chưa nối (đường dẫn hỏng).
      - RPG-7 (17942): tay cầm thật ở phần ba trước ống, thủ tục ở giữa ống.
      - Muốn gắn phải đổi số thủ tục (`muzzle`, `sight`, `support`) của từng khẩu cho giống súng thật (đổi cả hình thủ tục và đường
        ngắm, chỉ phía client), hoặc sửa mô hình.
- **Bước 6 (R3.6 cây cỏ) đợt 1 ĐÃ LÀM** (05/12/2026): lá thật trên hình dạng cũ, không đổi vị trí / collider / gió.
  - Nguồn: lá rời trong ảnh màu + ảnh alpha 2K của mô hình Poly Haven shrub_04 (6 lá bầu dục), shrub_03 (4 lá tim),
    grass_medium_02 (3 lá cỏ). Ảnh JPG tải trước đó không có alpha nên tải thêm ảnh Alpha.
  - `pnpm assets` (mục `sprites` trong sources.json): cắt, giữ vùng alpha liền lớn nhất, chuẩn hoá màu (sáng trung bình 0,8,
    bớt nửa độ đậm: game nhân màu từng cây lên), xoay cuống trái ngọn phải, ghép tấm WebP (`sprites/leaves`, `sprites/blades`,
    tổng ~140 KB), ghi vào manifest (`sprites`).
  - foliage.ts: ảnh canvas giữ nguyên bố cục, khi tấm về thì vẽ lại bằng lá thật (cùng Texture, không dịch lại shader).
    Chùm lá (tán cây, bụi) dùng lá bầu dục + lá tim, ảnh 512 (trước 256). Tàu lá (dừa, dương xỉ): lá chét là lá cỏ thật.
  - Lá cỏ: thảm cỏ (Grass.tsx) và cỏ bụi / cỏ cao / dứa dại (`grassClump`, thêm UV) nhân vân dọc của lá cỏ thật
    (`bladeShade`, nới tương phản 2,5 lần vì lá thật gần như một màu). Chỉ lấy mẫu thêm khi mức đồ hoạ có tài nguyên.
  - Lá chuối giữ hình vẽ (chưa có nguồn).
  - Kiểm (Chrome headless, WebGPU, Điện Biên, so với bản chặn tải `sprites/`): tán cây, bụi, tàu dừa ra lá thật; cỏ cao có
    sọc dọc mờ; không lỗi console. Chưa đo thời gian khung, chưa kiểm WebGL2.
- **Bước 6 đợt 2 ĐÃ LÀM một phần** (07/12/2026): dương xỉ mô hình thật ở mức gần; bụi rậm giữ thủ tục.
  - Nguồn: Poly Haven fern_02 (gói 4 cây, CC0). `pnpm assets` với mô hình `alpha`: ghép ảnh Alpha vào ảnh màu (PNG RGBA,
    alphaMode MASK), không gộp mesh (mỗi cây một biến thể), giữ viền khi giản lược.
  - Vegetation.tsx: `Instances` nhận `near`: khúc 108 m có tâm trong 95 m (`NEAR_LOD`) vẽ mô hình thật (chia điểm theo
    `index % số biến thể`) và ẩn bản thủ tục; xa hơn giữ thủ tục. Vị trí, số lượng, collider không đổi.
  - foliage.ts `foliageVariants`: đổi vị trí sang Float32 mét (meshopt lượng tử hoá, gió tính theo độ cao), gốc giữa đáy,
    nới ngang 1,6, co cao còn 0,32 m bằng dương xỉ thủ tục (mức đồ hoạ có mô hình không che người nằm nhiều hơn).
    Shader dịch sẵn (instanced, có bóng) trước khi bật.
  - Bụi rậm: shrub_02 nhẹ nhưng chỉ là cành thưa (đổi cả chỗ nấp), bụi dày lá CC0 khác (didelta, othonna, searsia)
    0,65–1,4 triệu tam giác, giản lược đủ nhẹ thì mất lá. Cần thẻ lá / impostor riêng: chưa làm.
  - Đo (Chrome headless WebGPU, Điện Biên, cùng trận bật/tắt vật liệu dương xỉ thật, 3 lần xen kẽ): ~220 cây gần, +70–90k tam
    giác, CPU +0,1–0,3 ms, thời gian vẽ +0,1–0,2 ms, khung hình trong nhiễu. Chưa kiểm WebGL2.
  - Cây to chờ nguồn.
- **Cỏ khóm thật** (07/12/2026, sau đợt 2): cỏ trông "nhựa" vì là dải tam giác to bản, và thảm cỏ lật pháp tuyến theo mặt
  sau (`faceDirection`) nên nửa số lá chiếu như quay xuống đất, thành gai xanh đen.
  - foliage.ts `grassTuftTexture`: 4 khóm × 34 lá mảnh trên ảnh 1024 × 512 (lá khuất tối, ~1/7 lá úa); canvas vẽ sẵn, tấm
    `blades` về thì vẽ lại bằng lá cỏ thật (không cần build lại tài nguyên). `tuftSample` nới alpha theo mức mip (lá mảnh
    không biến mất ở xa khi cắt alpha).
  - Cỏ thấp / vừa / cao / cỏ biển (Vegetation `grassTuft`): 3–6 tấm cắt alpha thay 5–9 dải lá. Dứa dại giữ dải lá to.
    Vị trí, số khóm, chiều cao giữ nguyên; cỏ cao 6 tấm dày nên vẫn che như cũ.
  - Thảm cỏ (Grass.tsx): mỗi instance một tấm khóm thay một lá; thấp hơn (0,25–0,7 m), màu sáng hơn, hai mặt cùng pháp tuyến.
  - Đo (WebGPU, Điện Biên, cùng chỗ, 4 hướng, mỗi bản 2 trận): khung 18,3 → 17,2 ms, CPU 7,9 → 7,4 ms, tam giác 2,85 → 2,4 triệu.
    Đã xem WebGL2 (`?webgl`) và mức thấp (không tài nguyên, không thảm cỏ): đúng hình.
- Cách đưa lên mạng (khi có tài khoản Cloudflare): `npx wrangler pages deploy assets/out --project-name <tên>`, rồi đặt biến
  `VITE_ASSET_BASE=https://<tên>.pages.dev/` cho bản build trên Vercel. Không đặt biến → bản build giữ hình thủ tục như cũ.

## Hiện trạng liên quan (đã đọc mã)
- **0 tệp tài nguyên**: không có `.glb`/ảnh/âm thanh; client chưa dùng `GLTFLoader`/`KTX2Loader`/`TextureLoader`; chưa có `public/`.
  Bản build hiện ~5,3 MB, chạy trên Vercel.
- **Bản đồ = các khối `BattleBox`** (`packages/content/src/battle.ts`: tâm, w/h/d, rot, pitch, `mat` 14 loại: concrete, plaster,
  brick, metal, container, wood, stone, sandbag, road, hull, rust, sign, fence, roof). Client tự sinh bản đồ từ seed (`mapOf`), nên
  thêm trường chỉ-để-vẽ vào khối **không cần đổi protocol**.
- `battle/Structures.tsx` gom khối theo chất liệu × ô 128 m thành InstancedMesh; vân bề mặt từ `textures.ts` (nhiễu canvas 256px,
  triplanar theo toạ độ thế giới, cộng lớp shader mài mép/tróc sơn/gạch từ đợt trước, cờ `Profile.surface`).
- Súng: `GunModel.tsx` (1.537 dòng, dựng bằng hình cơ bản, có API vị trí `muzzleOffset`, `railMount`, `opticHeight`, `ejectPort`,
  `magCenter`, `supportOffset`, `aimLineHeight`); tay góc nhất trong `ViewModel.tsx`; skin súng qua `skinMaterials.ts`.
- Lính: `Character.tsx` + `character/` (shapes loft, gait, IK, ragdoll verlet 13 điểm, accessories); lính xa `FarCrowd.tsx`; các
  phần gom bằng `gpu/parts.tsx` (BatchedMesh).
- Cây/cỏ: `Trees.tsx` (thân dừa cong khớp collider server `palmTopOffset`), `Grass.tsx`, `Vegetation.tsx`.
- Dịch sẵn shader `shaderPrep.ts`/`ShaderWarmup.tsx` phải phủ mọi vật liệu mới, nếu không sẽ khựng khi vào trận.

## Nguyên tắc kỹ thuật cho cả pha
1. **Thay tại chỗ, không đổi đồ thị shader**: vật liệu mới gắn sẵn texture giữ chỗ (4×4) ngay từ đầu; khi tải xong chỉ thay ảnh
   → không biên dịch lại shader, không khựng; trận bắt đầu được ngay bằng hình thủ tục rồi "nâng cấp" khi tài nguyên về.
2. **Giữ số lệnh vẽ**: vân theo mảng texture (một vật liệu cho nhiều chất liệu), đạo cụ cùng loại vẽ instanced, mô hình tĩnh vào
   BatchedMesh như hiện nay.
3. **Dự phòng**: mọi chỗ vẫn giữ mô hình thủ tục hiện có làm bản dự phòng (tải lỗi, máy yếu, mức Thấp) và làm LOD xa.
4. **Ba mức tài nguyên** theo `Profile`: Thấp = thủ tục như cũ; Vừa = vân 1K; Cao = vân 2K + mô hình chi tiết.
5. **Kích thước khớp va chạm**: test tự động so khung bao mô hình với khối/hitbox tương ứng (lệch ≤ 2–3 cm).

---

## R3.0 · Chuẩn bị nguồn và đường ống (2–3 ngày + thời gian chốt nguồn)
- **Thư mục**: `assets-src/` (tệp gốc: .blend, .fbx, ảnh 4K — **không đưa vào git**, dùng Git LFS hoặc ổ lưu riêng) →
  công cụ xuất → `assets/` đã nén (gắn hash vào tên), kèm `manifest.json` (id, đường dẫn theo mức 1K/2K, kích thước, khung bao,
  các điểm gắn).
- **Công cụ** (devDependency, chạy bằng script `pnpm assets`): `@gltf-transform/cli` (dedup, weld, simplify, **meshopt**, resize) và
  `toktx`/`basisu` để ra **KTX2** (ETC1S cho ảnh màu, UASTC + zstd cho normal/ORM). Gộp occlusion-roughness-metalness vào một ảnh (ORM).
- **Lưu trữ**: tài nguyên vài chục–trăm MB không nên phát qua bản build Vercel; khuyên CDN riêng (vd. bucket + CDN, tên có hash,
  cache vĩnh viễn), `manifest.json` chỉ tới phiên bản. Bản dev đọc từ thư mục cục bộ.
- **Bản quyền**: `CREDITS.md` liệt kê nguồn từng tài nguyên + giấy phép. Ưu tiên CC0 (Poly Haven, ambientCG). Tài nguyên mua phải
  cho phép dùng trong game **phát hành trên web** (người chơi tải được tệp về máy — nhiều giấy phép có điều khoản riêng). Không lấy
  mô hình trích từ game khác.
- **Ngân sách tải** (đề xuất, cần chốt): Vừa ≤ 40 MB, Cao ≤ 150 MB cho một trận; VRAM thêm ≤ 400 MB ở Cao.

## R3.1 · Bộ nạp tài nguyên chạy trong game (3–4 ngày)
- Tệp mới `apps/client/src/game/gpu/assets.ts`:
  - `GLTFLoader` + `MeshoptDecoder` + `KTX2Loader` (chép bộ giải mã basis `.wasm` từ `three/examples/jsm/libs/basis` ra thư mục tĩnh;
    `detectSupport(renderer)` cho cả WebGPU và WebGL2).
  - Đọc `manifest.json`, chọn mức theo `Profile`, tải song song có giới hạn, **Cache API** của trình duyệt, báo tiến độ.
  - API: `texSet(id)` (trả texture giữ chỗ ngay, thay ảnh khi xong), `model(id)` (Promise hình + điểm gắn), `release(map)` khi đổi trận.
- Tải trước ở sảnh/Command Center theo map đã chọn; hiện tiến độ nhỏ trên lớp "đang dịch sẵn" (`WarmOverlay`).
- Tích hợp dịch sẵn: biến thể vật liệu mới (texture array, skinned) phải có trong `prepareScene` — đã có cơ chế, chỉ thêm đối tượng mẫu.
- Test: chọn mức theo profile, đọc manifest lỗi → dự phòng thủ tục, `release` giải phóng texture.

## R3.2 · Vân PBR thật cho bản đồ (1–1,5 tuần) — **làm được ngay với nguồn CC0, lợi ích thấy rõ nhất**
| Nhóm | Bộ vân (CC0) | Chỗ thay |
|---|---|---|
| 14 chất liệu khối | bê tông (2 biến thể), thạch cao/vữa, gạch, thép sơn, tôn container, gỗ ván, đá xây, vải bao cát, nhựa đường, thép thân tàu, thép rỉ, biển hiệu, lưới/hàng rào, ngói/tôn mái | `Structures.tsx` + `textures.ts` |
| Mặt đất | cỏ, đất, cát, tuyết, bùn, đá núi, sỏi đường, đất hào | `Island.tsx`, `textures.ts` (đang trộn theo dốc/độ cao/biome) |
| Phụ | vải bạt, gỗ mục, bê tông vỡ (mặt cắt khi nhà sập) | `Wreckage.tsx`, `Debris.tsx` |
- Mỗi bộ: màu (sRGB) + normal + ORM; đóng thành **mảng texture** theo nhóm để một vật liệu phủ nhiều chất liệu (giữ số lệnh vẽ).
- Lấy mẫu triplanar theo toạ độ thế giới như hiện tại (khối không có UV chuẩn); chống lặp vân bằng trộn hai tỉ lệ + xoay ngẫu nhiên
  theo ô (stochastic) + nhiễu vĩ mô đã có.
- Giữ các lớp đợt trước chồng lên: mài mép/vát cạnh giả, tróc sơn ở mép, vệt nước, cavity AO; **bỏ gạch dựng bằng shader** khi đã
  có vân gạch thật (giữ cho mức Thấp).
- Ước dung lượng: 2K ≈ 2–3 MB/bộ sau nén → ~25 bộ ≈ 60–75 MB (Cao); 1K ≈ 15–20 MB (Vừa). Đo thật sau khi xuất.
- Tiêu chí: ảnh so sánh cố định (thành phố, chiến hào, làng, tuyết) trước/sau; fps không giảm quá 5% ở 2x; WebGL2 hiển thị đúng.

## R3.3 · Súng và tay góc nhất (1,5–2 tuần, cần nguồn mô hình)
- **Ưu tiên 6 khẩu** (thấy nhiều nhất): `m416`, `akm`, `ump45`, `p92`, `s1897`, `awm`. Các khẩu còn lại giữ thủ tục rồi thay dần.
- **Yêu cầu mô hình**: đơn vị mét, gốc ở tay cầm, trục nòng +Z (hoặc quy ước của `GunModel`), ≤ 15–25k tam giác (góc nhất), băng đạn là
  mảnh riêng, có các **điểm gắn đặt tên**: `muzzle`, `eject`, `rail`, `mag`, `grip`, `support`, `stock`, `sight_line`.
- **Nối API**: `muzzleOffset`, `railMount`, `opticHeight`, `ejectPort`, `magCenter`, `supportOffset`, `aimLineHeight` đọc từ điểm gắn
  của mô hình khi có, không thì dùng số thủ tục cũ → chớp lửa, vỏ đạn, ống ngắm, tay trái đúng chỗ.
- **Phụ kiện và ống ngắm** (red dot, holo, 2x–20x, giảm thanh, tay cầm…): mô hình riêng gắn vào `rail`/`muzzle`; ống ngắm giữ hiển thị
  ống kính hiện có (`ScopeView`).
- **Skin súng** (`skinMaterials.ts`): mô hình có kênh mặt nạ (vùng thân/báng/ốp) để phủ màu/hoa văn skin lên vật liệu PBR.
- **Tay**: một mô hình tay đeo găng có xương (cổ tay + ngón, 3–4 tư thế nắm), đặt theo vị trí IK hiện có của `ViewModel` (không đổi
  chuyển động, chỉ thay hình). Ống tay áo theo màu đội.
- **Góc ba/súng rơi**: dùng cùng mô hình bản giảm (LOD) hoặc giữ thủ tục ngoài ~30 m.
- Test: khung bao + điểm gắn của từng khẩu nằm trong khoảng lệch cho phép so với số thủ tục (để đường nhắm/vạch bù đạn không lệch).

## R3.4 · Đạo cụ (1 tuần, CC0 + mua lẻ)
- Bao cát (đoạn ≤ 2 m, đã chia đoạn ở đợt trước), thùng gỗ, phuy, lốp, nhím thép, dây thép gai, cọc rào, ụ súng, xác xe.
- **Gắn nhãn chỉ-để-vẽ**: thêm trường tuỳ chọn `prop?: PropId` vào `BattleBox`; các hàm dựng trong `warKit.ts`/`battle.ts`/map gắn nhãn
  khi tạo khối (server bỏ qua, client chọn mô hình theo nhãn, co giãn theo w/h/d trong giới hạn cho phép, không thì vẫn vẽ khối).
- Vẽ instanced theo loại; khi vỡ: ẩn mô hình, dùng mảnh vỡ thủ tục hiện có.
- Test: mọi khối có `prop` đều có mô hình hoặc dự phòng; khung bao mô hình ⊂ khối ± 3 cm.

## R3.5 · Chi tiết kiến trúc trên nền khối (1–1,5 tuần)
- Không thay khối tường (giữ va chạm, phá huỷ); thêm **mảnh trang trí mô-đun** dựng theo nhãn: khung cửa sổ, bậu cửa, khung cửa ra
  vào, gờ mái, máng xối, ống nước, điều hoà, dây điện, bậc thềm, lan can.
- Nhãn `part?: "wall" | "window" | "door" | "floor" | "roof" | "stair" | "column"` do hàm dựng nhà gắn (biết chỗ chừa lỗ cửa).
- Mái ngói/tôn: mô hình tấm lợp phủ lên khối `roof`.
- Nhà sập: mảnh trang trí thuộc nhà đó ẩn theo (đã có `building` index trong `BattleBox`).

## R3.6 · Cây, bụi, cỏ thật (1–1,5 tuần)
- Cây quét ảnh/bán thực (thông, sồi, dừa, bụi) có 3 mức LOD + impostor ở xa; cỏ dùng thẻ lá có vân thật (alpha, translucency từ pha 2).
- **Khớp collider**: vị trí, bán kính thân giữ như hiện tại; **dừa** phải khớp độ cong `palmTopOffset`/`PALM_SEGMENTS` (server dùng để
  chặn đạn) — chọn/uốn mô hình theo cùng công thức, có test.
- Giữ gió (lay theo shader hiện có), đổ cây (`Trees.tsx`), cắt cây theo ô và khoảng cách.

## R3.7 · Lính (2–3 tuần, rủi ro cao nhất)
- 2–4 mẫu lính có xương (mũ, giáp, túi đạn, ba lô), biến thể màu đội và skin; mặt/đầu theo hệ thống `head.ts`/`looks.ts`.
- **Retarget**: hoạt hình hiện là góc khớp thủ tục (hông, thắt lưng, đùi, gối, cổ chân, vai, khuỷu, cổ tay, đầu) + IK + ragdoll →
  dựng bộ xương có cùng điểm xoay, ghi góc vào xương thay cho nhóm Object3D. Giữ **nguyên chiều cao tư thế và nghiêng** (khớp hitbox
  server `BodyPose`/`LEAN`/`PRONE`; test `shapes.test.ts`, `locomotion.test.ts`).
- Hiệu năng: SkinnedMesh cho ~16–24 người gần nhất; xa hơn vẫn `FarCrowd` (instanced). Ragdoll 13 điểm ánh xạ sang xương.
- Phụ kiện/skin hiện có (`accessories.tsx`, `skinMaterials.ts`) chuyển sang mảnh gắn vào xương hoặc biến thể vật liệu.
- Test: chiều cao đầu/ngực theo từng tư thế lệch ≤ 2 cm so với hitbox; số lệnh vẽ trận 50v50 không tăng quá ~15%.

## R3.8 · Xe (1–1,5 tuần)
- Xe tăng, jeep, trực thăng, thuyền: mô hình có điểm xoay tên chuẩn (`turret`, `gun`, `rotor`, `wheel_*`, ghế), khớp collider/ghế
  (`packages/content/src/vehicles.ts` `SEATS`); xích xe chạy bằng dịch UV; xác xe dùng biến thể cháy.

---

## Thứ tự đề xuất
| Bước | Việc | Công (ước) | Chặn bởi |
|---|---|---|---|
| 1 | R3.0 đường ống + R3.1 bộ nạp | ~1 tuần | chốt nơi lưu trữ |
| 2 | **R3.2 vân PBR CC0** | 1–1,5 tuần | không (CC0) |
| 3 | R3.4 đạo cụ (CC0 trước) | ~1 tuần | — |
| 4 | R3.3 súng + tay | 1,5–2 tuần | **nguồn mô hình súng** |
| 5 | R3.5 chi tiết kiến trúc | 1–1,5 tuần | — |
| 6 | R3.6 cây/cỏ | 1–1,5 tuần | nguồn cây |
| 7 | R3.7 lính | 2–3 tuần | **nguồn mô hình lính** |
| 8 | R3.8 xe | 1–1,5 tuần | nguồn xe |

Mỗi bước: typecheck + test, ảnh so sánh cố định (WebGPU + WebGL2), đo fps và thời gian khựng vào trận trên Chrome thật, đo dung
lượng tải và VRAM theo mức.

## Rủi ro
- **Dung lượng tải và thời gian vào trận**: giảm bằng tải lười theo map, nâng cấp tại chỗ (trận bắt đầu bằng hình thủ tục), Cache API.
- **Khựng do biên dịch shader**: phải phủ trong dịch sẵn; dùng texture giữ chỗ để đồ thị shader không đổi khi tải xong.
- **Phong cách lẫn lộn** khi một nửa là thủ tục, một nửa là mô hình thật: làm theo nhóm trọn vẹn (vd. cả bộ vân bản đồ cùng lúc).
- **Retarget lính và khớp hitbox**: làm sau cùng, có test chiều cao tư thế.
- **Bản quyền khi phát trên web**: kiểm giấy phép từng tài nguyên mua, ghi `CREDITS.md`.
- WebGL2: KTX2 vẫn chạy (giải mã sang định dạng GPU hỗ trợ); kiểm hiển thị mỗi bước.

## Đã chốt (04/12/2026)
1. **Lưu trữ miễn phí: Cloudflare Pages** (một project riêng chỉ chứa tài nguyên, game vẫn ở Vercel).
   - Lý do: tệp tối đa 25 MiB/tệp, 20.000 tệp/site ở gói Free, phần tĩnh không tính băng thông (theo nguồn thứ ba, cần kiểm lại trên
     trang giá Cloudflare); không cần thẻ.
   - Không dùng Vercel Hobby cho tài nguyên: 100 GB truyền tải/tháng (≈ 650 lượt tải lần đầu 150 MB), chỉ cho dùng phi thương mại,
     vượt hạn mức thì tính năng bị khoá tới hết chu kỳ 30 ngày (game hỏng giữa tháng).
   - Cloudflare R2 (10 GB, không phí egress) để dự phòng; vượt hạn mức sẽ tính tiền nên không chọn.
   - Cách đẩy: `wrangler pages deploy assets/` từ máy (tải thẳng, không cần đưa tệp nén vào git). Tệp `assets/_headers`:
     `Access-Control-Allow-Origin: *` (game khác origin) và `Cache-Control: public, max-age=31536000, immutable` (tên tệp có hash).
   - Client đọc gốc tài nguyên từ biến `VITE_ASSET_BASE` (dev: thư mục cục bộ qua Vite).
2. **Ngân sách tải**: Vừa ≤ 40 MB, Cao ≤ 150 MB mỗi trận (đồng ý).
3. **Nguồn: chỉ CC0.** Hệ quả:
   - Vân PBR, đạo cụ, cây/đá, một phần xe: có nguồn CC0 tốt (Poly Haven, ambientCG; mô hình CC0 khác phải kiểm từng tệp).
   - Súng và lính siêu thực CC0 rất hiếm → phương án chính: **giữ hình thủ tục của súng/lính nhưng phủ vật liệu PBR thật** (thép,
     polymer, gỗ, vải, da từ bộ vân CC0, cộng lớp mài mép/tróc sơn sẵn có) và tinh chỉnh hình; thay bằng mô hình CC0 nào đạt chất
     lượng và đúng giấy phép khi tìm được. R3.3/R3.7 đổi trọng tâm tương ứng.
   - Mọi tài nguyên ghi `CREDITS.md` (nguồn, tác giả, đường dẫn, CC0).
4. **Có thêm trường chỉ-để-vẽ** `prop`/`part` vào `BattleBox` (server bỏ qua, không đổi protocol).

Còn chờ: tạo tài khoản Cloudflare + project Pages (người dùng tự làm khi cần đưa lên mạng; làm cục bộ trước được).
