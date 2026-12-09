# PARITY-CHECKLIST — P6.2 (web → Unity)

So sánh tính năng giữa bản web (nguồn thật) và bản port Unity. Dữ liệu trạng thái lấy từ mã nguồn thực tế (không dùng `UNITY-PORT-PLAN.md` vì đã lỗi thời).

Nguyên tắc đánh giá:
- `done`: Unity đã triển khai, trích dẫn file + lớp/phương thức.
- `partial`: Unity có một phần (thiếu một số chi tiết quan trọng đối với người chơi).
- `missing`: Unity chưa có, liệt kê các từ khóa đã tìm không thấy.
- `unverified`: Không chắc chắn, không đoán.

Các nhóm: vũ khí, di chuyển, xe cłt, không quân, hải chiến, khí tài, HUD, liên lạc, phá hủy, bản đồ/hình nét, hiệu ứng, âm thanh, sảnh/meta.

## Sảnh / meta / tài khoản

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Tạo phòng / vào phòng / mã phòng | `Lobby.tsx` (joinRoom, createBattleRoom, createRoom) | `Lobby/LobbyView.cs`, `Lobby/LobbyRules.cs` | done | `Messages.createRoom`, `Messages.joinRoom`, `roomId` | Unity có sảnh Battleground, chọn chế độ, chủ phòng xuất kích. |
| Thông báo phần cứng (WebGL2 / tăng tốc) | `Lobby.tsx` (hardwareNotice) | — | missing | `webgl2`, `tier === "software"`, `hardwareNotice` | Unity không chạy trong trình duyệt, không có kiểm tra WebGL2 tương đương. Có thể N/A cho bản native, chờ chủ dự án quyết định. |
| Lưu tên người chơi localStorage | `Lobby.tsx` (loadName/saveName) | `Lobby/LobbyView.cs` (NameKey, PlayerPrefs) | done | `NAME_KEY`, `localStorage` | Lưu và đọc tên bằng PlayerPrefs khoá `tentides.name` (LobbyView.cs:21, 144, 214), cùng khoá với web. |
| Đăng nhập / đăng ký tài khoản | `account/AccountPanel.tsx`, `account/account.ts` (login, register) | — | missing | `login`, `register`, `/api/login`, `/api/register` | Không tìm thấy script C# tài khoản (chỉ có `gacha.json` dữ liệu). |
| Chơi khách (guest) | `account/AccountPanel.tsx` (setGuest) | — | missing | `guest`, `setGuest`, `status === "guest"` | Không tìm thấy. |
| Lưu phiên token localStorage | `account/account.ts` (SESSION_KEY) | — | missing | `SESSION_KEY`, `sessionToken`, `writeSession` | Không tìm thấy. |
| Nạp hồ sơ (xu, skins, equipped, pity) | `account/account.ts` (refreshProfile, /api/me) | — | missing | `/api/me`, `Profile`, `coins`, `pity` | Không tìm thấy. |
| Đăng xuất | `account/account.ts` (logout) | — | missing | `/api/logout`, `logout` | Không tìm thấy. |
| Gacha quay 1 / 10 lượt | `gacha/GachaScreen.tsx` (rollGacha) | — | missing | `rollGacha`, `/api/gacha/roll`, `GACHA.cost1` | Có `gacha.json` dữ liệu, không có logic quay/giao diện Unity. |
| Bảo hiểm pity (Sử thi / Huyền thoại) | `gacha/GachaScreen.tsx` (pity.sinceEpic, GACHA.epicPity) | — | missing | `sinceEpic`, `sinceLegendary`, `epicPity`, `legendaryPity` | Không tìm thấy. |
| Lật thẻ reveals (kinh nghiệm gacha) | `gacha/GachaScreen.tsx` (Reveal) | — | missing | `Reveal`, `flip-card`, `gachaBuildUp` | Không tìm thấy. |
| Kho skins / lắp skin cho khẩu | `gacha/GachaScreen.tsx` (InventoryTab, equipSkin) | — | missing | `equipSkin`, `/api/skins/equip`, `SkinSwatch` | Không tìm thấy. |
| Xem trước skin (CSS gradient/swatch) | `gacha/swatch.ts` (swatchBackground) | — | missing | `swatchBackground`, `SkinFinish` | Không tìm thấy. |
| Gunsmith lưu bộ phụ kiện / loadout | `account/account.ts` (saveLoadout) | — | missing | `saveLoadout`, `/api/gunsmith/save`, `WeaponLoadout` | Không tìm thấy. |
| Lắp thẻ tên / huy hiệu | `account/account.ts` (equipCard) | — | missing | `equipCard`, `/api/profile/card`, `Progress` | Không tìm thấy. |
| Cài đặt: độ nhạy chuột / ngắm / ống | `game/settings.ts` (Settings) | `Settings/GameSettings.cs` (sensitivity, adsSensitivity, scopeSensitivity) | done | `sensitivity`, `adsSensitivity`, `scopeSensitivity` | Unity có đầy đủ 3 độ nhạy. |
| Cài đặt: đảo trục dọc | `game/settings.ts` (invertY) | `Settings/GameSettings.cs` (invertY), `Input/LookController.cs` | done | `invertY` | Unity có. |
| Cài đặt: bấm 1 lần để ngắm (toggleAim) | `game/settings.ts` (toggleAim) | `Settings/GameSettings.cs` (toggleAim), `Player/PlayerMotor.cs` | done | `toggleAim` | Unity có. |
| Cài đặt: FOV | `game/settings.ts` (fov) | `Settings/GameSettings.cs` (fov) | done | `fov` | Unity có. |
| Cài đặt: làm mượt camera | `game/settings.ts` (smoothing) | `Settings/GameSettings.cs` (smoothing), `GameSettings.ComputeSmoothingTau` | done | `smoothing` | Unity có. |
| Cài đặt: nhún camera đi (headBob) | `game/settings.ts` (headBob) | `Settings/GameSettings.cs` (headBob) | done | `headBob` | Unity có. |
| Bảng cài đặt trong trận (Esc/O) | `battle/BattleHud.tsx` (SettingsPanel) | `UI/Settings/SettingsMenuController.cs`, `SettingsMenu.uxml` | done | `SettingsPanel`, `SettingsMenuController` | Unity có panel cài đặt (âm thanh, đồ hoạ, điều khiển). |
| Âm lượng tổng / SFX / ambiente / nhạc | `battle/BattleHud.tsx` (SoundSettings) | `Settings/AudioMixerVolume.cs` | done | `master`, `sfx`, `ambience`, `music` | Unity có mixer âm lượng từng nhóm. |
| Đồ hoạ: chất lượng / FPS / DPR / thích ứng | `battle/BattleHud.tsx` (GraphicsSettings) | `Settings/GraphicsRuntime.cs`, `GameSettings.cs` | done | `quality`, `fpsCap`, `maxDpr`, `adaptive` | Unity có. |

