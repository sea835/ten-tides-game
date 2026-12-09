# Luật bắn 09/12 (A-SERVER): bộ phận, lực cản, xuyên vật liệu

Quyết định chủ dự án 09/12: được sửa luật server (bản web đã ngừng, chỉ còn client Unity). Việc này nâng ba luật bắn,
giữ server, `packages/content` và `TenTides.Core` (Unity) khớp nhau bằng vector.

Nguồn luật:
- `packages/content/src/battleItems.ts`: lực cản (`BULLET_DRAG`, `bulletDragOf`, `bulletSpeed`, `bulletTime`, `bulletEnergy`), `bulletAt` / `bulletDrop` / `weaponDrop` dùng thời gian bay có cản.
- `packages/content/src/wounds.ts` (mới): bộ phận trúng (`hitZone`), hệ số (`ZONE_MULT`, `zoneMult`), giáp theo bộ phận (`zoneArmor`), sát thương theo năng lượng (`ENERGY_FULL`, `energyFactor`, `damageAt`, `shotDamage`).
- `packages/content/src/ballistics.ts`: xuyên vật liệu (`PEN_THICK`, `PEN_MAT`, `penCost`, `penetration`, `penetrableBy`).
- `apps/server/src/battle/BattleRoom.ts`: `shootRays` (bộ phận, sát thương), `damage` (giáp theo bộ phận).
- Port C#: `Assets/Scripts/Core/Combat/BulletPhysics.cs`, `Ballistics.cs`, `Wounds.cs` (mới). Vector: `scripts/unity/vectors/combat.ts` → `CoreTests~/Vectors/combat.json` (thêm case cho lực cản, sức xuyên, bộ phận, sát thương), sinh lại `weapons.json`, `fire.json`.

Protocol không đổi: client vẫn khai `part: "head" | "body"`, server tự chia bộ phận từ điểm trúng trên đường đạn.
`Assets/Data/Tables/ballistics.json` + `index.json` sinh lại bằng `pnpm export:unity-tables` (bảng hằng số mới).

## 1. Sát thương theo bộ phận

**Cũ.** Hai phần: đầu (`damage × headshot`, mũ đỡ) và thân (`damage × 1`, áo giáp đỡ) cho mọi điểm không phải đầu.

**Mới.** Sáu phần. Server tính lại bộ phận từ điểm trúng (sau `checkBodyPoint`, kể cả viên nảy) theo tư thế đã tua lại
(lag comp):

| Bộ phận | Đứng (m từ chân) | Giáp đỡ |
|---|---|---|
| Đầu | client khai đầu và server xác nhận (như cũ) | mũ |
| Cổ | ≥ 1,40, giữa thân | không |
| Ngực | 1,08–1,40 | áo giáp |
| Bụng | 0,88–1,08 | áo giáp |
| Tay | lệch ngang khỏi trục thân > 0,20 m, cao ≥ 0,88 | không |
| Chân | < 0,88 | không |

Ngồi xổm: độ cao co theo hông (0,6 ↔ 0,95) và đầu (1,12 ↔ 1,62). Nghiêng: trục thân lệch theo `leanShift` như `checkBodyPoint`.
Nằm sấp: đo dọc trục từ vai về gót (ngực 0–0,35 m, bụng 0,35–0,6 m, còn lại chân); trước vai là cổ (cách tâm đầu < 0,3 m) hoặc tay.

Hệ số so với `damage` của súng (đầu vẫn là `headshot` riêng từng súng; cổ không vượt đầu):

| Cỡ đạn | Cổ | Ngực | Bụng | Tay | Chân |
|---|---|---|---|---|---|
| heavy (7.62, .300) | 1,6 | 1 | 0,95 | 0,7 | 0,8 |
| rifle (5.56) | 1,5 | 1 | 0,9 | 0,6 | 0,7 |
| light (9 mm, .45) | 1,4 | 1 | 0,85 | 0,55 | 0,6 |
| pellet (shotgun) | 1,3 | 1 | 0,9 | 0,7 | 0,75 |

