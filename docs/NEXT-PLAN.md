# NEXT-PLAN — Kế hoạch tiếp theo cho bản Unity (K5)

Lập sau đợt K3 (checklist 179 dòng: 152 xong, 6 dở, 21 thiếu). Chỉ đọc code, không chạy Unity. Đường dẫn Unity viết tắt tính từ
`apps/unity/Assets/Scripts/` (vd. `Audio/AudioEngine.cs:874`); web tính từ `apps/client/src/game/`; server từ `apps/server/src/`.
ID cũ (P*, K1–K4, U1–U8) lấy từ `UNITY-PORT-PLAN.md` §2/§2b; ID mới: A* (thiếu so với web), B-<nhóm>-n (làm tốt hơn web), K6+ và U9+
(đợt mới).

## 0. Tóm tắt

1. Đã có: toàn bộ lõi bắn súng (đạn đạo, giật, xuyên, nảy, 4 chế độ), xe/trực thăng/tàu, phá huỷ, comms, killcam, HUD, thời tiết, PBR, cỏ GPU.
2. Âm thanh là chỗ yếu nhất. Chỉ 11 chỗ trong code gọi AudioEngine (súng, nổ, đạn rít, va chạm, 3 tiếng cơ khí, radio, bị trúng, sấm).
3. Không có bước chân, máy xe/trực thăng/tàu, âm môi trường, nhạc. `CreateLoop` không có nơi gọi, dù 82 nhóm mẫu (có `step_*`, `eng_*`, `amb_*`) đã nạp.
4. Checklist ghi sai 3 dòng âm thanh là "done" (máy xe/tàu, cánh trực thăng, còi khoá IGLA); xem A1–A3.
5. Thiếu lớn khác: ống ngắm (khi ngắm bằng ống thì không có tâm), meta/tài khoản (U2), cửa hàng B + hồi máu (U3a), lệnh chỉ huy war (U3b).
6. Va chạm đạn hiện ngay lúc bắn chứ không chờ đạn bay tới; không có lỗ vào/ra khi xuyên tường (web có).
7. Hình ảnh: tắt STP thì không có khử răng cưa; nước sông/hồ là một quad URP Lit phẳng; sương mù kiểu Linear; gió cỏ không đổi.
8. Năm việc nên làm ngay: (1) U9 nền âm thanh: số voice, độ trễ DSP, cảnh nghe thử AudioLab, tiếng trúng/hạ;
9. (2) U3c+ bước chân + máy xe/trực thăng/tàu + nền môi trường; (3) K6 port `acoustics.ts` sang Core rồi U10 tiếng súng nhiều lớp;
10. (4) U3a+ ống ngắm + va chạm theo thời gian bay; (5) K8 sửa checklist để không ai tin các dòng "done" sai.

**Trạng thái sau wave C (cập nhật đợt D):** mục A-2 (A1–A18): 16 xong, 2 chưa (A10 nhạc, A17 giọt mưa trên kính). Mục B (60 dòng): 52 xong, 5 một phần, 3 chưa (B-VIS-11, B-AUD-14, B-REL-1). Việc còn lại và ước lượng nằm ở bảng cuối PARITY-CHECKLIST.md.

## A. Còn thiếu so với web

### A-1. Từ checklist (đã có ID trong §2b, chỉ ghép lại)

| Dòng checklist (thiếu/dở) | ID đã lập |
|---|---|
| Tài khoản (đăng nhập, đăng ký, khách, token, hồ sơ, đăng xuất), gacha 1/10 + pity + lật thẻ, kho skin, xem trước skin, gunsmith, thẻ tên/huy hiệu, dòng XP | K1 (Core) → U2 (UI) — **[XONG]** wave A (A-ACC) và B (META-UI): Core/Account/AccountClient.cs:24–97 (endpoint); Account/Meta/GachaScreen.cs; Account/Meta/Gunsmith/GunsmithScreen.cs. Chưa kiểm trong trận: skin, tài khoản có DB |
| Cửa hàng B, băng bó/túi y tế (`heal`), HUD Adrenaline, mũi tên hướng bị bắn, hitstop, ống ngắm | U3a — **[MỘT PHẦN]** wave A (A-HUD): cửa hàng UI/Battle/BattleShopController.cs, heal (dòng 355–358), adrenaline (Gadgets/GadgetHudController.cs), mũi tên hướng bị bắn (UI/HudOverlayElements.cs:131), ống ngắm (UI/ScopeElement.cs). Còn thiếu hitstop (CHƯA) |
| WarCommand + clearOrders, tường vùng an toàn, vòng kế tiếp trong thế giới | U3b — **[XONG]** wave A (A-WAR): Comms/WarCommandController.cs; Comms/WarCommandModel.cs; Comms/ZoneWallView.cs. Chưa thử trong trận thật |
| Gió/mưa, tiếng radio/ping, máy tàu/máy bay | U3c (mở rộng thành U3c+, xem Phần C) — **[XONG]** wave A–B: Audio/Ambience/AmbienceController.cs (gió, mưa); Comms/RadioAudio.cs; Audio/AudioEngine.Vehicles.cs; Air/AirAudioDriver.cs |
| Voice chat | U8 — **[XONG]** wave B (VOICE): Voice/VoiceController.cs; Voice/WebRtc/WebRtcVoiceLink.cs. Chưa thử giữa 2 máy (E-3) |
| Thông báo phần cứng WebGL2 | Không áp dụng cho bản native → đề nghị đánh dấu N/A (câu hỏi D8) — **[N/A]** đề xuất cho bản native (xem PARITY-CHECKLIST). Chờ chủ dự án trả lời D8 |

### A-2. Tự phát hiện, checklist chưa có hoặc ghi sai

| ID | Thiếu gì | Bằng chứng web | Bằng chứng Unity | Xử lý bằng |
|---|---|---|---|---|
| A1 | Checklist dòng 240–241 ghi "done" cho máy xe/tàu và cánh trực thăng, thực tế chưa có | `sound/motors.ts:18`, `sound/guns.ts:1920` (tankEngine), `sound/air.ts:23` (rotorSound), `sound/naval.ts:56,134` | `AudioEngine.CreateLoop` (`Audio/AudioEngine.cs:1078`) không có nơi gọi; Vehicles/, Air/, Naval/ không tham chiếu AudioEngine | B-AUD-4 — **[XONG]** wave B (AUD-VEH): Audio/AudioEngine.Vehicles.cs; Vehicles/VehicleAudioDriver.cs; Air/AirAudioDriver.cs (HeliAudio, dòng 35, 165); Naval/NavalAudioDriver.cs; test Tests/EditMode/Audio/Vehicles/VehicleAudioEngineTests.cs |
| A2 | Checklist dòng 131 ghi "done" cho còi khoá IGLA, thực tế chỉ có HUD | `sound/air.ts:114` (playLockBeep), `:126` (playCockpitWarning) | Air/ không gọi âm thanh nào | B-AUD-5 — **[XONG]** wave B: Air/AirAudioDriver.cs:191 (StepLockBeeps, còi khoá IGLA) |
| A3 | Checklist dòng 242 ghi đạn rít "done", nhưng cờ siêu thanh bị gán cứng nên không có tiếng "vút" cận âm | `battle/Effects.tsx:927` truyền `fb.supersonic` theo vận tốc | `Weapons/WeaponController.cs:810` `supersonic: true`; `Audio/AudioEngine.cs:1029` bỏ qua mọi đạn cận âm | B-AUD-7 — **[XONG]** wave B (AUD-GUNS): Weapons/WeaponController.cs:895 (siêu thanh theo vận tốc thật); Audio/AudioEngine.Guns.cs:429–452 (PlayBulletWhiz: cận âm và giảm thanh chỉ rít) |
| A4 | Bước chân, đáp đất, lội nước (mình và người khác) | `RemotePlayers.tsx:399`, `sound/guns.ts:1495,1528` | Không có nơi gọi `step_*`/`land`; `Player/PlayerMotor.cs:624–653` có pha bước nhưng chỉ dùng cho nhún camera | B-AUD-2 — **[XONG]** wave B (AUD-STEPS): Character/SoldierFootsteps.cs; Audio/Footsteps/PlayerFootsteps.cs; test Tests/EditMode/Audio/Footsteps/FootstepEngineTests.cs |
| A5 | Tiếng dấu trúng, trúng đầu, hạ, trúng giáp | `battle/Shooter.tsx:166,408,422`, `battle/killConfirm.ts:71` | `HandleServerHit` (`Weapons/WeaponController.cs:751–764`) chỉ ghi log và phát sự kiện | B-AUD-6 — **[XONG]** wave A (U9): Audio/HitSounds.cs; Audio/HitSynth.cs; test Tests/EditMode/Audio/HitFeedbackTests.cs |
| A6 | Tiếng nạp đạn theo pha, kéo khoá nòng, bơm shotgun | `sound/guns.ts:1018` (playReload), `:1098` (pump), `:1130` (bolt) | Chỉ một mẫu lúc bắt đầu nạp (`Weapons/WeaponController.cs:304`) | B-AUD-9 — **[XONG]** wave B: Weapons/WeaponController.Audio.cs:67–85 (nạp theo pha, bolt và bơm sau phát) |
| A7 | Âm thanh khí tài, dao, ném: rút chốt, ném, đặt hộp/bao cát/mìn, cờ lê, tiêm | `sound/gadgets.ts:9–63`, `sound/guns.ts:1434,1734,1745,1805,1820` | Gadgets/ không gọi AudioEngine; nhóm `grenade_pin`, `place`, `wrench`, `inject` đã nạp nhưng không dùng | B-AUD-8 — **[XONG]** wave B (AUD-DETAIL): Audio/Detail/DetailSfxTable.cs:135–152 (rút chốt, đặt, cờ lê, tiêm); Audio/AudioEngine.Detail.cs (dao, vỏ đạn) |
| A8 | Âm thanh vũ khí phương tiện và chi viện: pháo tăng, cối + còi rơi, rocket, pháo sáng, còi báo động | `sound/guns.ts:1880` (playCannon), `sound/mortar.ts:8,25`, `sound/air.ts:141,155`, `sound/streaks.ts:11` | Vehicles/, Air/, Naval/, Destruction/ không gọi AudioEngine (chỉ tiếng nổ qua `Audio/AudioDirector.cs:117`) | B-AUD-5 — **[XONG]** wave B (AUD-VEH): Vehicles/VehicleAudioDriver.cs:96, 201, 210; Air/AirAudioDriver.cs:220–244; Naval/NavalAudioDriver.cs:238, 276 |
| A9 | Âm thanh thế giới: sập nhà, đạn nảy, vỏ đạn rơi, lựu đạn nảy, mìn bíp, tíc vùng bo, đếm ngược, mua đồ | `battle/Wreckage.tsx:225`, `battle/Shooter.tsx:978`, `battle/Casings.tsx:103`, `battle/Effects.tsx:650,988`, `battle/BattleHud.tsx:642,681,781` | Không có nơi gọi (nhóm `crumble`, `ricochet`, `shell_brass` có trong `Assets/Audio/sample_index.json`) | B-AUD-8 — **[XONG]** wave B (AUD-DETAIL): Audio/Detail/DetailSfxTable.cs:143–169 (mìn bíp, vỏ đạn, sập nhà, tíc vùng, đếm ngược); Weapons/Impacts/ImpactPlanner.cs:163 (đạn nảy) |
| A10 | Nhạc nền theo nhịp trận (Music) và phím N tắt nhạc | `sound/Soundscape.tsx:140–240, 548, 723` | `Bus.Music` có (`Audio/AudioTypes.cs:10`) nhưng không có nguồn phát | B-AUD-14 — **[CHƯA]** không có nguồn phát nhạc. Bus.Music chỉ là ánh xạ mixer (Audio/AudioTypes.cs:123–181); phím N chưa gán (Input/TenTidesInput.cs) |
| A11 | Âm thanh UI và nhịp dồn trước khi lật thẻ gacha | `sound/ui.ts:74,84` | Không có (cần cho U2) | B-AUD-19 — **[XONG]** wave B (META-UI): Account/UiSound/UiSfx.cs:50–63; Account/UiSound/UiSoundSynth.cs:110; Account/Meta/GachaReveal.cs:106 |
| A12 | Nền môi trường ngoài gió/mưa: biển, sóng vỗ, lửa, rừng, đêm (checklist dòng 243 chỉ nhắc gió/mưa) | `sound/Soundscape.tsx:528–536` | Không có nơi gọi `amb_*` | B-AUD-10 — **[XONG]** wave B (AUD-WORLD): Audio/Ambience/AmbienceController.cs:40 (amb_*); Audio/Ambience/AmbienceProfile.cs:22–28 |
| A13 | Hiệu ứng bị áp chế: mép màn tối và mờ khi đạn sượt sát | `battle/Suppression.tsx`, gắn ở `battle/BattleHud.tsx:1209` | Không có (grep `suppression` trong UI/ không ra) | B-GUN-7 — **[XONG]** wave A (A-HUD): UI/HudEffects.cs:12–112 (SuppressionState, SuppressionBus). Giảm âm thế giới khi bị áp chế chưa có (xem B-GUN-7) |
| A14 | Đầu lâu hạ dưới tâm (viền vàng khi trúng đầu) | `battle/KillSkulls.tsx:29`, `battle/BattleHud.tsx:1207` | Không có; chỉ có callout chuỗi hạ trong `Destruction/StreakController.cs:62–88` | B-UI-1 — **[XONG]** wave A–C: UI/HudEffects.cs:259–274 (KillSkullTracker); UI/HudOverlayElements.cs:353–381 |
| A15 | Nhiệt nòng: khí nóng méo hình sau hơn 10 viên, khói đầu nòng | `battle/BarrelFx.tsx:158`, `battle/barrelHeat.ts` | `Core/Weapons/BarrelHeat.cs` đã port nhưng không có nơi gọi | B-GUN-4 — **[XONG]** wave B (GUN-FEEL): Weapons/BarrelHeatSim.cs; Weapons/BarrelHeatFx.cs:37–44; Weapons/WeaponController.Feel.cs:129 |
| A16 | Va chạm theo thời gian bay, lỗ vào + lỗ ra khi xuyên, tia nảy phụ | `battle/Shooter.tsx:918–921, 969–978` | Decal/FX/âm thanh tạo ngay lúc bắn, chỉ ở điểm cuối (`Weapons/WeaponController.cs:669–694`); bên người khác cũng vậy (`:815–818`) | B-GUN-1, B-GUN-2 — **[XONG]** wave B (GUN-IMPACT): Weapons/Impacts/ImpactPlanner.cs:70–97 (lỗ vào và lỗ ra); Weapons/Impacts/ImpactBallistics.cs:37–41 (thời gian bay) |
| A17 | Giọt mưa trên kính | `RainGlass.tsx`, gắn ở `Game.tsx:346` | Không có | B-VIS-4 — **[CHƯA]** không có mã giọt mưa trên kính (grep RainGlass, raindrop, glass trong Atmosphere, Vehicles, Air, UI không ra giọt mưa) |
| A18 | Tia nắng (god rays) | `GodRays.tsx`, `postFx.ts:118` | Không có | B-VIS-6 — **[XONG]** wave C (vis-sky): Atmosphere/GodRaysPass.cs; Atmosphere/GodRaysMath.cs; Shaders/Sky/TenTidesGodRays.shader |

## B. Làm game tốt hơn, thật hơn

Ràng buộc chung cho mọi dòng: server quyết luật. Sát thương theo bộ phận, lực cản không khí của đạn, độ xuyên vật liệu là luật
server (`Core/Fire/HitBody.cs:130,143` chỉ có Head/Body; `Core/Combat/BulletPhysics.cs:21` chỉ có trọng lực, khớp server). Client
không được tự đổi những thứ đó, nên các đề xuất dưới đây chỉ đổi phần hiển thị, âm thanh và cảm giác. Đổi luật là câu hỏi D7.

Cột "Ed." = cần Unity Editor (Có/Không). Model: sonnet = sonnet-5.5, haiku = haiku-5.5, opus = opus-5.5.

### B-GUN. Bắn súng

Hiện trạng:
- Giật, độ tán, nín thở, quán tính đã port có vector (`Core/Weapons/Recoil.cs:46`, `Core/Fire/FireRecoil.cs:40,83`, `Core/Weapons/ViewInertia.cs`). Súng trên tay giật bằng lò xo (`Weapons/WeaponViewModel.cs:261–288`).
- Ngắm bằng ống: súng trên tay bị ẩn khi `AdsT > 0.85` (`Weapons/WeaponViewModel.cs:178`), tâm cũng bị ẩn khi `IsScoped` (`UI/HudView.cs:1219`), và không có lớp ống ngắm. Kết quả: ngắm ống không có tâm (đã ghi trong U3a).
- Rung camera có cho nổ, pháo, cối, bị trúng, trực thăng va (`Camera/CameraDirector.cs:423–491`); súng bộ binh bắn thì không rung.
- Va chạm: xem A16. Đạn rít: xem A3.

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-GUN-1 | Hàng đợi va chạm: mỗi điểm cuối có thời điểm tới = `BulletPhysics.FlightTime(vel, s, boost)`; decal, hạt, âm thanh phát lúc tới, âm thanh trễ thêm `d/343` theo người nghe. Áp cho súng mình và `HandleRemoteShot`. Pool cố định, không cấp phát mỗi khung. | Bắn tỉa 600 m thấy bụi bay sau 0,7 s như thật; tiếng va không còn đến trước tia đạn | `Weapons/WeaponController.cs:669–694, 815–818, 823–842`; `Weapons/WeaponFxPool.cs` | M | P0 | — | Có | sonnet | **[XONG]** wave B (GUN-IMPACT): Weapons/Impacts/ImpactBallistics.cs:37–41; Weapons/Impacts/ImpactEvent.cs:21 (trễ theo 343 m/s); pool cố định ImpactPlanner.cs:12. Chưa kiểm video và sai số ±1 khung — Cách kiểm: EditMode: phát bắn 300 m với vel 900 thì FX hiện ở t ≈ 0,33 s ±1 khung; quay video so sánh |
| B-GUN-2 | Khi `WallScan` cho xuyên: decal lỗ vào + lỗ ra (pháp tuyến ngược) và bụi phía sau vách; khi nảy: tia phụ + tiếng `ricochet` (giống `battle/Shooter.tsx:918–921, 974–978`) | Thấy rõ đạn xuyên tường gỗ, hiểu vì sao bị hạ sau vách | `Weapons/WeaponController.cs` (SpawnShotEffects), `Core/Fire/WallScan.cs` (chỉ đọc) | M | P1 | B-GUN-1 | Có | sonnet | **[XONG]** wave B (GUN-IMPACT): Weapons/Impacts/ImpactPlanner.cs:70–97 (ImpactKind.Exit, lỗ vào và lỗ ra). Chưa có ảnh vách gỗ — Cách kiểm: Ảnh trước/sau vách gỗ; EditMode đếm 2 decal cho 1 lần xuyên |
| B-GUN-3 | = B-AUD-6 (tiếng dấu trúng/hạ/giáp) | | | | | | | | **[XONG]** = B-AUD-6 |
| B-GUN-4 | Nhiệt nòng: dùng `Core/Weapons/BarrelHeat.cs` cho khí nóng méo hình (shader dùng `_CameraOpaqueTexture`, chỉ lớp view model) + vệt khói mỏng ở đầu nòng và cửa thoát vỏ | Bắn liên thanh có cảm giác súng nóng | `Weapons/WeaponViewModel.cs`, shader mới `Shaders/Weapons/` | M | P2 | — | Có | opus | **[XONG]** wave B (GUN-FEEL): Weapons/BarrelHeatSim.cs bọc Core BarrelHeat; Weapons/BarrelHeatFx.cs:37–44 (shader TenTidesBarrelHeat). Chưa đo GPU, chưa có ảnh 15 viên — Cách kiểm: Ảnh sau 15 viên M249; đo GPU < 0,2 ms |
| B-GUN-5 | Rung camera nhỏ khi tự bắn (Impulse riêng, theo lớp súng: sniper/shotgun/launcher mạnh, SMG gần như không), tắt theo cài đặt "tắt rung" như các Impulse khác | Súng nặng có lực đẩy vai | `Camera/CameraDirector.cs`, `Camera/CameraImpulseLogic.cs` | S | P1 | — | Có | sonnet | **[XONG]** wave B (GUN-FEEL): Settings/FeelMath.cs:77 (ComputeFireStrength); Weapons/WeaponController.Feel.cs:123; Camera/CameraDirector.Feel.cs:84 — Cách kiểm: EditMode: `ComputeFireStrength` = 0 khi tắt rung; quay video AWM |
| B-GUN-6 | Ống ngắm (ngoài phần U3a): bóng mép ống, thị sai khi lắc/đi, lệch tâm theo nín thở, chớp kính địch (glint) khi ống địch hướng về mình | Ngắm ống ra dáng súng thật; glint giúp chống bắn tỉa | `UI/HudView.cs`, `Weapons/WeaponViewModel.cs`, `Character/SoldierAnimator.cs` (glint) | M | P1 | U3a | Có | opus | **[MỘT PHẦN]** parallax và lắc ống (UI/ScopeMath.cs). Wave J: bóng mép ống (`ScopeMath.ShadowOffset`), nín thở Shift chỉ ở HUD (`ScopeBreath`), chớp kính địch < 10° (Character/GlintMath.cs, ScopeGlint.cs; trước đây ghi nhầm ánh đầu lâu là glint). Còn: nín thở giảm lắc camera thật, kiểm trong trận — Cách kiểm: Ảnh ống 4x/8x; kiểm glint chỉ hiện khi góc < 10° |
| B-GUN-7 | Áp chế: khi đạn sượt (`TryComputeWhiz` báo miss < 4 m), tối mép + mờ nhẹ + giảm âm thế giới ~0,3 s (port `battle/Suppression.tsx`) | Biết mình đang bị bắn trúng chỗ ẩn nấp | `UI/HudView.cs`, `Weapons/WeaponController.cs:797–812`, `Audio/AudioEngine.cs` | S | P1 | — | Có | sonnet | **[MỘT PHẦN]** HUD áp chế có (UI/HudEffects.cs:12–112, giảm theo exp(-3,2t)). Giảm âm thế giới: wave I (sup-duck) Audio/AudioEngine.Suppression.cs (duck 0,36/0,7 s như web `playSuppressed`); loop SampleLoop giảm theo ở wave J; HUD chỉ khi còn sống (wave J). Còn: rung màn hình khi đạn sượt — Cách kiểm: EditMode: amount giảm theo `exp(-3.2t)` như web |

### B-MOV. Di chuyển và nhân vật

Hiện trạng:
- Hoạt ảnh thủ tục port từ `Character.tsx`, có IK chân bám đất (`Character/SoldierAnimator.cs:540–560`), IK hai tay lên súng (`:839–841`), nghiêng, leo (`_climb`), giật khi bắn (`:331–338`).
- IK chân tắt ngoài 26 m tính từ camera (`Character/SoldierAnimator.cs:43, 546, 1244`). Đây có thể bị coi là "giảm hoạt ảnh" (câu hỏi D3). Kế hoạch này không đề xuất giảm thêm.
- Phản ứng trúng đạn: lò xo giật khi HP giảm, hướng ngang chọn ngẫu nhiên (`Character/SoldierAnimator.cs:341–349`), không theo hướng đạn.
- Ragdoll Verlet 13 điểm, vận tốc ban đầu lấy từ vận tốc chạy (`Character/SoldierAnimator.cs:1055`), chỉ va với một mặt phẳng đất (`Core/Character/Ragdoll.cs:19`) dò lại mỗi 0,25 s (`Character/SoldierAnimator.cs:301–304`). Xác có thể xuyên tường.
- Vượt chướng ngại có trong luật di chuyển (`Core/Movement/MovementStep.cs:55` VaultCurve).

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-MOV-1 | Phản ứng trúng có hướng: lấy hướng từ tia `shot` có điểm cuối trong 1 m quanh lính (hoặc gốc `hurt`), đẩy lò xo `_hit/_hitZ` theo hướng đó; trúng đầu thì đầu giật mạnh hơn | Nhìn là biết mình bắn trúng và trúng phía nào | `Character/SoldierAnimator.cs:341–349`, `Net/RemotePlayers.cs` | S | P1 | — | Có | sonnet | **[XONG]** wave A (A-MOV): Core/Character/HitReact.cs; Character/SoldierAnimator.cs:152, 246–251. Chưa có video 3 phát — Cách kiểm: EditMode: bắn từ trái thì `_hitZ` dương; video 3 phát |
| B-MOV-2 | Ragdoll: (a) xung lực ban đầu theo hướng phát hạ hoặc tâm nổ; (b) va chạm với hộp nhà gần (BoxIndex, tối đa 8 hộp) ngoài mặt đất. Phần (b) viết trong Core với test riêng, ghi rõ là mở rộng so với web | Xác ngã theo hướng bị bắn, không chui vào tường | `Core/Character/Ragdoll.cs`, `Character/SoldierAnimator.cs:1038–1060` | M | P1 | — | Không (Core) + Có (gắn) | sonnet | **[XONG]** wave A (A-MOV): Core/Character/Ragdoll.cs:6, 40–49 (RagdollBox), 107–108; test CoreTests~/RagdollBoxTests.cs. Chưa có ảnh xác cạnh tường — Cách kiểm: `dotnet test` ca mới: điểm không vào trong hộp sau 2 s; ảnh xác cạnh tường |
| B-MOV-3 | = B-AUD-2 (bước chân) | | | | | | | | **[XONG]** = B-AUD-2 |
| B-MOV-4 | Hạt dưới chân khi chạy: bụi ở sa mạc, bọt ở nước nông, tuyết bắn ở map tuyết; lấy bề mặt giống B-AUD-2 | Chạy trên các mặt đất khác nhau trông khác nhau | `Character/SoldierAnimator.cs` (pha bước), `Weapons/WeaponFxPool.cs` | S | P2 | B-AUD-2 | Có | sonnet | **[XONG]** wave A–C: Character/SoldierFootFx.cs (bụi, tối đa 160 hạt); Core/Character/FootSurface.cs:17, 50 (MaxPerSecond = 40). Chưa có ảnh Alamein và sông — Cách kiểm: Ảnh Alamein/sông; giới hạn 40 hạt mỗi giây |
| B-MOV-5 | Tay khi vượt/leo: đặt đích IK tay lên mép vật đang vượt trong pha VaultCurve | Vượt tường thấp trông như chống tay thật | `Character/SoldierAnimator.cs` (SolveArm), `Core/Movement/MovementStep.cs:55` (chỉ đọc) | M | P2 | — | Có | opus | **[XONG]** wave A (A-MOV): Character/SoldierAnimator.cs:1079–1117 (VaultHandTarget). Chưa có video vượt bao cát — Cách kiểm: Video vượt bao cát ở 3 tốc độ |
| B-MOV-6 | Tay trái hở trên súng lục (P3.8e CÒN) | | `Weapons/ViewArmsRig.cs` | S | P1 | — | Có | sonnet | **[XONG]** wave A–C: Weapons/ViewArmsRig.cs:124–127 (PoseLeftPistol); test Tests/EditMode/Character/P92ArmsTests.cs. Chưa có ảnh P92 — Cách kiểm: Ảnh P92 hông/ngắm |