## Vũ khí / bắn súng (chế độ chiến đấu)

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Bắn (chuột trái, giữ liên thanh) | `battle/Shooter.tsx` (fire) | `Weapons/WeaponController.cs` | done | `fire`, `Messages.shot`, `gun.mag` | Unity có bắn, quản lý băng đạn. |
| Ngắm (chuột phải, bám/toggle) | `battle/Shooter.tsx` (aimHeld, aimToggle) | `Player/PlayerMotor.cs` (_currentAiming) | done | `aimHeld`, `aimToggle`, `toggleAim` | Unity có. |
| Thay đạn (R, buffer nếu bị khóa) | `battle/Shooter.tsx` (reload) | `Core/Weapons/Reload.cs` | done | `reload`, `Messages.reload`, `reloadUntil` | Unity có, giữ lần bấm R trong buffer. |
| Đổi khẩu 1–3 / dao (X) | `battle/Shooter.tsx` (switchTo) | `Weapons/WeaponController.cs` | done | `switchTo`, `Messages.switchSlot`, `slot` | Unity có. |
| Ném lattu / khói / choáng 4–6 | `battle/Shooter.tsx` (isThrown, battleThrow) | `Core/Gadgets/Throwing.cs` | done | `battleThrow`, `frag`, `smoke`, `flash` | Unity có. |
| Băng bó / hộp cứu thương 8–9 | `battle/Shooter.tsx` (heal) | `Core/Fire/FireTrigger.cs` (StartHeal), `UI/HudView.cs` (item-bandage, item-medkit) | partial | `heal`, `Messages.heal`, `bandage`, `medkit` | Có thời gian hồi và khoá nòng khi hồi (FireTrigger.cs:73–88) và HUD đếm 8 BĂNG, 9 TÚI Y TẾ (HudView.cs:1425–1426); thiếu gửi message `heal` (không có caller, chỉ có hằng Messages.g.cs:60), nên không hồi được máu. |
| Đâm dao (V) | `battle/Shooter.tsx` (melee) | `Core/Gadgets/Melee.cs`, `Gadgets/GadgetController.cs` | done | `melee`, `Messages.melee`, `Melee.Body` | Unity có, đâm từ sau lưng nhân đôi sát thương. |
| Vứt khẩu (G) | `battle/Shooter.tsx` (Messages.drop) | `Weapons/WeaponController.cs` (Drop) | done | `Messages.drop`, `drop` | Phím G (`<Keyboard>/g`) gọi `netClient.Room?.Send(MessageNames.Drop)` (WeaponController.cs:440–446). |
| Chuyển góc nhìn (T) | `battle/Shooter.tsx` (toggleCameraView) | `Player/PlayerMotor.cs` (CameraView, SetFirstPerson) | done | `toggleCameraView`, `KeyT` | Phím T (`<Keyboard>/t`) đổi `SetFirstPerson` (PlayerMotor.cs:375–377). |
| Chỉnh cự ly thước ngắm (PageUp/PageDown) | `battle/Shooter.tsx` (zeroRange) | `Weapons/WeaponController.cs` (ZeroUp/ZeroDown), `Core/Weapons/Fitting.cs` (ZeroRange) | done | `zeroRange`, `PageUp`, `PageDown`, `stance.zero` | PageUp/PageDown đổi ±100 m trong giới hạn của Fitting.ZeroRange (WeaponController.cs:450–455; Fitting.cs:89). |
| Lực dao / giật theo khẩu (recoilFor) | `battle/Shooter.tsx` (recoilFor, PUNCH) | `Core/Weapons/Recoil.cs` | done | `recoilFor`, `recoil`, `PUNCH`, `RECOIL_SCALE` | Unity có giật theo khẩu, khẩu nòng lên. |
| Độ tán (bloom): hông/ngắm, di chuyển, nhảy, cúi, sấp | `battle/Shooter.tsx` (spread) | `Core/Weapons/WeaponRules.cs` | done | `spread`, `hipSpread`, `adsSpread`, `prone` | Unity có độ tán. |
| Thước ngắm chỉnh (zero),丸 rơi (bulletDrop) | `battle/Shooter.tsx` (zeroRange, bulletDrop) | `Core/Combat/Ballistics.cs` | done | `bulletDrop`, `weaponDrop`, `zero` | Unity có. |
| Đánh dấu trúng (hitmarker) + số sát thương | `battle/Shooter.tsx` (presentMark), `BattleHud.tsx` | `UI/HitmarkerElement.cs` | done | `hit`, `hitMarker`, `armor`, `amount` | Unity có dấu trúng,Impact. |
| Xác nhận hạ (confirmKill, killstreak) | `battle/Shooter.tsx` (confirmKill), `killStreak.ts` | `Core/Destruction/KillStreak.cs` | done | `confirmKill`, `killStreak`, `KillStreak.cs` | Unity có. |
| Tốc độ bắn đúng RPM mọi khung hình | `battle/Shooter.tsx` (gun.nextShotAt lịch) | `Core/Weapons/WeaponRules.cs` | done | `nextShotAt`, `interval`, `rpm` | Unity có bắn theo lịch. |
| Minigun quay nòng rồi mới bắn | `battle/Shooter.tsx` (Minigun, streakRpm) | `Core/Fire/FireRules.cs` (StreakRpm), `Core/Fire/FireState.cs` (MinigunSpin) | done | `minigun`, `streakRpm`, `gun.spin` | Không bắn trong 450 ms quay (WeaponRules.MinigunSpinup), sau đó RPM tăng theo thời gian bắn (FireRules.cs:76–87), dùng ở FireTrigger.cs:194. |
| Nổ bằng penthet (shell reload S1897) | `battle/Shooter.tsx` (gun.shells) | `Core/Weapons/Reload.cs` | done | `shells`, `shell`, `reload` từng viên | Unity có nạp từng viên. |
| Hộp đạn kép (dual mag, lật băng nhanh) | `battle/Shooter.tsx` (dualFlip, DUAL_MAG_RELOAD) | `Core/Weapons/Reload.cs` | done | `dualFlip`, `dualMag`, `DUAL_MAG_RELOAD` | Unity có. |
| Súng im lặng (flashless, không loé lửa) | `battle/Shooter.tsx` (gun.flashless, m.s) | `Weapons/WeaponFxPool.cs` (SpawnMuzzleFx), `Weapons/WeaponViewModel.cs` (_flashless) | done | `flashless`, `suppressor`, `m.s` | Cờ flashless từ phụ kiện comp/suppressor (WeaponController.cs:664, 790) bỏ lửa đầu nòng (WeaponFxPool.cs:357) và giảm khói (:396); view model tắt flash (WeaponViewModel.cs:415). |
| Súng nã (explosive, RPG) | `battle/Shooter.tsx` (def.explosive) | `Core/Combat/BulletPhysics.cs` | done | `explosive`, `launcher`, `RPG` | Unity có. |
| Súng nã dẫn đường (tow) | `battle/Airdrops.tsx`? không; `StreakHud.tsx` (tow) | `Core/Destruction/Streaks.cs` | done | `tow`, `TOW`, `ngư lôi dẫn đường` | Unity có tên lửa dẫn đường (streak). |
| Đạn xuyên tường (penetration,箭通过 gỗ/sắt) | `battle/Shooter.tsx` (penetration, pens) | `Core/Combat/WallScan.cs` | done | `penetration`, `pens`, `WallScan` | Unity có xuyên vách. |
| Đạn nảy (ricochet) | `battle/Shooter.tsx` (ricochet) | `Core/Combat/BulletPhysics.cs` | done | `ricochet`, `RICOCHET` | Unity có. |
| Va chạm theo thời gian bay: lỗ vào và lỗ ra khi xuyên, tia nảy phụ | `game/battle/Shooter.tsx` (918–921, 969–978) | `Weapons/WeaponController.cs` (669–694, 815–818) | partial | `wallScan`, `penetration`, `flight` | Decal, hạt và âm va chạm tạo ngay lúc bắn ở điểm cuối (WeaponController.cs:669–694), kể cả với bắn của người khác (:815–818). Không có lỗ ra khi xuyên và không có trễ theo thời gian bay. Xem A16 (B-GUN-1, B-GUN-2). |
| Vệt đạn (tracers) | `battle/Effects.tsx` (Tracers) | `Weapons/WeaponFxPool.cs` | done | `tracers`, `Tracer` | Unity có vệt đạn. |
| Lửa đầu nòng (muzzle flash) | `battle/ViewModel.tsx` (MuzzleFlash) | `Weapons/WeaponFxPool.cs` | done | `muzzle`, `flash`, `MuzzleFlash` | Unity có. |
| Đèn chớp đầu nòng soi sáng | `battle/Effects.tsx` (MuzzleLights) | `Weapons/WeaponFxPool.cs` (_flashLights, 4 đèn) | done | `MuzzleLights`, `muzzleLight` | Pool 4 `Light`, bật cường độ đỉnh khi bắn rồi tắt dần (WeaponFxPool.cs:31, 671–680, 596–608). |
| Vỏ đạn văng (casings) | `battle/Effects.tsx` (Casings) | `Weapons/WeaponFxPool.cs` (SpawnCasing), `Weapons/WeaponController.cs` | done | `casings`, `Casing`, `eject` | WeaponController.cs:700–707 gọi SpawnCasing, pool tối đa 128 vỏ (WeaponFxPool.cs:29, 508). |
| Máu / vết máu (blood, sprayBlood) | `battle/Effects.tsx` (Blood), `battle/Blood.tsx` | `Weapons/WeaponFxPool.cs` (SpawnBlood) | done | `blood`, `sprayBlood`, `Blood` | Khi đạn trúng người gọi SpawnBlood, có phân biệt headshot (WeaponController.cs:687; WeaponFxPool.cs:468). |
| Lỗ đạn / decals (BulletHoles) | `battle/Effects.tsx` (BulletHoles) | `Settings/DecalLibrary.cs`, `Settings/DecalPool.cs` | done | `bulletHoles`, `DecalLibrary`, `DecalPool` | Unity có decals lỗ đạn. |
| Nhiệt nòng: khí nóng méo hình, khói đầu nòng | `game/battle/BarrelFx.tsx` (158), `game/battle/barrelHeat.ts` | `Core/Weapons/BarrelHeat.cs` (đã port) | missing | `barrelHeat`, `BarrelFx`, `heat` | Lớp Core có nhưng không có nơi gọi (grep `BarrelHeat` ngoài file định nghĩa không ra kết quả). Xem A15 (B-GUN-4). |
| Khí tài: tiêm (syringe) | `battle/gadgets.ts` (syringe) | `Gadgets/GadgetController.cs` (UseValues.Syringe), `Core/Movement/MovementStep.cs` | done | `syringe`, `inject`, `GadgetGate` | Gửi use `syringe` (GadgetController.cs:469); hiệu lực chạy nhanh qua gear.boost (PlayerMotor.cs:523; MovementStep.cs:301). |
| Khí tài: nã M203 | `battle/gadgets.ts` (m203) | `Core/Gadgets/Throwing.cs` | done | `m203`, `M203`, `Messages.gadget` | Unity có. |
| Khí tài: ống nhòm (binoculars, đánh dấu) | `battle/gadgets.ts` (binoculars, SPOT) | `Core/Gadgets/Spot.cs` | done | `binoculars`, `Spot`, `SPOT.zoom` | Unity có ống nhòm đánh dấu. |
| Khí tài: hộp đạn (ammobox) | `battle/gadgets.ts` (ammobox) | `Gadgets/GadgetController.cs` (case ammobox), `Gadgets/DeployableModelBuilder.cs` | done | `ammobox`, `ammoBox` | Xem trước và đặt hộp đạn (GadgetController.cs:508, 587–589); mô hình theo phe (DeployableModelBuilder.cs:77–79, 174). |
| Khí tài: bao cát (sandbag) | `battle/gadgets.ts` (sandbag) | `Core/Gadgets/Deploy.cs` | done | `sandbag`, `Sandbag`, `Deploy` | Unity có bao cát. |
| Khí tài: mìn chống tăng (atmine) | `battle/gadgets.ts` (atmine) | `Core/Gadgets/Deploy.cs` | done | `atmine`, `mine`, `Messages.placeMine` | Unity có mìn. |
| Khí tài: sửa xe (repair) | `battle/gadgets.ts` (repair) | `Core/Gadgets/Repair.cs` | done | `repair`, `repairTarget`, `GadgetGate` | Unity có sửa xe. |
| Khí tài: Adrenaline | `battle/GadgetHud.tsx` (boost, ADRENALINE) | `Core/Movement/MovementStep.cs` (ADRENALINE_SPEED); HUD `Gadgets/GadgetHudController.cs` không có | partial | `adrenaline`, `ADRENALINE`, `boost` | Hiệu ứng chạy nhanh có (MovementStep.cs:301) nhưng thiếu thanh Adrenaline trên HUD khí tài (web GadgetHud.tsx:87 `boost > 0`); không có chuỗi `boost` trong Gadgets/. |
| Cooldown khí tài | `battle/gadgets.ts` (readyAt, GADGETS[id].cooldown) | `Core/Gadgets/GadgetGate.cs` | done | `readyAt`, `cooldown`, `GadgetGate` | Unity có cooldown. |

