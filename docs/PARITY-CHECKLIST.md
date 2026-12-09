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
| Thông báo phần cứng (WebGL2 / tăng tốc) | `Lobby.tsx` (hardwareNotice) | — | missing | `webgl2`, `tier === "software"`, `hardwareNotice` | Unity không chạy trong trình duyệt, không có kiểm tra WebGL2 tương đương. |
| Lưu tên người chơi localStorage | `Lobby.tsx` (loadName/saveName) | — | unverified | `NAME_KEY`, `localStorage` | Unity có lưu tên? Chưa tìm thấy mã tương đương rõ ràng. |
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
| Băng bó / hộp cứu thương 8–9 | `battle/Shooter.tsx` (heal) | `Core/Gadgets/` | unverified | `heal`, `Messages.heal`, `bandage`, `medkit` | Chưa xác định rõ lớp Unity triển khai heal. |
| Đâm dao (V) | `battle/Shooter.tsx` (melee) | `Core/Gadgets/Melee.cs`, `Gadgets/GadgetController.cs` | done | `melee`, `Messages.melee`, `Melee.Body` | Unity có, đâm từ sau lưng nhân đôi sát thương. |
| Vứt khẩu (G) | `battle/Shooter.tsx` (Messages.drop) | — | unverified | `Messages.drop`, `drop` | Chưa tìm thấy mã vứt khẩu rõ rệt. |
| Chuyển góc nhìn (T) | `battle/Shooter.tsx` (toggleCameraView) | — | unverified | `toggleCameraView`, `KeyT` | Chưa tìm thấy. |
| Chỉnh cự ly thước ngắm (PageUp/PageDown) | `battle/Shooter.tsx` (zeroRange) | — | unverified | `zeroRange`, `PageUp`, `PageDown`, `stance.zero` | Chưa tìm thấy rõ. |
| Lực dao / giật theo khẩu (recoilFor) | `battle/Shooter.tsx` (recoilFor, PUNCH) | `Core/Weapons/Recoil.cs` | done | `recoilFor`, `recoil`, `PUNCH`, `RECOIL_SCALE` | Unity có giật theo khẩu, khẩu nòng lên. |
| Độ tán (bloom): hông/ngắm, di chuyển, nhảy, cúi, sấp | `battle/Shooter.tsx` (spread) | `Core/Weapons/WeaponRules.cs` | done | `spread`, `hipSpread`, `adsSpread`, `prone` | Unity có độ tán. |
| Thước ngắm chỉnh (zero),丸 rơi (bulletDrop) | `battle/Shooter.tsx` (zeroRange, bulletDrop) | `Core/Combat/Ballistics.cs` | done | `bulletDrop`, `weaponDrop`, `zero` | Unity có. |
| Đánh dấu trúng (hitmarker) + số sát thương | `battle/Shooter.tsx` (presentMark), `BattleHud.tsx` | `UI/HitmarkerElement.cs` | done | `hit`, `hitMarker`, `armor`, `amount` | Unity có dấu trúng,Impact. |
| Xác nhận hạ (confirmKill, killstreak) | `battle/Shooter.tsx` (confirmKill), `killStreak.ts` | `Core/Destruction/KillStreak.cs` | done | `confirmKill`, `killStreak`, `KillStreak.cs` | Unity có. |
| Tốc độ bắn đúng RPM mọi khung hình | `battle/Shooter.tsx` (gun.nextShotAt lịch) | `Core/Weapons/WeaponRules.cs` | done | `nextShotAt`, `interval`, `rpm` | Unity có bắn theo lịch. |
| Minigun quay nòng rồi mới bắn | `battle/Shooter.tsx` (Minigun, streakRpm) | — | unverified | `minigun`, `streakRpm`, `gun.spin` | Chưa xác định. |
| Nổ bằng penthet (shell reload S1897) | `battle/Shooter.tsx` (gun.shells) | `Core/Weapons/Reload.cs` | done | `shells`, `shell`, `reload` từng viên | Unity có nạp từng viên. |
| Hộp đạn kép (dual mag, lật băng nhanh) | `battle/Shooter.tsx` (dualFlip, DUAL_MAG_RELOAD) | `Core/Weapons/Reload.cs` | done | `dualFlip`, `dualMag`, `DUAL_MAG_RELOAD` | Unity có. |
| Súng im lặng (flashless, không loé lửa) | `battle/Shooter.tsx` (gun.flashless, m.s) | `Core/Weapons/WeaponDef.cs` | unverified | `flashless`, `suppressor`, `m.s` | Chưa xác định rõ. |
| Súng nã (explosive, RPG) | `battle/Shooter.tsx` (def.explosive) | `Core/Combat/BulletPhysics.cs` | done | `explosive`, `launcher`, `RPG` | Unity có. |
| Súng nã dẫn đường (tow) | `battle/Airdrops.tsx`? không; `StreakHud.tsx` (tow) | `Core/Destruction/Streaks.cs` | done | `tow`, `TOW`, `ngư lôi dẫn đường` | Unity có tên lửa dẫn đường (streak). |
| Đạn xuyên tường (penetration,箭通过 gỗ/sắt) | `battle/Shooter.tsx` (penetration, pens) | `Core/Combat/WallScan.cs` | done | `penetration`, `pens`, `WallScan` | Unity có xuyên vách. |
| Đạn nảy (ricochet) | `battle/Shooter.tsx` (ricochet) | `Core/Combat/BulletPhysics.cs` | done | `ricochet`, `RICOCHET` | Unity có. |
| Vệt đạn (tracers) | `battle/Effects.tsx` (Tracers) | `Weapons/WeaponFxPool.cs` | done | `tracers`, `Tracer` | Unity có vệt đạn. |
| Lửa đầu nòng (muzzle flash) | `battle/ViewModel.tsx` (MuzzleFlash) | `Weapons/WeaponFxPool.cs` | done | `muzzle`, `flash`, `MuzzleFlash` | Unity có. |
| Đèn chớp đầu nòng soi sáng | `battle/Effects.tsx` (MuzzleLights) | — | unverified | `MuzzleLights`, `muzzleLight` | Chưa tìm thấy rõ lớp đèn chớp Unity. |
| Vỏ đạn văng (casings) | `battle/Effects.tsx` (Casings) | — | unverified | `casings`, `Casing`, `eject` | Chưa tìm thấy rõ vỏ đạn Unity. |
| Máu / vết máu (blood, sprayBlood) | `battle/Effects.tsx` (Blood), `battle/Blood.tsx` | — | unverified | `blood`, `sprayBlood`, `Blood` | Chưa tìm thấy rõ máu Unity. |
| Lỗ đạn / decals (BulletHoles) | `battle/Effects.tsx` (BulletHoles) | `Settings/DecalLibrary.cs`, `Settings/DecalPool.cs` | done | `bulletHoles`, `DecalLibrary`, `DecalPool` | Unity có decals lỗ đạn. |
| Khí tài: tiêm (syringe) | `battle/gadgets.ts` (syringe) | `Core/Gadgets/GadgetGate.cs` | unverified | `syringe`, `inject`, `GadgetGate` | Chưa xác định rõ tiêm. |
| Khí tài: nã M203 | `battle/gadgets.ts` (m203) | `Core/Gadgets/Throwing.cs` | done | `m203`, `M203`, `Messages.gadget` | Unity có. |
| Khí tài: ống nhòm (binoculars, đánh dấu) | `battle/gadgets.ts` (binoculars, SPOT) | `Core/Gadgets/Spot.cs` | done | `binoculars`, `Spot`, `SPOT.zoom` | Unity có ống nhòm đánh dấu. |
| Khí tài: hộp đạn (ammobox) | `battle/gadgets.ts` (ammobox) | `Core/Gadgets/Deploy.cs` | unverified | `ammobox`, `ammoBox` | Chưa xác định rõ. |
| Khí tài: bao cát (sandbag) | `battle/gadgets.ts` (sandbag) | `Core/Gadgets/Deploy.cs` | done | `sandbag`, `Sandbag`, `Deploy` | Unity có bao cát. |
| Khí tài: mìn chống tăng (atmine) | `battle/gadgets.ts` (atmine) | `Core/Gadgets/Deploy.cs` | done | `atmine`, `mine`, `Messages.placeMine` | Unity có mìn. |
| Khí tài: sửa xe (repair) | `battle/gadgets.ts` (repair) | `Core/Gadgets/Repair.cs` | done | `repair`, `repairTarget`, `GadgetGate` | Unity có sửa xe. |
| Khí tài: Adrenaline | `battle/GadgetHud.tsx` (boost, ADRENALINE) | — | unverified | `adrenaline`, `ADRENALINE`, `boost` | Chưa xác định rõ Adrenaline Unity. |
| Cooldown khí tài | `battle/gadgets.ts` (readyAt, GADGETS[id].cooldown) | `Core/Gadgets/GadgetGate.cs` | done | `readyAt`, `cooldown`, `GadgetGate` | Unity có cooldown. |