### B-VEH. Xe, trực thăng, tàu

Hiện trạng:
- Lái là luật chung với server (`Core/Vehicles/VehicleDrive.cs:161`) và có dự đoán (`Vehicles/VehicleController.cs:199`). Không đổi cảm giác lái ở client.
- Phần vẽ: xe tăng/jeep nghiêng theo 4 điểm dò đất (`Vehicles/VehicleWorld.cs:399–415`), jeep có rung sóng sin và bánh quay (`:416–426`). Không có lò xo treo từng bánh, không chúi khi tăng tốc/phanh, không nghiêng khi cua. Xích xe tăng không chạy (không có code cuộn UV trong Vehicles/).
- Hư hại: chỉ có hai trạng thái nguyên/xác (`Vehicles/VehicleWorld.cs:276, 456`). Tàu có vết cháy và lỗ thủng (`Naval/NavalWorld.cs`).
- Không có âm thanh động cơ (A1).

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-VEH-1 | Treo hình ảnh: lò xo-giảm chấn cho từng bánh/bánh tì (dò đất dưới từng bánh), thân chúi theo gia tốc dọc, nghiêng theo gia tốc ngang; chỉ đổi transform của mesh, không đổi pose gửi server | Xe có trọng lượng, qua ổ gà thấy nảy | `Vehicles/VehicleWorld.cs:390–447`, `Vehicles/Models/GroundVehicleMeshes.cs` (pivot bánh) | M | P1 | — | Có | opus | **[XONG]** wave A (A-VEH): Vehicles/VehicleSuspension.cs; Vehicles/VehicleRig.cs:54 (TreadOffset). Chưa có video jeep — Cách kiểm: Video jeep qua đồi; EditMode: thân về cân bằng < 1 s khi dừng |
| B-VEH-2 | Xích chạy (cuộn UV từng bên theo tốc độ trái/phải khi quay tại chỗ) + vết xích decal (P3.8d CÒN), mờ dần sau 30 s, tối đa 256 đoạn | Xe tăng trông đang bám đất | `Vehicles/Models/VehicleTextureAtlas.cs`, `Settings/DecalPool.cs` | M | P1 | — | Có | sonnet | **[XONG]** wave A–C: Vehicles/TrackMarkRenderer.cs:10–11 (tối đa 256 đoạn, mờ sau 30 s); Vehicles/Models/TreadTextures.cs. Chưa có ảnh xe tăng — Cách kiểm: Ảnh xe tăng quay tại chỗ; đếm decal ≤ 256 |
| B-VEH-3 | Hư hại theo cấp: dưới 60% HP khói trắng, dưới 30% khói đen + lửa nhỏ ở khoang máy, xích đứt có tia lửa; trực thăng dưới 40% HP kéo khói | Đọc được tình trạng xe địch mà không cần HUD | `Vehicles/VehicleFxPool.cs`, `Air/AirFxPool.cs` | M | P1 | — | Có | opus | **[XONG]** wave A–C: Vehicles/VehicleDamageLogic.cs:46–48, 74–80 (ngưỡng 60, 30, 40 phần trăm; TierOf); Vehicles/VehicleFxPool.cs (khói hỏng). Chưa có ảnh 3 mức — Cách kiểm: Ảnh 3 mức HP; đo hạt ≤ 1 ms GPU với 10 xe cháy |
| B-VEH-4 | Bụi bánh theo bề mặt (cát, đất, tuyết), bắn nước khi jeep/tăng qua sông | Thấy xe từ xa qua bụi | `Vehicles/VehicleFxPool.cs:389–400`, `Terrain/TerrainSplatRules.cs` (đọc biome) | S | P2 | — | Có | sonnet | **[XONG]** wave A–C: Vehicles/VehicleFxPool.cs:278–283 (bụi bánh); :284–323 (EmitSplash, bọt nước) — Cách kiểm: Ảnh Alamein/Normandy |
| B-VEH-5 | Va chạm: khi `DriveStep` báo bị chặn hoặc tốc độ giảm đột ngột, phát tia lửa + tiếng kim loại + rung camera nhẹ | Đâm tường có phản hồi | `Vehicles/VehicleController.cs:199`, `Camera/CameraDirector.cs` | S | P2 | B-AUD-4 | Có | sonnet | **[XONG]** wave C (glue): Vehicles/VehicleImpactLogic.cs; Camera/CameraDirector.VehicleImpact.cs — Cách kiểm: Thử tay: đâm nhà ở 10 m/s |
| B-VEH-6 | = B-AUD-4 (động cơ), B-AUD-5 (vũ khí xe) | | | | | | | | **[XONG]** = B-AUD-4 và B-AUD-5 |

### B-VIS. Hình ảnh

Hiện trạng:
- URP Forward+, HDR, bóng 4 tầng 120 m, shadowmap 4096 (`apps/unity/Assets/Settings/PC_RPAsset.asset:26, 46, 57–58`); decal + SSAO bật (`PC_Renderer.asset:69–92`).
- Khử răng cưa: MSAA tắt (`PC_RPAsset.asset:28`); `GraphicsRuntime.ApplyCameraAntiAliasing` chỉ bật TAA khi có STP, tắt STP thì đặt `None` (`Settings/GraphicsRuntime.cs:95–118`). Cỏ, dây, mép nhà sẽ răng cưa.
- Hậu kỳ: ColorAdjustments, Bloom, ColorLookup (AgX), Vignette, Tonemapping (`apps/unity/Assets/Settings/Atmosphere/AtmosphereGrade.asset`). Sương mù `FogMode.Linear` (`Atmosphere/AtmosphereController.cs:332–333`).
- Nước battle: quad phẳng (`Map/MapLoader.cs:471–529`), vật liệu `Materials/Water.mat` dùng shader URP Lit (`Water.mat:11`, guid 933532a4…), gắn ở `Scenes/P2_Battle.unity:686`. Hải chiến có shader riêng với 4 sóng Gerstner, Fresnel, bọt (`apps/unity/Assets/Shaders/Naval/TenTidesNavalWater.shader:70–168`).
- Gió cỏ là hằng số (`Grass/GrassField.cs:93`), không theo thời tiết. Mưa không làm ướt bề mặt (không có `wet`/`puddle` trong Atmosphere/).
- Decal: 6 loại (`Settings/DecalLibrary.cs:6–14`), các loại lỗ đạn dùng chung một ảnh (P3.8d CÒN).

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-VIS-1 | Khử răng cưa mặc định: tắt STP thì dùng SMAA High (High/Medium), FXAA (Low); thêm lựa chọn "TAA" trong tab Đồ hoạ | Cỏ và mép nhà hết nhấp nháy | `Settings/GraphicsRuntime.cs:95–118`, `Settings/GameSettings.cs`, `UI/Settings/SettingsMenuController.cs` | S | P0 | — | Có | sonnet | **[XONG]** wave A (U9): Settings/AntiAliasingPlan.cs:20–21 (SMAA High, FXAA); Settings/GameSettings.cs:49 (TAA); test Tests/EditMode/Render/AntiAliasingPlanTests.cs. Chưa có ảnh cỏ trước và sau — Cách kiểm: Ảnh cỏ 1080p trước/sau; đo GPU SMAA ≤ 0,4 ms |
| B-VIS-2 | Nước sông/hồ dùng biến thể của shader nước hải chiến: sóng nhỏ hơn, bọt bờ theo độ sâu (depth texture), khúc xạ nhẹ (opaque texture), màu theo độ sâu | Sông ở Normandy/Điện Biên trông như nước thật thay vì tấm kính | `Map/MapLoader.cs:496–512`, `Materials/Water.mat`, shader mới `Shaders/Water/` | M | P1 | — | Có | opus | **[XONG]** wave A (A-ENV): Shaders/Water/TenTidesRiverWater.shader; Map/MapLoader.cs (dùng shader nước sông). Chưa có ảnh bờ sông Normandy — Cách kiểm: Ảnh bờ sông Normandy 3 giờ trong ngày; GPU ≤ 0,5 ms |
| B-VIS-3 | Sương mù theo độ cao + phối cảnh không khí (exponential height fog trong sky/terrain, màu theo mặt trời) thay Linear | Chiều sâu cảnh xa, núi xa xanh nhạt | `Atmosphere/AtmosphereController.cs:320–340`, `Shaders/Sky/TenTidesSky.shader` | M | P1 | — | Có | opus | **[XONG]** wave A (A-ENV): Atmosphere/HeightFogPass.cs; Shaders/Sky/TenTidesHeightFog.shader — Cách kiểm: Ảnh đồi bao quát 3 thời tiết |
| B-VIS-4 | Ướt khi mưa: tăng smoothness, tối albedo cho 16 vật liệu Surfaces và TerrainLayer theo cường độ mưa; vũng nước ở chỗ phẳng, gợn mưa; giọt mưa trên kính khi ở trong xe/trực thăng (A17) | Mưa có cảm giác ướt | `Atmosphere/AtmosphereWeather.cs`, `Map/MapLoader.cs` (MapArtLibrary), `Terrain/` | M | P1 | — | Có | opus | **[MỘT PHẦN]** wave A–C: Atmosphere/WetSurfaces.cs (16 vật liệu, _TT_Wetness tại Atmosphere/AtmosphereController.cs:55). Thiếu vũng nước, gợn mưa và giọt mưa trên kính (A17) — Cách kiểm: Ảnh mưa/khô cùng góc |
| B-VIS-5 | Gió theo thời tiết: nối cường độ/hướng gió của AtmosphereWeather vào `_GrassWind` và lá cây, có cơn giật | Bão thì cỏ rạp, trời lặng thì yên | `Grass/GrassField.cs:93`, `Atmosphere/AtmosphereWeather.cs`, `Shaders/Vegetation/TenTidesInstanced.shader` | S | P1 | — | Có | sonnet | **[XONG]** wave A (A-ENV) và C (vis-sky): Atmosphere/AtmosphereController.cs:531–532 (_GrassWind, _TT_Wind); Shaders/Grass/TenTidesGrass.shader:153–158 (gust); Atmosphere/WindMath.cs — Cách kiểm: EditMode: wind > 1,5× khi storm; video |
| B-VIS-6 | Tia nắng (renderer feature làm mờ tỏa từ mặt trời, đọc depth, A18) + bóng mây chạy trên đất (light cookie nhiễu sinh bằng code) | Bình minh/hoàng hôn đẹp hơn | `Atmosphere/`, renderer feature mới, `Settings/PC_Renderer.asset` | M | P2 | — | Có | opus | **[XONG]** wave C (vis-sky): Atmosphere/GodRaysPass.cs; Atmosphere/GodRaysMath.cs; Shaders/Sky/TenTidesGodRays.shader. Chưa đo GPU ≤ 0,4 ms — Cách kiểm: Ảnh hoàng hôn; GPU ≤ 0,4 ms |
| B-VIS-7 | Hậu kỳ phản hồi: mất màu + chromatic nhẹ khi máu thấp/choáng, DOF nhẹ cho súng khi ngắm, motion blur tuỳ chọn (mặc định tắt) | Cảm giác bị thương, ngắm tập trung | `Atmosphere/AtmosphereController.cs` (runtime profile), `UI/HudView.cs` | S | P2 | — | Có | sonnet | **[XONG]** wave B (GUN-FEEL): Settings/FeelPostFx.cs:32–33 (DOF); UI/Settings/FeelSettingsPanel.cs:17 (sáu hiệu ứng: nòng nóng, rung, bị thương, chromatic, motion blur, DOF) — Cách kiểm: Ảnh HP 20; bật/tắt trong Cài đặt |
| B-VIS-8 | Vân decal riêng (P3.8d CÒN): sinh bằng code các biến thể lỗ đạn gỗ (dăm), kim loại (viền sáng), bê tông (vỡ), đất; atlas 4×4, chọn ngẫu nhiên | Hết lặp hình lỗ đạn | `Settings/DecalLibrary.cs`, `Settings/DecalPool.cs`, editor script sinh ảnh | M | P1 | — | Có | opus | **[XONG]** wave A (A-FX): Editor/Decals/DecalAtlasGenerator.cs; Editor/Decals/DecalAtlasPainter.cs. Chưa có ảnh tường sau 30 phát — Cách kiểm: Ảnh tường sau 30 phát |
| B-VIS-9 | Phá huỷ: đống vụn còn lại sau sập, bụi cuộn lớn lúc sập (kèm tiếng `crumble`, A9) | Nhà sập để lại dấu, chiến trường thay đổi | `Destruction/DestructionWorld.cs:340–366`, `Destruction/DebrisPool.cs` | M | P1 | B-AUD-8 | Có | opus | **[XONG]** wave A (A-FX): Destruction/RubbleField.cs; Destruction/DestructionWorld.cs. Chưa có video sập — Cách kiểm: Video sập nhà Stalingrad |
| B-VIS-10 | Khói nổ, khói lựu đạn có ánh sáng (lit particles), soft particles, trôi theo gió | Khói hoà vào cảnh, không thành tấm phẳng | `Destruction/`, `Weapons/WeaponFxPool.cs`, `apps/unity/Assets/VFX` | S | P2 | B-VIS-5 | Có | opus | **[XONG]** wave A (A-FX): Editor/Decals/SmokeLitGenerator.cs; Destruction/SmokeFx.cs. Chưa kiểm ảnh khói ngược sáng — Cách kiểm: Ảnh khói ngược sáng |
| B-VIS-11 | 8 súng chưa có GLB (P3.8e, chờ BLENDSWAP_KEY) | | | | | | | | **[CHƯA]** 8 súng chưa có GLB, cần BLENDSWAP_KEY (E-5) |

### B-AUD. Âm thanh (ưu tiên cao)