## Di chuyển / nhân vật

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Đi bộ / chạy (Shift) | `game/LocalPlayer.tsx`, `input.ts` | `Player/PlayerMotor.cs` | done | `sprinting`, `Shift`, `move` | Unity có đi/chạy. |
| Ngồi xổm (C) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `crouching`, `KeyC` | Unity có. |
| Nằm sấp (Z) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `prone`, `KeyZ` | Unity có. |
| Nghiêng người (Q/E) | `game/LocalPlayer.tsx` (LEAN) | `Core/Character/Gait.cs`, `HitBody.cs` | done | `lean`, `LEAN_SIDE`, `Q`, `E` | Unity có nghiêng. |
| Nhảy (Space) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `jump`, `Space` | Unity có. |
| Trượt (cúi khi chạy) | `CommandCenter.tsx` (phím C) | `Core/Movement/MovementStep.cs` (Slide), `Player/PlayerMotor.cs` (Crouch) | done | `slide`, `crouch` run | Cúi khi đang chạy bắt đầu trượt với tốc độ × BATTLE_SLIDE_BOOST 1,3 (MovementStep.cs:667–672); phím C ở PlayerMotor.cs:466. |
| Nhìn/thân (view, look) | `game/input.ts` (view, look) | `Input/LookController.cs` | done | `view`, `look`, `yaw`, `pitch` | Unity có. |
| Làm mượt camera (smoothing) | `game/settings.ts` (smoothing) | `Settings/GameSettings.ComputeSmoothingTau` | done | `smoothing`, `tau` | Unity có. |
| Quán tính súng / chin lắc (ViewModel) | `battle/ViewModel.tsx` (inertia, bob) | `Core/Weapons/ViewInertia.cs` | done | `inertia`, `bob`, `ViewInertia` | Unity có quán tính, lắc theo bước. |
| Hít thở nín thở khi ngắm (Shift) | `battle/Shooter.tsx` (updateSteady) | `Core/Weapons/WeaponRules.cs` | done | `holding`, `breath`, `Shift` | Unity có nín thở. |
| Giật màn hình khi bị bắn (hitStop) | `battle/runtime.ts` (hitStop) | — | missing | `hitStop`, `stopHit` | Không có mã tương đương: grep `hitStop`, `stopHit`, `hitstop`, `Time.timeScale` trong apps/unity/Assets/Scripts không có kết quả; web khựng súng trên tay khi hạ bằng súng khoá nòng (ViewModel.tsx:284–285). |