## Di chuyển / nhân vật

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Đi bộ / chạy (Shift) | `game/LocalPlayer.tsx`, `input.ts` | `Player/PlayerMotor.cs` | done | `sprinting`, `Shift`, `move` | Unity có đi/chạy. |
| Ngồi xổm (C) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `crouching`, `KeyC` | Unity có. |
| Nằm sấp (Z) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `prone`, `KeyZ` | Unity có. |
| Nghiêng người (Q/E) | `game/LocalPlayer.tsx` (LEAN) | `Core/Character/Gait.cs`, `HitBody.cs` | done | `lean`, `LEAN_SIDE`, `Q`, `E` | Unity có nghiêng. |
| Nhảy (Space) | `game/LocalPlayer.tsx` | `Player/PlayerMotor.cs` | done | `jump`, `Space` | Unity có. |
| Trượt (cúi khi chạy) | `CommandCenter.tsx` (phím C) | `Player/PlayerMotor.cs` | unverified | `slide`, `crouch` run | Chưa xác định rõ trượt. |
| Nhìn/thân (view, look) | `game/input.ts` (view, look) | `Input/LookController.cs` | done | `view`, `look`, `yaw`, `pitch` | Unity có. |
| Làm mượt camera (smoothing) | `game/settings.ts` (smoothing) | `Settings/GameSettings.ComputeSmoothingTau` | done | `smoothing`, `tau` | Unity có. |
| Quán tính súng / chin lắc (ViewModel) | `battle/ViewModel.tsx` (inertia, bob) | `Core/Weapons/ViewInertia.cs` | done | `inertia`, `bob`, `ViewInertia` | Unity có quán tính, lắc theo bước. |
| Hít thở nín thở khi ngắm (Shift) | `battle/Shooter.tsx` (updateSteady) | `Core/Weapons/WeaponRules.cs` | done | `holding`, `breath`, `Shift` | Unity có nín thở. |
| Giật màn hình khi bị bắn (hitStop) | `battle/runtime.ts` (hitStop) | `Core/Combat/` | unverified | `hitStop`, `stopHit` | Chưa xác định rõ hitStop Unity. |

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
| Thông báo lên xe gần (TankPrompt) | `battle/SquadHud.tsx` (TankPrompt) | — | unverified | `TankPrompt`, `nearTank` | Chưa xác định rõ. |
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
| Trực thăng: cảnh báo bị khoá (còi, HUD) | `battle/Heli.tsx` (alert, playCockpitWarning) | `Air/AirClient.cs` (IglaLock) | done | `alert`, `IglaLock`, `playCockpitWarning` | Unity có cảnh báo khoá IGLA. |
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
| Âm thanh máy tàu / máy bay | `battle/naval/NavalSounds.tsx` | — | unverified | `shipEngineSound`, `planeEngineSound`, `naval.ts` | Chưa xác định rõ âm thanh naval Unity. |