Hiện trạng và chỗ yếu cụ thể:
1. **Độ phủ.** Chỉ 11 nơi gọi: `Weapons/WeaponController.cs:250, 304, 330, 632, 792, 810, 828, 840`, `Audio/AudioDirector.cs:117, 127`, `Comms/CommsController.cs:495`. `CreateLoop` (`Audio/AudioEngine.cs:1078`) không có nơi gọi. `Assets/Audio/sample_index.json` có 82 nhóm, trong đó `step_*` (6 bề mặt, 6–12 tệp mỗi nhóm), `eng_*` (8), `amb_*` (8), `ir_*` (3) chưa dùng.
2. **Cấu hình engine.** `apps/unity/ProjectSettings/AudioManager.asset:14` RealVoiceCount 32, trong khi pool có 32 one-shot + 16 loop + 1 UI (`Audio/AudioEngine.cs:21`, `Audio/VoiceLimiter.cs:39`). Khi thêm động cơ và bước chân, Unity sẽ ảo hoá bớt nguồn. DSP buffer 1024 (`AudioManager.asset:12`), khoảng 21 ms ở 48 kHz, cộng vào độ trễ tiếng súng của mình.
3. **Tiếng súng một lớp.** `PlayGunshot` phát một mẫu và một đuôi; đuôi chính là mẫu `gun_distant` dùng lại (`Audio/AudioEngine.cs:904–925`), chỉ có khi ngoài trời với súng mình hoặc xa hơn 45 m. So với web (`sound/guns.ts:827–933`) thiếu: lớp cơ khí của mình (`:870–877`), lớp trầm "thump" trong 40 m (`:880–886`), phản xạ sớm trong nhà (`:900–906`), tiếng dội vách theo `echoTaps` (`:908–913`, `sound/acoustics.ts:166`), tiếng dội đồi muộn cho súng lớn (`:915–917`), cao độ riêng từng khẩu (`:840`), đuôi nhỏ lại khi bắn liên thanh (`:843–845`).
4. **Chuyển gần/xa cứng.** Đổi sang mẫu xa ở đúng 150 m (`Audio/AudioTypes.cs:62`, `Audio/AudioEngine.cs:874`), nghe thấy bước nhảy khi địch đi qua ngưỡng.
5. **Môi trường âm.** Chỉ 3 loại Outdoor/Indoor/Tunnel (`Audio/AudioTypes.cs:35–39`), dò quanh người nghe. Web có 5 loại open/hilltop/forest/urban/indoor (`sound/acoustics.ts:110–124, 142–153`) và tính theo vị trí của nguồn (`sound/guns.ts:854`).
6. **Vang.** Một SFX Reverb chung, thông số đổi theo 8 snapshot (`Editor/Audio/AudioMixerBuilder.cs:56–130, 240`). Snapshot cắt hẳn từ môi trường này sang môi trường khác, không trộn.
7. **Che tiếng.** Đếm số vách trên một tia rồi giảm âm/lọc thấp (`Audio/AudioMath.cs:33–37, 260–290`). Không phân biệt vật cản một phần (âm đi vòng cửa) với tường kín, không theo vật liệu.
8. **Mix động.** AmbienceDuck chỉ là mức cố định theo snapshot (`Editor/Audio/AudioMixerBuilder.cs:220–230`), Master có một Compressor (`:237`). Không có ducking theo tiếng súng/nổ gần, không có cửa sổ loudness kiểu HDR audio, không có limiter.
9. **Va chạm và đạn rít.** `PlayImpact` cố định âm lượng 0,55, nghe 60 m, không trễ (`Audio/AudioEngine.cs:1038–1042`). Đạn rít chỉ có tiếng nứt siêu thanh (`:1027–1036`), xem A3.
10. **Bị trúng.** Mẫu `impact_flesh` 2D, không hướng (`Audio/AudioDirector.cs:127`).
11. **Người nghe.** Đặt ở camera (`Audio/AudioDirector.cs:82`). Ở góc nhìn thứ ba, tai nằm sau lưng lính vài mét nên tiếng ở gần bị lệch hướng.
12. **Đã tốt, giữ:** pool không cấp phát, giới hạn voice theo ưu tiên (`Audio/VoiceLimiter.cs`), trễ 343 m/s, lọc theo hướng + lệch thời gian hai tai (`Audio/AudioItdFilter.cs`), ù tai tự sinh (`Audio/AudioEngine.cs:661–690, 1599`), raycast có ngân sách 16/khung.

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-AUD-0 | RealVoiceCount 32 → 96, DSP buffer 1024 → 512, loop pool 16 → 32; ghi số đo độ trễ trước/sau | Không mất tiếng khi đông; súng mình phản hồi nhanh hơn ~10 ms | `ProjectSettings/AudioManager.asset`, `Audio/AudioEngine.cs:21` | S | P0 | — | Có | sonnet | **[MỘT PHẦN]** wave A (U9): ProjectSettings/AudioManager.asset:12 (DSP 512), :14 (RealVoiceCount 96); Audio/AudioEngine.cs:21 (loop pool 32). Thiếu số đo Profiler và độ trễ loopback — Cách kiểm: Profiler Audio: 0 voice bị ảo hoá trong cảnh 40 bot; đo trễ bằng ghi âm loopback |
| B-AUD-1 | (K6) Port `sound/acoustics.ts` + `sound/environment.ts` sang `Core/Audio` (C# thuần): `classifyEnvironment` 5 loại, `ENV_SHAPE`, `echoTaps`, `closestApproach`, `flybyTiming`, `duckAt`, lưới AcousticCell 6 m có TTL 15 s; vector sinh từ TS (`scripts/unity/vectors/acoustics.ts`) | Nền đúng như web cho B-AUD-3/7/12 | `Core/Audio/` (mới), `apps/unity/CoreTests~` | M | P0 | — | Không | sonnet | **[XONG]** wave A (K6): Core/Audio/Acoustics.cs; Core/Audio/AcousticGrid.cs; CoreTests~/AcousticsTests.cs và Vectors/acoustics.json — Cách kiểm: `dotnet test` khớp vector TS |
| B-AUD-2 | Bước chân, đáp đất, lội nước cho mình và người khác: kích theo pha bước (`Player/PlayerMotor.cs:634–649`, chân chạm đất trong SoldierAnimator), bề mặt lấy từ TerrainSplatRules (cỏ/cát/đất/tuyết), BoxMat (gỗ/kim loại/bê tông), boong tàu, nước; mức theo đi/chạy/cúi/sấp; thêm tiếng sột soạt đồ nghề khi chạy; chỉ 8 người gần nhất được phát | Nghe được địch đến gần và từ hướng nào, đây là thông tin chiến thuật chính | `Audio/`, `Player/PlayerMotor.cs`, `Character/SoldierAnimator.cs`, `Terrain/TerrainSplatRules.cs` | M | P0 | B-AUD-0 | Có | opus | **[XONG]** wave B (AUD-STEPS): Character/SoldierFootsteps.cs; Audio/Footsteps/PlayerFootsteps.cs; Audio/Footsteps/FootstepPlanner.cs; test Tests/EditMode/Audio/Footsteps/FootstepEngineTests.cs — Cách kiểm: EditMode: 1 tiếng mỗi lần chạm đất, đúng nhóm bề mặt; AudioLab: nghe 5 bề mặt |
| B-AUD-3 | Tiếng súng nhiều lớp: (a) cơ khí của mình (mẫu `mech_bolt` + lớp tổng hợp), (b) thump trong 40 m, (c) đuôi theo 5 môi trường với hold/fade/cut như `ENV_SHAPE`, (d) 3 phản xạ sớm trong nhà, (e) tiếng dội vách theo `echoTaps` tại môi trường của nguồn, (f) dội đồi 0,35–0,7 s cho sniper/DMR/LMG xa > 110 m, (g) đuôi liên thanh × 0,6, (h) cao độ theo hash tên súng; crossfade gần/xa 100–220 m thay ngưỡng 150 m | Mỗi khẩu nghe riêng, nghe được bắn trong nhà hay ngoài phố, ở xa hay gần | `Audio/AudioEngine.cs:849–932`, `Audio/AudioMath.cs` | L | P0 | B-AUD-1, B-AUD-17 | Có | opus | **[XONG]** wave B (AUD-GUNS): Audio/AudioEngine.Guns.cs; Audio/Guns/GunLayerFx.cs; Audio/Guns/GunSampleMap.cs; test Tests/EditMode/Audio/Guns/GunAudioTests.cs — Cách kiểm: AudioLab: 6 khẩu × 5 môi trường × 4 cự ly; EditMode đếm lớp và trễ đúng `2d/343` |
| B-AUD-4 | Vòng động cơ bằng `SampleLoop` (đã có `Set(level, rate, at)`): tank (`eng_tank` + `eng_diesel`), jeep, boat/rhib, heli (`eng_heli` + nhịp cánh theo spin/tải như `sound/air.ts:23`), tàu theo cỡ (`sound/naval.ts:56`), máy bay (`:134`); cao độ theo tốc độ và tải, Doppler tính tay cho máy bay/trực thăng, ngồi trong thì lọc thấp | Phương tiện có tiếng, nghe được xe tăng đến | `Vehicles/VehicleWorld.cs`, `Air/AirWorld.cs`, `Naval/NavalWorld.cs`, `Audio/SampleLoop.cs` | M | P0 | B-AUD-0 | Có | opus | **[XONG]** wave B (AUD-VEH): Vehicles/VehicleAudioDriver.cs; Air/AirAudioDriver.cs; Naval/NavalAudioDriver.cs; Audio/Vehicles/VehicleEngineVoices.cs; test Tests/EditMode/Audio/Vehicles/VehicleAudioEngineTests.cs — Cách kiểm: EditMode: số loop = số xe trong 300 m (tối đa 24); thử tay lái |
| B-AUD-5 | Vũ khí phương tiện và chi viện: pháo tăng (`gun_cannon`), cối + `whistle_incoming` theo thời gian rơi, rocket/tên lửa/pháo sáng (`flare`), còi khoá IGLA (A2), pháo/AA tàu, `siren` streak | Biết sắp bị pháo, bị khoá tên lửa | `Vehicles/VehicleFxPool.cs:276–326`, `Air/AirFxPool.cs:246`, `Air/AirHudController.cs`, `Naval/NavalFxPool.cs`, `Destruction/StreakController.cs` | M | P1 | B-AUD-4 | Có | sonnet | **[XONG]** wave B (AUD-VEH): Audio/AudioEngine.Vehicles.cs (pháo, cối và còi, tên lửa, pháo sáng); Air/AirAudioDriver.cs:191 (còi khoá); Audio/Vehicles/SirenPlayer.cs — Cách kiểm: EditMode: mỗi gói fx phát đúng nhóm; nghe còi khoá |
| B-AUD-6 | Phản hồi chiến đấu: tiếng dấu trúng thân/đầu/hạ, tiếng giáp, tiếng xác nhận hạ (tổng hợp như `sound/guns.ts:1142–1195, 1231`); bị trúng thì phát có hướng từ gốc đòn; thở nặng khi HP < 30 | Biết chắc mình trúng mà không nhìn HUD | `Weapons/WeaponController.cs:751–764`, `Audio/AudioDirector.cs:120–128` | S | P0 | — | Có | sonnet | **[XONG]** wave A (U9): Audio/HitSounds.cs; Audio/HitSynth.cs; test Tests/EditMode/Audio/HitFeedbackTests.cs — Cách kiểm: EditMode: `HitMessage` kind head → đúng mẫu |
| B-AUD-7 | Đạn bay đủ 3 dải: crack siêu thanh < 12 m, whiz cận âm < 4 m, snap sát tai < 1 m (`sound/acoustics.ts:10–14`), siêu thanh theo vận tốc thật của súng; kèm B-GUN-7 | Biết đạn sượt sát cỡ nào; súng giảm thanh cận âm có tiếng riêng | `Weapons/WeaponController.cs:797–812`, `Audio/AudioEngine.cs:1027–1036` | S | P1 | B-AUD-1 | Có | sonnet | **[XONG]** wave B (AUD-GUNS): Weapons/WeaponController.cs:895 (siêu thanh theo vận tốc thật); Audio/AudioEngine.Guns.cs:429–452 (crack, whiz, snap) — Cách kiểm: EditMode theo vector `flybyTiming` |
| B-AUD-8 | Âm thanh thế giới theo thời gian bay (gắn B-GUN-1): va chạm trễ + giảm theo khoảng cách, nảy (`ricochet`), vỏ đạn rơi theo bề mặt (`shell_brass`), lựu đạn nảy, mìn bíp, sập nhà (`crumble`), rút chốt/ném/đặt đồ/cờ lê/tiêm (`grenade_pin`, `place`, `wrench`, `inject`), dao, tíc vùng bo, đếm ngược | Chiến trường có chi tiết, nghe được lựu đạn rơi cạnh mình | `Weapons/`, `Gadgets/GadgetController.cs`, `Destruction/DestructionWorld.cs`, `UI/HudView.cs` | M | P1 | B-GUN-1 | Có | sonnet | **[XONG]** wave B (AUD-DETAIL): Audio/Detail/DetailSfxTable.cs:135–169; Audio/AudioEngine.Detail.cs; test Tests/EditMode/Audio/Detail/DetailSfxTests.cs — Cách kiểm: Danh sách 15 sự kiện, EditMode mỗi sự kiện 1 ca |
| B-AUD-9 | Nạp đạn theo pha (tháo băng 0,12, lắp 0,62–0,76, kéo khoá) khớp hoạt ảnh `Weapons/WeaponViewModel.cs:332–389`; bolt/pump sau phát; nạp từng viên; nghe người gần nạp đạn | Nghe địch đang nạp là cơ hội tấn công | `Weapons/WeaponController.cs:296–310`, `Character/SoldierAnimator.cs` (ActN) | M | P1 | — | Có | sonnet | **[XONG]** wave B (AUD-GUNS): Weapons/WeaponController.Audio.cs:67–85 (ScheduleGunReload: thời lượng nạp, số viên, kéo khoá; ScheduleGunAfterShot: bolt và bơm); :126 (nghe người gần nạp) — Cách kiểm: EditMode: Kar98k phát 1 bolt sau mỗi phát |
| B-AUD-10 | Nền môi trường (U3c+): gió theo độ cao/thời tiết, mưa theo cường độ (trong nhà lọc thấp như mưa trên mái), biển/sóng vỗ gần bờ, rừng ban ngày, côn trùng ban đêm, lửa gần xác xe; trộn theo lưới 6 m của B-AUD-1 | Bản đồ có không khí riêng, im lặng không "chết" | `Audio/`, `Atmosphere/AtmosphereWeather.cs`, `Map/` | M | P1 | B-AUD-1 | Có | opus | **[XONG]** wave B (AUD-WORLD): Audio/Ambience/AmbienceController.cs:40; Audio/Ambience/AmbienceProfile.cs:22–28 (côn trùng, lửa); Audio/Ambience/ShoreField.cs; test Tests/EditMode/Audio/World/AmbienceTests.cs — Cách kiểm: AudioLab: đi một vòng map 2 phút, ghi âm |
| B-AUD-11 | Che tiếng tốt hơn: 3 tia (thẳng + 2 lệch 1,5 m) để ước lượng âm đi vòng; hệ số truyền theo BoxMat (gỗ, tôn mỏng nhẹ hơn bê tông); cửa mở/tường thủng theo DestructionSim | Nghe đúng địch ở phòng bên hay sau góc | `Audio/AudioOcclusion.cs`, `Audio/AudioMath.cs:260–290` | M | P2 | — | Có | sonnet | **[XONG]** wave B (AUD-WORLD): Audio/AudioOcclusion.cs:186 (DiffractionOffset 1,5 m), ngân sách tia; test Tests/EditMode/Audio/World/OcclusionWorldTests.cs — Cách kiểm: EditMode: nguồn sau cửa mở bị lọc ít hơn sau tường kín; đo ≤ 16 tia/khung |
| B-AUD-12 | Vang theo 5 môi trường: thêm snapshot Forest/Urban/Hilltop, trộn nhiều snapshot có trọng số (`TransitionToSnapshots` với nhiều phần tử) thay vì cắt; gửi reverb theo môi trường của nguồn | Bắn trong phố vang khác bắn trong rừng | `Editor/Audio/AudioMixerBuilder.cs:56–130`, `Audio/AudioEngine.cs:1410–1461` | M | P1 | B-AUD-1 | Có | opus | **[XONG]** wave B (AUD-MIX): Audio/Mix/MixTypes.cs:11–33 (Hilltop, Forest, Urban và bản ADS); Audio/AudioEngine.Mix.cs; Editor/Audio/AudioMixerBuilder.cs:56–130 — Cách kiểm: Dựng lại mixer bằng builder; AudioLab so 5 môi trường |
| B-AUD-13 | Mix động: (a) cửa sổ loudness kiểu HDR audio, tức sự kiện to nhất trong 300 ms quyết định sàn, tiếng nhỏ hơn sàn bị giảm hoặc loại khỏi VoiceLimiter; (b) ducking sidechain (Duck Volume) Ambience/Music theo bus Weapons; (c) limiter cuối Master | Trận đông vẫn rõ tiếng quan trọng, không vỡ tiếng | `Audio/VoiceLimiter.cs`, `Audio/AudioEngine.cs`, `Editor/Audio/AudioMixerBuilder.cs:237` | M | P1 | B-AUD-0 | Có | opus | **[XONG]** wave B (AUD-MIX): Audio/Mix/LoudnessWindow.cs:15 (DuckStartDb); Audio/Mix/PeakLimiter.cs; Audio/Mix/MasterLimiterFilter.cs. Chưa có ghi âm 40 bot — Cách kiểm: Ghi âm cảnh 40 bot: đỉnh ≤ −1 dBFS, không clip |
| B-AUD-14 | Nhạc: port lớp Music của `sound/Soundscape.tsx:140–240` (tổng hợp, theo phase/vùng bo), stinger thắng/thua/streak, phím N | Không khí đầu/cuối trận | `Audio/` (mới), Bus.Music | M | P2 | B-AUD-13 | Có | opus | **[CHƯA]** không có nguồn phát nhạc (Audio/AudioTypes.cs:123–181 chỉ ánh xạ mixer; Audio/AudioEngine.cs:265 chỉ có cờ bật tắt). Chưa có phím N. Chủ dự án ghi "nhạc để sau" (E-4) — Cách kiểm: Nghe 1 trận solo; tắt nhạc bằng N |
| B-AUD-15 | Radio: lọc dải 300–3400 Hz + méo nhẹ + tiếng squelch đầu/cuối cho lệnh radio và ping (`sound/radio.ts:8, 30`), đưa sang bus Voice thay UI; chuẩn bị đường tiếng cho voice chat U8 | Lệnh đội nghe như bộ đàm | `Comms/CommsController.cs:495`, `Audio/` | S | P1 | — | Có | sonnet | **[XONG]** wave C (glue): Comms/RadioAudio.cs (PingSound, bíp theo loại ping); Audio/Mix/RadioFilter.cs; Audio/Mix/RadioDsp.cs — Cách kiểm: AudioLab: 4 loại ping |
| B-AUD-16 | Người nghe ở góc nhìn thứ ba: vị trí ở đầu lính, hướng theo camera | Hướng tiếng gần đúng khi chơi góc 3 | `Audio/AudioDirector.cs:74–90` | S | P1 | — | Có | sonnet | **[XONG]** wave A–C: Audio/AudioDirector.cs:150 (listener theo playerMotor.EffectiveFirstPerson) — Cách kiểm: EditMode: listener = đầu khi `!FirstPerson` |
| B-AUD-17 | (K7) Bộ mẫu tự sinh bằng code (script Node trong `scripts/audio/`, xuất WAV 48 kHz, CC0 vì tự làm): lớp cơ khí từng loại khoá nòng, thump, tiếng UI, squelch radio, đuôi biến thể; thêm biến thể cho nhóm ít tệp (`gun_magnum` 1, `gun_9mm` 2, `ricochet` 1, `impact_water` 1) bằng biến đổi cao độ/EQ/thời lượng | Giảm lặp tiếng, có lớp B-AUD-3 cần mà không mua tài nguyên | `scripts/audio/` (mới), `apps/unity/Assets/Audio/Sfx` | M | P1 | — | Không | opus | **[XONG]** wave A (K7, A-SFX): scripts/audio/ (generate.mjs, recipes.mjs); Assets/Audio/Sfx (226 mẫu theo E-1) — Cách kiểm: Script chạy lại ra tệp giống nhau (seed cố định); nghe thử |
| B-AUD-18 | AudioLab: cảnh/menu debug phát mọi sự kiện ở 10/50/150/400 m, trong 5 môi trường, quanh 8 hướng; hiện meter từng bus và số voice | Chủ dự án nghe bằng tai nghe và duyệt từng thay đổi | `Audio/`, `Bench/`, cảnh mới `Scenes/AudioLab.unity` | S | P0 | — | Có | sonnet | **[XONG]** wave A (U9, AudioLab) và C (glue, 7 trang): Audio/Lab/AudioLabController.cs; Audio/Lab/AudioLabCatalog.cs:28 (10, 50, 150, 400 m); test Tests/EditMode/Glue/AudioLabPagesTests.cs — Cách kiểm: Mở cảnh, bấm phím phát từng nhóm |
| B-AUD-19 | Âm thanh UI (hover, click, trang bị, gacha build-up theo `sound/ui.ts:74, 84`) cho U2 | Meta có cảm giác chạm | `UI/`, `Lobby/` | S | P2 | U2, B-AUD-17 | Có | sonnet | **[XONG]** wave B (META-UI): Account/UiSound/UiSfx.cs; Account/Meta/GachaReveal.cs:106, 202 (nhịp dồn và lật thẻ) — Cách kiểm: Nghe trong sảnh |

### B-UI. Giao diện

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-UI-1 | Đầu lâu hạ dưới tâm (A14), nối với callout chuỗi hạ có sẵn | Phản hồi hạ rõ | `UI/HudView.cs`, `Destruction/StreakController.cs:62–88` | S | P1 | — | Có | sonnet | **[XONG]** wave A–C: UI/HudEffects.cs:259–274 (KillSkullTracker, 1,6 s, tối đa 5); UI/HudOverlayElements.cs:353–381; callout chuỗi hạ có sẵn — Cách kiểm: Ảnh 3 lần hạ liên tiếp |
| B-UI-2 | Màn tải trận có tiến độ (dựng map, làm nóng shader U1) thay khung đứng hình | P0.5 đo khựng 161–2018 ms lúc vào map | `Map/RoomMapLoader.cs`, `Bench/PsoWarmup.cs`, UXML mới | S | P1 | U1 | Có | sonnet | **[XONG]** wave A (A-HUD): UI/Battle/MapLoadingScreen.cs:38–61 (LoadProgressMath theo shader và PSO). Chưa đo số khung trên 100 ms — Cách kiểm: Video vào trận; không khung > 100 ms khi đã hiện thanh tiến độ |
| B-UI-3 | Netgraph trong PerfOverlay (F3): ping, số `correct`/phút, tuổi gói nội suy | Biết vì sao giật/lệch khi chơi online | `Bench/PerfOverlay.cs`, `Net/NetClient.cs` | S | P1 | — | Có | haiku | **[XONG]** wave A (U9): Bench/PerfOverlay.cs; Net/NetGraphStats.cs (NetClient dùng); phím F3 (Input/TenTidesInput.cs); test Tests/EditMode/NetGraphStatsTests.cs — Cách kiểm: Ảnh F3 trong trận thật |

### B-PERF, B-NET, B-REL. Hiệu năng, mạng, phát hành

Hiện trạng:
- `Debug.Log` trong đường nóng: mỗi phát trúng (`Weapons/WeaponController.cs:762`), mỗi lần server sửa lệch (`Net/NetClient.cs:631`). Trong bản build mỗi log tốn tạo stack trace.
- `Net/NetClient.cs:333` ghi 8 ký tự đầu của token khách vào log.
- Nội suy lùi cố định 0,1 s (`Net/NetInterp.cs:196`), phải khớp `LAG_INTERP = 0.1` của server (`apps/server/src/battle/lagComp.ts:14`). Đổi một bên là trượt dò trúng, nên không đề xuất nội suy thích ứng.
- Gửi move 15 Hz (`Net/NetClient.cs:61`), dội rtt có (`Net/NetClient.cs:473–477`).
- Shader lấy bằng `Shader.Find` ở 44 chỗ ngoài Editor, có chuỗi dự phòng về "Standard" (vd. `Vehicles/VehicleModelBuilder.cs:591`, `Naval/NavalWorld.cs:739`). Shader "Standard" không chạy trên URP. Nếu URP Lit/Unlit bị loại khỏi bản build thì vật thể hiện màu hồng.
- Burst và Collections có sẵn gián tiếp qua URP (`apps/unity/Packages/packages-lock.json:29, 54–56`), chưa khai báo trong `manifest.json`.

| ID | Việc cụ thể | Vì sao | Tệp/vùng Unity | Công | Ưu tiên | Phụ thuộc | Ed. | Model | Cách kiểm |
|---|---|---|---|---|---|---|---|---|---|
| B-PERF-1 | Bọc log đường nóng bằng cờ verbose hoặc `[Conditional("TT_VERBOSE")]` | Bỏ giật nhỏ khi bắn trúng liên tục | `Weapons/WeaponController.cs:762`, `Net/NetClient.cs:631`, các log khác ngoài Bench/Editor | S | P0 | — | Không (biên dịch lúc nghiệm thu) | haiku | **[XONG]** wave A–C: Weapons/WeaponController*.cs không còn Debug.Log trong đường bắn; Net/NetClient.cs không còn log sửa lệch; Net/BattleConnection.cs:43–44 (TT_VERBOSE); Net/NetLog.cs. Log còn lại chạy khi vào và rời phòng — Cách kiểm: grep không còn `Debug.Log(` trong đường mỗi khung/mỗi phát |
| B-NET-1 | Bỏ token khỏi log | Không lộ token khách trong log người chơi gửi lên | `Net/NetClient.cs:333` | S | P0 | — | Không | haiku | **[XONG]** wave A–C: Net/NetLog.cs (che token: Hide, Scrub); Net/NetClient.cs:252, 333 chỉ ghi dạng đã che — Cách kiểm: grep `GuestToken` trong chuỗi log = 0 |
| B-PERF-2 | Kiểm shader bản build: thay `Shader.Find` dự phòng bằng tham chiếu serialize (MapArtLibrary hoặc asset mới), bỏ dự phòng "Standard"; ghép vào U1 | Bản IL2CPP không hồng | 44 chỗ `Shader.Find` | S | P1 | U1 | Có | sonnet | **[XONG]** wave B (HYGIENE): Settings/ShaderLibrary.cs (mọi Shader.Find nằm trong thư viện, không dùng "Standard"); test Tests/EditMode/Net/ShaderLibraryRefTests.cs; docs/PERF.md (0 vật liệu hồng ở 9 map) — Cách kiểm: Bản build: 0 vật liệu hồng ở 9 map |
| B-PERF-3 | Ngân sách âm thanh 50v50 sau B-AUD-2/4: đo `AudioEngine.Tick` và số raycast/khung | Âm thanh mới không ăn FPS | `Audio/AudioEngine.cs:407–480` | S | P1 | B-AUD-2, B-AUD-4 | Có | sonnet | **[MỘT PHẦN]** có ngân sách 16 tia mỗi khung (Audio/AudioEngine.cs:22; Audio/AudioOcclusion.cs). Thiếu số đo AudioEngine.Tick ≤ 0,3 ms trong trận 50v50 — Cách kiểm: Profiler: Tick ≤ 0,3 ms, raycast ≤ 16/khung |
| B-NET-2 | Test khoá hằng: `NetInterp.INTERP_DELAY` = `LAG_INTERP` server (đọc từ vector hoặc hằng xuất) | Không ai vô tình đổi làm hỏng dò trúng | `Net/NetInterp.cs:196`, test EditMode Net | S | P1 | — | Có | haiku | **[XONG]** wave A–B: Tests/EditMode/Net/NetInterpLockTests.cs — Cách kiểm: Test đỏ khi đổi hằng |
| B-NET-3 | Thử mạng xấu: 100/200 ms, mất 2% gói (Network Link Conditioner của macOS); đo số `correct`, tỉ lệ trúng xác nhận, killcam | Biết game chơi được với mạng thật | Không đổi code, ghi kết quả vào §2 | M | P1 | B-UI-3 | Có | sonnet | **[XONG]** wave B (NET-REAL) và C (server-lag): docs/NET-REAL.md. Số liệu là mô phỏng và bot headless, chưa qua mạng thật — Cách kiểm: Bảng số đo 3 mức mạng |
| — | Hiệu năng lớn (Burst/Jobs, Mesh LOD nhà, 50v50 ≥ 120 FPS) | | | | | | | | đã có: U6 |
| — | Build Mac IL2CPP + làm nóng shader | | | | | | | | đã có: U1 |
| B-REL-1 | Build Windows: Mono build được từ Mac; IL2CPP Windows cần máy Windows; ký và Steam cần phí (D5) | Có bản cho người chơi Windows | Build Profiles | M | P2 | U1, D4 | Có | sonnet | **[CHƯA]** chưa cài module Windows; IL2CPP Windows cần máy Windows (E-4, E-5) — Cách kiểm: Chạy được trên máy Windows thật |
| — | Báo crash (Sentry) | | | | | | | | tạm hoãn (P6.6) |

## C. Lộ trình theo đợt

Nguyên tắc như §2b: việc cần Unity xếp một hàng (một Editor, một agent vào Play mode); việc không cần Unity chạy song song trong
worktree `oc/<tên>`. ID cũ giữ nguyên, chỉ thêm việc mới hoặc mở rộng.

**Trạng thái 12/2026 (sau wave A, B, C).** Bảng ánh xạ ngắn, lấy từ E-1, E-2 và bằng chứng trong mã. Đợt chưa xác định được wave ghi rõ.

| Đợt | Trạng thái | Ghi chú |
|---|---|---|
| K4 | Xong (wave C) | Bảng chuỗi vi/en, 862 khoá |
| K6 | Xong (wave A) | Core/Audio và vector acoustics |
| K7 | Xong (wave A) | 226 mẫu tự sinh (B-AUD-17) |
| K9 | Có mã, chưa rõ đợt | Log đường bắn đã bỏ, log token đã che |
| K10 | Xong (wave A) | RagdollBoxTests trong CoreTests~ |
| U1 | Không rõ | E-4 ghi "đang chạy" lúc bàn giao. Cần Claude xác nhận |
| U2 | Xong (wave A và B) | Đăng nhập (A-ACC), gacha, kho skin, gunsmith, thẻ tên (META-UI). Skin trong trận chưa kiểm |
| U3a | Một phần | Thiếu hitStop (A-HUD đã có cửa hàng, heal, ống ngắm, áp chế) |
| U3b | Xong (wave A) | WarCommand, tường vùng bo, vòng kế tiếp |
| U3c | Xong (wave A và B) | Gió, mưa, radio, ping, máy tàu và máy bay |
| U3c+ | Xong (wave B và C) | Bước chân, động cơ, nền môi trường, radio |
| U4 | Một phần (wave C) | Đổi vi/en lúc chạy xong. Phụ đề và mù màu chưa |
| U5 | Xong (wave A) | UAV, thùng dù, TOW |
| U6 | Một phần (wave C) | Đo build IL2CPP (docs/PERF.md). Chưa đo 50v50 ≥ 120 FPS |
| U7 | Đang làm (wave D) | B-NET-2 xong. Chốt parity là việc đợt D |
| U8 | Xong (wave B) | Voice WebRTC. Chưa thử giữa 2 máy |
| U9 | Xong (wave A) | AudioLab, 96 voice, DSP 512, tiếng trúng và hạ, SMAA/FXAA/TAA, netgraph F3 |
| U10 | Xong (wave B và A) | Súng nhiều lớp, vang 5 môi trường, đạn bay |
| U11 | Một phần | B-AUD-5, B-AUD-9, B-AUD-13 xong. B-PERF-3 chưa đo |
| U12 | Một phần | B-VIS-2, 3, 5, 8 xong. B-VIS-4 thiếu vũng nước và giọt mưa |
| U13 | Xong (wave A) | B-VEH-1 đến B-VEH-5 |
| U14 | Xong (wave A và B) | B-MOV-1, 2 (có test Core), 4, 5, 6 |
| U15 | Một phần | B-GUN-4, 5, 7 và B-VIS-6, 7, 9, 10, B-UI-1, 2 có mã. B-GUN-6 còn thiếu |
| U16 | Một phần | B-AUD-11, B-AUD-19 xong. B-AUD-14 và B-REL-1 chưa |
| K8 | Đang làm (wave D) | Đợt docs này |

### Hàng không cần Unity (chạy song song ngay)

| ID mới | Gồm | Model | Worktree | Ghi chú |
|---|---|---|---|---|
| K6 | B-AUD-1 (Core/Audio + vector acoustics) | sonnet | oc/acoustics | Chặn B-AUD-3, 7, 10, 12 |
| K7 | B-AUD-17 (bộ mẫu tự sinh) | opus | oc/sfxgen | Chỉ tạo tệp mới trong `scripts/audio/` và `Assets/Audio/Sfx`; nhập vào Unity ở U10 |
| K8 | Sửa checklist: A1–A3 đổi trạng thái, thêm dòng A4–A18, dòng phần cứng thành N/A (nếu D8 đồng ý) | haiku | oc/parity4 | Chỉ sửa `docs/PARITY-CHECKLIST.md` |
| K9 | B-PERF-1 + B-NET-1 (log) | haiku | oc/logs | Biên dịch và chạy test khi đến lượt Unity tiếp theo |
| K10 | Phần Core của B-MOV-2 (ragdoll va hộp + xung lực) | sonnet | oc/ragdoll | `dotnet test`; gắn vào view ở U14 |
| K4 | (đã lập) bảng chuỗi vi/en | haiku | oc/strings | |

### Hàng Unity (lần lượt, đề xuất thứ tự)

| Thứ tự | ID | Gồm | Model | Lý do xếp chỗ này |
|---|---|---|---|---|
| 1 | U1 | (đang chạy) build Mac IL2CPP + làm nóng shader; thêm B-PERF-2 | sonnet | Đã chạy |
| 2 | U9 (mới) | B-AUD-0, B-AUD-18, B-AUD-6, B-AUD-16, B-VIS-1, B-UI-3 | sonnet | Việc nhỏ, lợi ngay, dựng AudioLab để duyệt các đợt âm thanh sau |
| 3 | U2 | (đã lập) meta UI | sonnet | Giữ vị trí cũ sau U9; nếu chủ dự án muốn âm thanh trước thì đổi chỗ với U3c+ (D6) |
| 4 | U3c+ | U3c cũ (gió/mưa, radio, máy tàu/máy bay) + B-AUD-2 bước chân, B-AUD-4 mọi động cơ, B-AUD-10 nền môi trường, B-AUD-15 radio | opus | Lấp lỗ âm thanh lớn nhất (A1, A4, A12) |
| 5 | U10 (mới) | B-AUD-3 tiếng súng nhiều lớp, B-AUD-12 vang 5 môi trường, B-AUD-7 đạn bay; nhập mẫu K7 | opus | Cần K6, K7 xong |
| 6 | U3a+ | U3a cũ (cửa hàng, heal, adrenaline, hướng bị bắn, hitstop, ống ngắm, killcam xe) + B-GUN-1, B-GUN-2, B-GUN-7, B-AUD-8 | sonnet | Cùng vùng WeaponController/HudView nên gộp một lượt |
| 7 | U3b | (đã lập) WarCommand, tường vùng bo | sonnet | |
| 8 | U11 (mới) | B-AUD-5, B-AUD-9, B-AUD-13, B-PERF-3 | opus | Hoàn thiện âm thanh, đo ngân sách |
| 9 | U4 | (đã lập) song ngữ, phụ đề + chỉ báo âm thanh, mù màu | sonnet | Phụ đề âm thanh cần danh sách sự kiện từ U3c+/U10/U11 |
| 10 | U12 (mới) | B-VIS-2, B-VIS-3, B-VIS-4, B-VIS-5, B-VIS-8 | opus | Đợt hình ảnh môi trường |
| 11 | U13 (mới) | B-VEH-1 … B-VEH-5 | opus | |
| 12 | U14 (mới) | B-MOV-1, B-MOV-2 (gắn K10), B-MOV-4, B-MOV-5, B-MOV-6 | sonnet (B-MOV-5: opus) | |
| 13 | U5 | (đã lập) UAV, thùng dù, TOW | opus | |
| 14 | U15 (mới) | B-GUN-4, B-GUN-5, B-GUN-6, B-VIS-6, B-VIS-7, B-VIS-9, B-VIS-10, B-UI-1, B-UI-2 | opus | Đánh bóng |
| 15 | U6 | (đã lập) hiệu năng 50v50 | sonnet | Đo sau khi đã thêm âm thanh và hiệu ứng |
| 16 | U7 | (đã lập) chốt parity + web/Unity cùng phòng; thêm B-NET-2, B-NET-3 | sonnet | |
| 17 | U8 | (đã lập) voice chat, cần hỏi gói | sonnet | |
| 18 | U16 (mới) | B-AUD-11, B-AUD-14, B-AUD-19, B-REL-1 | sonnet | P2 |

Mỗi đợt Unity xong thì Claude Code nghiệm thu như §2b: Core `dotnet test`, EditMode, `pnpm typecheck`, `pnpm test`, chạy trận thật,
ảnh hoặc bản ghi âm từ AudioLab gửi chủ dự án.

## D. Câu hỏi cho chủ dự án

1. **Gói Unity miễn phí:** đồng ý thêm `com.unity.localization` (U4) và `com.unity.webrtc` (U8) không? Có muốn khai báo tường minh `com.unity.burst` và `com.unity.collections` (đang có gián tiếp qua URP) cho U6 không? Kế hoạch không cần gói âm thanh ngoài (Steam Audio đã bị bỏ).
2. **Nguồn âm thanh:** chỉ tự sinh (K7), hay chấp nhận thêm mẫu Freesound có giấy phép đúng CC0 (lọc từng tệp)? Các bộ "royalty-free" như Sonniss GDC không phải CC0 nên kế hoạch không dùng.
3. **IK chân tắt ngoài 26 m** (`Character/SoldierAnimator.cs:43, 546`): có tính là "giảm hoạt ảnh nhân vật" bị cấm không? Giữ hay bật ở mọi khoảng cách?
4. **Thiết bị test:** tai nghe để duyệt AudioLab; một máy Windows (đo hiệu năng, build IL2CPP); tay cầm thật; cài Network Link Conditioner (Xcode Additional Tools, miễn phí, cần Apple ID) cho B-NET-3.
5. **Phí:** Apple Developer 99 USD/năm (ký, notarize), chứng chỉ ký Windows, Steam Direct 100 USD. Khi nào làm?
6. **Thứ tự:** làm U3c+ (bước chân, động cơ) trước U2 (meta UI) không? Mặc định trong Phần C là U9 → U2 → U3c+.
7. **Luật server:** sát thương theo bộ phận (tay/chân), lực cản đạn, xuyên theo vật liệu chi tiết hơn đều là thay đổi server. Mặc định giữ nguyên server. Có muốn mở dự án riêng (sửa cả server và web) không?
8. **Dòng "Thông báo phần cứng WebGL2"** trong checklist: đánh dấu N/A cho bản native được không?
9. **Hiệu ứng mạnh** (chromatic, motion blur, rung khi tự bắn): mặc định tắt hay bật?
10. **Nhạc:** muốn nhạc tổng hợp như web (B-AUD-14) hay bỏ hẳn nhạc trong trận?

## E. Trạng thái bàn giao — cập nhật 2026-12-18 (Claude Code điều phối; agy/Gemini viết mã, haiku chạy Unity/đo, Claude duyệt)

### E-00000. Kế hoạch lên mức A (25/12, Q1–Q5 đã chốt)
Phê bình kiểu reviewer + kế hoạch theo giai đoạn, có tiêu chí đo: `docs/A-GAME-PLAN.md`. Q1–Q5 đã chốt 25/12 (mục 6): hướng hiện đại, thật nhất có thể. Trạng thái từng đợt ở mục 10 của tệp đó.

### E-0009. Đợt W32 (02/01/2027, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
Kế hoạch: `docs/W30-PLAN.md` mục 7. Đợt tiếp theo: W33 (công trình đáng để chiếm), `docs/W33-PLAN.md`.

**Đã làm**
- **Trường học ở Điện Biên (cờ D):** hai tầng, sân giữa, cổng và tường bao (`Map/School/*`).
- **Khu nghiên cứu ở Stalingrad (cờ C, dời 35 m về nam):** gian máy, hành lang, phòng kín. Phá máy phát thì tối, có đèn khẩn cấp đỏ; giữ E 4 giây để sửa (`Map/Lab/*`, `apps/server/src/battle/power.ts`, dữ liệu `war.power`).
- **Bến cảng ở Alamein (cờ G):** mê cung container, cần cẩu, kho, cầu cảng (`Map/Harbour/*`).
- **Đèn pin gắn súng:** phụ kiện `flashlight`, 300 đồng, mọi súng trừ ống phóng. Phím **N** (bật nhạc chuyển sang **Alt+N**), tay cầm LB+RB. Người khác thấy luồng sáng. Trong vùng tối, bot nhìn gần hơn; ai bật đèn thì dễ bị thấy hơn. Đèn tự dịu khi soi tường gần.
- **Cân Alamein:** trước đây lệch hẳn về phía tây (73 thắng, 6 thua), có từ trước W32. Nửa đông nay đối xứng nửa tây, bỏ gờ đất, thêm `front`.
- **Sửa lỗi W31:** nhà chứa và đài chỉ huy sân bay bị mất vật liệu bề mặt trong bản build. Thời gian đặt công trình lúc tải cũng giảm.

Va chạm của ba công trình chỉ có một nguồn là bảng `Boxes`, bản chép ở `packages/content/src/siteBoxes.ts`.

**Kết quả kiểm (02/01):** EditMode 2318/2318, Core 726, pnpm 928 đạt / 1 bỏ qua, chuỗi 1245 khoá, build Mac 0 lỗi, 0 ngoại lệ. Ảnh duyệt từ bản build.
**Đèn pin qua server thật** (ba máy giả): mua, bật, tắt, chống bấm dồn, đổi súng thì tắt, người khác thấy, người vào muộn thấy: đúng. Tin nhắn sai dạng không làm sập server.
**Bot chiếm được cờ mới:** D 80/80 trận, G 80/80, C 40/40. Không có bot kẹt trong 200 trận.

**Cân bằng hai phía bản đồ** (vé tây trừ đông)

| Bản đồ | Số trận | Lệch | Thắng tây / đông |
|---|---|---|---|
| Alamein | 80 | +3,2 ± 4,3 | 40 / 39 |
| Điện Biên, mẫu xác nhận | 80 | +3,3 ± 5,4 | 39 / 38 |
| Điện Biên, gộp mọi mẫu | 140 | +8,9 ± 3,9 | 79 / 58 |
| Stalingrad | 40 | −15,9 ± 9,9 | 19 / 21 |

Điện Biên đạt ở mẫu đã hẹn trước, nhưng gộp lại thì hơi quá ngưỡng 7. Stalingrad mới có 40 trận, chưa kết luận được. Cân lại cùng luật mới ở W33.

**fps** (99 bot, mưa, 1080p, Điện Biên, 3 cặp xen kẽ W31/W32): góc 118 ngang nhau: CPU luồng chính chênh +0,21, −0,13 và −0,01 ms, GPU −0,17, +0,30 và −0,43 ms. Góc 18, sát trường học: CPU +0,46, +0,06 và −0,08 ms, GPU +0,49, +0,33 và +1,09 ms.
**Khựng còn sót, có từ trước W32:** thỉnh thoảng một chuỗi khung 50–90 ms, kẹt ở luồng chính trong `PostLateUpdate`, không do GC hay GPU, bộ ghi khựng để `việc=?`. Gặp ở 2/6 lượt W31 và 4/6 lượt W32, mẫu nhỏ nên chưa kết luận W32 làm nặng hơn. Việc đầu tiên của W33.
**Đèn pin:** GPU thêm khoảng 1 ms mỗi khung ở góc nhìn một ban đêm (2 cặp, chỗ đứng không giống hệt nhau).

**Chưa kiểm**
- Bắn hỏng và sửa máy phát qua mạng thật; đèn tắt khi chết qua mạng thật (ba việc này đã có test đơn vị ở server).
- fps ngay trong từng công trình so với góc 118; nhiều người cùng bật đèn trong bản build.
- Bản Windows, 1440p, mức thấp, âm thanh, tay cầm.

**Phát hiện để làm tiếp**
- Kính khu nghiên cứu không cản đạn. Bot không dùng tầng trên của trường.
- Cát Alamein nhìn từ trên cao thấy rõ ô lặp. Ở Điện Biên, sông cắt qua gờ núi rìa bản đồ thành vách dựng đứng.
- Tên cờ chỉ có tiếng Việt, kể cả khi chọn tiếng Anh (mọi bản đồ).
- Bến cảng ở Normandy chưa làm.

**Công cụ mới:** `-tt-power off`, `-tt-light` (không dùng cùng `-tt-view`: góc nhìn tự do ẩn súng nên không có luồng sáng), `apps/server/src/tools/siteNav.ts`.

### E-0008. Đợt W31 (02/01/2027, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
Kế hoạch: `docs/W30-PLAN.md` mục 6. Đợt tiếp theo: W32 (bến cảng, khu nghiên cứu, trường học), mục 7 của tệp đó.

**Đã làm**
- **Máy bay phản lực ở chế độ chiến trường:** mỗi phe một chiếc, có lại sau 120 giây. Chạy đà cất cánh, pháo, 2 bom, 2 tên lửa không đối không, pháo sáng; ra khỏi rìa phía nhà 700 m trong 6 giây để nạp lại. Igla khoá được. Bot lái được. Luật ở `packages/content/src/warJet.ts`, `apps/server/src/battle/{jets,jetPilot}.ts`, bản C# `Core/Air/WarJet.cs`; máy khách ở `Scripts/Air/Jet*`.
- **Sân bay Điện Biên:** nhà chứa, đài chỉ huy leo lên được, bồn nhiên liệu nổ được, đèn đường băng ban đêm (`Map/Airfield/*`, va chạm ở `packages/content/src/airfieldBoxes.ts`).
- **Nhìn từ trên cao:** núi xa ngoài biên ở 4 bản đồ (`Terrain/FarTerrain*.cs`), đất bớt lặp vân, sương mù riêng khi bay.
- **Khói rẻ hơn:** `TenTidesSmokeLit.shader`. Tường khói dày ngay trước ống kính: GPU từ 61–81 ms xuống 13–14 ms mỗi khung (99 bot, 1080p, mức cao).
- **Bot giữ lệnh:** bot đang được người chơi ra lệnh không còn bỏ đi lái máy bay, trực thăng hay ngồi ụ súng ngoài vùng lệnh.
- **Cân hai phía Điện Biên:** dời điểm chiếm cờ D về phía tây 24 m. `pace.ts` có thêm thống kê theo phía bản đồ.

**Kết quả kiểm (02/01):** EditMode 2291/2291, Core 726, pnpm 920 đạt / 1 bỏ qua, chuỗi 1239 khoá, build Mac 0 lỗi và 0 ngoại lệ. Ảnh duyệt từ bản build.
**Máy bay** (10 trận bot): 38/38 lần cất cánh được, 0 lần tự rơi; gây khoảng 2% số hạ gục (trần 12%).
**Cân bằng** (160 trận, hạt giống khác lúc chỉnh, nửa số trận đổi chỗ): đông hơn tây −4,3 ± 3,6 vé, trong ngưỡng 7. Trước khi sửa là +22,7. Phía tây thắng 93, phía đông 65, nên vẫn hơi nghiêng về tây.
**fps** (99 bot, mưa, 1080p, 3 cặp xen kẽ W30/W31): thời gian CPU luồng chính ở góc 118 chênh +0,45, +0,26 và −0,24 ms; GPU giảm khoảng 1,2 ms. Góc 18 bớt giật: khung p99 từ 49–89 ms xuống 19–23 ms. Phần chậm 0,6 ms của W30 chưa tìm ra nguồn.

**Chưa kiểm**
- **Người lái máy bay qua mạng thật: chưa kiểm.** Lần thử bằng phòng thật bị dừng giữa chừng, không có kết quả dùng được. Mới có test đơn vị ở server và máy khách, trận toàn bot, và chế độ xem thử trong bản build. Cần chơi thử tay.
- Người vào trận muộn khi máy bay đang bay; mạng 200 ms / mất 3% với máy bay; bồn nhiên liệu cháy trong bản build; âm thanh máy bay bằng tai; tay cầm.
- Bản Windows, 1440p, bảng màu cho người mù màu; khói ở mức thấp và trung bình.

**Phát hiện để làm tiếp**
- Ở Điện Biên bot gần như chỉ đánh ở cờ D, một phần ở B và C. Cờ A, F, G không đổi chủ lần nào trong 160 trận.
- Server không biết núi xa; máy khách tự giữ máy bay cao hơn núi 4 m.
- Lựu đạn nổ gần cũng kích nổ được bồn nhiên liệu.

**Công cụ mới:** `-tt-jet park|roll|fly|cockpit|dive`, `-tt-smokewall <n>`.

### E-0007. Đợt W30 (01–02/01/2027, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
Kế hoạch: `docs/W30-PLAN.md`. Đợt tiếp theo: W31 (máy bay phản lực, sân bay), mục 6 của tệp đó.

**Đã làm**
- **Vết thương đúng chỗ trúng:** server báo vùng, bên, điểm trúng (`wound`); máu loang trên vải, giọt và vệt trên đất, khô dần (`SoldierWound*`, `GoreDirector.Bleed.cs`). Cài đặt "Máu: Giảm" và "Ẩn mất chi" chỉ đổi hình, không đổi luật.
- **Mất tay, mất chân:** đạn từ 60 sát thương vào chi, nổ từ 40, hoặc đại liên trúng lại chi đã bị thương. Mất tay chỉ còn súng lục; mất chân thì chậm, không nhảy, không chạy nhanh. Giữ E để garô cho mình hoặc đồng đội, kéo đồng đội vào chỗ nấp. Luật ở `apps/server/src/battle/wounds.ts`, số ở `packages/content/src/wounds.ts` và `Core/Combat/Wounds.cs`.
- **Túi đồ (phím J):** 12 ô, lắp và tháo phụ kiện khi đang chơi, có hoạt ảnh tay và súng (`UI/Bag/*`, `WeaponViewModel.Fitting.cs`, server `bag.ts`).
- **HUD và bản đồ nhỏ:** ẩn bớt khi không cần, hình người báo chi bị thương, bản đồ nhỏ có ba mức phóng.

**Kết quả kiểm (02/01):** EditMode 2257/2257, Core 723, pnpm 896 đạt / 1 bỏ qua, chuỗi 1219 khoá, build Mac 0 lỗi. Ảnh duyệt từ bản build. Phòng thật với 3–5 máy giả qua WebSocket: lắp, tháo, từ chối, mất chi, garô, kéo, người vào muộn đều đúng. Bản build chạy 180 giây với 99 bot không có ngoại lệ.
**Cân bằng** (Điện Biên, 99 bot): mất chi 5,79% số lần trúng mà còn sống (mục tiêu 3–8%). 160 trận, nửa số trận đổi chỗ hai phe: phía đông bản đồ hơn vé 101 trận, phía tây 57. Lệch do bản đồ, sửa ở W31.
**fps** (99 bot, mưa, 1080p, 3 cặp xen kẽ W29/W30): góc 118 chậm hơn khoảng 0,6 ms mỗi khung (80,5 → 76,6 fps), vượt trần 0,5 ms đã đặt. Góc 18 trung vị ngang nhau.

**Chưa kiểm:** bản Windows; 1440p; bảng màu cho người mù màu trong ảnh; mạng 200 ms / mất 3% với luật mới; trúng đạn thật qua mạng (mới gọi thẳng hàm server); nguồn gây mất chi theo từng loại súng (công cụ đo chưa tách).

**Phát hiện để làm tiếp**
- Khói dày ngay trước ống kính làm GPU tốn 50–80 ms mỗi khung. Có từ trước W30.
- Tay cầm và báng lắp vào chưa có mô hình trên súng. Băng đạn rút ra lúc thay đạn thường còn vệt nâu (ảnh nướng), cần nướng lại ở `guns_bake.py`.
- Gói tin sai định dạng thì Colyseus ngắt kết nối máy gửi (thiết kế của thư viện). Client phải kiểm trước khi gửi.

**Công cụ mới:** `-tt-wound`, `-tt-wounds`, `-tt-bag [fit:<điểm>[@0..1]]`, `-tt-hudstate`, `-tt-minimap 0..2[n]`.

### E-0006. Đợt W29 (01/01/2027, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
Đợt tiếp theo: `docs/W30-PLAN.md`.

**Đã làm** (theo `docs/A-GAME-PLAN.md`)
- **Khung hình (1C.6):** `PuddleLit` và mảnh vỡ vào lại SRP Batcher (`TenTidesPuddleInput.hlsl`, `DebrisPool` dùng chung vật liệu).
- **Khựng đầu trận (3.1):** dựng trước lưới trang bị và súng dưới màn tải (`SoldierPrewarm.cs`), tối đa 4 lính mới mỗi khung, sổ ghi khựng `[Hitch]` (`HitchLog.cs`).
- **Bước chân (1E.3):** hướng và khoảng cách rõ hơn (`FootstepSpatial.cs`), bài thử 10 lần ở Audio Lab, phím T (`StepTrial.cs`).
- **Bot (1D.5):** phản ứng chậm khi bị bất ngờ, phát đầu ở xa hay trượt rồi chụm dần (`botSenses.ts`).
- **Súng phóng:** RPG-7, Igla, TOW có mô hình riêng, ống ngắm AWM tròn. Đường ngắm RPG-7 và TOW trước đây cao hơn thước ngắm thật, đã sửa.
- **Dưới nước:** chìm sâu thì bỏ phần tính mép sóng, mặt nước nhìn từ dưới rẽ sớm trong shader.

**Kết quả kiểm (01/01):** EditMode 2227/2227, Core 713, pnpm 878 đạt / 1 bỏ qua, chuỗi 1174 khoá, build Mac 0 lỗi. Ảnh duyệt từ bản build.
**fps** (99 bot, Điện Biên, cùng hạt giống cây, 3 cặp xen kẽ W28/W29, trung vị): góc 118: 62 → 99 fps (từng cặp +38%, +49%, +65%); góc 18: 82 → 81 fps, không khác biệt rõ. Máy bận hơn từ lượt hai nên phần trăm chỉ để tham khảo. Chưa đạt 120 fps.
**Khựng** (khoá 60 fps): các khung khoảng 300 ms nằm trọn dưới màn tải. Sau màn tải, 3 lượt thường có tổng cộng một khung 50 ms; lượt kèm theo dõi PSO có thêm 51 và 83 ms.
**Lặn:** 150 → 155 fps khi yên, 136 → 139 fps khi bom đạn. Đã thử vẽ nửa độ phân giải và bỏ bước chép màu, không nhanh hơn nên gỡ.
**Bot** (80 trận): hạ gục −3,8%, thắng 40:40.

**Chưa kiểm:** bản Windows; bài thử hướng bước chân bằng tai nghe (mục tiêu 8/10); cảm giác bot với người thật; súng phóng trên vai lính nhìn từ ngoài; 1B.6 chờ chủ dự án chơi thử.

**Công cụ mới:** `BATTLE_SEED` (server, cố định cây để đo fps), `-tt-fpscap N`, `-tt-hitch`, `-tt-hitch-pso`, `-tt-ab srp:puddle|srp:debris|dive:pass|dive:flat|dive:under`.

### E-0005. Đợt W28 (27–28/12, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
**Đã làm** (theo `docs/A-GAME-PLAN.md`)
- **Quân phục hai phe (1A.6):** Xanh ô liu sẫm, Đỏ cát sáng có mũ trùm, băng tay và găng theo phe. Trang phục mua vẫn giữ tông phe (`OutfitLook.TeamKey`). Phân biệt được ở 30 và 60 m khi nắng, mưa, đêm; ở 100 m khi nắng.
- **Súng:** M249 (dây đạn, hộp đạn), DP28, Kar98k, hai shotgun và SCAR có mô hình riêng (`scripts/assets/guns_new.py`). M416, UMP45, SCAR có kính chấm đỏ có khung; chấm tròn tính theo góc nhìn (`Materials/Fx/Reticle.shader`).
- **Nạp đạn góc nhìn thứ nhất (1B.4):** súng nghiêng vào giữa, thấy băng đạn và tay trái; kéo khoá khi hết đạn; bị ngắt thì về tư thế không giật (tối đa 3 cm mỗi khung). `WeaponViewModel.Reload.cs`, `Core/Combat/GunActTimeline.cs`.
- **Ba địa danh Điện Biên (1C.4):** hầm chỉ huy, sân bay Mường Thanh, đồi A1 (`Map/LandmarkDress.cs`, `scripts/blender/landmarks.py`).
- **Di vật và lửa (1C.5):** xác M24, đạn pháo, dù, cục đất văng; lửa nổ đi vàng, cam, khói đen, không ngả hồng trên trời xanh.
- **Hồi sinh (1D.3):** server liệt kê chỗ ra và lý do chỗ bị khoá (`spawnOptions`), thêm "cạnh đồng đội"; không chọn thì ra chỗ gần mặt trận nhất.
- **Âm thanh súng (1E.2):** thêm mẫu gần, xa và đuôi vang thung lũng; cân lại độ to.
- Mặt cắt gần của camera trận 0,3 → 0,05 m: trước đó đứng trong hầm thấp ngước lên là nhìn xuyên trần.

**Kết quả kiểm (28/12):** EditMode 2211/2211, Core 711, pnpm 873 đạt / 1 bỏ qua, chuỗi 1174 khoá, 280 tệp âm thanh khớp bản dựng lại, build Mac không lỗi shader hay ngoại lệ. Ảnh duyệt từ bản build.
**Nhịp trận Điện Biên** (40 trận, 99 bot, seed 700 và 900, nửa số trận đổi chỗ): từ lúc ra tới lúc gặp địch trung vị 10,2–10,9 giây (mục tiêu dưới 25); thấy địch trong 2,2 giây đầu 5,6% (mục tiêu dưới 8%); thắng Xanh 22, Đỏ 18.
**fps** (99 bot, mưa, 1080p, 3 cặp xen kẽ W27/W28, trung vị): góc 18: 87,4 → 90,5 fps; góc 118: 89,1 → 88,0 fps, GPU 10,4 ms cả hai. Ngang nhau. Góc 18 dao động mạnh giữa các lượt (83–106) nên đừng coi là nhanh hơn. Chưa đạt 120 fps (W29).
**Test sửa:** hai test âm thanh trước đây xanh nhờ may (nhóm `gun_*` chỉ cho 4 tiếng cùng lúc nên pool không bao giờ đầy), nay kiểm đúng clip, vị trí và pool đầy.

**Chưa kiểm:** bản Windows; nghe thử tiếng súng mới bằng tai nghe; đuôi vang thung lũng trong trận thật; bộ nhớ GPU của vân súng 2K; người thật chơi với chỗ hồi sinh mới.

**Phát hiện để làm tiếp**
- RPG-7, TOW, Igla còn mượn hình; ống ngắm AWM là khối hộp (xong ở W29). Ghi chú cũ về xác xe tăng đồi A1 là sai: ba khối hộp nằm ở hầm chỉ huy và W28 đã thay bằng mô hình M24.
- Shader đất A1 không nhận đèn phụ (chớp nổ ban đêm). Cỏ mọc xuyên tấm lát sân bay.
- Công cụ chụp mới: `-tt-soldiers`, `-tt-gunpose reload:<mốc>[e]`, `-tt-shot-deploy` (server cần `BATTLE_DEV=1`), `-tt-waterfx land`.

### E-0004. Đợt W27 (26–27/12, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
**Đã làm** (theo `docs/A-GAME-PLAN.md`)
- **Nước thật** (chủ dự án yêu cầu 26/12): mặt nước có sóng, độ sâu, gợn quanh người và thuyền (`Scripts/Water/`, `Shaders/Water/`). Dưới nước có khối nước màu ô liu, tầm nhìn giảm dần, tia nắng, vân nắng trên đáy, phù sa lơ lửng, cửa sổ sáng khi nhìn lên; ngoi lên thì nước chảy trên ống kính. Bom nổ dưới nước dựng cột nước, sương, bọt loang và sóng tròn; đạn bắn xuống nước toé tia, dưới nước để lại vệt bọt (`WeaponFxPool.Water.cs`, `Core/Combat/WaterImpactAtlas.cs`). Thuyền ngồi đúng mớn nước.
- **Trời theo giờ (1C.2):** trời, nắng, sương và màu đất khớp nhau ở bình minh, ngày, hoàng hôn, đêm, mưa, tuyết. Bình minh của server dời sớm hơn (0,1 → 0,04 chu kỳ) vì trước đó mặt trời đã cao như ban ngày.
- **Tay lính (1A.4, 1A.5):** hai tay bám đúng điểm nắm 6 khẩu, có động tác nạp đạn, trúng đạn, chết chuyển sang ragdoll.
- **Tay góc nhìn thứ nhất (1B.3, 1B.5):** tay áo liền, găng chiến thuật theo phe. Khi ngắm, súng kéo sát mắt nên báng ra ngoài khung; ngang hông súng và tay che dưới 15% màn hình.
- **Cây nhiệt đới (1C.3):** tre, chuối, lau, gốc cây cháy, mỗi loài nhiều dáng. Mọi loài về cùng một dải sáng (trước đây cọ và tán rừng quá tối vì màu bị đổi sang tuyến tính hai lần).
- **Bot theo tổ (1D.4):** tổ 4–5 máy thay phiên tiến và yểm trợ, vòng sườn, ném khói khi qua chỗ trống, tổ mòn thì nhập tổ khác (`battle/squadTactics.ts`, `botTeam.ts`). Bản đầu làm trận lặng đi (hạ gục −33%) nên đã sửa lại: chỉ thay phiên khi địch gần, sát cờ thì xông vào.
- **Tải CPU:** bỏ tính light probe cho từng cây (khoảng 20 nghìn lần mỗi khung), gộp lệnh vẽ bao cát và ván (`DressSink`). Công cụ mới: `-tt-prof`, `-tt-ab cascades|hide|noshadow|feature`.

**Kết quả kiểm (27/12):** EditMode 2135/2135, Core 705, pnpm 863 đạt / 1 bỏ qua, chuỗi 1166 khoá, build Mac không lỗi shader hay ngoại lệ. Ảnh nước, cây, súng, trời và bốn bản đồ khác đã duyệt từ bản build.

**Test sửa:** `naval.sim.test.ts` thỉnh thoảng đỏ từ trước W27 (đo chỗ cuối so với chỗ đầu, tàu chạy vòng thì tính là đứng yên); nay đo quãng đường thật và bắt cả hai tàu cùng chạy trên 100 m.

**fps** (99 bot, mưa, 1080p, 3 cặp xen kẽ W26/W27, trung vị): góc 18: 93,2 → 96,4 fps, GPU 8,8 → 10,6 ms; góc 118: 83,9 → 81,2 fps, GPU 9,6 → 10,6 ms. Coi như ngang nhau, chưa đạt 120 fps. GPU nặng thêm 1–1,7 ms (chưa tách được phần nào do cây, phần nào do nước). Phần tối ưu luồng chính mới đủ bù cho nội dung thêm vào, chưa đạt mục tiêu giảm 25%.
**Khi lặn:** hiệu ứng nước tốn khoảng 2,6–2,9 ms GPU (157 fps so với 187 khi tắt, 0 bot), chưa đạt mục tiêu 1,2 ms dù đã giảm số bước tia nắng từ 8 xuống 5. Khoảng 10 vụ nổ dưới nước cùng lúc: thêm 2,1 ms (đo 26/12).

**Nhịp trận Điện Biên** (99 bot, 10 phút/trận). Bot theo tổ, 80 trận: cờ bị tranh cùng lúc 0,24–0,40 (W26: 0,19–0,24); thắng Xanh 33, Đỏ 47. So 40 trận cùng seed, chưa có sửa đổi cuối: hạ gục 16.623 (W26 17.674); 71–75% lượt băng chỗ trống có đồng đội cùng tổ bắn che hay ném khói (W26 64–69%).
**Đính chính số W26:** `pace --swap` trước đây chỉ đổi căn cứ, không đổi khoảng tiến ra khi hồi sinh và sân đỗ trực thăng, nên các con số thắng thua của trận đổi chỗ ở mục E-0003 không đáng tin. Đã sửa công cụ.

**Chưa kiểm:** bản Windows; người thật chơi cùng bot theo tổ; nước ở bản đồ hải chiến (chưa có hiệu ứng dưới nước); phản chiếu thuyền trên nước (chưa có).

**Phát hiện để làm tiếp**
- M416, UMP45, SKS: tay kéo khoá nòng nằm sát dưới đường ngắm nên còn to trước mắt; cần nâng thước ngắm, lắp kính chấm đỏ (W28).
- M249 và DP28 còn mượn hình M416, hai shotgun mượn SKS, Kar98k mượn AWM; SCAR vân thô (W28).
- Viền lửa nổ ngả hồng trên nền trời; mảng cỏ xanh giữa tuyết Stalingrad; mảnh đất, gỗ, xác M24 còn thô (W28).
- Chưa thấy động tác vung tay trước khi ném lựu đạn vì server chỉ báo lúc ném (W28).

### E-0003. Đợt W26 (26/12, xong, commit và push trên `test/code-with-openCode`, gộp `feat/unity`)
**Đã làm** (theo `docs/A-GAME-PLAN.md`)
- **Dáng đi lính (1A.3):** 8 hướng theo clip mocap, chân trụ khoá xuống đất, IK chân vẫn bật ở mọi khoảng cách (`SoldierAnimator.Gait.cs`, `SoldierGaitSet`, `Core/Character/GaitCycle.cs`). Bò và đứng yên chưa có clip riêng.
- **Súng (1B.2):** M416, UMP45, SKS, AWM có vật liệu nướng riêng (màu, normal, mặt nạ); cả 6 khẩu (thêm AKM, P92) có băng đạn và khoá nòng rời. Dựng lại bằng `scripts/assets/guns.sh`. Sửa lỗi cũ: lính cầm AKM hiện hình M416, P92 hiện Deagle; nay lính và góc nhìn thứ nhất dùng chung `WeaponDatabase`.
- **Ánh sáng gián tiếp (1C.1):** bản đồ dựng lúc chạy nên không nướng APV được; thay bằng lưới 3D độ thoáng bầu trời (`Core/Lighting/SkyVisibility.cs`, `SkyVisibilityHook.cs`), dựng 0,23–0,33 s ở luồng phụ. Trong hầm hết đen kịt, hết rò sáng ở góc.
- **Mặt trận (1D.2):** chế độ War chỉ mở 2–3 cờ ở giữa hai phe, chiếm được thì mặt trận dịch đi; cờ khoá hiện mờ; báo trước khi cờ sắp mở; hồi sinh xa địch. Bot vượt được bao cát thấp.
- **Điện Biên cân lại:** đầu trận mở C và D; vòng cờ D dời về phía sông, chỗ hồi sinh hai căn cứ chỉnh lại. **Đổi luật:** cầu Mường Thanh không phá được nữa (`fixedDecks`, chỉ bản đồ này): cho phá thì chỉ 30% lượt hạ gục ở gần cờ, không cho phá là 73,5%.
- **Chống chạy nhanh (3.5):** server tính ngân sách quãng đường theo thời gian (`MoveBudget`) và chặn bắn quá nhịp súng, vẫn chịu được trễ và mất gói.
- **Tối ưu:** dựng shader và pool trong màn chờ, bao cát ba tầng, bỏ cây xa ngoài tầm nhìn.
- **Công cụ:** `pace --swap` (đổi chỗ hai phe), cờ bản chạy khói `-tt-gun`, `-tt-gunpose`, `-tt-skyvis`.

**Kết quả kiểm (26/12):** EditMode 2108/2108, Core 688, pnpm 857 đạt / 1 bỏ qua, chuỗi 1166 khoá, build Mac 0 lỗi shader. Ảnh súng, ánh sáng, bao cát, cờ, dáng đi (dải ảnh) đã duyệt.

**Nhịp trận Điện Biên** (40 trận, 99 bot, seed 700 và 900, nửa số trận đổi chỗ hai phe): phía tây thắng 16, phía đông 23, hoà 1; vé 66 / 76; 58–80% lượt hạ gục cách cờ mở dưới 40 m (W25: giao tranh ở bãi trống); gặp địch trung vị khoảng 12 s, p25 khoảng 6 s (W25: 2,2 s). Số cờ bị tranh cùng lúc mới khoảng 0,2, mong muốn 0,5: để W27 bot theo tổ.

**fps** (99 bot, trời mưa, 1080p, 3 cặp chạy xen kẽ W25/W26 trên cùng server W26, trung vị): góc nhìn 18: 72,5 → 70,7 fps, GPU 11,0 → 9,4 ms; góc nhìn 118: 60,5 → 63,2 fps, GPU 11,3 → 10,2 ms. fps hai bản coi như ngang nhau (từng cặp lúc hơn lúc kém), GPU nhẹ hơn 10–15%. Đang nghẽn CPU: luồng chính 12–16 ms, chưa đạt mốc 120 fps. Hai lượt W26 có một khung 100–111 ms, chưa rõ nguyên nhân (máy đang mở VS Code). Số buổi sáng cao hơn ở cả hai bản nên không so chéo lượt đo.

**Chưa kiểm:** bản Windows; dáng đi trong trận thật; khoá nòng lùi lúc bắn; băng nối dài của P92.

**Phát hiện để làm tiếp**
- Khi ngắm, báng súng nằm giữa màn hình; găng tay vỡ mảng, tay áo nhoè; lính cầm P92 tay trái úp lên khoá nòng; báng súng dài xuyên giáp ngực (W27).
- Mảnh đất văng gần camera là khối đa diện phẳng lì; bàn và thùng gỗ gần đen; xác M24 là khối hộp (W28).
- `routes` của `war.ts` và Verdun còn dùng cửa sổ khúc cạn 8 m, chưa dò; màn hồi sinh chưa làm mờ cờ đang bị tranh; `Core/Fire/ServerGate.cs` còn nhịp bắn cũ.

### E-0002. Đợt W25 (26/12, xong, đã commit, push và gộp `feat/unity` 26/12)
**Đã làm** (8 phần, theo `docs/A-GAME-PLAN.md`)
- **Lính:** bộ xương 56 khúc có ngón tay, avatar Humanoid hợp lệ; hai tay nắm đúng súng khi đứng, ngồi, nằm, ngắm; nằm sát đất (trước đây lơ lửng 6–18 cm); đệm gối, bốt, dây đeo, cổ tay áo làm lại. Công cụ chụp `CharShots.Poses`.
- **Clip động tác:** 26 clip CC0 (Mesh2Motion) trong `Assets/Animations/Soldier/`, nguồn ghi ở `CREDITS.md`. Chưa nối vào animator (W26).
- **Trời:** trưa xanh trong, mây theo giờ và thời tiết, hoàng hôn cam đất, đêm mưa và bão không còn mảng nhợt hay sao xuyên mây; tuyết có gợn, cỏ khô nhô lên. Gốc lỗi: `Material.SetColor` tự đổi sRGB sang tuyến tính nên màu đã tuyến tính bị tối hai lần.
- **Cây:** 4 dáng tán, dừa 15 tàu, đổi tầng theo từng cây ở 115 m, ảnh cành lá vẽ lúc nạp (`MapVegetation.LeafAtlas.cs`).
- **Đồ vật:** tường bao cát dài thành từng bao, xác C-47 đúng dáng, mép tường sờn.
- **HUD:** ẩn đồng hồ ở chế độ War, dòng hạ gục hết viết tắt [HS]/[TK], sửa test đỏ `FxRenderGuard`.
- **Đo:** script `pace` của `apps/server` (nhịp trận), `BuildMac.BuildProfile` + `HitchReport` (khựng khung hình).

**Kết quả kiểm (26/12):** EditMode 2086/2086, Core 676, pnpm 845 đạt / 1 bỏ qua, chuỗi 1163 khoá, build Mac 0 lỗi shader. Ảnh trời, cây, đồ vật, lính, tuyết đã duyệt từ bản build.
**Chưa kiểm:** bản Windows; bò khi nằm, lao xuống nằm, nằm trên dốc; động tác thật khi chuyển động (mới xem ảnh tĩnh); các bản đồ ngoài Điện Biên và Frontier.

**Phát hiện để làm ở W26**
- Khựng giữa trận 200–460 ms do dựng shader lần đầu: vật vẽ không qua SRP Batcher (instancing) và decal DBuffer. Cần thêm vào bước chuẩn bị trước trận.
- Điện Biên 100 bot: chạm trán đầu tiên trung vị 11,7 s, p25 2,2 s (có chỗ hồi sinh quá sát địch); trung bình chỉ 0,04 cờ được tranh cùng lúc, giao tranh nằm ở bãi trống giữa Đồi A1 và Hầm Đờ Cát.
- Tốc độ (Điện Biên, mưa, 99 bot, góc cố định, đo xen kẽ 3 lượt, trung vị): bãi giao tranh W24 107 → W25 98 fps; sân bay 101 → 93 fps. Chậm khoảng 8%, thêm ~0,8 ms CPU mỗi khung, chưa tách nguyên nhân. Chỉ so bằng `-tt-view` cố định: chỗ hồi sinh ngẫu nhiên làm số lệch tới 2 lần.
- La bàn tiếng Anh hiện "N" cho hướng nam và "T" cho hướng tây; nhiều chuỗi còn viết cứng; cây và nhà chưa bám tuyết; AKM và RPG-7 mượn hình M416; đêm mưa và đêm bão hơi tối hơn mục tiêu.

### E-0001. Đợt W24 (25–26/12, đã commit và push 26/12 lên `test/code-with-openCode`, gộp `feat/unity` cùng W25)
**Đã làm**
- **Lính:** tay trái nắm ốp súng (`SoldierAnimator.Grip`), súng nhìn thật hơn (`SoldierGunLook`), đi khập khiễng 8 s sau khi trúng chân (`Core/Character/Limp`), da và đồ mòn.
- **Nước, bùn:** nước nông/sâu ở chỗ lội, tiếng chân trên bùn tối đa 3 lớp.
- **Cây, cỏ:** tán lá, lá rụng, cỏ sát đất.
- **Nhà:** phong hoá (rêu, vệt gỉ, chân tường bẩn) cho tôn, container, vỏ tàu, hàng rào.
- **Máu:** bắn máu, vệt trên tường và đất, chảy máu, giọt trên màn hình; công tắc "Giảm máu me" trong tab Trợ năng.
- **Hiệu năng:** bao cát tầm giữa 32 tam giác, cỏ bị loại sớm; công cụ `-tt-perfsplit` và `-tt-view "x,y,z,tx,ty,tz"`.
- **Lỗi lớn chỉ có trong bản build (cũ, trước W24 đã có):**
  - Cây không hiện: biến thể `INSTANCING_ON` bị cắt. Giữ lại bằng `Settings/VegetationInstancing.mat`.
  - Phong hoá nhà, tuyết và đất ướt không chạy: `UsePass` trỏ vào pass bị cắt (GBuffer, Meta) làm mất cả SubShader, rơi về URP Lit. Đã bỏ các `UsePass` đó ở `TenTidesPuddleLit` và `TenTidesTerrainSnow`; có test chặn quay lại.
- **Màu:** ACES (kiểu D, 18/12) → Neutral, tương phản +24, bão hoà −2, bù sáng +0,1 EV ngày, thêm +0,25 EV đêm. ACES ép mặt khuất nắng thành đen trong bản build. Quay về: `AtmosphereGrade.asset` + `GradeExposureBias` + `AtmosphereTests`.

**Kết quả kiểm (26/12):** Core 676; pnpm 841 đạt, 1 bỏ qua; chuỗi 1162 khoá; EditMode 2060/2061, đỏ duy nhất `FxRenderGuard_RejectsInvalidStretchEmissions_AndVegetationMatrices` (có từ trước, cần sửa). Build Mac không lỗi, các lượt đo và trận Frontier 60 bot không có Exception.
**FPS** (M5 Pro, 1080p high, Điện Biên, mưa, yêu cầu 99 bot, đã có cây): đồi 217 và 229; góc người chơi 123 và 190 (điểm xuất phát khác nhau). Số đo trước 26/12 không có cây, đừng so.

**Chưa kiểm:** bản Windows; số bot thật trong lượt đo; lửa, khói, chớp nòng, máu dưới màu mới; tàu và container ở đảo; khập khiễng và gợn nước khi chuyển động.

**W25 (chủ dự án duyệt 26/12, đang làm)** (theo `docs/A-GAME-PLAN.md` mục 10: 0.4, 1A.1, 1A.2, 1B.1, 1D.1, 2.7), cộng:
- xương ngón tay cho lính (hai bàn tay vẫn xoè);
- hình cây (đang tròn như kẹo mút); trời ban ngày còn tối; tuyết trắng phẳng; đêm mưa quá sáng; sờn mép tường quá mờ;
- tường bao cát lớn trên 320 bao vẫn là khối hộp; máy bay C-47 dựng bằng hộp;
- sửa test đỏ `FxRenderGuard`.

**Luật mới:** hình ảnh chỉ được duyệt bằng ảnh từ BẢN BUILD, không dùng ảnh Editor.

### E-0000. Bản chơi thử 23/12 (chưa commit — chờ "commit đi" và đồng ý push)
- `Net/ServerAddress.cs` (+ gọi trong `NetClient.Awake`): địa chỉ server = tham số `-server <url>` > biến môi trường `TENTIDES_SERVER_URL` >
  dòng đầu `StreamingAssets/server.txt` > `ws://localhost:2567`. server.txt chỉ ghi vào BẢN BUILD, không ghi vào Assets.
- `Editor/Build/BuildWindows.cs`: build Windows Mono x64 ngay trên Mac (IL2CPP Windows cần máy Windows).
- Bản build: `~/tt-work/w23/dist/TenTides-{Windows,Mac}.zip`, server.txt = `wss://ten-tides-server.onrender.com`.
- Server lên Render: `render.yaml` (Docker, Free, Singapore, nhánh feat/unity), Dockerfile node:24-slim, `.dockerignore` bỏ Unity/tài sản/tài liệu.
  Chủ dự án tạo dịch vụ trên dashboard (không có RENDER_API_KEY).
- Sửa test chập chờn W23 `squad.test.ts` (bắn nhầm: chỗ sinh ngẫu nhiên có tường chặn đạn, hỏng ~1/3 lần) → đưa lên y 260 như `friendly.test.ts`, 40/40.
- Lính nghe tiếng súng không trúng mình thì liếc về phía nòng (`RemotePlayers.HandleShot` → `IRemoteSoldierAnimator.NotifyHeardShot`,
  tầm 60 m, giảm thanh 15 m, `HeardStrength` tuyến tính; test `HeardShotTests`). Mục 4 của E-000 (NotifyHeardShot) xong. Chưa có trong 2 zip.
- Cổng (sau HeardShot): EditMode 2023/2027 (1 hỏng FxBlack có sẵn, 3 skip), Core 667, pnpm 841/1 skip, chuỗi 1160; smoke Mac 40 bot 0 exception.

### E-000. Đợt W23 (23/12, commit a818c8c, gộp feat/unity b1e0caf, đã push 23/12)
Chủ dự án giao 4 bug + 9 tính năng; coder (sonnet/agy Gemini) KHÔNG tự test, tester riêng (sonnet) chạy cổng + chụp ảnh. Gộp trong
worktree tích hợp `~/tt-wt/integ` rồi mới vào cây chính. Patch dự phòng `~/tt-work/w23/patches/`, spec `~/tt-work/w23/*.md`.
- **mounts**: súng máy xe/trực thăng/ụ súng có giật 0,3–0,6°/phát, quá nhiệt ~5,5 s rồi kẹt 3 s, tiếng riêng "hmg" (Core `MountGun.cs`,
  `MountGunFeel`, `AudioEngine.Mounts`, `CameraDirector.Mounts`, `HudView.MountHeat`). Server: HMG sát thương 36, tầm 100, toả 0,02,
  `HMG_HEAT` + `VehicleState.heat/jam/heat2/jam2`; client theo nhiệt server (`MountGunState.SyncServer`, bỏ toả đôi khi có số server).
- **vaudio**: động cơ 3 lớp idle/mid/rev theo một tần số nổ ảo, nổ pô, về số, rít xích, sóng thuyền, đường jeep, trầm khi lướt qua, lọc cabin.
- **water**: thoát nước khi kẹt (leo lên sau 0,25 s hoặc Space, mép ≤ 1,4 m), lội chậm (gối 85 %, eo 65 %), lính hạ thấp khi bơi, xe tăng/jeep
  đặt cao theo `VehicleFit` (không nổi). Nguyên nhân kẹt gốc của chủ dự án CHƯA tái hiện trong trận thật.
- **hitfx/wire**: banner hạ gục, loé trắng + ù tai + tim đập khi trúng đầu (server gửi cờ `head`), tiếng trúng theo loại (đầu/giáp/đồng đội/dao),
  máu phụ `SpawnBloodFeel`, killfeed `[TK]` đỏ, XP "−50 Bắn nhầm đồng đội".
- **srv**: bắn tỉa Kar98k 140 (đầu 300), AWM 160 (đầu 360), tay chân 90; bắn trúng đồng đội BẬT (hitscan, dao, mìn, xe), phạt teamkill −50 XP.
  Bot `botSenses.ts`: nghe tiếng súng (ước lượng có sai số), giật mình → nấp → ló bắn trả 2 loạt, tầm nhìn 120°, cỏ cao che, phản xạ
  0,25–0,6 s, đổi chỗ sau 3 loạt, kiểm vị trí cuối, không bắn khi đồng đội trong đường đạn.
- **surf**: bùn đọng trong hõm (splat), vân cát gợn + bùn (đất vẫn mờ), tiếng bước bùn, đạn vào cát/bùn, decal bùn, dấu chân (96, 20 s, ≤ 30 m).
- **mud**: bùn chạy −18 %/đi −12 %, cát −8 %/−5 %, gia tốc ×0,8 và nhảy ×0,9 trên bùn, nhún đầu nặng hơn; trên hộp/nhà không chậm.
- **wfp**: tỉa bỏ giật hất trời và bỏ nín thở (Shift), thêm kéo khoá nòng (`BoltCycle`, `WeaponController.Bolt`, `WeaponViewModel.Bolt`),
  tư thế cầm súng theo loại + FOV viewmodel (`GunHold`), đo lại ray gắn ống ngắm (`GunSpecs.Rails`, dp28 ray trước băng đạn).
- **veg**: tán ô-liu (bỏ neon), lá nhỏ hơn (`_LeafTiles` 3), 250 thẻ tán (`MapVegetation.Canopy`), cắt thẻ nhìn cạnh, gió dùng chung, AO tán,
  rễ/cành/lá mục dưới gốc (`MapVegetation.Litter`), cỏ khóm 3 loài có mảng trơ. Ảnh `~/tt-work/w23/shots/veg/{before,after4}`.
- **bldg**: phong hoá nhà trong shader (`TT_ApplyBuildingWeathering`: bẩn chân tường theo `_TT_GroundHeight`, vệt nước, mảng 3–8 m, rêu mặt bắc,
  mái); 8 vật liệu tường sang PuddleLit + profile; `WetSurfaces` nhận PuddleLit. Bê tông/vữa rõ; đá Normandy, gạch, gỗ còn yếu.
- **chars**: chuyển động thứ cấp (`SecondaryMotion`: thở theo từng lính + mệt sau chạy, xoắn hông-vai, khựng khi dừng, nén gối, súng trễ,
  đổi chân trụ, đầu giữ thẳng, liếc về tiếng súng, giật trúng đạn ×1,45, khuỵu khi trúng chân); bake AO/bùn quần/da hồng má-mũi-tay
  (`SoldierLookBake.Wear`), đế bốt thu nhỏ. 100 lính 0,73 ms, 0 B.
- **music (W23b)**: nhạc nền trận port từ web `Soundscape.Music.war()` — 12 WAV tổng hợp thủ tục (`recipes.music.mjs`), `MusicPlan`
  (Core) + `AudioEngine.Music` (PRNG riêng, không làm lệch `_rng` của engine), stinger thắng/thua, phím N. Chưa nghe bằng tai.
- Công cụ ảnh: `VegShots`, `BldgShots`, `WfpShots` (Editor/Shots/Feel), `CharShots` (Editor/Shots/Soldier).

**Việc tiếp (ưu tiên)**
1. Trận thật cùng chủ dự án: kẹt nước, xe nổi, HMG, bot, kéo khoá nòng, cảm giác trúng/hạ, bùn/cát, bắn nhầm đồng đội.
2. Tán: vài lớp lá dẹt nằm ngang lòi dưới đáy tán (backlit); que cành dựng đứng ở gốc.
3. Nhà: đá/gạch/gỗ phong hoá còn yếu — cần chỉnh shader (vân rối che hiệu ứng), sờn mép cần UV/pháp tuyến hộp.
4. Lính: da mặt lốm đốm do texture MakeHuman gốc; tay trái cứng khi chạy cầm súng; tấm trắng dưới súng ở tư thế chạy (mesh súng);
   súng trên lính trắng bệch trong ảnh CharShots; gọi `SoldierAnimator.NotifyHeardShot` từ `RemotePlayers` (liếc khi nghe súng không trúng).
5. Bị thương chân → khập khiễng; tiếng "lép nhép" bùn khi có sample.
6. `RealMapRiverCross` cho stalingrad/normandy/island (đang skip vì không có nước sâu).
7. Trận thật bản build integ (Alamein, cổng 2977, 125 s): 0 exception, ~270 fps M5 Pro 720p medium; hitch 1,4 s/1,0 s lúc nạp, 0,55 s ở 76 s.
   Một bức tường dài ở sân bay trông xám đen phẳng (ảnh `~/tt-work/w23/live/shot_25s.png`) — chưa rõ do bóng hay do PuddleLit/phong hoá ở
   đường vật liệu bản build (bản build không nạp .mat qua AssetDatabase). Nhà vữa không vân + cảnh báo "Missing vertex input" có từ trước đợt.
8. Hiệu năng 99 bot (23/12): Frontier 214 fps, Stalingrad bão 143, Điện Biên mưa 91 (trước W23: 66). Điện Biên nghẽn GPU ~10 ms,
   3452 draw, 14 triệu tam giác — việc riêng: tìm nguồn tam giác (cỏ? cây? bao cát?) bằng frame debugger; KHÔNG giảm hoạt ảnh/LOD lính.
9. Bài học quy trình: `mkwt.sh` từ base không phải cây chính sẽ chép đè LFS (WAV/PNG) bằng bản cây chính → chép lại từ integ + `git add -u`.

### E-00. Mới nhất 19/12 (chủ dự án giao chạy tự động: làm tiếp kế hoạch, commit việc đã kiểm + gộp vào `feat/unity` cục bộ, KHÔNG push; caffeinate bật)
Đã commit trên `test/code-with-openCode` và gộp vào `feat/unity` (`c495f47`, `7f4f644`; `feat/unity` trước đó chỉ có squash `bde10f2` = cây `65891be` đã có sẵn):
- `9b8915b` cỏ nướng sau khi TerrainTexturer áp splat (`TerrainTexturer.Applied`), giữ khóm theo mảng nhiễu 2,5 m, đảo dither vòng xa.
- `b5f645f` đất mờ: kênh A mask map (độ bóng) kẹp `TerrainTexturer.GroundMaxSmoothness = 0.12` qua `MatteRemap` (mọi pass, cả add-pass/basemap);
  mưa chỉ làm tối đất, bỏ vũng trên địa hình (TenTidesTerrainSnow.shader). Tường/xe/đường bê tông (PuddleLit) vẫn ướt bóng. Code vũng địa hình
  (`TerrainPuddleLayers`, `_TT_TerrainRect`) còn chạy nhưng không ai đọc — dọn khi rảnh.
- `6afbe46` kiểu màu D: ACES, LUT 0, bão hoà −10, tương phản +10; bù phơi sáng `GradeExposureBias` = +0,5 EV ngày, +1,3 EV đêm. Trời ngày ra
  xanh navy đậm — chủ dự án chưa xem.
- `1dd3a28` cỏ thật: lá 2–5 cm, 9 lá/khóm, mật độ khóm giảm để giữ ngân sách đỉnh (test `GrassTiers_GpuVertexBudget`), 12 % lá khô, rủ theo chiều cao.
  Điện Biên xa vẫn hơi gai. Ảnh `~/tt-work/grass/v4/`.
- `3bfffd3` sông Nậm Rốm Điện Biên sâu 2,6 m cho thuyền, 2 khúc cạn (z 95, −150), mố cầu, 2 bến (mỗi phe 1 thuyền + 1 xuồng), bot đi qua cầu/khúc
  cạn (`dienBienRoute`). Test server `vehicles.test.ts` xác nhận ≥ 2 thuyền trên nước; trận thật chưa nhìn thấy thuyền (chưa có góc máy bờ sông).
- Bao cát xếp thật (`SandbagDress.cs`): mỗi khối "sandbag" vừa cỡ thành bao gối xếp so le, LODGroup (gần bao, xa hộp 12 tam giác), va chạm/phá huỷ
  vẫn theo khối. `sandbag.mat` nhuộm nâu bao bố (vân `rough_linen` vốn xanh nhạt → bao trắng/xanh); test `Sandbag_LooksLikeBurlap_NotBlueLinen`.
  Chi phí: draw call +950–1600/map, FPS −3…−7 % (đo bản màu trắng). Tối ưu sau: gộp theo chunk mà vẫn ẩn được từng khối. Ảnh `~/tt-work/sandbag/sheets2/`.
- Sông Meuse Verdun: tây→đông qua giữa map, đáy −2,6 m, khúc cạn x = ±60 (−0,7 m), cầu gỗ x = 0, 2 bến, hào chính dừng trước sông, `verdunRoute`.
  Kiểm bằng ảnh nhìn từ trên (`~/tt-work/verdun/river_strip.png`) + test server; player headless treo sau PsoWarmup nên chưa có ảnh trong trận.
- ĐÃ THỬ, BỎ: khói nổ lớn dùng atlas CC0 `fx_smoke_billow` — cụm khói mép cứng đa giác, giả hơn atlas tự sinh (`~/tt-work/cfx-smoke/`,
  patch `~/tt-work/cfx-smoke-REJECTED.patch`). Lõi khói nổ tự sinh hơi đen quá — việc riêng nếu cần.
- Màu tint khối (`MapLoader.TintedBaseColor`): tint web là màu cuối thay màu mặc định web của chất liệu → nay nhân tỉ lệ tint / mặc định
  từng kênh (chặn 1,6), không nhân thẳng tint lên vân PBR (gỗ Verdun ra albedo ~0,4 %, mặt khuất nắng đen kịt mọi map, ~21k khối).
  Ảnh `~/tt-work/tint/sheets/`: Frontier/Stalingrad/Normandy gỗ đọc rõ vân; trong lòng hào Verdun vẫn tối (bóng + SSAO, ambient thấp — việc riêng).
  Gạch Stalingrad trông sáng hơn dù công thức không đổi với gạch (chưa tách: có thể khác lượt chạy).
- Vách hào gỗ (`PlankDress.cs`): tấm "wood" mỏng (1,2–3,2 m × 0,6–1,8 m) thành ván ngang + 2 cọc, LODGroup, giữ tint từng khối; ~+490 draw call Verdun.
- Gộp bao cát/ván theo chunk bằng CombineMeshes (`0426a06`) ĐÃ REVERT (`40c3e41`): chép đỉnh từng bao → ~12,8 triệu đỉnh (~600 MB GPU + bản CPU)
  ở Pha Đin. Làm lại bằng `Graphics.RenderMeshInstanced` từ mesh dùng chung (spec `~/tt-work/dress-inst-task/task.md`).
- Bao cát chỉ xếp lớp vỏ thấy được, trần 160 → 320 bao/khối: 1027/1047 khối trước để trơn nay được xếp (Pha Đin 533 khối, gồm tường chuẩn 4,4×0,9×0,9 m),
  tổng số bao gần như cũ.
- Kiểm trận thật 19/12 (`~/tt-work/live-check/`): Verdun mỗi bến 2 xuồng nổi, cầu bắc qua hai bờ; Điện Biên ~4 xuồng; tường bao cát vỏ Pha Đin ổn.
  Chỗ lội trông như nước sâu (chưa có dấu hiệu nhìn). Mặt khuất nắng (cầu, lòng hào, lõi khói) gần đen: A/B `~/tt-work/shadow-ab/` — chờ chủ dự án chọn
  (V2 AmbientGain 1,35 đẹp nhất ở nhà gỗ, không giúp lòng hào; cần A/B đêm/hoàng hôn trước khi áp).
- Bao cát/ván vẽ instanced (`DressInstancing.cs`): mỗi chunk 48 m × vật liệu một `DressBatch`, `Graphics.RenderMeshInstanced` mesh dùng chung khi
  camera trong 70 m biên chunk, xa thì 1 renderer hộp gộp (24 đỉnh/khối); proxy rỗng + `SetPropVisible` → ẩn từng khối. Draw call −32…35 %,
  Pha Đin FPS ~74 → ~95 (2 lượt), bộ nhớ không tăng (tổng cấp phát 515 → 512 MB). Bóng đổ giữ nguyên (`~/tt-work/dress-inst/sheets/shadow_check_5m.png`).
  `[DefaultExecutionOrder(10000)]` để chọn LOD sau CameraDirector. `BenchBuilder` dựng P0 (bench offline); chạy `-tt-smoke` trận thật cần bản P2 (`~/tt-work/live-check/shots/`).
- Khựng đầu trận: phần lớn đã xong từ `c81b785` (atlas xe/máy bay dựng sau màn tải): khung tệ nhất 10 s đầu 2,5 s → ~140 ms; tạo lính chỉ ~0,44 MB
  nên KHÔNG làm pool lính. Còn một khung ~140 ms lúc ~2 s và GC ~8 MB lúc ~3 s ở Frontier (`~/tt-work/perf-mark/after/summary_table.txt`).
- Thân mình ở góc 3 là lính thật thay Capsule xám: `RemotePlayers` dựng thêm một Soldier.prefab cho chính người chơi (tách khỏi `_soldiers`,
  `RemoteCount` không đổi), theo vị trí/hướng `LocalPlayer`, hiện khi Capsule (`visualRoot` của PlayerMotor) bật = góc 3 và không ngồi xe;
  tắt MeshRenderer của Capsule (giữ collider). `RemoteSoldierMotion.Self` bỏ tiếng bước chân (đã có `PlayerFootsteps`) và chớp kính ống.
  Test `SelfBodyTests` (5).
- Bộ rằn ri mua được hiện trên lính: desert/urban/digital/snow/ghillie → `Soldier_Suit_<bộ>` (Resources), woodland/mặc định giữ bộ theo phe;
  tay áo góc 1 `Soldier_Sleeve_<khoá>` theo phe/bộ (trước đây mọi phe dùng vân pixel xanh-be của glb). Bot đã được server phát bộ luân phiên
  nên ~4/5 bot giờ mặc rằn ri theo bộ; phe nhận qua băng mũ/băng tay (ảnh `~/tt-work/outfits-live/sheet.png`, băng xanh rõ ở 6 m; đội đỏ chưa chụp).
  `SoldierLookBake` nướng vân; chạy bake headless (batchmode) làm hỏng vật liệu cũ (mất tag RenderType, _MainTex) — chỉ chạy trong Editor
  hoặc khôi phục `.mat` cũ sau bake; vật liệu mới được sao từ `Soldier_Suit_Blue.mat` rồi đổi texture. `sleeve_fp_albedo.png` cũ không còn dùng.
- Phụ đề/chỉ hướng âm thanh cho bước chân (≤ 30 m, đứng đi), xe/thuyền (≤ 150 m) và trực thăng (≤ 250 m): quét state mỗi 0,8 s
  (`Weapons/WeaponController.CaptionsWorld.cs`); âm liên tục dùng `SoundCaptionBus.Sustain` (một dòng/loại theo nguồn gần nhất, không "×N").
  Chưa xem trên HUD trận thật (cần bật phụ đề trong cài đặt).
- ĐÃ THỬ, KHÔNG GỘP: ghi lại PSO 8 map/thời tiết bằng `-recordpso` rồi gộp (111 → 273 state, 82 → 151 variant). A/B cùng mã
  (2 lượt × Frontier/Alamein): khựng > 100 ms không giảm (2,75 → 2,5/lượt, phần lớn trong 0,6 s đầu), làm nóng chậm thêm 0,3–0,5 s,
  FPS ổn định Frontier ~192 → ~142 (chưa rõ lý do). Tệp gộp giữ ở `~/tt-work/pso-rec/merged_TenTidesMatch.graphicsstate`, số đo `~/tt-work/pso-rec/ab2/`.
Tiếp theo (dừng chạy tự động 19/12 theo lời chủ dự án): xem STATUS.md trong skill `tentides-delegate` (fx-ring2; lộ trình E-6; quyết định chờ chủ dự án).
Gộp `feat/unity`: worktree tạm `git worktree add ~/tt-wt/feat-unity feat/unity` → `merge --no-ff test/code-with-openCode` → xoá worktree (không đổi nhánh ở cây chính vì Editor đang mở).

### E-0. Mới nhất (14–18/12, nhánh `test/code-with-openCode`, chưa push)
Đã commit: wave M (`98faf1b`, `65891be`, chủ dự án), `492c9ec` sọc đen màn hình (luồng đỉnh hạt instanced lệch `DefaultParticleInstanceData`
khi renderer Mesh — chỉ đặt vertex stream cho billboard; A/B trận thật cũ ≥ 8 lần/200 nổ → 0/144), `4e22a08` FX render guards (của chủ dự án),
`c33a83b` khói thật (Unity Labs Cloud01 CC0, 16 khung, `Textures/Fx/SmokeSource/LICENSE.txt`) cho lựu đạn khói, bụi, sập nhà.
Đã commit 18/12 (`adc2b45` sương, `9735939` GC, `2d4889d` tài liệu):
- **Sương nâng cấp:** cây/cỏ có pass DepthOnly + DepthNormals (`TenTidesInstanced.shader`, `TenTidesGrass.shader`) — trước đó SSAO bật prepass nên cây
  không có trong depth và sương theo độ cao phủ thành tấm phẳng lên cây; trời phủ sương khi thời tiết fog (`TT_SkyAmount`, cover 0 = y như cũ);
  bờ sương trôi theo giờ server (`NetClient.TryEstimateServerTime`, nhiễu thế giới chu kỳ 128 ô, trung bình ≈ 1); nắng dịu −40 % / bóng −50 % khi sương
  đầy (`AtmosphereFog.FogSunSoftening`); quầng mặt trời trong sương; lens flare tắt theo Fog. Test `FogUpgradeTests` + đột biến (4/4 bị bắt).
  Chi phí GPU (player dev Mac, rừng dày Điện Biên, A/B trong một tiến trình): pass depth cây/cỏ +0,52 ms ở 1080p (720p chưa tách khỏi nhiễu);
  shader sương mới +0,12–0,16 ms ở 1080p. Ảnh: `~/tt-work/fog/part3–5/`.
- **GC:** `FootSurface.Classify` (mỗi bước chân) và `GetOccupant` xe/máy bay (mỗi khung) không còn cấp phát; test bước chân siết 8 → 0 (agy viết).
- Cổng trên cây làm việc 18/12: EditMode 1848/1849 (hỏng duy nhất `FxRenderGuard_RejectsInvalidStretchEmissions_AndVegetationMatrices`: startColor là
  Color32 nên NaN mất trước khi kiểm — test viết không thể đạt, chờ chủ dự án quyết), Core 588, ns2.1 OK, typecheck OK, pnpm 791/1 skip, chuỗi 1155 khoá.
- **Theme UI (agy, gộp 18/12):** PanelSettings tạo bằng mã ở VoiceSettingsPanel, WarCommandController, PerfOverlay, PsoWarmup và nhánh dự phòng HudView
  nay có theme; test `RuntimePanelSettings_InUiCode_AllGetATheme` quét mọi mã ngoài Editor, không còn ngoại lệ. EditMode 1848/1849 (hỏng như trên).
- **Chưa commit (18/12 tối):** (1) không bấm mua được bằng chuột — gốc UIDocument của WarCommandController (sortingOrder 60) và
  VoiceSettingsPanel (70) để pickingMode Position phủ cả màn hình trên HUD (50), nuốt chuột kể cả khi đóng → đặt `PickingMode.Ignore` cho gốc
  (agy); test `RuntimePanelSettings_InUiCode_AllIgnoreRootPicking`. (2) AK lốm đốm gỉ/gỗ trên thân thép: UV của `gun_akm.glb`, `gun_p92.glb`,
  `gun_att_x4.glb` ngược chiều V (glTFast đọc đúng spec, dữ liệu sai) → lật V, ghi UV float (`~/tt-work/akm/tool/flipv.mjs`); `soldier.glb` đúng,
  không đổi. Test `GunGlbUvTests` (đột biến: file cũ trượt). EditMode 1850/1851 (hỏng như trên). Chưa thử trong trận thật.
- Kiểm đồ hoạ 18/12 (`~/tt-work/gfx-audit/AUDIT.md`): 8/18 súng chưa có mô hình (m249, dp28, s686, s1897, kar98k, rpg7, igla, tow — khối thủ tục);
  8 GLB còn lại chỉ màu phẳng gear:*; lính 16 xương, 0 clip, hoạt ảnh thủ tục, thân trên cứng. Nghiên cứu nguồn: `~/tt-work/gfx-research/RESEARCH.md`.
- **Đo khựng đầu trận (18/12, bản Development Mono, vào trận bằng `-tt-smoke`, 2 map × 2 lần; số liệu `~/tt-work/perf-start/`):** 10 s đầu sau màn
  tải có 2 đợt: ~0,4–1,1 s (19–48 MB GC trong 1–3 khung) và ~4,7 s (một khung ~1,2 s); mỗi đợt kéo 3–7 GC gen2. ~97 % byte nằm dưới
  `UnitySynchronizationContext.ExecuteTasks` (continuation SDK Colyseus: áp state đầu + Instantiate lính) nhưng callstack Mono không giải được —
  việc tiếp: đo bản IL2CPP có symbol hoặc đặt ProfilerMarker quanh `NetClient.HandleStateChange` (NetClient.cs:570) / OnAdd của RemotePlayers.
  Nguồn phụ: SoldierAnimator.Awake ~0,5 MB, glyph HUD `FontAsset.UpdateGlyphAdjustmentRecords` 5,3 MB, SoldierAnimator.LateUpdate 1,3–2,9 MB.
  Ổn định sau 20 s: ~10–12 KB/khung (IMGUI 4,5 KB — nghi overlay bản Development; AudioDirector 1,7; Vehicle/HeliController ~1 mỗi bên).
  Harness đo ở worktree `~/tt-wt/perf-start` (chưa gộp, chỉ để đo).
- **Trận thật 18/12 (bản Development, frontier, `~/tt-work/live-check/`):** AK cầm tay đúng (thép tối + gỗ). Sương ngày dày đều, không vệt cứng.
  **Lỗi mới thấy: sương đêm sáng xám như ban ngày** — trời giờ phủ màu sương (`TT_SkyAmount`) mà `FogColor` đêm chỉ trung hoà sắc độ, cộng phơi
  sáng đêm ×2,1 (`ExposureTarget`) → cả khung xám nhạt. **Đã sửa (chưa commit):** `AtmosphereFog.NightFogDim = 0.08` (màu sương × 1 − 0,92·Night·fog; 0,35 vẫn như
  chạng vạng vì gamma) — cùng góc máy: trời 165 → 30 luma (đêm quang 35), địa hình 69 → 60, ngày không đổi; test so theo gamma (đột biến 1 và 0,35
  trượt). Ảnh `~/tt-work/live-check/night_fog_compare.png`. Banding 8-bit nhẹ trên trời đêm khi kéo tương phản. Đêm tối hơn là gu — chủ dự án xem. Log: 18 dòng/trận "Missing vertex input:
  texcoord4/texcoord/normal" (Metal, chưa rõ mesh nào), 0 exception. Chưa chụp: menu mua (không có cờ mở), cây trong sương, lựu đạn khói.
- **Khựng đầu trận — nguồn tìm ra (marker, 3 lần × 2 map):** ~19 MB là khởi tạo lười một lần khi xe/máy bay đầu tiên spawn
  (VehicleTextureAtlas.CreateAll ~5 MB, AirTextureAtlas.CreateAll ~4,3, VehicleRigFactory.EnsureTankAssets ~4); SDK decode chỉ ~2 MB.
  **Đã sửa (agy, gộp, chưa commit):** `RoomMapLoader.Prewarming` (sự kiện tĩnh, gọi trước MapPrewarm khi màn tải còn hiện) → VehicleWorld/AirWorld
  `Prewarm()`. EditMode 1856/1857. **Đo lại (2 map × 2 lần, cùng ngày, build cũ vs mới):** khung tệ nhất 10 s đầu sau màn tải 2,4–2,7 s → 37–150 ms;
  gen2 5–6 → 2–4; khung GC lớn nhất 20–56 MB → ≤ 8 MB. Prewarm chạy lúc màn tải 1,2–2,6 s main thread (chưa đo màn tải có đứng hình không).
  Còn lại ~8 MB ở frontier ~3 s: glyph UI Toolkit `FontAsset.UpdateGlyphAdjustmentRecords` 5 MB (làm nóng chữ HUD), dựng mesh xe 3 MB.
  RoomMapLoader/GrassField 15–21 MB nằm TRƯỚC khi tắt màn tải. Dữ liệu `~/tt-work/perf-mark/after/`.
- KHÔNG commit: `ProjectSettings.asset` (Editor tự ghi `organizationId: ngohai835`), `UnityConnectSettings.asset`, `Assets/_Recovery/`.
Chưa kiểm: sương mới trong trận thật (mới chỉ ảnh dựng bằng harness), khói mới ở trận thật, `cfx_smoke.png` (khói nổ lớn) vẫn là art thủ tục cũ.
Chờ chủ dự án: tầm nhìn sương (ngày 50 % ở ~40 m, 90 % ở ~95 m; đêm 30/70 m) giữ hay nới gấp đôi; test NaN ở trên.
Công cụ: `agy_run.sh` nhận `AGY_REPO=<worktree trong ~/tt-wt/>` + `AGY_NO_COMMON=1` (mẫu `unity-common.md` đã cũ); worktree trong `/private/tmp` mất khi khởi động lại.

### E (cũ). Trạng thái bàn giao — 2026-12-11 ~18:20 (Kiro orchestrator; wave M gộp xong, CHƯA COMMIT — chờ Claude nghiệm thu; LUẬT CỨNG: chỉ orchestrator dùng opus, mọi agent thợ dùng sonnet/haiku)

Đọc trước: `CLAUDE.md` (luật + quy trình), skill `~/.claude/skills/tentides-delegate/SKILL.md` và `tentides-unity-verify/SKILL.md`.
Prompt khởi động orchestrator: `~/.claude/skills/tentides-delegate/templates/kiro-orchestrator.md` (agent Kiro `tentides-orch`).

### E-1. Đã xong — commit `47eb866` trên feat/unity (chưa push)
Cổng lúc commit: EditMode 1163/1163, Core 577, ns2.1 OK, typecheck OK,
pnpm 748/1 skip, `generate.mjs --check` OK (237 tệp), check-strings OK (659 khoá); trận thật trời bão: OK, console không lỗi.
- **Wave A (12 agent):** U9 nền âm thanh (96 voice, DSP 512, AudioLab, tiếng trúng/hạ, SMAA/FXAA/TAA, netgraph F3), K6 acoustics (Core),
  A-NET (bỏ Shader.Find → ShaderLibrary), A-SFX (226 mẫu tự sinh), A-WAR (bản đồ chỉ huy M, tường vùng), A-ACC (đăng nhập/đăng ký/hồ sơ;
  client gửi `session` khi vào phòng), A-SERVER (6 bộ phận cơ thể, lực cản, xuyên vật liệu — `docs/SERVER-RULES-1209.md`), A-U5 (UAV/TOW/thùng dù),
  A-FX (decal atlas, đống vụn, khói lit), A-HUD (cửa hàng B, ống ngắm, áp chế, màn tải, killcam xe), A-VEH, A-ENV (nước sông, sương theo độ
  cao, gió), A-MOV (dáng đi, ragdoll).
- **Wave B (13 agent):** AUD-GUNS (súng nhiều lớp + vang), AUD-VEH (máy xe/trực thăng/tàu, va chạm xe), AUD-WORLD (che khuất, môi trường),
  AUD-MIX (bus/duck/ù tai), AUD-STEPS (bước chân theo bề mặt), AUD-DETAIL (âm chi tiết), GUN-IMPACT (decal theo vật liệu), GUN-FEEL,
  HYGIENE (ShaderLibrary mọi nơi, StreakModelKit một bản), META-UI (U2b: gacha, kho skin, gunsmith, thẻ tên, huy hiệu), FIXES,
  VOICE (U8, com.unity.webrtc 3.0.0-pre.8), NET-REAL (B-NET-3, đo mạng xấu — `docs/NET-REAL.md`).
- Hạ tầng: hub `partial`, `Localization/pending` (đã nhập hết, thư mục đã xoá), `merge_wt.sh`, `make_base.sh`, `launch_agent.sh`.

### E-2. Wave C — đã commit `488852e` (Claude nghiệm thu: cổng + trận thật mưa/hoàng hôn, 0 lỗi console)
Base `a3eeb5a`; cả 6 agent xong, gộp bằng `merge_wt.sh` không xung đột; worktree + nhánh `oc/*` đã gỡ. Patch + log lưu ở
`~/tt-work/orch/wave-c/<tên>.patch|.out.txt`. Báo cáo chi tiết: `~/tt-work/orch/REPORT-wave-c.md`.
- **server-lag:** `lagComp.ts` rtt trung vị 9 mẫu (chặn 0,5 s), dung sai 0,5 m + vận tốc×0,1 s (tối đa 0,8 m); BattleRoom xô nhịp bắn 0,15 s;
  `PatchClock(true)` kéo 50% khi gói sớm (NetClient). Mô phỏng bot: 150 ms/2% 79,7→97,0%, 200 ms/3% 63,9→95,5%. `docs/NET-REAL.md` cập nhật.
- **vis-sky:** god rays (Render Graph, nửa độ phân giải, tắt ở mức Thấp), `SkyPaintMath` màu trời bình minh/hoàng hôn, cây lắc theo `_TT_Wind`,
  tuyết cho hạt chân qua `_SnowCover`. Normandy không có sông trong dữ liệu web nên bỏ mục sông.
- **perf (U6):** đo build Mac IL2CPP → `docs/PERF.md`; sửa terrain không hiện trong build (`drawInstanced = Application.isEditor`, MapLoader).
- **skins:** skin súng góc 1 + 3 (`SkinMaterials`, shader `TenTidesSkinSurface` qua Resources), bảng tổng kết MVP, thẻ kẻ hạ, nút Kho Quân Nhu.
- **loc (U4 phần ngôn ngữ):** `Assets/Scripts/Localization` (bảng asset + bộ dịch quét cây UI), tab Cài đặt "Chung", mặc định theo OS, 183 khoá mới.
- **glue:** AudioLab 7 trang mới, radio/ping, công tắc ù tai, nút "Giọng nói…" ở Esc, `microphoneUsageDescription`, dấu voice bảng điểm,
  `EmitVehicleImpact`, xoá code chết Air, âm mua/dao, che khuất số thực.
- Orchestrator tự sửa khi gộp: nhập 3 tệp pending (204 dòng) vào `strings.csv`, khoá trùng `match.col.score` → dùng lại `match.summary.score`,
  test `MatchMetaViewTests.ChuoiDungLai…` chấp nhận trạng thái sau khi đã nhập pending (trước đó đọc thẳng tệp pending nên hỏng sau gộp),
  dựng lại `LocalizationTable.asset` (menu TenTides/Localization/Rebuild table).
- Cổng sau gộp: EditMode 1270/1270 (trước 1163), Core 577, ns2.1 OK, typecheck OK, pnpm 763/1 skip (trước 748), generate --check 237 OK,
  check-strings 862 khoá (trước 659); trận thật bão/đêm + nắng/hoàng hôn: vào trận, console không lỗi.

### E-2b. Wave D — đã commit `9115207` (Kiro orchestrator, 10/12 ~03:00–04:10)
Base `80b1220` (= HEAD `8339f90`, cây sạch). 5 agent, gộp bằng `merge_wt.sh`; worktree + nhánh `oc/*` đã gỡ. Patch + log:
`~/tt-work/orch/wave-d/<tên>.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-d.md`.
- **net-fire:** trường tuỳ chọn `t` (giờ server ước lượng lúc bắn) trong `FireMessage`; server tua theo `t − LAG_INTERP`, kẹp trong
  [now − LAG_MAX_REWIND, now] và ≤ rtt + 0,2 s so với cách cũ; thiếu `t` (web) chạy như cũ. Client `Net/ServerClock.cs` + hook
  `StampFireTime(msg)` (WeaponController.cs:737). AirWorld/VehicleWorld `PatchClock(true)`. `ServerHits.SlackAt(speed)` + vector netSlack.
  Mô phỏng p150 97,8→99,6%, p200 96,0→98,6%, p200l5 91,8→95,4% (`docs/NET-REAL.md` §7). Test comms "Lệnh lên xe tăng" cố định hạt giống.
- **loc-core / loc-meta:** chuỗi động trong trận (khí tài, lớp, tàu, chuỗi hạ, bộ đàm, gợi ý phím xe/tàu, cửa hàng, lý do từ chối) và ngoài trận
  (quân hàm, skin, sảnh, tài khoản, cài đặt, phím, voice, màn tải) đi qua `Loc.Tr`; Core không đổi chuỗi. 234 khoá mới. Test cũ kiểm chữ
  Việt chạy với `[SetUpFixture]` `LocViFixture*` ép vi (máy test mặc định en).
- **smoke (B-VIS-10):** texture khói atlas 4×4 mép mềm + normal map, soft particles; DebrisPool và NavalFxPool đổi khối cầu sang billboard
  (giữ trần 160/64 hạt); GadgetFxPool, WeaponFxPool.Smoke.cs, Vehicle/AirFxPool dùng cùng vật liệu. `Mat_Fx_SmokeLit` dời vào `Materials/Fx/Resources`.
- **docs:** §0/§A/§B/§C của tệp này và `docs/PARITY-CHECKLIST.md` có trạng thái + bằng chứng; bảng "Còn lại sau wave C" cuối checklist.
- Orchestrator sửa khi gộp: nhập pending (196 + 38 dòng; bỏ 17 dòng loc-meta trùng chuỗi vi với loc-core, lấy bản en đầy đủ hơn),
  `LocCoreTests.PendingLocCore…` đọc được cả sau khi đã nhập pending, thêm `LocViFixtureDestruction` (+ ref Localization) vì
  `DestructionViewTests.StreakHud…` hỏng sau gộp, dựng lại `LocalizationTable.asset`. Sửa `merge_wt.sh` (PNG LFS: dùng `git cat-file --filters`,
  bỏ qua tệp đã giống worktree) và `launch_agent.sh` (worktree ở `/private/tmp/claude-501/tt-wt`, vì agent `tentides` không được tạo tệp mới
  trong `~/tt-work/wt` — lần chạy đầu 4 agent bị chặn ghi, đã dừng và chạy tiếp).
- Cổng sau gộp: EditMode 1310/1310 (trước 1270), Core 580 (577), ns2.1 OK, typecheck OK, pnpm 779/1 skip (763/1), generate --check 237 OK,
  check-strings 1096 khoá (862), vector protocol/netSlack + `messages:unity` sinh lại giống hệt. Trận thật bão/đêm: vào trận, HUD en đúng.

### E-2c. Wave E — đã commit `7edfc73` (Kiro orchestrator, 10/12 ~03:50–04:20)
Base `0c2dd78` (= HEAD `9115207`, cây sạch). 2 agent sonnet-5.5, gộp bằng `merge_wt.sh` không xung đột; worktree + nhánh `oc/*` đã gỡ.
Patch + log: `~/tt-work/orch/wave-e/<tên>.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-e.md`.
- **loc-3:** `HeliController` (gợi ý lên trực thăng, phím phi công/xạ thủ/hành khách, tên camera), `AirGeometry.HeliSeatName(i)`,
  `NavalFxPool` chữ nổi "FIRE!"/"DESTROYED: {0}" qua `Loc.Tr`. Server: `apps/server/src/battle/rejects.ts` (bảng `REJECTS`, `rejection()`),
  mọi tin `rejected` trong BattleRoom/streaks có `code` + `args` tuỳ chọn, `reason` vi giữ nguyên (web đọc). 13 mã: `room.hostOnly`,
  `buy.{soloNoLauncher,notForSale,noMoney,noGunForSight,cannotCarry}`, `streak.{noPoints,cooldown,outOfMap,uavActive,tooClose,dropTooFar,noDropSpace}`.
  Client `Net/RejectedText.cs` + 1 dòng `NetClient.cs`: có khoá `server.<code>` thì dùng, không thì `Loc.Tr(reason)`; 3 mã streak ánh xạ sang khoá cũ.
  `TenTides.Net.asmdef` thêm ref Localization (không vòng). `ServerMessages.g.cs` + vector `serverMessages.json` sinh lại. json dữ liệu không đổi
  (vehicles/aircraft không có tên hiển thị; attachments đã dịch ở BuyCatalog/Gunsmith).
- **smoke-2:** khói xác xe (`VehicleModelBuilder`) và máy bay/ụ AA (`AirModelBuilder`) từ 11 khối cầu unlit → 1 ParticleSystem billboard
  (Mat_Fx_SmokeLit qua Resources, flipbook 4×4), vẫn 11 hạt. `StreakWorld` đã đi qua `DebrisPool.SpawnDust` nên chỉ bỏ mesh cầu thừa + hằng tốc độ.
  `FxAssetGenerator.IsSoftSmokeMaterial`: Upgrade/GenerateAll bỏ qua vật liệu đã mềm. Ảnh Edit mode: `~/tt-work/orch/wave-e/smoke-2/*.png`.
- Orchestrator khi gộp: nhập `pending/loc-3.csv` (22 dòng) vào `strings.csv`, xoá pending, dựng lại `LocalizationTable.asset`.
- Cổng sau gộp: EditMode 1335/1335 (trước 1310), Core 580, ns2.1 OK, typecheck OK, pnpm 785/1 skip (779/1), check-strings 1118 khoá (1096),
  `messages:unity`/`messages:unity:server`/vector serverMessages sinh lại giống hệt. Trận thật bão/đêm (server cũ cổng 2567): vào trận, HUD en, console 0 lỗi.

### E-2d. Wave F — đã commit `c1cf2c5` (Kiro orchestrator, 10/12 ~04:25–04:50)
Base `fd83797` (= HEAD `7edfc73`, cây sạch). 1 agent sonnet-5.5 (credit gần ngưỡng 55%), gộp bằng `merge_wt.sh` không xung đột; worktree + nhánh đã gỡ.
Patch + log: `~/tt-work/orch/wave-f/join-err.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-f.md`.
- **join-err:** `apps/server/src/battle/joinErrors.ts` (`JOIN_ERRORS`, `joinError()` → `ServerError(num, message vi)`): 4230 `room.kicked`,
  4231 `room.full` (onAuth), 4232 `room.noCode` (uniqueRoomCode). Dải 4230–4249 cho lỗi vào phòng; test kiểm không trùng mã Colyseus/4021.
  Client `Net/JoinErrorText.cs`: `CodeOf(Exception)` đọc `MatchMakeException.Code` (cả Inner/Aggregate) → mã chuỗi → khoá `server.<code>`
  (qua `RejectedText.KeyOf`). `LobbyRules.ErrorText(code, message)`; nhánh cuối `Loc.Tr(m)` thay vì trả nguyên câu vi. `LobbyView.cs:380` truyền mã.
  Test: 6 vitest (`joinErrors.test.ts` có vòng qua mạng thật, `joinErrorsNoCode.test.ts`), 12 EditMode (`Tests/EditMode/Lobby/JoinErrTests.cs`).
- Orchestrator khi gộp: nhập `pending/join-err.csv` (3 dòng), xoá pending, sửa số dòng nguồn `lobby.err.noServer/generic` (→ LobbyRules.cs:160/161),
  dựng lại `LocalizationTable.asset`.
- Cổng sau gộp: EditMode 1347/1347 (trước 1335), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip (785/1), check-strings 1121 khoá (1118).
  Trận thật bão/đêm (server cũ cổng 2567): vào trận, 32 lính, mưa, HUD en, console 0 lỗi. Ảnh `~/tt-work/orch/wave-f/live_storm_night.png`.

### E-2e. Wave G — đã commit `46634f2` (Kiro orchestrator, 10/12 ~04:55–05:20)
Base `19f1ddb` (= HEAD `c1cf2c5`, cây sạch). 1 agent sonnet-5.5 (credit 54,2% lúc chạy), gộp bằng `merge_wt.sh` không xung đột; worktree + nhánh đã gỡ.
Patch + log: `~/tt-work/orch/wave-g/rain-near.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-g.md`.
- **rain-near:** `AtmosphereWeather.FadeRainNearCamera(camPos)` (gọi trong `SetLevels` sau khi đặt vị trí hệ mưa) đặt alpha từng hạt theo
  khoảng cách tới camera, smoothstep từ `RainNearFadeDistance` 1,5 m (alpha 0) tới `RainFarFadeDistance` 4 m (đủ); mảng `_rainBuf` dựng sẵn.
  `RainAlpha` 0,55→0,42, không tăng theo Storm. Bỏ camera fading của URP (`_FADING_ON` là shader_feature_local, `_CameraFadeParams` chỉ ShaderGUI
  đặt → bị cắt trong build) và `maxParticleSize` (không giảm độ phủ hạt Stretch khi đo). Ảnh Edit mode: `~/tt-work/orch/wave-g/rain-near/*.png`
  (vùng sáng ở cảnh dày đặc 9,1%→2,6%, cảnh thường 1,1%→0,7%). Test mới `Tests/EditMode/Atmosphere/RainNearTests.cs` (5); shot
  `Scripts/Editor/Shots/RainNear/` có asmdef riêng `TenTides.Editor.RainNearShot` (ref AtmosphereView, Editor-only).
- Cổng sau gộp: EditMode 1352/1352 (trước 1347), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1121 khoá.
  Trận thật bão/đêm (server cũ cổng 2567): vào trận, 33 lính, 899 hạt mưa, vạch mưa mảnh, không còn vệt trắng to sát camera, console 0 lỗi.
  Ảnh `~/tt-work/orch/wave-g/live_storm_night.png`.

### E-2f. Wave H — đã commit `d4b6165` (Kiro orchestrator, 10/12 ~05:25–05:45)
Base `b5ee473` (= HEAD `46634f2`, cây sạch). 1 agent claude-haiku-5.5 (credit 54,5% lúc chạy), gộp bằng `merge_wt.sh` không xung đột; worktree + nhánh đã gỡ.
Patch + log: `~/tt-work/orch/wave-h/wreck-smoke.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-h.md`.
- **wreck-smoke:** `Scripts/Fx/WreckSmoke/WreckSmokeParticles.cs` (asmdef mới `TenTides.WreckSmoke`, không tham chiếu gì; VehiclesView, AirView và
  test Fx thêm ref): `Build(go, mat, count)` (null khi thiếu vật liệu) và `Step(ps, arr, seeds, size, top, burn, t, quadScale, lightPhase = 2,
  rotationScale = 360)`. Hai bản cũ khác nhau đúng 2 chỗ, giữ qua tham số: hạt xám sáng `i%3==2` (xe) / `==0` (máy bay), góc xoay seed×360 / ×36.
  Orchestrator đã so 43 dòng cấu hình hệ hạt cũ của hai builder: giống hệt. Builders: 149 dòng xoá, 11 thêm. Test mới `Tests/EditMode/Fx/WreckSmokeSharedTests.cs` (7).
- Cổng sau gộp: EditMode 1359/1359 (trước 1352), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1121 khoá.
  Trận thật bão/đêm (server cũ cổng 2567): vào trận, 32 lính, mưa 900 hạt, HUD en, console 0 lỗi. Ảnh `~/tt-work/orch/wave-h/live_storm_night.png`.
  Chưa xem khói xác xe/máy bay trong trận (không có xác trong khung chụp).

### E-2g. Wave I — đã commit `76b2882` (và `4aa85b3 fix LOC bug`) (Kiro orchestrator, 10/12 ~05:35–06:15)
Base `1d9c96c` (= HEAD `d4b6165`, cây sạch). 1 agent claude-haiku-5.5, 2 lượt (credit 54,8–54,9% lúc chạy), gộp bằng `merge_wt.sh` không xung đột;
worktree + nhánh đã gỡ. Patch + log: `~/tt-work/orch/wave-i/sup-duck.patch|.out.txt` (lượt 1: `sup-duck/out-1.txt`, `sup-duck-1.md`).
Báo cáo: `~/tt-work/orch/REPORT-wave-i.md`.
- **sup-duck (B-GUN-7 phần âm thanh):** lượt 1 làm theo số trong §B (4 m, exp(−3,2t), −6 dB, chỉ tiếng mới) → orchestrator so với web thấy lệch,
  trả lượt 2 theo web: chỉ khi `FlybyZone.Snap` (< 1 m) và người chơi còn sống (`Effects.tsx:929–937`), mỗi lần thêm duck
  `{trễ crackDelay + 0,04 s, dài 0,7 s, sâu 0,36, attack 0,03 s}` (`guns.ts:1727–1729`), độ sâu = MAX `Acoustics.DuckAt` (Core sẵn có),
  gain `1 − depth·0,985`, làm mượt 0,03 s / 0,2 s (`engine.ts:198–230`). Áp live: voice định vị nhân vào `TargetGain` trong `UpdateVoiceSpatial`,
  voice không định vị đặt `volume` khi gain đổi. Bus bị giảm: Sfx, Weapons, Ambience (cả súng mình, như web); UI/Music/Voice không.
  Tệp mới `Audio/AudioEngine.Suppression.cs` (lớp `SuppressionDuck`, 8 khe cố định), 3 dòng hook `AudioEngine.cs`, 1 dòng `WeaponController.Audio.cs`.
  Test mới `Tests/EditMode/Audio/SuppressionDuckTests.cs` (13). Gain mô phỏng sau một lần sượt: 0,1 s 0,715; 0,3 s 0,667; 0,5 s 0,808; 1,0 s 0,993.
- Giới hạn: loop (`SampleLoop`: còi xe, lửa xác, động cơ) tự ghi `volume` mỗi khung nên KHÔNG bị giảm; HUD `SuppressionBus.NotifyWhiz` vẫn
  không kiểm còn sống. Chưa NGHE trong trận.
- Cổng sau gộp: EditMode 1372/1372 (trước 1359), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1121 khoá.
  Trận thật bão/đêm (server cũ cổng 2567): vào trận, 32 lính, mưa 900 hạt, HUD en, console 0 lỗi. Ảnh `~/tt-work/orch/wave-i/live_storm_night.png`.

### E-2h. Wave J — đã commit `ed01808` trên `test/code-with-openCode` (Kiro orchestrator, 11/12 ~10:40–11:20)
Base `12f3e2f` (= HEAD `4aa85b3` + sửa docs CLAUDE.md/NEXT-PLAN của chủ dự án). 5 agent song song (4 sonnet-5.5, 1 opus-5.5), gộp bằng
`merge_wt.sh` không xung đột; worktree + nhánh `oc/*` đã gỡ. Patch + log: `~/tt-work/orch/wave-j/<tên>.patch|.out.txt`. Báo cáo: `~/tt-work/orch/REPORT-wave-j.md`.
- **hitstop (U3a):** `Weapons/HitStopClock.cs` + `WeaponController.HitStop.cs`; hạ gục bằng awm/kar98k (không `crew`, bắn cuối < 1500 ms) → dt súng trên tay ×0,15 trong 40 ms
  (`runtime.ts:203–229`, `killConfirm.ts:75`); 2 dòng hook WeaponController.cs (dt của `UpdateViewModel`, `HandleServerHit`). 14 test.
- **xp-feed:** `UI/XpFeedState.cs`, `UI/HudView.XpFeed.cs`, `NetClient.OnXpReceived`, `HudBinder.HandleXp`; "+N XP · loại" 1,8 s, "Lên quân hàm X!" 3,2 s, giữ 4 dòng
  (`BattleProgress.tsx:61–105`); nhãn dùng lại khoá `meta.xp.*`, khoá mới `hud.xp.rankup`. 13 test. Ảnh `~/tt-work/orch/wave-j/xp-feed/xp_feed_{vi,en}.png`.
- **loop-duck (B-GUN-7 còn lại):** `SampleLoop` tách `_gain` (chưa nhân duck) và volume thực = `_gain × SuppressionGain` trên bus Sfx/Weapons/Ambience; fade-out/dừng
  tính trên `_gain`. `NotifyWhiz` (HUD) chỉ khi còn sống như web. 9 test.
- **rain-glass (A17):** `Scripts/Fx/RainGlass/` (asmdef mới `TenTides.RainGlass`, chỉ ref URP), mô phỏng 48 giọt đúng số web, pass URP
  `AfterRenderingPostProcessing` chèn qua `beginCameraRendering` chỉ khi còn giọt, shader `Hidden/TenTides/RainGlass` (ExtraNames + ShaderLibrary.asset).
  Đầu vào `RainGlassInputs`: mưa (AtmosphereController), Indoor/Underwater (AudioDirector.World), Scoped (HudBinder). CPU ~0,001 ms/bước, 0 B cấp phát. 12 test.
  Ảnh `~/tt-work/orch/wave-j/rain-glass/{a_clear,b_rain,c_storm}.png`.
- **scope-b6 (B-GUN-6):** bóng mép ống lệch theo mắt (`ScopeMath.ShadowOffset`, kẹp 35% bán kính), nín thở giữ Shift khi ngắm (port `Shooter.tsx:738–757`, CHỈ hiệu ứng HUD),
  chớp kính địch `Character/GlintMath.cs` + `ScopeGlint.cs` (địch đang ngắm ống ≥ 4x/súng tỉa, góc < 10°, billboard cộng sáng), hook 2 dòng `SoldierAnimator.cs`,
  1 dòng HudBinder. 31 test. Ảnh `~/tt-work/orch/wave-j/scope-b6/shots/`.
- Orchestrator khi gộp: nhập `pending/xp-feed.csv` (1 dòng, sửa nguồn → HudView.XpFeed.cs:17), xoá pending, dựng lại `LocalizationTable.asset`.
- Cổng sau gộp: EditMode 1451/1451 (trước 1372), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1122 khoá (1121).
  Trận thật bão/đêm (server MỚI do orchestrator mở cổng 2567, code hiện tại): vào trận, 31 lính, mưa 900 hạt, giọt mưa trên kính hiện, HUD en, console 0 lỗi.
  Ảnh `~/tt-work/orch/wave-j/live_storm_night.png`. Editor chính lúc đầu mở cảnh trống: orchestrator mở `Assets/Scenes/P2_Battle.unity`.

### E-2i. Wave K — đã commit `a197813` trên `test/code-with-openCode` (Kiro orchestrator, 11/12 ~11:55–13:10)
Base `f46d40c` (= HEAD `ed01808` + sửa NEXT-PLAN của chủ dự án). 5 agent song song (aud-fix opus, gun-recoil sonnet, ui-game-hud opus, u4-access sonnet,
vis-puddles opus). Gộp bằng `merge_wt.sh`; 1 xung đột ở `UI/HudView.cs` (hai dòng hook liền nhau của ui-game-hud và u4-access, đã hợp cả hai). Worktree +
nhánh `oc/*` đã gỡ. Patch + log: `~/tt-work/orch/wave-k/<tên>.patch|.out.txt`, spec `~/tt-work/orch/wave-k/<tên>.md`. Báo cáo: `~/tt-work/orch/REPORT-wave-k.md`.
- **aud-fix (P0 âm thanh):** nguyên nhân gốc có bằng chứng (bàn đo `Editor/Audio/AudioFixBench.cs`, 40 bot + m416 10 phát/s): (1) `AudioEngine.PlayClipInternal`
  thêm tiếng mới vào VoiceLimiter SAU `Play()` nên khi pool đầy nạn nhân bị cướp chính là tiếng vừa phát (cả cũ lẫn mới im); (2) mỗi phát súng mình giữ
  thân 2,1 s + đuôi 2 s + phản xạ → 10 phát/s chiếm hết 32 voice; (3) `LoudnessWindow` bỏ hẳn tiếng Combat khi thấp hơn đỉnh 42 dB; (4) occlusion hết ngân
  sách tia thì coi là hở → tiếng sau tường bật sáng rồi bí lại; (5) m249/minigun dùng mẫu là CẢ LOẠT (web dùng `gun_556`), độ to các mẫu cùng khẩu lệch tới
  7,8 dB, không lặp mẫu tính chung cả nhóm. Sửa: cướp trước rồi mới phát, nạn nhân mờ 30 ms; pool 48/trần 40; mỗi lớp/nguồn chỉ giữ vài voice mới nhất;
  đuôi/phản xạ súng mình lên Vital; Combat chỉ duck ≤ 6 dB; occlusion có 4 lượt đo riêng cho tiếng mới + giữ giá trị cũ + làm mượt τ 0,1 s; chuẩn độ to từng
  mẫu (`Guns/SampleLoudness.cs`, qua `HostGain`), bỏ đoạn im đầu mẫu (`timeSamples`); `AudioManager.asset` 128 voice thật; priority mình 8/Vital 32/Combat 96/
  Distant 176. Đo: phát súng mình có tiếng 4/30 → 30/30, Vital 2/12 → 32/32, lệch độ to 7,8 → 1,0 dB, trùng mẫu liền 19/30 → 0. Doppler/rolloff/listener/
  mixer ducking: không phải nguyên nhân. Log chẩn đoán: env `TT_AUDIO_STATS=1`. 15 test (`Tests/EditMode/Audio/Fix/`); sửa 3 test cũ vì pool 32→48 và Combat
  không còn bị bỏ.
- **gun-recoil:** `Weapons/RecoilFeel.cs` bảng theo lớp; viewmodel lùi AWM 4,3 → 26 mm, nâng 0,88 → 3,4°, đỉnh 43 ms, hồi 288 ms; AR ×3,9/×2,6; SMG ×3,4/×2,4;
  ADS còn 60%. Aim kick khuếch ×1,35–1,6 cộng vào `PendPitch` (không đổi số Core), hồi tâm ±0,11° sau 5 s. `FireJolt` camera ngóc ~22 ms + rung 75 Hz. Rung khi
  đạn sượt (snap +0,16 kẹp 0,5 trễ crackDelay; whiz < 2 m +0,04 kẹp 0,4) — 1 dòng hook `WeaponController.Audio.cs`. Nín thở thật: port `updateSteady` web
  (`WeaponController.Sway.cs`, sway ảnh hưởng đường đạn như web), giữ hơi còn 12% lắc, cạn hơi 170%. 22 test; test cũ FeelMath SMG < 0,02 → 0,04–0,08.
- **ui-game-hud:** HUD/bảng điểm Tab/menu B/màn cuối kiểu tactical (khung vát `UI/TacticalFrame.cs` Painter2D, nền tối viền 1 px, số lớn), biến màu
  `--tt-friend|enemy|squad|neutral|hit|kill|warn|accent` ở `:root` BattleHud/CommsHud/NavalHud, `UI/HudPalette.cs`, máu < 30% viền đỏ nhịp, hết đạn/đang nạp,
  `UI/ScoreboardView.cs` hai cột phe, huy hiệu `RankBadgeElement` ở dòng rankup (`TenTides.UI` thêm ref `TenTides.AccountView`, không vòng), XP trận trên màn
  cuối (`MatchFlow` cộng `OnXpReceived`). 14 test. Ảnh `~/tt-work/orch/wave-k/ui-game-hud/{before,after}/`.
- **u4-access (U4 còn lại):** tab Trợ năng: phụ đề âm thanh, chỉ báo hướng 8 cung, mù màu Deuteranopia/Protanopia/Tritanopia (Okabe–Ito, ΔE sau mô phỏng
  Machado ≥ 90), USS `Assets/UI/Access/Resources/Access/Colorblind-*.uss`, minimap tròn/tam giác/vuông, hitmarker hạ X dày. Nguồn phụ đề: súng người khác, nổ,
  choáng, cối, đạn sượt (`WeaponController.Captions.cs`, 2 dòng hook WeaponController.cs). 48 test. Ảnh `~/tt-work/orch/wave-k/u4-access/`.
- **vis-puddles (B-VIS-4 còn lại):** `Atmosphere/PuddleMath|PuddleState|PuddleSurfaces|RainOcclusion.cs`, `Terrain/TerrainPuddleLayers.cs`, shader
  `Shaders/Weather/TenTidesPuddleLit.shader` (ExtraNames + ShaderLibrary.asset); vũng đầy 60 s mưa to, khô 120 s, pháp tuyến y ≥ 0,92, gợn toán học trong
  shader, tắt gợn trong nhà/mức Thấp, lưới mái che 1 m để sàn trong nhà không có vũng. GPU ước 0,05–0,15 ms (chưa đo). 17 test. Ảnh `~/tt-work/orch/wave-k/vis-puddles/`.
- Orchestrator khi gộp: hợp hook HudView.cs; nối mù màu → HudPalette (`HudView.ToHudPalette` trong `HudView.Access.cs` + `Tests/EditMode/Access/PaletteBridgeTests.cs`, 4 test);
  `HudBinder.FillWeapons` gán `IsReloading`/`MagCapacity` (+1 test `HudBinderTests`); nhập `pending/u4-access.csv` (18) + `pending/ui-game-hud.csv` (10), xoá
  pending, dựng lại `LocalizationTable.asset`.
- Cổng sau gộp: EditMode 1572/1572 (trước 1451), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1150 khoá (1122), `generate.mjs --check` OK.
  Trận thật bão/đêm (server cổng 2567 có sẵn từ 11:37, không do orchestrator mở; wave K không đổi server): vào trận, 31 lính, mưa 900 hạt, HUD tactical en,
  console 0 lỗi. Ảnh `~/tt-work/orch/wave-k/live_storm_night.png`. CHƯA ai NGHE âm thanh sau sửa.

### E-2j. Wave L — đã commit `cfe115c` trên `test/code-with-openCode` (Kiro orchestrator, 11/12 ~13:35–15:15)
Base `c8ff7f1` (= HEAD `a197813` + sửa NEXT-PLAN của chủ dự án). 6 agent opus-5.5 song song: aud-overhaul, gun-recoil-vis, vis-fx-combat, vis-water-grass,
vis-soldier, perf-gfx. Gộp bằng `merge_wt.sh`, không xung đột. Worktree + nhánh `oc/*` đã gỡ. Patch + log + spec: `~/tt-work/orch/wave-l/<tên>.patch|.out.txt|.md`;
ảnh + snippet trận thật `~/tt-work/orch/wave-l/<tên>/live_*.cs` (+ `live_README.md`). Số đo trước sửa của orchestrator: `~/tt-work/orch/wave-l/probe/`. Báo cáo: `~/tt-work/orch/REPORT-wave-l.md`.
- **Đo trước sửa (trận thật, Editor chính):** đứng yên 17/25 voice là `explosion_far` 4–6 s ở vol 0,01–0,14; AKM của mình phát 3 clip thân khác nhau + đuôi open và urban cùng lúc;
  viewmodel AKM chỉ lùi ~10 mm / ngóc 1,5° (đường hook chạy đúng, fired tăng).
- **aud-overhaul:** pool 32/trần 30, ngân sách voice theo nhóm (`Audio/Mix/VoiceBudget.cs`), voice mờ rời limiter, thu hồi voice < −50 dBFS sau 0,12 s (`Mix/ClipEnvelope.cs`),
  nổ xa 1 voice; `Guns/GunSampleTable.cs` mỗi khẩu 1 mẫu thân/xa/giảm thanh, 1 đuôi/môi trường (trễ 0,6 s), pitch ±1,8%, gain ±0,5 dB; trực thăng tổng hợp
  (`Audio/Vehicles/HeliRotorSynth.cs`, `HeliRotorFx.cs`, `AudioEngine.Heli.cs`): blade 4 lá 18,4 Hz, tuabin lọc, buồng lái ≤ 750 Hz, tầm 1200 m; `Mix/MixBalance.cs` 26 dòng;
  `AudioEngine.StatsEnabled`; DSP buffer 512. +20 test. Hook `AudioEngine.cs` 471/1326/1408. Điểm kém: thân súng địch < 150 m có tiếng 82/86 (bàn đo), tối đa 9 cùng lúc.
- **gun-recoil-vis:** `RecoilFeel.cs` bảng mới (AR 45 mm/5,6°, sniper 72 mm/9,5°, shotgun 78 mm/10°, pistol 8°), `WeaponViewModel` `[DefaultExecutionOrder(95)]` +
  `LateSyncToCamera` (camera punch không còn xoá chuyển động súng), bỏ GC chuỗi key; `Character/SoldierRecoilKick.cs` (giật thân bot góc 3, không đụng IK chân). +17 test; sửa ngưỡng
  đỉnh `GunRecoilTests` 25–45 → 30–60 ms.
- **vis-fx-combat:** gỡ `_ALPHAPREMULTIPLY_ON`/preserve-specular ở Mat_Fx_Smoke/Dust/SmokeLit (nguyên nhân ô vuông); `WeaponFxPool.Muzzle|Casings|Tracers.cs` (lửa nòng layer 7,
  vỏ đạn cỡ thật, tracer theo pixel 1/4 AR); hệ nổ chung `Fx/WreckSmoke/Combat/CombatFx` (dedupe 4 pool), khói xác xe không còn bị tắt; asset sinh bởi `VFX/Editor/CombatFxGenerator.cs`.
  Hook `WeaponController.cs:656`. +15 test; sửa `VehiclesViewTests`, `GadgetsViewTests` (bỏ quả cầu cũ).
- **vis-water-grass:** `TenTidesWaterCommon.hlsl`, sông/biển hấp thụ theo độ sâu + Fresnel + bọt bờ; vũng phủ toàn cục ~20%, chặn phản chiếu đêm (`shUpLuma` 0,07); cỏ khóm 1–3 lá
  (`Grass/GrassLook.cs`), màu/chiều cao theo nhiễu, AO gốc, bão rạp, số instance theo mức. +19 test; sửa `GrassFieldTests`.
- **vis-soldier:** `Character/SoldierGear*.cs` (mũ MICH, kính, giáp, túi theo vai trò, balo, bốt…), 1 SkinnedMesh dùng chung xương, +1 draw, ≤ 4,3k tam giác; camo theo phe (ΔE 38),
  texture tự sinh `Textures/Soldier/` (LFS 7,5 MB), `soldier_arms.glb` đổi ảnh nhúng. Hook `SoldierAnimator.cs` 70/404/424. +14 test.
- **perf-gfx:** GC: `CommsUtils.BuildReplayPlayers` (~5 KB/khung) + `CommsWorld` closure + `HudView.cs:1513` chuỗi; `Map/MapPrewarm.cs` (camera tạm 12 khung + 57 vật liệu
  `MapArtLibrary.prewarm` khi màn tải còn che, rồi GC.Collect); sương gần trong hơn (150 m: 58–65% → 28%), hoàng hôn bớt đỏ. `Bench/LivePerfProbe.cs`, `Editor/Shots/PerfGfx/GcSweep.cs`. +17 test. `docs/PERF.md` mục Wave L.
- Orchestrator khi gộp: chạy lại `PrewarmLibrarySetup.Install()` để `MapArtLibrary.prewarm` có vật liệu mới của vis-soldier (test `Prewarm_LibraryCoversRuntimeMaterialsAndShaders`
  hỏng do gộp chéo); sửa `vis-fx-combat/live_boom.cs` (codedom không nhận hàm cục bộ); trả 6 .mat bị Editor tự lưu (Fx_Blood, Guns/gear_*) về HEAD.
- Cổng sau gộp: EditMode 1674/1674 (trước 1572), Core 580, ns2.1 OK, typecheck OK, pnpm 791/1 skip, check-strings 1150, `generate.mjs --check` OK (237). Không có chuỗi pending mới.
- **Trận thật (server cổng 2567 có sẵn, không do orchestrator mở):** giật AKM/M416 hipfire: px đầu nòng 32–37 (trước 4,9), BackMeters đỉnh 52–56 mm, RiseDeg 6,7–7,1°, dao động 71%;
  bot có SoldierRecoilKick (367 lần đá/15 s). Âm: AudioEngine 11–12/32 voice khi giữ cò, cướp tiếng nghe được 0, `explosion_far` ≤ 2, súng mình 1 clip `gun_762_156073`, 1 đuôi.
  Fx: lửa nòng layer viewmodel, vỏ đạn 38,7×11,4 mm, khói premul tắt, nổ thử 0 B GC. Lính: 30/30 có trang bị, đúng phe, lod=0. Nước/cỏ: vũng 18,9%, reflCap 0,12.
  Perf (Editor, chỉ tương đối): GC PlayerLoop ~29 KB/khung khi có Profiler, top: `UnitySynchronizationContext.ExecuteTasks` 8,4 KB, `VehicleWorld.Update` 6,4 KB, `NetClient.Update` 2,3 KB,
  `WeaponController.Update` 2,3 KB, `SoldierAnimator.LateUpdate` 1,4 KB; 6 s sau nạp map (gồm đổi cài đặt): 6 khung > 50 ms, tệ nhất 545 ms. Console 0 lỗi.
  Ảnh: `~/tt-work/orch/wave-l/live_storm_night.png`, `probe/before_*.png`, `probe/after_*.png`, `vis-fx-combat/live_after_*.png`, `vis-soldier/live_soldier_*.png`. CHƯA ai NGHE.

### E-2k. Wave M — đã commit `98faf1b` (+ `65891be`, chủ dự án tự commit) (Kiro orchestrator opus, 11/12 ~16:35–18:20)
Base `064c643` (= HEAD `cfe115c` + sửa NEXT-PLAN của chủ dự án); aud-heli chạy sau trên base `46919d6` (= cây chính sau khi gộp aud-p0-fix). 6 agent claude-sonnet-5.5.
Gộp bằng `merge_wt.sh`, không xung đột (`PerfGfxTests.cs` do perf-gc2 và vis-wet-terrain cùng sửa, hợp 3-way tự động). Worktree + nhánh `oc/*` đã gỡ.
Patch + log + spec: `~/tt-work/orch/wave-m/<tên>.patch|.out.txt|.md`; snippet trận thật `~/tt-work/orch/wave-m/<tên>/live_*.cs` (+ `live_README.md`);
đo trước sửa của orchestrator `~/tt-work/orch/wave-m/probe/`. Báo cáo: `~/tt-work/orch/REPORT-wave-m.md`.
- **Đo trước sửa (orchestrator, Alamein mây/ngày, 32 lính):** khối đen (vành tròn + 2 hộp) trước chân người chơi, tắt từng thứ để loại trừ (decal, nước, rubble, cỏ,
  tay, ViewModelCamera, UI) → không phải Renderer ⇒ đồ vặt MapVegetation (`probe/before_alamein_1.png`, `crop_black.png`); cảnh báo `Ran out of Graphics Ring Buffer space`
  tái hiện sau ~5 phút.
- **aud-p0-fix (BUG P0 #1):** kênh riêng súng mình `Audio/Guns/SelfGunChannel.cs` (6 thân, 4 đuôi, 4 dội; luôn active, priority 0, GunLayerFx gắn sẵn, không qua
  SetActive/VoiceLimiter/VoiceBudget/LoudnessWindow, cắt cũ bằng fade 5 ms trên luồng DSP); `Guns/GunClipTrim.cs` cắt sẵn im đầu (23–44 ms → 0) thay `timeSamples = lead`;
  GunLayerFx đổi cấu hình bằng `Interlocked.Exchange` (không lock), thump chỉ chạy khi thân có tiếng; compressor Master −6/10/120 → −2 dB/15/60 ms (14 snapshot, giữ GUID);
  nhóm `HeavyBody`/`HeavyTail`/`GunFoley` có trần + MaxLife (pháo/cối/súng nặng không còn rơi vào Other). Probe `Audio/Diagnostics/GunOutputProbe.cs`. Hook `AudioEngine.cs` 471/1326/1768/1807.
  +25 test; sửa 11 test cũ (súng mình không còn trong pool chung). Trực thăng không làm → tách thành aud-heli.
- **aud-heli:** `HeliRotorSynth` làm lại (nhịp cánh + thân xung 60–400 Hz, tuabin mềm, rotor đuôi, wash), `HeliDsp.cs`, lọc theo khoảng cách/buồng lái, Doppler; bàn đo WAV/phổ
  `Editor/Audio/Heli/` (bản wave L giữ ở `HeliRotorSynthLegacy.cs` làm mốc). Số đo 30 m: > 6 kHz −51 → −69 dB, điều biến 55 → 75 %; 300 m điều biến 100 %; peak ≤ −4,9 dBFS. +20 test.
- **fx-black-fix (BUG P0 #2):** nguyên nhân khối đen: `MapVegetation.Mat` đổi màu sRGB→linear rồi `SetColor` đổi thêm lần nữa ⇒ lốp (0,0,0), hộp đạn (17,17,1); đồ vặt nay truyền sRGB
  (lốp 18,15,12; hộp 97,95,46; can 107,76,44). Ring buffer: ma trận cây không gửi cho camera không thấy layer 0 (ViewModelCamera), `TrackMarkRenderer` chỉ đẩy dải đổi, trần hạt
  (WreckColumn 640→320, Cfx_Smoke 640→384, Debris 320→192, Smoke_Grenade 420→300, SmokeFx 900→660), `maxParticleSize` 4→1, GroundRing 40→1,5; khói lớn mờ 0,8–3 m sát camera;
  bỏ 3 quad lửa cũ viewmodel; `SmokeLitGenerator` luôn tắt premultiply. Công cụ `Fx/Diagnostics/` (FxBudget, FxRingProbe, FxStressDriver). +23 test; sửa 2 test trần/cỡ hạt.
- **vis-wet-terrain:** `Atmosphere/NightTone.cs` (đêm giữ độ chói, bỏ ngả lam), lớp ướt tối 20–35 %, smoothness ≤ 0,5, normal −35 %; `_BaseColor` 14 vật liệu Surfaces 1,6 → 1 (độ sáng
  chuyển vào `Textures/Terrain/surface_detail_bright.png`, LFS 343 KB); vũng ngưỡng 0,56→0,59; sông hấp thụ theo kênh (`RiverColorMath.cs`); cỏ khóm 3/5 lá, đầu bo, mép dither. +22 test; sửa 4 test.
- **perf-gc2:** gửi `move` dựng khung MsgPack tay (`NetClient.MoveWire.cs`, so byte với `Room.Send` 60 mẫu) 99 → 1 cấp phát; NetSim không cấp phát; `NetSimLabel` thay OnGUI;
  `Mathf.Max` params ở SoldierAnimator; `WeaponController.Gc.cs` (nhớ `Fitting.WithAttachments`, delegate nạp đạn dựng 1 lần); Radio.Prune, ReplayBuffer.Record; LocalizationRuntime
  chỉ duyệt cây khi đổi (+ lưới an toàn 0,1 s); MapPrewarm thêm 6 shader giữa trận. `docs/PERF.md` mục Wave M. +32 EditMode, +6 Core.
- **ui-game-meta:** assembly mới `TenTides.UI.Frame` (FramePainter/TacticalUi/TextFit/UiText), `UI/Shared/Resources/TacticalUi.uss` + theme `TenTidesTheme.tss`; sảnh, tài khoản,
  Gacha/Kho skin/Hồ sơ/Gunsmith, Cài đặt, màn tải, menu B theo kiểu tactical; `UI/ScoreboardGate.cs` (MatchFlow là bảng chính, bảng Comms chỉ khi không có MatchFlow; thêm cột
  Gục/Điểm/Ping, thu gọn khi ≥ 26/phe); `UiTranslator` bỏ qua `tt-notranslate`/nhãn cờ, khoá la bàn chỉ dịch trên `b-compass-mark`; `:last-child` → lớp `tt-last`. +27 test.
  Ảnh `~/tt-work/orch/wave-m/ui-game-meta/{before,after}/`.
- **Orchestrator khi gộp:** trả 6 .mat Editor tự lưu (Fx_Blood, gear_*) về HEAD; khoá `ui.col.score` trùng cặp vi/en → dùng lại `hud.comms.colScore`; nhập `pending/ui-game-meta.csv`
  (5 dòng), xoá pending, dựng lại `LocalizationTable.asset`; chạy `PrewarmLibrarySetup.Install()`; sửa `Core/MapGen/WarTerrain.cs` FlattenSites `foreach` → `for` (đề xuất của perf-gc2;
  VehicleWorld.Update 5,9 KB → 9 B/khung); `FxRingProbe.Begin` tìm probe bằng `Resources.FindObjectsOfTypeAll` (DontSave nên FindFirstObjectByType không thấy, gọi lại tạo probe thứ hai);
  sửa snippet `ui-game-meta/live_ui.cs` (codedom không nhận extension `Q/Query`) và `fx-black-fix/live_ring_read.cs`.
- **Cổng sau gộp:** EditMode 1823/1823 (trước 1674), Core 586 (580), ns2.1 OK, typecheck OK, pnpm 791/1 skip, `generate.mjs --check` OK (237), check-strings 1155 khoá (1150).
- **Trận thật (server cổng 2567 có sẵn, không do orchestrator mở):**
  - Âm (AKM/M416, Frontier + Alamein): phát đơn 10/10 có peak ≥ −18 dBFS trên kênh súng mình (−14 … −4,8); sấy 30/30 (−5,6 … −4,6 dB, lệch 1 dB), cắt cứng 0, tắtGO 0,
    voice súng/nổ trong Other 0, cướp tiếng nghe được 0. Peak sau Master khi sấy −11,5 … −1,2 dBFS (có nổ xung quanh). Bộ đếm `noOnset` của probe báo sai (= số phát dù dòng nào cũng onset+0).
  - Trực thăng: 1 HeliRotorFx chạy ở 386 m, RPM 276, nhịp 18,4 Hz, cutoff 120 Hz, peakMax −8,4 dBFS, mẫu `eng_heli` cũ 0. CHƯA NGHE.
  - Fx: đồ vặt hết đen (`probe/after_alamein_1.png`); stress Alamein (10 nổ, 3 khói, 4 xác, vết xích) đỉnh 1924 hạt, 0 hạt > 20 m, 0 NaN, ViewModelCamera bị bỏ qua mỗi khung
    — VẪN 1 cảnh báo `Ran out of Graphics Ring Buffer space` trong ~2 phút Alamein có stress (trước: 1 cảnh báo sau ~5 phút không stress). Frontier bão đêm ~4 phút: 0 cảnh báo.
  - Đêm bão Frontier: nửa dưới ảnh B>R+0,15 73,7 % (wave L) → 0,1 %, độ chói 0,27 → 0,10; `maxBase` vật liệu Wet 0,94 (`probe/after_storm_night.png`).
  - UI (en, giữ Tab): 1 bảng điểm, cờ `ABCDEFG`, la bàn N/E, 0 tài liệu UI thiếu theme, 0 tràn chữ → PASS (`probe/after_tab_en.png`). Console 0 cảnh báo theme / `last-child`.
  - Giật AKM/M416: BackMeters 39 mm, RiseDeg 5,0° sau 8 phát (vẫn chạy sau khi bỏ quad lửa cũ).
  - GC (Editor + Profiler): PlayerLoop 21,5 KB/khung (Frontier bão), trong đó `ExecuteTasks` (SDK Colyseus) 14,1 KB, `UpdateAssetsInEditor` 2,5 KB (chỉ Editor); NetClient 0,
    SoldierAnimator 0,1 KB, WeaponController 32 B, VehicleWorld 9 B, LocalizationRuntime 0,17–0,5 KB (vượt ngưỡng 64 B).
  - Khựng đầu trận (LivePerfProbe cài ở sảnh): Alamein 3 khung > 50 ms, tệ nhất 786 ms (khung có 20 MB GC); Frontier bão 5 khung > 50 ms, tệ nhất 537 ms, một khung 49 MB GC. CHƯA ĐẠT.

### E-3. Vấn đề mở (chưa ai xử lý xong)
- Chuỗi còn tiếng Việt khi en (sau wave F): chỉ `IslandRoom.ts` (chế độ bỏ). Lỗi vào phòng có mã từ wave F nhưng CHƯA thử qua trận thật
  (kick rồi vào lại bằng mã, người thứ 7) vì server cổng 2567 là tiến trình cũ. Tên bot là tên riêng tiếng Việt (giữ).
- Server trận thật chạy cổng 2567 là tiến trình có từ trước (không do orchestrator mở) nên CHƯA chạy code server mới (`t` của wave D, `code`
  của wave E) — cần khởi động lại server rồi bắn thử ở `-netsim p150/p200`, thử mua khi hết tiền / gọi UAV 2 lần ở en. Client gửi `t` được server cũ bỏ qua (zod bỏ khoá lạ), trận vẫn chạy.
- Khói mới chưa xem trong trận (lựu đạn khói ngược sáng, sập nhà, khói xác xe/máy bay, cột pháo kích, mức Thấp). Khói xác máy bay (wave E)
  trông thưa/nhỏ hơn khối cầu cũ. Với xe, `VehicleFxPool` tắt renderer dưới `WreckFireRoot` nên khói builder không hiện (khói Shuriken của pool thay).
  (Phần hệ hạt trùng giữa AirModelBuilder/VehicleModelBuilder đã gom ở wave H.)
- Perf: GC ~20 KB/khung, p95 14–19 ms ở Frontier đồi, khựng 100–190 ms 4 giây đầu.
- `ServerHits.Resolve` chưa được client gọi lúc chạy (chỉ có test). Số mạng vẫn là mô phỏng.
- Chưa kiểm trong trận: skin trên súng (cần DB), bảng voice Esc, phím 8/9, god rays + TAA, đổi ngôn ngữ giữa trận (cửa hàng dựng lại, hồ sơ).
- Skin chưa có cho súng góc 3 của người chơi cục bộ. VOICE chưa thử giữa 2 máy; build mac cần entitlement micro.
- Chưa ai NGHE các âm mới. Tài khoản chưa thử thật (server local không có DB).
- Wave J chưa kiểm trong trận: khựng AWM khi hạ, dòng XP (cần tài khoản + DB), loop bị duck khi đạn sượt, giọt kính khi vào nhà/lặn/ngắm, Shift khi ngắm
  (nín thở) có làm nhân vật chạy/bỏ ngắm không, glint địch ở ≥ 300 m. Nín thở chưa giảm lắc camera thật. Chưa có rung màn hình khi đạn sượt (web snap +0,16, whiz < 2 m +0,04).
- Unity headless trong worktree cần `XDG_CACHE_HOME` (lỗi giả "Stevedore cache-folder could not be inferred"); cả 5 agent wave J tự đặt. Nên thêm
  `export XDG_CACHE_HOME=${XDG_CACHE_HOME:-$HOME/.cache}` vào `unity_test.sh`/`unity_exec.sh`.

- Wave K chưa kiểm/nghe trong trận: (1) NGHE 40 bot + giữ cò m416 3 s, đứng sau tường nghe địch, m249 giờ là phát đơn; xác nhận `HostGain` và
  `timeSamples` + `PlayDelayed` chạy đúng trên Unity thật; compressor/limiter có bơm không. (2) Giật AWM/shotgun 26–28 mm có quá tay không, aim kick ×1,35–1,6
  làm khó điều khiển, FireJolt chồng KickSpring. (3) HUD: 2 bảng điểm Tab (MatchFlow và Comms) có đè nhau không, 1280×720/2560×1440. (4) Mù màu trong trận,
  Resources USS trong build IL2CPP. (5) Vũng nước đêm mưa to trông như ngập (mặt đường xanh gương — ảnh `vis-puddles/normandy_c_rain60s_*`), đường thẳng mép vũng
  sát tường (lưới mái 1 m), GPU chưa đo.
- Lỗi có sẵn (ui-game-hud phát hiện): ở en `UiTranslator` dịch chữ cờ "B" thành "N" (khoá la bàn Bắc) — thấy trên thanh cờ trong ảnh trận thật. Sửa ở `Localization/UiTranslator.cs`.
- Phụ đề còn thiếu nguồn: bước chân (Audio/), xe (`VehicleAudioDriver.cs`), trực thăng (`Air/AirWorld.cs`) — hook `SoundCaptionBus.Report(...)` đề xuất trong `wave-k/u4-access.out.txt`.
  `HudModel` chưa có danh sách địch cho minimap. `HudAccessibility.uss` còn tô cứng màu lớp cũ (nên chuyển sang ghi đè biến `--tt-*`).

- Wave L còn mở (ưu tiên cho wave M):
  (1) **Mặt đất đêm/bão vẫn xanh như ngập**: ảnh `~/tt-work/orch/wave-l/live_storm_night.png` mặt đường xanh lam bóng. vis-water-grass chỉ ra nguồn là lớp ướt địa hình
  (`Shaders/Weather/TenTidesTerrainSnow.shader` + layer terrain): giảm tối/độ bóng/normal khi ướt. Ảnh "storm night" chụp ra trời sáng như ngày — kiểm `cs/settings_only.cs`/server time.
  (2) **Thân mình ở góc 3 là Capsule** (`visualRoot` PlayerMotor trong `P2_Battle.unity`, object 1670661026) — thay bằng Soldier.prefab (cần quyền sửa cảnh).
  (3) GC còn ~29 KB/khung (Editor + Profiler): `ExecuteTasks` (async Colyseus?) 8,4 KB, `VehicleWorld.Update` 6,4 KB, `NetClient.Update`, `WeaponController.Update`, `SoldierAnimator.LateUpdate`,
  `LocalizationRuntime.LateUpdate` duyệt cây UI mỗi khung, `Core/Comms/Radio.cs:39` RemoveAll lambda, `ReplayBuffer.Record` foreach IList. Khựng 6 s đầu chưa hết (Editor: 6 khung > 50 ms,
  tệ nhất 545 ms; `LivePerfProbe` mode start phải cài TRƯỚC khi tạo phòng). `TenTidesMatch.graphicsstate` thiếu 9 shader mới — ghi lại bằng `-recordpso`.
  (4) Âm: thân súng địch < 150 m có tiếng 82/86 khi đông (trần 9) — có thể nâng trần remBody; chưa NGHE trực thăng mới (không có trực thăng quay cánh lúc đo), DSP 512 trễ.
  (5) Fx: viewmodel còn 3 quad lửa cũ (`WeaponViewModel` cần API ẩn); `Editor/Decals/SmokeLitGenerator.cs` sinh lại sẽ bật premultiply — sửa generator; shockwave chưa méo ảnh; bụi chưa theo bề mặt.
  (6) Nước sông gần camera xanh lá quá bão hoà; cỏ hoàng hôn lá còn nhọn tối, lộ đất nâu. Vật liệu `Materials/Surfaces/*.mat` `_BaseColor` 1,6 làm albedo > 1 (khối trắng loá).
  (7) Lính: tay góc 1 luôn camo phe Xanh (cần ref `TenTides.Character` trong Weapons asmdef + `ViewArmsRig.cs:154`); `CrowdSim` đổi shadowCasting không áp cho SMR trang bị; trang bị cận cảnh còn thô.
  (8) Khoá nòng không có ở m416/ump45/scar/vector/minigun (glb thiếu nút `action`). Giật shotgun/sniper 9,5–10° cần chủ dự án xem có quá tay.
  (9) Editor chính tự lưu lại `Materials/Fx/Fx_Blood.mat`, `Materials/Guns/gear_*.mat` khi chạy test/Play — orchestrator đã trả về HEAD; nếu lại hiện trong `git status` thì bỏ qua khi commit.

- Wave M còn mở (ưu tiên cho wave N):
  (1) Ring buffer: còn 1 cảnh báo khi stress Alamein (Editor có thêm Scene/Game view). Nguồn còn lại: hạt CPU (~375 KB/khung lúc đỉnh), ma trận cây 181 KB/khung lúc đỉnh,
  vết xích đẩy liên tục khi có xe chạy (~20 MB tổng trong 2 phút stress), mesh biên khổng lồ Naval 1800 m. Cần đo trong bản build (không có Scene view) trước khi cắt tiếp.
  (2) Khựng đầu trận chưa hết: khung 20–49 MB GC ở giây 2–5 sau màn tải (chưa biết nguồn: giải mã state Colyseus đầu trận? dựng map?) — đo bằng Profiler deep trong 6 s đầu.
  (3) GC `ExecuteTasks` 8–16 KB/khung là SDK Colyseus (`Room.ParseMessage` async void + MemoryStream/MsgPack) — cần gói nhúng bản vá. `LocalizationRuntime` còn 0,2–0,5 KB/khung.
  `Core/Character/FootSurface.cs:28` ToLowerInvariant mỗi bước; `VehicleUtils.GetOccupant` ToString; HeliController/VehicleController.Update ~1 KB (Editor).
  (4) Âm: CHƯA AI NGHE kênh súng mình mới (dội 5 ms có "chặt" quá không), compressor mới, trực thăng mới. Probe `noOnset` đếm sai. `Mix/MixBalance.cs:84` heli −14 → −23,5 LUFS (ghi chú).
  (5) Khói lựu đạn đứng trong tâm vẫn che 53–65 % (chủ ý); `Mat_Fx_Smoke/Dust` giữ mờ gần cũ. Cỏ mép dither răng cưa cận cảnh; Frontier hoàng hôn/đêm tối 50–60 %; vũng góc đường 16–37 %.
  (6) Theme còn thiếu ở `Voice/VoiceSettingsPanel.cs:121`, `Comms/WarCommandController.cs:307`, `Bench/PerfOverlay.cs:103`, `Bench/PsoWarmup.cs:361`; la bàn en: "N" cho Nam, "T" cho Tây
  (`HudView.cs:1735–1745`). Gacha còn thấy chữ sảnh phía sau. Ô nhập/slider vẫn theme mặc định. Chuỗi "Hold L to talk · U bộ đàm" lẫn vi/en.
  (7) `TenTidesMatch.graphicsstate` vẫn thiếu 9 shader: phải build Player + `-recordpso`. MoveWire tự mã hoá — đã chạy trận thật 2 lần không rớt kết nối, cần thêm thử `-netsim`.
  (8) Editor chính vẫn tự lưu `Materials/Fx/Fx_Blood.mat` + `Materials/Guns/gear_*.mat` (đã trả về HEAD; nếu lại hiện thì bỏ khi commit).

### E-4. Hàng đợi tiếp theo (cập nhật 18/12; wave M đã commit; mã do agy/Gemini viết, haiku chạy Unity + đo, Claude duyệt)
0. Sau "commit đi": trận thật trời sương ngày/hoàng hôn/đêm (ảnh + console), xem khói mới trong trận; thay `cfx_smoke.png` bằng khói thật (cùng nguồn Cloud01).
Hàng cũ của wave N vẫn giữ nguyên thứ tự dưới đây (mục 1 đã xong một phần: FootSurface/GetOccupant).
Đề xuất (mỗi việc phải có số đo trong trận thật bằng `live_*.cs`):
1. `perf-start` (sonnet): khựng đầu trận (khung 20–49 MB GC giây 2–5) + vá SDK Colyseus `ParseMessage`/giải mã không cấp phát (gói nhúng) + LocalizationRuntime còn lại + FootSurface/GetOccupant (E-3 M2, M3).
2. `fx-ring2` (sonnet): đo ring buffer trong bản build Mac (không Scene view), cắt tiếp hạt CPU/vết xích/ma trận cây (GraphicsBuffer tĩnh + RenderMeshIndirect) (E-3 M1).
3. `player-body` (sonnet): thân góc 3 của mình = Soldier.prefab (cảnh), tay góc 1 theo phe, khoá nòng cho glb thiếu `action` (E-3 L2, L7, L8).
4. `aud-polish` (sonnet): nghe-đo lại kênh súng mình (dội), trần remBody địch gần, phụ đề bước chân/xe/trực thăng (SoundCaptionBus), nhạc nền `B-AUD-14` + phím N.
5. `ui-polish` (sonnet): theme còn thiếu, la bàn S/W ở en, ô nhập/slider tactical, Gacha nền đục, chuỗi voice hint (E-3 M6).
6. `vis-weapons` (sonnet) + `parity-doc` (haiku): material súng/phụ kiện; chốt `docs/PARITY-CHECKLIST.md`.

### E-5. Cần chủ dự án
Commit: Claude Code nghiệm thu + commit khi orchestrator báo xong một đợt; nghe AudioLab bằng tai nghe; thử lái xe/bay/tàu; secrets UNITY_* trên GitHub cho CI;
BLENDSWAP_KEY trong env nếu muốn thêm súng GLB.

### E-6. Lộ trình lên chất lượng AAA (chủ dự án yêu cầu 18/12; thứ tự = tác động / công sức; mỗi bước có tiêu chí đo)
Nền đã có: hệ thống chơi đủ (battle room), âm thanh nhiều lớp, sương/thời tiết, phá huỷ, xe/bay/tàu, 1850+ test. Khoảng cách lớn nhất là **nghệ thuật
(nhân vật, súng, vật liệu) và cảm giác tay**, không phải tính năng.
- **G1 Nhân vật (lớn nhất):** rig Humanoid đầy đủ (MPFB ~50+ xương thay 16), bộ clip mocap (đi/chạy 8 hướng blend tree, ngồi, nằm, nạp đạn theo
  loại súng, ném, trúng đạn, chết → ragdoll sẵn có), IK tay bám súng + IK chân (mọi khoảng cách, không LOD), aim offset thân trên, nghiêng/lắc
  thủ tục. Da/quân phục PBR có normal. Tiêu chí: ảnh trận thật 3 khoảng cách + video 10 s, không trượt chân, tay không xuyên súng.
- **G2 Súng + tay góc 1:** đủ 18 mô hình PBR (băng đạn/khoá nòng tách), hoạt ảnh góc 1 (rút, nạp nhanh/đầy, ngắm, chạy, xem súng), giật theo mẫu
  + lò xo camera, rung theo cỡ đạn. 8 GLB màu phẳng: shader triplanar PBR ngay (không cần UV). Tiêu chí: ảnh cận 18 khẩu, không khẩu nào khối hộp.
- **G3 Ánh sáng/hậu kỳ:** chỉnh tonemapping + LUT + phơi sáng vật lý, reflection probe theo map, APV (GI tĩnh) nếu Metal ổn, bóng tiếp xúc,
  STP (upscale + khử răng cưa thời gian của URP 17) thay MSAA tắt, DoF/motion blur chỉ khi ngắm. Tiêu chí: A/B ảnh + chi phí GPU ms.
- **G4 Vật liệu thế giới:** 50 material phẳng → quét CC0 (ambientCG/Poly Haven), decal bẩn/nứt, đất pha theo độ cao, nhà có cạnh vát/khung cửa,
  cây thật hơn (thay nón/khối). Tiêu chí: ảnh 4 map cùng góc trước/sau.
- **G5 Hiệu ứng:** lửa nòng flipbook, tia lửa, vết đạn decal theo bề mặt (thay ô vuông), mảnh vỡ có hình, máu decal, nổ có sóng xung kích +
  méo nhiệt, khói thật cho nổ lớn (`cfx_smoke.png`). Tiêu chí: ảnh từng hiệu ứng trong trận + 0 B GC mỗi lần phát.
- **G6 Mượt:** 0 khung > 50 ms sau màn tải (đang sửa: prewarm xe/bay; còn RoomMapLoader/GrassField lúc nạp), PSO ghi sẵn (`-recordpso`),
  ring buffer, ổn định 60 fps p99 trên Mac M-series ở High, 120 fps ở Medium. Tiêu chí: trace 2 map × 2 lần.
- **G7 Mạng/cảm giác bắn:** đo bù trễ/hit-reg ở 100–150 ms (netsim), dấu trúng/âm trúng tức thì, không giật khi đồng bộ. Tiêu chí: bot-harness + netsim.
- **G8 UI/UX:** menu và HUD cùng một hệ thiết kế, hướng dẫn chơi lần đầu, cài đặt đủ (đồ hoạ/âm/điều khiển/khả năng tiếp cận), tay cầm.
- **G9 Phát hành:** CI build ký, báo crash, phiên bản/changelog, chơi thử nhiều người, sửa theo phản hồi.
Cần chủ dự án cho G1/G2: nguồn mô hình (BLENDSWAP_KEY / tài khoản Asset Store / Epic-Fab cho Megascans / mua gói), chấp nhận CC-BY, Mixamo hay chỉ
Quaternius CC0. G3–G6 làm được ngay bằng nguồn miễn phí.