## Xe cłt (đất)

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Xe tăng: lái W/S/A/D, tháp chuột, pháo trái/phải | `battle/Vehicles.tsx` (TankDriver) | `Vehicles/VehicleController.cs` | done | `tank`, `turret`, `pitch`, `tankFire` | Unity có lái xe tăng. |
| Xe tăng: kính ngắm pháo thủ (chuột phải/Q) | `battle/Vehicles.tsx` (drive.zoom) | `Vehicles/VehicleController.cs` | done | `zoom`, `tankHud.zoom` | Unity có. |
| Xe tăng: nạp đạn, hitzone tháp | `battle/Vehicles.tsx` (drive.readyAt, TANK.reload) | `Vehicles/VehicleController.cs` | done | `reload`, `tankHud.reload` | Unity có. |
| Xe tăng: xích đứt (chỉ quay tại chỗ) | `battle/Vehicles.tsx` (v.tracks) | `Vehicles/VehicleController.cs` | done | `tracks`, `xích đứt` | Unity có. |
| Xe tăng: va chạm với xe khác, наклон theo dốc | `battle/Vehicles.tsx` (tiltX/tiltZ) | `Vehicles/VehicleController.cs`, `Core/Vehicles/VehicleDrive.cs` | done | `tilt`, `blocked`, `vehicleStep` | Unity có. |
| Hình xe tăng (thân, xích, tháp, nòng) | `battle/Vehicles.tsx` (TankModel) | `Vehicles/VehicleModelBuilder.cs` | done | `TankModel`, `hull`, `turret` | Unity có mô hình. |
| Wreck fire xe tăng nổ | `battle/Vehicles.tsx` (WreckFire) | `Vehicles/VehicleWorld.cs` | done | `WreckFire`, `wreck` | Unity có lửa xác xe. |
| Xe trinh sát (jeep): 4 ghế, đại liên | `battle/Carriers.tsx` (JeepModel) | `Vehicles/VehicleController.cs` | done | `jeep`, `JeepModel`, `HMG` | Unity có. |
| Thuyền tuần tra (boat): đại liên mũi | `battle/Carriers.tsx` (BoatModel) | `Vehicles/VehicleController.cs` | done | `boat`, `BoatModel` | Unity có. |
| Xuồng cao tốc (rhib): phao hơi, lướt nước | `battle/Carriers.tsx` (RhibModel) | `Vehicles/VehicleController.cs` | done | `rhib`, `RhibModel`, `spray` | Unity có. |
| Đa liên cửa hông (trên xe/đảo) | `battle/Carriers.tsx` (MountedGun) | `Vehicles/VehicleController.cs` | done | `MountedGun`, `HMG`, `fireMounted` | Unity có. |
| Vào / rời xe (F, 1–5 đổi ghế) | `battle/Carriers.tsx`, `SquadHud.tsx` | `Vehicles/VehicleController.cs` | done | `vehicleSeat`, `F`, `1–5` | Unity có. |
| Thông báo lên xe gần (TankPrompt) | `battle/SquadHud.tsx` (TankPrompt) | `Vehicles/VehicleController.cs` dòng 261, `Vehicles/VehicleUtils.cs` (EnterPrompt) | done | `PromptText`, `EnterPrompt` | HUD hiện "[E / F] …" khi đứng gần xe (Claude Code sửa lại kết luận của K3). |
| HUD xe tăng (máu, nạp, tốc độ, tâm ngắm) | `battle/SquadHud.tsx` (TankHud) | `Vehicles/VehicleHudController.cs` | done | `TankHud`, `tankHud`, `VehicleHudSnapshot` | Unity có HUD xe tăng. |

## Không quân (trực thăng)

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Trực thăng: bay W/S/A/D/Q/E/Space/Shift | `battle/Heli.tsx` (HeliSeat) | `Air/HeliController.cs`, `Core/Air/HeliFlight.cs` | done | `heli`, `HeliFlight.Step`, `W`, `S` | Unity có bay trực thăng. |
| Trực thăng: bắn rocket mũi | `battle/Heli.tsx` (rocket, tankFire) | `Air/HeliController.cs`, `Core/Air/HeliWeapons.cs` | done | `rocket`, `nextRocket`, `HeliWeapons` | Unity có. |
| Trực thăng: súng máy cửa hông (xạ thủ) | `battle/Heli.tsx` (gunner, door gun) | `Air/HeliController.cs` | done | `gunner`, `door gun`, `mountMuzzle` | Unity có. |
| Trực thăng: phóng sáng (X, flare) | `battle/Heli.tsx` (heliFlare) | `Air/HeliController.cs` | done | `flare`, `heliFlare`, `FlareCooldown` | Unity có. |
| Trực thăng: đổi ghế 1–4, nhảy ra (F) | `battle/Heli.tsx` (vehicleSeat) | `Air/HeliController.cs` | done | `vehicleSeat`, `seat`, `KeyF` | Unity có. |
| Trực thăng: camera buồng lái / sau đuôi (C) | `battle/Heli.tsx` (cockpit) | `Air/HeliController.cs` | done | `cockpit`, `KeyC` | Unity có. |
| Trực thăng: cảnh báo bị khoá (còi, HUD) | `battle/Heli.tsx` (alert, playCockpitWarning) | `Air/AirHudController.cs` (ô khoá AA, dòng 319–331), `Core/Air/AirSpec.cs` (IglaLock, dòng 100) | partial | `alert`, `IglaLock`, `playCockpitWarning` | HUD có cảnh báo khoá (AirHudController.cs:319–331), nhưng không có còi: thư mục Air/ không gọi AudioEngine, không có `playLockBeep` (air.ts:114) hay `playCockpitWarning` (air.ts:126). Xem A2 (B-AUD-5). |
| Trực thăng: IGLA tên lửa khoá máy bay | `battle/Heli.tsx` (IGLA) | `Air/AirClient.cs` | done | `IGLA`, `igla`, `missile` | Unity có IGLA. |
| Trực thăng: réarm tại tàu sân bay | `battle/Heli.tsx` (rearm, HeliSpec.RearmEvery) | `Core/Air/AirSim.cs` | done | `rearm`, `rockets`, `flares`, `RearmRadius` | Unity có réarm. |
| Vệt tên lửa, pháo sáng (AirFx) | `battle/Heli.tsx` (useAirFx) | `Air/AirFxPool.cs` | done | `airFx`, `flare`, `missile`, `AirFxPool` | Unity có. |

## Hải chiến (naval)

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Hải chiến 3v3, hai chiến hạm | `CommandCenter.tsx` (naval mode) | `Game/MatchRules.cs`, `MatchFlow.cs` | done | `naval`, `ModeNaval`, `3v3` | Unity có chế độ naval. |
| Lái tàu: tay chuông máy (throttle), bánh lái (rudder) | `battle/naval/NavalControl.tsx` | `Naval/NavalController.cs` | done | `throttle`, `rudder`, `navalHelm` | Unity có. |
| Tàu ngầm: lặn/nổi (C), nông/sâu (Q/E) | `battle/naval/NavalControl.tsx` | `Naval/NavalController.cs` | done | `dive`, `KeyC`, `depth`, `submarine` | Unity có. |
| Pháo chính (bbGun/ddGun) với hỗ trợ ngắm, bóng đón đầu | `battle/naval/NavalControl.tsx` (gunSight) | `Naval/NavalController.cs` | done | `bbGun`, `ddGun`, `gunSight`, `aimAssist` | Unity có Elip tản đạn, bóng đón đầu. |
| Phòng không (aa), đánh trúng máy bay/tên lửa | `battle/naval/NavalControl.tsx` (aa) | `Naval/NavalController.cs` | done | `aa`, `phòng không`, `aaVolley` | Unity có. |
| Ngư lôi (torpedo), ngư lôi dẫn đường (gtorpedo) | `battle/naval/NavalControl.tsx` (torpedo) | `Naval/NavalController.cs` | done | `torpedo`, `gtorpedo`, `torpedoLead` | Unity có. |
| Tên lửa (missile), máy bay (jet/pilot) | `battle/naval/NavalControl.tsx` (missile, pilot) | `Naval/NavalController.cs` | done | `missile`, `jet`, `pilot`, `catapult` | Unity có. |
| Bom chìm (depth), mồi nhử (decoy) | `battle/naval/NavalControl.tsx` (depth, decoy) | `Naval/NavalController.cs` | done | `depth`, `decoy`, `navalFire` | Unity có. |
| Dập lửa trên tàu (giữ F) | `battle/naval/NavalControl.tsx` (extinguish) | `Naval/NavalController.cs` | done | `extinguish`, `fire`, `dousing` | Unity có. |
| Đánh dấu tàu địch trên màn hình | `battle/naval/NavalControl.tsx` (markEnemy) | `Naval/NavalController.cs` | done | `markEnemy`, `enemy` | Unity có. |
| Hư hỏng bộ phận tàu (parts, cháy, hỏng) | `battle/naval/ShipDamage.tsx`, `NavalHud.tsx` | `Naval/NavalWorld.cs`, `Naval/NavalFxPool.cs` | done | `parts`, `fires`, `hỏng`, `wreckMarks` | Unity có vết cháy sém, lỗ thủng, thrust. |
| Tau chìm (nổ dây chuyền, cột khói) | `battle/naval/NavalFx.tsx` (startSink) | `Naval/NavalFxPool.cs`, `Ships.tsx` | done | `sink`, `startSink`, `fireball` | Unity có chìm tàu. |
| Đạn pháo bay cầu vồng, cột nước | `battle/naval/NavalFx.tsx` (shells, splash) | `Naval/NavalFxPool.cs` | done | `shell`, `splash`, `waterColumn` | Unity có. |
| HUD tàu: thẻ máu hai phe, trạng thái bộ phận | `battle/naval/NavalHud.tsx` (ShipCard, OwnShip) | `Naval/NavalHudController.cs` | done | `ShipCard`, `OwnShip`, `nv-station` | Unity có HUD tàu. |
| Âm thanh máy tàu / máy bay | `battle/naval/NavalSounds.tsx` | — | missing | `shipEngineSound`, `planeEngineSound`, `naval.ts` | Không có vòng âm thanh động cơ tàu hoặc máy bay: grep `ship`, `boat`, `naval`, `plane` trong Audio/ và Naval/ không khớp; web: naval.ts:56 (shipEngineSound), :134 (planeEngineSound). |