Lý do: tay chân trúng đạn ít chết người hơn ngực; cổ có mạch máu lớn; đạn nặng xé mô nhiều hơn đạn súng lục; viên chì toả
đều nên ít chênh. Áo giáp chỉ che thân (ngực, bụng), không che cổ, tay, chân.

Shotgun: nhiều viên vào nhiều phần trong một phát thì cộng sát thương, giáp tính theo phần nhận nhiều nhất; có viên vào đầu
thì cả đòn tính là đầu (mũ đỡ, hạ gục bằng đầu) như cũ. Dao, va chạm, nổ, vùng độc giữ nguyên (`"body"` / `"blast"` / `"zone"`).

## 2. Lực cản và rơi đạn theo vận tốc

**Cũ.** Bay đều ở sơ tốc, rơi `g·t²/2` với `t = s / v0`.

**Mới.** Lực cản ∝ v²: `v(s) = v0·e^(−k·s)`, `t(s) = (e^(k·s) − 1) / (k·v0)`, rơi `g·t²/2`. Hệ số `k` nội suy theo sơ tốc,
từ 0,0016/m ở 350 m/s xuống 0,0007/m ở 950 m/s (giữ mốc ngoài khoảng đó). `k` lấy theo sơ tốc chứ không theo bảng loại đạn để
mọi chỗ gọi `bulletAt(o, d, velocity, s)` (server, `Core/Fire` WallScan / FireTrace / ServerHits) tự khớp mà không đổi chữ
ký hàm; giá trị gần số đo thật (5.56: thật ≈ 640 m/s ở 300 m, luật mới 691 m/s; 7.92 Kar98k thật k ≈ 0,0008, luật mới 0,00099).

Đạn pháo, rocket (`projectileAt`, `flightTime`) vẫn không cản như cũ: đạn nặng, hệ số cản nhỏ so với quãng bay; xe tăng,
cối, RPG, Hydra không đổi. `weaponDrop` (nâng thước ngắm) dùng thời gian bay có cản khi súng không có động cơ.

| Súng | v0 | k (1/m) | 100 m: v, năng lượng | rơi 100 m cũ → mới | 300 m: v, năng lượng | rơi 300 m cũ → mới |
|---|---|---|---|---|---|---|
| P92 | 360 | 0,00159 | 307, 73% | 0,38 → 0,44 | 224, 39% | 3,41 → 5,58 |
| UMP45 | 300 | 0,00160 | 256, 73% | 0,55 → 0,64 | 186, 38% | 4,91 → 8,08 |
| AKM | 715 | 0,00105 | 644, 81% | 0,10 → 0,11 | 521, 53% | 0,86 → 1,19 |
| M416 | 880 | 0,00081 | 812, 85% | 0,06 → 0,07 | 691, 62% | 0,57 → 0,73 |
| SKS | 800 | 0,00093 | 729, 83% | 0,08 → 0,08 | 606, 57% | 0,69 → 0,92 |
| Kar98k | 760 | 0,00099 | 689, 82% | 0,08 → 0,09 | 566, 55% | 0,76 → 1,03 |
| AWM | 945 | 0,00071 | 880, 87% | 0,05 → 0,06 | 764, 65% | 0,49 → 0,61 |

Kar98k ở 400 m rơi 2,04 m (cũ 1,36 m).

## 3. Sát thương giảm theo năng lượng còn lại

**Cũ.** `falloff`: đủ trong tầm `range`, giảm thẳng còn 0,5 ở 2 × tầm.

**Mới.** `damageAt = falloff × energyFactor`. `energyFactor = 1` khi đạn còn ≥ 70% động năng đầu nòng (`ENERGY_FULL`), dưới đó
`√(E / 0,7E0)`. `falloff` giữ nguyên vì nó là tầm hiệu quả của súng (đạn tản, mất ổn định), còn năng lượng là vật lý; hai thứ
nhân nhau. Đạn đủ sát thương tới: 5.56 ~220 m, 7.62x39 ~170 m, súng lục ~110 m. Áp cho người, vỏ xe (`bulletHit`) và tường.

Hệ số `falloff / damageAt` theo cự ly:

| Súng | 50 m | 100 m | 200 m | 300 m | 400 m |
|---|---|---|---|---|---|
| P92 | 0,94 / 0,94 | 0,50 / 0,50 | 0,50 / 0,44 | 0,50 / 0,37 | 0,50 / 0,32 |
| AKM | 1 / 1 | 1 / 1 | 0,59 / 0,57 | 0,50 / 0,44 | 0,50 / 0,39 |
| M416 | 1 / 1 | 1 / 1 | 0,67 / 0,67 | 0,50 / 0,47 | 0,50 / 0,43 |
| SKS | 1 / 1 | 1 / 1 | 1 / 0,99 | 0,82 / 0,74 | 0,59 / 0,49 |
| Kar98k | 1 / 1 | 1 / 1 | 1 / 0,98 | 1 / 0,89 | 1 / 0,81 |
| AWM | 1 / 1 | 1 / 1 | 1 / 1 | 1 / 0,97 | 1 / 0,90 |

## 4. Xuyên vật liệu theo BoxMat và cỡ đạn

**Cũ.** Bảng cố định: gỗ / biển báo / vữa / tôn cho xuyên (giữ 1; 0,9; 0,8…) nếu dày ≤ `PEN_THICK` (0,5 / 0,45 / 0,3 / 0,2 m);
gạch, bê tông, đá, bao cát, thép dày chặn hẳn. Độ dày không ảnh hưởng sát thương còn lại.

**Mới.** Mỗi cỡ đạn có sức xuyên tính bằng mét gỗ tương đương (`PEN_THICK`: heavy 0,75, rifle 0,6, light 0,3, pellet 0,15).
Đi qua vật liệu tốn `quãng trong khối × hệ số` (`PEN_MAT.perM`: gỗ 0,6, vữa 1, mái 1,5, gạch 2,6, bê tông 6,5) hoặc tốn cố
định với tấm mỏng thật mà hộp bản đồ vẽ dày hơn (`fixed`: biển báo 0,08, tôn / kim loại ≤ 0,12 m 0,2). Tốn ≥ sức xuyên thì găm;
không thì còn `√(1 − tốn / sức xuyên)` sát thương (mất động năng đúng phần đã tốn, sát thương theo căn năng lượng). Đá, bao
cát, thép dày, thân tàu, đường vẫn chặn hẳn. Mỗi tia vẫn xuyên tối đa 1 lớp, nảy giữ như cũ.

Phần sát thương còn lại (heavy / rifle / light / pellet); tường trên bản đồ dày 0,25 m:

| Vật liệu, dày | Cũ | Mới |
|---|---|---|
| Gỗ 0,25 | 1 / 1 / 0,7 / 0 | 0,89 / 0,87 / 0,71 / 0 |
| Gỗ 0,15 | 1 / 1 / 0,7 / 0,45 | 0,94 / 0,92 / 0,84 / 0,63 |
| Vữa 0,25 | 0,9 / 0,8 / 0,5 / 0 | 0,82 / 0,76 / 0,41 / 0 |
| Mái 0,18 | 0 | 0,80 / 0,74 / 0,32 / 0 |
| Gạch 0,25 | 0 | 0,37 / 0 / 0 / 0 |
| Bê tông 0,10 | 0 | 0,37 / 0 / 0 / 0 |
| Bê tông 0,25 | 0 | 0 |
| Tôn ≤ 0,12 | 0,9 / 0,8 / 0 / 0 | 0,86 / 0,82 / 0,58 / 0 |
| Biển báo | 1 / 1 / 0,75 / 0,5 | 0,95 / 0,93 / 0,86 / 0,68 |
| Thép 0,25, đá, bao cát | 0 | 0 |

## 5. Cân bằng: thời gian hạ địch (TTK)

Tính bằng mô phỏng (20 000 lượt, hạt cố định), 100 máu. "Trộn" là phân bố trúng giả định khi nhắm tâm người ở 50 m: đầu 10%,
cổ 5%, ngực 35%, bụng 20%, tay 15%, chân 15% (luật cũ: cổ, ngực, bụng, tay, chân đều là "thân"). "Giáp 2" là áo giáp cấp 2
+ mũ cấp 2. TTK = (số phát − 1) × 60 / rpm. Kiểm tự động: `packages/content/src/wounds.test.ts` (súng trường M416, SCAR-L,
AKM: ±20%, ngực liên tục không đổi số phát).