## HUD giao diện trận

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Thân máu, giáp, mũ (Vitals) | `battle/BattleHud.tsx` (Vitals) | `UI/HudView.cs`, `UI/HudModel.cs` | done | `Vitals`, `b-vitals`, `armor`, `helmet` | Unity có. |
| Thanh máu máu / giáp theo cấp | `battle/BattleHud.tsx` (ARMOR, HELMETS) | `UI/HudView.cs` | done | `armor`, `helmet`, `lv` | Unity có. |
| Súng và đạn (b-slot, b-ammo) | `battle/BattleHud.tsx` (Vitals) | `UI/HudView.cs` | done | `b-slot`, `b-ammo`, `mag` | Unity có. |
| Tiền trong trận (b-money, cửa hàng B) | `battle/BattleHud.tsx` (k.money) | `UI/HudView.cs` | unverified | `money`, `b-money`, `$` | Chưa xác định rõ tiền trong trận Unity. |
| Cửa hàng trong trận (B, BuyMenu) | `battle/BattleHud.tsx` (BuyMenu) | `Core/Protocol/Messages.g.cs` (Buy) | partial | `BuyMenu`, `battleBuy`, `/api/buy` | Protocol có `buy`, chưa rõ giao diện cửa hàng trong trận Unity đầy đủ. |
| Bảng điểm (Tab, Scoreboard) | `battle/BattleHud.tsx` (Scoreboard) | `Comms/CommsScoreboard.cs` | done | `Scoreboard`, `b-score`, `Tab` | Unity có bảng điểm 2 phe K/D/Ping. |
| Tâm ngưỡng (crosshair, khoảng hở theo độ tán) | `battle/BattleHud.tsx` (Reticle) | `UI/HudModel.cs` (ComputeCrosshairGapPx) | done | `crosshair`, `spread`, `ComputeCrosshairGapPx` | Unity có. |
| Dấu trúng / sát thương (hit, dmg) | `battle/BattleHud.tsx` (Reticle) | `UI/HitmarkerElement.cs` | done | `hit`, `dmg`, `b-hitmark` | Unity có. |
| Hướng bị bắn (hurtBox, b-hurt) | `battle/BattleHud.tsx` (hurts) | `UI/HudView.cs` | unverified | `hurts`, `hurtBox`, `b-hurt` | Chưa xác định rõ. |
| Máu thấp (b-lowhp) | `battle/BattleHud.tsx` | `UI/HudView.cs` | unverified | `lowHp`, `b-lowhp` | Chưa xác định rõ. |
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
| Băng rôn kẻ hạ (KillerBanner) | `progress/BattleProgress.tsx` (KillerBanner) | `UI/HudView.cs` | unverified | `KillerBanner`, `b-killer` | Chưa xác định rõ. |
| Dòng XP (+100 XP, lên quân hàm) | `progress/BattleProgress.tsx` (XpFeed) | `UI/HudView.cs` | unverified | `XpFeed`, `b-xp`, `rankup` | Chưa xác định rõ. |
| Squad HUD (máu đội, vai trò, lệnh Y/I/H) | `battle/SquadHud.tsx` | `UI/HudView.cs` (squad-panel) | done | `SquadHud`, `b-squad`, `ORDER_LABEL` | Unity có squad HUD. |
| Nhập xác máy (1–5, F) | `battle/SquadHud.tsx` (possess) | `Core/Comms/Squad.cs` | done | `possess`, `Messages.possess` | Unity có. |
| Tank HUD | `battle/SquadHud.tsx` (TankHud) | `Vehicles/VehicleHudController.cs` | done | `TankHud`, `tankHud` | Unity có. |
| Comms HUD (bộ đàm radio, vòng khẩu lệnh) | `battle/CommsHud.tsx` | `Comms/CommsHudController.cs` | done | `CommsHud`, `radio`, `RADIO_KEY` | Unity có bộ đàm, vòng khẩu lệnh. |
| Ping wheel (chuột giữa, đánh dấu) | `battle/CommsHud.tsx` (PingWheel) | `Comms/CommsHudController.cs` | done | `pingWheel`, `PingWheel`, `chuột giữa` | Unity có. |
| Dấu ping trên bản đồ nhỏ | `battle/CommsHud.tsx` (PingMarks) | `UI/MinimapElement.cs` | done | `PingMarks`, `bm-ping` | Unity có. |
| Streak HUD (UAV, pháo, thùng, pip, máy tính bảng) | `battle/StreakHud.tsx` | `Destruction/StreakHudController.cs` | done | `StreakHud`, `streak-pip`, `streak-menu` | Unity có. |
| War HUD (vé quân, cờ A–G, chiếm cờ) | `battle/WarHud.tsx` (WarTop, CaptureBar) | `UI/HudView.cs` | done | `WarTop`, `CaptureBar`, `w-top`, `w-flags` | Unity có. |
| Deploy (hồi sinh chọn lớp/chỗ) | `battle/WarHud.tsx` (Deploy) | `UI/HudView.cs` | done | `Deploy`, `respawn`, `Messages.respawn` | Unity có. |
| Lệnh chỉ huy chiến trường (WarCommand, M) | `battle/WarCommand.tsx` | — | unverified | `WarCommand`, `warCommand`, `Messages.warCommand` | Chưa xác định rõ bản đồ chỉ huy Unity. |
| Làm mới bản đồ chỉ huy (clearOrders) | `battle/WarCommand.tsx` | — | unverified | `clearOrders` | Chưa xác định rõ. |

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
| Hộp tiếp đạn (ammobox) | `battle/Deployables.tsx` | `Core/Gadgets/Deploy.cs` | unverified | `ammobox`, `Deployables` | Chưa xác định rõ. |
| Zona tường an toàn (zone wall) | `battle/Effects.tsx` (ZoneWall) | — | unverified | `ZoneWall`, `zone wall` | Chưa xác định rõ. |
| Đường vòng kế tiếp (NextZone) | `battle/Effects.tsx` (NextZone) | — | unverified | `NextZone`, `z.nr` | Chưa xác định rõ. |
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