## HUD giao diện trận

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Thân máu, giáp, mũ (Vitals) | `battle/BattleHud.tsx` (Vitals) | `UI/HudView.cs`, `UI/HudModel.cs` | done | `Vitals`, `b-vitals`, `armor`, `helmet` | Unity có. |
| Thanh máu máu / giáp theo cấp | `battle/BattleHud.tsx` (ARMOR, HELMETS) | `UI/HudView.cs` | done | `armor`, `helmet`, `lv` | Unity có. |
| Súng và đạn (b-slot, b-ammo) | `battle/BattleHud.tsx` (Vitals) | `UI/HudView.cs` | done | `b-slot`, `b-ammo`, `mag` | Unity có. |
| Tiền trong trận (b-money, cửa hàng B) | `battle/BattleHud.tsx` (k.money) | `UI/HudView.cs` (_moneyValue), `Game/HudBinder.cs` | done | `money`, `b-money`, `$` | Tiền lấy từ `k.money` (HudBinder.cs:197) và hiển thị khi đổi (HudView.cs:1508–1514). |
| Cửa hàng trong trận (B, BuyMenu) | `battle/BattleHud.tsx` (BuyMenu) | — | missing | `BuyMenu`, `battleBuy`, `/api/buy` | Chỉ có hằng `Messages.Buy` (Core/Protocol/Messages.g.cs) và phím BuyMenu (TenTidesInput.cs, mục cài đặt "Mở cửa hàng"); không có mã mở menu hoặc gửi buy. Trạng thái cũ `partial` dựa trên protocol, không có tính năng. |
| Bảng điểm (Tab, Scoreboard) | `battle/BattleHud.tsx` (Scoreboard) | `Comms/CommsScoreboard.cs` | done | `Scoreboard`, `b-score`, `Tab` | Unity có bảng điểm 2 phe K/D/Ping. |
| Tâm ngưỡng (crosshair, khoảng hở theo độ tán) | `battle/BattleHud.tsx` (Reticle) | `UI/HudModel.cs` (ComputeCrosshairGapPx) | done | `crosshair`, `spread`, `ComputeCrosshairGapPx` | Unity có. |
| Dấu trúng / sát thương (hit, dmg) | `battle/BattleHud.tsx` (Reticle) | `UI/HitmarkerElement.cs` | done | `hit`, `dmg`, `b-hitmark` | Unity có. |
| Đầu lâu hạ dưới tâm (viền vàng khi trúng đầu) | `game/battle/KillSkulls.tsx` (29), `game/battle/BattleHud.tsx` (1207) | `Destruction/StreakController.cs` (callout chuỗi hạ, dòng 62–88) | missing | `KillSkulls`, `skull` | Chỉ có callout chuỗi hạ, không có dấu đầu lâu khi trúng đầu. Xem A14 (B-UI-1). |
| Hướng bị bắn (hurtBox, b-hurt) | `battle/BattleHud.tsx` (hurts) | `Camera/CameraDirector.cs` (EmitHurt) | partial | `hurts`, `hurtBox`, `b-hurt` | Có xung camera từ điểm gốc đòn đánh (CameraDirector.cs:474–526); thiếu chỉ báo hướng bị bắn trên HUD, web vẽ bằng `hurtBox` quanh tâm (BattleHud.tsx:243–275). |
| Máu thấp (b-lowhp) | `battle/BattleHud.tsx` | `UI/HudView.cs` (lowhp-vignette) | done | `lowHp`, `b-lowhp` | Vignette hiện khi HP < 30 (HudView.cs:1325–1335), cùng ngưỡng web (BattleHud.tsx:308). |
| Áp chế khi đạn sượt (mép tối, mờ) | `game/battle/Suppression.tsx`, gắn ở `game/battle/BattleHud.tsx` (1209) | — | missing | `suppression`, `suppressed` | Không có: grep `suppress` trong UI/ không ra kết quả. Xem A13 (B-GUN-7). |
| La bàn (Compass) | `battle/BattleHud.tsx` (Compass) | `UI/HudView.cs` | done | `compass`, `Compass` | Unity có la bàn B/Đ/N/T. |
| Bản đồ nhỏ (BattleMinimap) | `battle/BattleHud.tsx` (BattleMinimap) | `UI/MinimapElement.cs` | done | `BattleMinimap`, `b-map`, `minimap` | Unity có bản đồ nhỏ, cờ, đồng đội, xe, airdrop. |
| Bản đồ lớn (M) | `battle/BattleHud.tsx` (bigMap) | `UI/MinimapElement.cs` | done | `bigMap`, `M` | Unity có bản đồ lớn. |
| Vùng an toàn (zone, next zone) | `battle/BattleHud.tsx` (OutsideZone, zone) | `UI/HudView.cs` | done | `zone`, `OutsideZone`, `bm-zone` | Unity có vùng an toàn. |
| Airdrop notice + dấu bản đồ | `battle/battle/Airdrops.tsx` (AirdropNotice, AirdropMarks) | `Destruction/Airdrop.cs` | done | `airdrop`, `AirdropNotice`, `bm-drop` | Unity có. |
| Kill feed | `battle/BattleHud.tsx` (KillFeed) | `UI/HudView.cs` | done | `killFeed`, `b-feed` | Unity có kill feed. |
| Topbar (còn sống, hạ, zone, thời tiết, đồng hồ) | `battle/BattleHud.tsx` (TopBar) | `UI/HudView.cs` | done | `TopBar`, `aliveCount`, `kills` | Unity có. |
| Nút cài đặt (O, SettingsButton) | `battle/BattleHud.tsx` (SettingsButton) | `UI/Settings/SettingsMenuController.cs` | done | `SettingsButton`, `KeyO` | Unity có. |
| Màn gục / thắng (DeathAndWin) | `battle/BattleHud.tsx` (DeathAndWin) | `UI/HudView.cs` | done | `DeathAndWin`, `b-end`, `winner` | Unity có. |
| Killcam (chiếu lại kẻ hạ) | `battle/battle/Killcam.tsx` | `Comms/KillcamController.cs`, `Core/Comms/ReplayBuffer.cs` | done | `Killcam`, `killcamSkip`, `ReplayBuffer` | Unity có killcam. |
| Xem trận (spectator, free cam Q/E/Space) | `battle/battle/Spectator.tsx` | `Comms/SpectatorController.cs` | done | `Spectator`, `freeCam`, `cycleSpectate` | Unity có xem trận. |
| Băng rôn kẻ hạ (KillerBanner) | `progress/BattleProgress.tsx` (KillerBanner) | `UI/HudView.cs` (_killerBanner) | done | `KillerBanner`, `b-killer` | Hiện khi đã chết, có tên kẻ hạ và cấp bậc (HudView.cs:1593–1623); dữ liệu từ HudBinder.cs:118. |
| Dòng XP (+100 XP, lên quân hàm) | `progress/BattleProgress.tsx` (XpFeed) | — | missing | `XpFeed`, `b-xp`, `rankup` | Không tìm thấy `XpFeed`, `rankup`, `b-xp` hay mã cộng XP trong UI Unity; chỉ có RankName của băng rôn (HudModel.cs:100). |
| Squad HUD (máu đội, vai trò, lệnh Y/I/H) | `battle/SquadHud.tsx` | `UI/HudView.cs` (squad-panel) | done | `SquadHud`, `b-squad`, `ORDER_LABEL` | Unity có squad HUD. |
| Nhập xác máy (1–5, F) | `battle/SquadHud.tsx` (possess) | `Core/Comms/Squad.cs` | done | `possess`, `Messages.possess` | Unity có. |
| Tank HUD | `battle/SquadHud.tsx` (TankHud) | `Vehicles/VehicleHudController.cs` | done | `TankHud`, `tankHud` | Unity có. |
| Comms HUD (bộ đàm radio, vòng khẩu lệnh) | `battle/CommsHud.tsx` | `Comms/CommsHudController.cs` | done | `CommsHud`, `radio`, `RADIO_KEY` | Unity có bộ đàm, vòng khẩu lệnh. |
| Ping wheel (chuột giữa, đánh dấu) | `battle/CommsHud.tsx` (PingWheel) | `Comms/CommsHudController.cs` | done | `pingWheel`, `PingWheel`, `chuột giữa` | Unity có. |
| Dấu ping trên bản đồ nhỏ | `battle/CommsHud.tsx` (PingMarks) | `UI/MinimapElement.cs` | done | `PingMarks`, `bm-ping` | Unity có. |
| Streak HUD (UAV, pháo, thùng, pip, máy tính bảng) | `battle/StreakHud.tsx` | `Destruction/StreakHudController.cs` | done | `StreakHud`, `streak-pip`, `streak-menu` | Unity có. |
| War HUD (vé quân, cờ A–G, chiếm cờ) | `battle/WarHud.tsx` (WarTop, CaptureBar) | `UI/HudView.cs` | done | `WarTop`, `CaptureBar`, `w-top`, `w-flags` | Unity có. |
| Deploy (hồi sinh chọn lớp/chỗ) | `battle/WarHud.tsx` (Deploy) | `UI/HudView.cs` | done | `Deploy`, `respawn`, `Messages.respawn` | Unity có. |
| Lệnh chỉ huy chiến trường (WarCommand, M) | `battle/WarCommand.tsx` | `Comms/WarCommandController.cs` (phím Map, dòng 181–220; gửi + MessageValidator, dòng 402), `Comms/WarCommandModel.cs` (luật quyền dòng 88, chọn/giao lệnh dòng 299–420), `Comms/WarCommandMapElement.cs` (bản đồ Painter2D), `UI/Hud/Resources/WarCommand.uxml` | done | `WarCommand`, `warCommand`, `Messages.warCommand` | Phím M (gán "Map") mở bản đồ lớn: kéo trái chọn, phải giao đánh chiếm (kéo tô vùng 12–60 m), Shift+phải nấp giữ, A/Q/X. Chỉ người thật còn sống, chế độ war, đang trận/chuẩn bị. Nối vào CommsController.cs:130. Test: `Tests/EditMode/War/WarCommandTests.cs`. Ảnh: scratchpad par/war/war_command_map.png. Chưa thử trong trận thật (cần Claude kiểm). |
| Làm mới bản đồ chỉ huy (clearOrders) | `battle/WarCommand.tsx` | `Comms/WarCommandModel.cs` (ClearOrders dòng 208, ResetAll dòng 216), `Comms/WarCommandController.cs` (dòng 156 rời phòng, dòng 189 hết trận) | done | `clearOrders` | Lệnh đã vẽ bị quên khi hết trận (phase rời prep/battle) và khi rời phòng; lệnh mới lấy lính khỏi lệnh cũ, lệnh hết lính thì xoá. Test `Controller_ClosesOnEscapeDeathAndMatchEnd_AndClearsOrdersAtMatchEnd`, `NewOrderTakesSoldiersFromOldOrder_EmptyOrderIsRemoved`. |