**50 m** (ms, cũ / mới):

| Súng | Ngực liên tục (phát) | Ngực liên tục | Trộn, không giáp | Trộn, giáp 2 |
|---|---|---|---|---|
| **M416** | 3 / 3 | 171 / 171 | 155 / 168 (+8,2%) | 233 / 247 (+6,0%) |
| **SCAR-L** | 3 / 3 | 192 / 192 | 174 / 188 (+8,2%) | 261 / 271 (+3,8%) |
| **AKM** | 3 / 3 | 200 / 200 | 170 / 161 (−5,4%) | 272 / 233 (−14,3%) |
| M249 | 3 / 3 | 160 / 160 | 145 / 147 (+1,3%) | 218 / 208 (−4,2%) |
| DP-28 | 2 / 2 | 109 / 109 | 98 / 163 (+66%) | 297 / 235 (−21%) |
| SKS | 2 / 2 | 182 / 182 | 164 / 238 (+45%) | 462 / 344 (−26%) |
| Kar98k | 2 / 2 | 1250 / 1250 | 1125 / 1060 (−5,8%) | 2130 / 1445 (−32%) |
| AWM | 1 / 1 | 0 / 0 | 0 / 437 | 1350 / 1272 (−5,8%) |
| UMP45 | 3 / 3 | 185 / 185 | 167 / 227 (+36%) | 335 / 338 (+0,9%) |
| Vector | 4 / 4 | 164 / 164 | 148 / 172 (+16%) | 248 / 246 (−0,6%) |
| P92 | 4 / 4 | 400 / 400 | 363 / 395 (+9,0%) | 605 / 582 (−3,8%) |

**300 m**: M416 trộn không giáp 311 → 408 ms (+31%), AKM 272 → 405 ms (+49%), Kar98k 1125 → 1085 ms; giáp 2: M416 −4,9%, AKM +5,4%.

Súng trường ở 50 m nằm trong ±20% (+8,2%, +8,2%, −5,4%; có giáp +6,0%, +3,8%, −14,3%). Thay đổi lớn hơn ở súng khác:
- Súng 2 phát hạ (DP-28, SKS) và AWM: một phát vào tay / chân không còn đủ, nên TTK trộn không giáp tăng; AWM không còn hạ
  một phát khi trúng tay chân (trúng ngực, bụng, cổ, đầu thì vẫn một phát).
- Địch có giáp: tay, chân, cổ không được áo giáp đỡ, nên súng nặng hạ địch có giáp nhanh hơn (Kar98k −32%).
- Ở xa (≥ 200 m), đạn mất năng lượng nên súng trường cần thêm một phát vào ngực (M416 300 m: 5 → 6 phát).

## 6. Client Unity: cái gì tự khớp, cái gì chưa

Tự khớp (cùng hàm trong Core/Combat): đường đạn (`BulletAt` dùng ở `Core/Fire` WallScan, FireTrace, ServerHits), nâng thước ngắm
(`FireRules.LiftFor` → `WeaponDrop`), xuyên (`Ballistics.Penetration`, `PenetrableBy`, `Boxes.BulletThrough`).

Chưa nối (ngoài vùng tệp của việc này, đề xuất ở báo cáo):
- `Core/Weapons/WeaponRules.HitAmount` và `Core/Fire/ServerHits.Resolve` vẫn đoán sát thương theo luật cũ (đầu / thân, `Falloff`).
  Nên đổi sang `Wounds.HitZoneOf` + `Wounds.ShotDamage`; `Core/Fire/Damage.Apply` nhận `HitZone` và dùng `Wounds.ArmorOf`.
- `Weapons/WeaponFxPool.cs` (vệt đạn, hàng đợi va chạm B-GUN-1) tính thời gian bay `len / speed`; nên dùng `BulletPhysics.BulletTime`
  cho đạn không có động cơ.
- Dấu trúng `HitMessage.kind` vẫn chỉ "head" / "body"; muốn hiện bộ phận thì thêm trường tuỳ chọn vào protocol.