## Âm thanh

| Tính năng | File web | File Unity (lớp/phương thức) | Trạng thái | Rằng buộc / từ khóa tìm | Ghi chú |
|---|---|---|---|---|---|
| Tiếng súng (playGunshot) | `game/sound/guns.ts` | `Audio/AudioEngine.cs` | done | `gunshot`, `playGunshot` | Unity có tiếng súng. |
| Tiếng nổ (playExplosion) | `game/sound/guns.ts` | `Audio/AudioEngine.cs` | done | `explosion`, `playExplosion` | Unity có. |
| Tiếng máy xe / tàu | `game/sound/motors.ts`, `game/sound/naval.ts` | `Audio/AudioEngine.cs` | done | `engine`, `motor`, `shipEngine` | Unity có. |
| Tiếng cánh trực thăng | `game/sound/air.ts` (rotorSound) | `Audio/AudioEngine.cs` | done | `rotorSound`, `heli` | Unity có. |
| Đạn rít qua đầu / onomatopoeia (flyby) | `game/sound/acoustics.ts` (flybyTiming) | `Audio/AudioOcclusion.cs` | unverified | `flyby`, `whiz`, `acoustics` | Chưa xác định rõ flyby Unity. |
| Âm môi trường / gió mưa | `game/sound/environment.ts` | `Audio/AudioEngine.cs` | unverified | `environment`, `ambience` | Chưa xác định rõ. |
| Giọng nói / voice chat | `game/voice/VoiceChat.tsx` | — | unverified | `voiceChat`, `voice` | Chưa tìm thấy voice chat Unity. |
| Tiếng radio / bộ đàm | `game/sound/radio.ts` (playRadio, playPing) | `Audio/AudioEngine.cs` | unverified | `radio`, `playRadio`, `ping` | Chưa xác định rõ. |