## Liên lạc / đội

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Lớp lính (assault/recon/support/engineer) | `battle/GadgetHud.tsx` (ClassPicker, CLASSES) | `Core/Gadgets/Classes.cs` | done | `CLASSES`, `ClassPicker`, `pickClass` | Unity có lớp lính. |
| Khí tài theo lớp (gadgets) | `battle/GadgetHud.tsx` (gadgetSlots) | `Core/Gadgets/Classes.cs` | done | `gadgets`, `gadgetSlots` | Unity có. |
| Biểu tượng lớp trên bảng điểm | `battle/GadgetHud.tsx` (ClassIcon) | `UI/HudView.cs` | done | `ClassIcon`, `b-team-dot` | Unity có. |

## Phá hủy / hiệu ứng

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Nổ (fireball, shockwave, embers) | `battle/Effects.tsx` (Blasts) | `Destruction/DestructionWorld.cs` | done | `blast`, `fireball`, `boom` | Unity có. |
| Cột khói sau nổ (plumes) | `battle/Effects.tsx` (Plumes) | `Destruction/DestructionWorld.cs` | done | `plume`, `khói cột` | Unity có. |
| Mảnh vỡ (debris) | `battle/Effects.tsx` (Debris) | `Destruction/DebrisPool.cs` | done | `debris`, `DebrisPool` | Unity có. |
| Vết cháy sém / lỗ thủng tàu | `battle/naval/ShipDamage.tsx` | `Naval/NavalWorld.cs`, `Naval/NavalFxPool.cs` | done | `scorch`, `hole`, `wreckMarks` | Unity có vết hư hại tàu. |
| Vũ khí cố định: ổ đại liên (hmg_nest) | `battle/Emplacements.tsx` | `Vehicles/VehicleController.cs` | done | `hmg_nest`, `NestModel` | Unity có. |
| Vũ khí cố định: cối 82mm (mortar) | `battle/Emplacements.tsx` | `Core/Vehicles/Mortar.cs`, `Vehicles/VehicleController.cs` | done | `mortar`, `mortarFire`, `mortarImpact` | Unity có cối, điểm rơi dự đoán. |
| Hộp tiếp đạn (ammobox) | `battle/Deployables.tsx` | `Gadgets/DeployablesWorld.cs`, `Gadgets/DeployableModelBuilder.cs` | done | `ammobox`, `Deployables` | Mô hình hộp đạn theo phe (DeployableModelBuilder.cs:77–79, 174); nhận tiếp tế qua GadgetController.cs:723 và GadgetHudController.cs:252. |
| Zona tường an toàn (zone wall) | `battle/Effects.tsx` (ZoneWall) | `Comms/ZoneWallView.cs` (Step dòng 104, mesh dòng 249), `Map/ZoneMath.cs` (WallVisible dòng 29, ZoneSmoother dòng 67), `Shaders/Zone/Resources/TenTidesZoneWall.shader` | done | `ZoneWall`, `zone wall` | Trụ 128 đoạn trong suốt (URP, không ghi độ sâu, ép sát mặt phẳng xa như web), bán kính làm mượt giữa các gói. Chỉ solo/squad khi phase battle và 0,5 < r < 1000 (war không vẽ, như web). Tự gắn từ CommsController.cs:131. Test: `Tests/EditMode/War/ZoneTests.cs`. Ảnh: par/war/zone_*.png. |
| Đường vòng kế tiếp (NextZone) | `battle/Effects.tsx` (NextZone) | `Comms/ZoneWallView.cs` (UpdateRing dòng 144), `Map/ZoneMath.cs` (RingVisible dòng 35), `Shaders/Zone/Resources/TenTidesZoneLine.shader`, `UI/MinimapElement.cs` (NextZone, giữ nguyên) | done | `NextZone`, `z.nr` | Vòng trắng 160 đoạn bám mặt đất (độ cao Terrain, kẹp ≥ 0, +0,6 m) bằng LineRenderer; minimap vẫn có vòng riêng. Test `Step_NextRing_HugsGroundWithLiftAndClampsSea`. |
| Bom khói (smoke shell) | `battle/SmokeShell.tsx` | `Destruction/DestructionWorld.cs` | done | `smoke`, `smokeShell`, `SmokeState` | Unity có. |
| Mìn của mình (myMines) | `battle/Effects.tsx` (MyMines) | `Destruction/DestructionWorld.cs` | done | `myMines`, `mineClick` | Unity có. |
| Granade đang bay (Grenades) | `battle/Effects.tsx` (Grenades) | `Destruction/DestructionWorld.cs` | done | `projectiles`, `grenade` | Unity có. |

## Bản đồ / hình nét / môi trường

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Bản đồ: Normandy, Verdun, Stalingrad, Alamein, Dien Bien, Pha Din | `CommandCenter.tsx` (WAR_MAP_LIST) | `Core/MapGen/*Map.cs`, `WarMaps.cs` | done | `NormandyMap`, `VerdunMap`, `StalingradMap`, `AlameinMap`, `DienBienMap`, `PhaDinMap` | Unity có 6 bản đồ. |
| Bản đồ Pha Đin (súng bắn tỉa) | `Game.tsx` (sniperMap) | `Core/MapGen/PhaDinMap.cs` | done | `PhaDinMap`, `phadin` | Unity có. |
| HeightField / địa hình | `game/terrainField.ts` | `Core/MapGen/HeightField.cs` | done | `heightField`, `heightAt` | Unity có. |
| Cỏ / cây / thực vật | `game/Trees.tsx`, `game/Vegetation.tsx` | `Grass/GrassField.cs`, `Map/MapVegetation.cs` | done | `grass`, `vegetation`, `Trees` | Unity có. |
| Bóng tĩnh (static shadows) | `game/StaticShadows.tsx` | `Grass/GrassBake.cs` | done | `staticShadow`, `StaticShadow` | Unity có. |
| Ánh sáng / chu kỳ ngày đêm | `game/DayCycle.tsx` | `Atmosphere/AtmosphereWeather.cs` | done | `dayCycle`, `AtmosphereWeather` | Unity có. |
| Sương mù / thời tiết | `game/Weather.tsx` | `Atmosphere/AtmosphereWeather.cs` | done | `weather`, `fog`, `storm` | Unity có. |
| Nước / biển | `game/Water.tsx` | `Naval/NavalOcean.cs` | done | `water`, `NavalOcean` | Unity có nước/biển. |
| Mặt đáy tàu / boong đi theo tàu | `game/naval/navalRuntime.ts` (carryAt, deckOfState) | `Core/Naval/NavalDeck.cs` | done | `carryAt`, `deckOfState`, `shipUnder` | Unity có người đứng trên boong tàu. |
| Giọt mưa trên kính (trong xe, trực thăng) | `game/RainGlass.tsx`, gắn ở `game/Game.tsx` (346) | — | missing | `RainGlass`, `raindrop` | Không có. Xem A17 (B-VIS-4). |
| Tia nắng (god rays) | `game/GodRays.tsx`, `game/postFx.ts` (118) | — | missing | `GodRays`, `godRay` | Không có. Xem A18 (B-VIS-6). |