## Tổng kết

Đếm theo trạng thái (tổng 179 hàng):
- done: 134
- partial: 1
- missing: 13
- unverified: 31

10 thiếu / partial quan trọng nhất (theo ảnh hưởng người chơi), xếp hạng:

1. **Hệ thống tài khoản (đăng nhập/đăng ký, phiên, localStorage)** — ảnh hưởng trực tiếp khả năng lưu tiến độ, xu, skins; người mới không thể đăng nhập trên Unity.
2. **Gacha quay skins + bảo hiểm pity** — toàn bộ hệ thống thu hút gacha, thiếu sẽ làm mất lõi monetization.
3. **Kho skins / lắp skin cho khẩu** — thiếu thì skin đã mua không thể lắp, ảnh hưởng nội dung trả phí.
4. **Gunsmith lưu bộ phụ kiện / loadout** — thiếu tính năng tùy chỉnh khẩu, ảnh hưởng chiến thuật.
5. **Cửa hàng trong trận (B, BuyMenu giao diện)** — thiếu mua súng/giáp giữa trận, ảnh hưởng gameplay Battleground.
6. **Băng rôn kẻ hạ + dòng XP trong trận** — thiếu phản hồi trực tiếp sau mỗi giết/đến cấp.
7. **Hiệu ứng máu / vỏ đạn / đèn chớp đầu nòng** — giảm chất lượng "game feel" của bắn súng.
8. **Bản đồ chỉ huy chiến trường (M, WarCommand)** — thiếu lệnh tactical cho phe war, ảnh hưởng đội chơi war.
9. **Âm thanh flyby / spoken / voice chat** — giảm nhận diện tỉa/xạ và phối hợp nhóm.
10. **HUD chi tiết (hướng bị bắn, máu thấp, tank prompt)** — thiếu phản hồi chiến đấu cơ bản.

Ghi chú: Kết quả lấy từ so sánh mã nguồn thực tế (`apps/client/src/**`, `apps/unity/Assets/Scripts/**`, `apps/unity/Assets/UI/**`). Không sử dụng `UNITY-PORT-PLAN.md`. Đây là tài liệu chỉ đọc, không thay đổi mã.