## Âm thanh

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Tiếng súng (playGunshot) | `game/sound/guns.ts` | `Audio/AudioEngine.cs` | done | `gunshot`, `playGunshot` | Unity có tiếng súng. |
| Tiếng nổ (playExplosion) | `game/sound/guns.ts` | `Audio/AudioEngine.cs` | done | `explosion`, `playExplosion` | Unity có. |
| Tiếng máy xe / tàu | `game/sound/motors.ts`, `game/sound/naval.ts` | `Audio/AudioEngine.cs` (CreateLoop, dòng 1078) | missing | `engine`, `motor`, `shipEngine`, `CreateLoop` | Không có vòng động cơ: `CreateLoop` chỉ được gọi trong Tests/EditMode/AudioSystemTests.cs:260; Vehicles/ và Naval/ không tham chiếu AudioEngine. Xem A1 (B-AUD-4). |
| Tiếng cánh trực thăng | `game/sound/air.ts` (rotorSound) | `Audio/AudioEngine.cs` (CreateLoop, dòng 1078) | missing | `rotorSound`, `heli` | Không có vòng cánh: Air/ không gọi AudioEngine. Xem A1 (B-AUD-4). |
| Đạn rít qua đầu / onomatopoeia (flyby) | `game/sound/acoustics.ts` (flybyTiming) | `Weapons/WeaponController.cs` (TryComputeWhiz, dòng 887–910; cờ `supersonic: true` dòng 810), `Audio/AudioEngine.cs` (PlayBulletWhiz, dòng 1027–1036) | partial | `flyby`, `whiz`, `acoustics` | Chỉ có tiếng cho đạn siêu thanh. Đạn cận âm hoặc giảm thanh không phát gì (TryComputeWhiz trả false, WeaponController.cs:903). Có một mẫu `bullet_crack`, không có tiếng vút cận âm. Xem A3 (B-AUD-7). |
| Âm môi trường / gió mưa | `game/sound/environment.ts` | `Audio/AudioEngine.cs` (phân loại môi trường, bus Ambience) | partial | `environment`, `ambience` | Có phân loại môi trường âm (AudioEngine.cs:439) và bus Ambience (AudioTypes.cs); thiếu vòng gió và mưa (web Soundscape.tsx:530–532, 597). |
| Giọng nói / voice chat | `game/voice/VoiceChat.tsx` | — | missing | `voiceChat`, `voice` | Chỉ có tên message `voiceSignal`/`voiceTalk` (Messages.g.cs:110–114) và mức âm lượng bus Voice; không có thu hay phát giọng nói. |
| Tiếng radio / bộ đàm | `game/sound/radio.ts` (playRadio, playPing) | `Comms/CommsHudController.cs` (vòng radio, bảng tin radio), `Comms/CommsController.cs` (mẫu `radio`, dòng 495) | partial | `radio`, `playRadio`, `ping` | Có vòng radio, bảng tin radio (CommsHudController.cs:100–109) và một mẫu `radio` (CommsController.cs:495). Thiếu lọc dải và tiếng squelch của playRadio, thiếu playPing (không tìm thấy trong Audio/ hay Comms/). |
| Bước chân, đáp đất, lội nước (người mình và người khác) | `game/RemotePlayers.tsx` (399), `game/sound/guns.ts` (1495, 1528) | `Player/PlayerMotor.cs` (StepHeadBob, dòng 624–653) | missing | `step_`, `footstep`, `land` | Pha bước chỉ dùng cho nhún camera. Không có nơi gọi AudioEngine cho nhóm `step_*` hay `land`. Xem A4 (B-AUD-2). |
| Tiếng dấu trúng, trúng đầu, hạ, trúng giáp | `game/battle/Shooter.tsx` (166, 408, 422), `game/battle/killConfirm.ts` (71) | `Weapons/WeaponController.cs` (HandleServerHit, dòng 751–764) | missing | `hitSound`, `confirmKill`, `armor` | HandleServerHit chỉ ghi log và phát OnHitConfirmed (WeaponController.cs:763). Không có bên nghe sự kiện này. Xem A5 (B-AUD-6). |
| Tiếng nạp đạn theo pha, kéo khoá nòng, bơm shotgun | `game/sound/guns.ts` (playReload 1018, pump 1098, bolt 1130) | `Weapons/WeaponController.cs` (TryReload, dòng 296–310) | partial | `playReload`, `pump`, `bolt` | Chỉ phát một mẫu lúc bắt đầu nạp, `mech_mag` hoặc `shell_brass` (WeaponController.cs:304). Không có tiếng theo pha hay kéo khoá. Xem A6 (B-AUD-9). |
| Âm thanh khí tài, dao, ném: rút chốt, ném, đặt, cờ lê, tiêm | `game/sound/gadgets.ts` (9–63), `game/sound/guns.ts` (1434, 1734, 1745, 1805, 1820) | `Gadgets/GadgetController.cs` | missing | `grenade_pin`, `place`, `wrench`, `inject` | Thư mục Gadgets/ không gọi AudioEngine. Các nhóm mẫu đã nạp nhưng không phát. Xem A7 (B-AUD-8). |
| Âm thanh vũ khí xe và chi viện: pháo tăng, cối và còi rơi, rocket, pháo sáng, còi báo động | `game/sound/guns.ts` (playCannon 1880), `game/sound/mortar.ts` (8, 25), `game/sound/air.ts` (141, 155), `game/sound/streaks.ts` (11) | `Vehicles/`, `Air/`, `Naval/`, `Destruction/` | missing | `playCannon`, `whistle`, `flare`, `siren`, `gun_cannon` | Các thư mục này không gọi AudioEngine. Chỉ tiếng nổ đi qua `Audio/AudioDirector.cs:117`. Xem A8 (B-AUD-5). |
| Âm thanh thế giới: sập nhà, đạn nảy, vỏ đạn rơi, lựu đạn nảy, mìn bíp, tíc vùng bo, đếm ngược, mua đồ | `game/battle/Wreckage.tsx` (225), `game/battle/Shooter.tsx` (978), `game/battle/Casings.tsx` (103), `game/battle/Effects.tsx` (650, 988), `game/battle/BattleHud.tsx` (642, 681, 781) | `Destruction/DestructionWorld.cs`, `Weapons/WeaponFxPool.cs` | missing | `crumble`, `ricochet`, `shell_brass` | Nhóm `crumble` và `ricochet` có trong sample_index nhưng không có nơi gọi. `shell_brass` chỉ phát khi nạp shotgun (WeaponController.cs:304). Xem A9 (B-AUD-8). |
| Nhạc nền theo nhịp trận và phím N tắt nhạc | `game/sound/Soundscape.tsx` (140–240, 548, 723) | `Audio/AudioTypes.cs` (Bus.Music, dòng 10) | missing | `Music`, `music` | Có bus Music và mức âm lượng, nhưng không có nguồn phát nhạc. Xem A10 (B-AUD-14). |
| Âm thanh UI và nhịp dồn trước khi lật thẻ gacha | `game/sound/ui.ts` (74, 84) | — | missing | `ui`, `gachaBuildUp` | Không có. Cần cho U2 (gacha). Xem A11 (B-AUD-19). |
| Nền môi trường ngoài gió và mưa: biển, sóng vỗ, lửa, rừng, đêm | `game/sound/Soundscape.tsx` (528–536) | `Audio/AudioEngine.cs` | missing | `amb_`, `ambience` | Không có nơi gọi nhóm `amb_*` (8 mẫu đã nạp). Gió và mưa xem dòng Âm môi trường ở trên. Xem A12 (B-AUD-10). |

## Tổng kết

Đếm theo trạng thái (tổng 194 hàng, không còn hàng `unverified`), tính sau lần K8:
- done: 152
- partial: 9
- missing: 32
- unverified: 0

Lần xác minh K3 (P6.2) đã đổi 32 hàng: 17 hàng `unverified` thành `done`, 6 hàng `unverified` thành `partial` (kể cả 1 hàng cũ), 8 hàng `unverified` thành `missing` (Claude Code sửa lại TankPrompt thành `done`); hàng `partial` "Cửa hàng trong trận" đổi thành `missing` vì chỉ có hằng protocol.

Lần K8 (theo NEXT-PLAN A-2): đổi ba dòng âm thanh/trực thăng ghi "done" sai thành partial hoặc missing (máy xe/tàu, cánh trực thăng, đạn rít cận âm) và một dòng cảnh báo IGLA thành partial (A1–A3). Thêm 15 hàng mới cho A4–A18 vào đúng nhóm. Dòng "Thông báo phần cứng (WebGL2)" giữ trạng thái, thêm ghi chú có thể N/A cho bản native. Các hàng sửa từ `unverified` ở lần trước (ví dụ Vứt khẩu, Trượt, Minigun) được giữ nguyên và chưa kiểm lại trong lần K8.

Lần U3b (theo NEXT-PLAN, đề A-WAR): bốn hàng (WarCommand, clearOrders, zone wall, NextZone) lên `done`: done 152, partial 9, missing 32. Việc kiểm trong trận thật war/squad do Claude làm khi gộp.

10 thiếu sót quan trọng nhất (theo ảnh hưởng tới người chơi), xếp hạng:

1. **Cửa hàng trong trận (BuyMenu)** — không mua súng, đạn hay giáp giữa trận.
2. **Băng bó và túi y tế (phím 8, 9)** — không gửi được message `heal`, nên người chơi không hồi máu được trong trận.
3. **Bước chân và tiếng máy xe, trực thăng, tàu** — không có tiếng bước chân, động cơ hay cánh quạt, nên người chơi không nghe được địch đến gần hay xe tăng đến (A1, A4).
4. **Không có tiếng và hiệu ứng khi trúng hoặc hạ địch** — HandleServerHit không phát âm thanh nào, không có đầu lâu hay tiếng xác nhận hạ (A5, A14).
5. **Tài khoản, hồ sơ và xu (đăng nhập, đăng ký, khách, nạp hồ sơ, đăng xuất)** — Unity không có dữ liệu xu và tiến độ theo tài khoản.
6. **Gacha quay 1/10, bảo hiểm pity và kho skin (lắp, xem trước)** — thiếu toàn bộ vòng quay skin, skin đã có không lắp được lên súng.
7. **Gunsmith lưu loadout và lắp thẻ tên, huy hiệu** — không lưu được cấu hình khẩu giữa các trận.
8. ~~**Lệnh chỉ huy chiến trường (M, WarCommand) và clearOrders**~~ — đã xong ở U3b (bản đồ chỉ huy Comms/WarCommand*.cs), còn chờ kiểm trong trận thật.
9. **Tường vùng an toàn và vòng kế tiếp trong thế giới** — chế độ solo/squad không thấy ranh giới vùng bo.
10. **Chỉ báo hướng bị bắn trên HUD (hurtBox)** — chỉ có xung camera, không có mũi tên hướng.

Nguồn: mã nguồn thực tế (`apps/client/src/**`, `apps/unity/Assets/Scripts/**`). Không sử dụng `UNITY-PORT-PLAN.md`. Tài liệu này chỉ mô tả trạng thái, không thay đổi mã.
