# Kho mẫu âm thanh Unity: kiểm kê và đề xuất (A-SFX, NEXT-PLAN B-AUD-17)

Lập 09/12/2026. Kho ở `apps/unity/Assets/Audio/Sfx`, chỉ mục `apps/unity/Assets/Audio/sample_index.json`
(nhóm → danh sách `{file, id}`), Editor tự đồng bộ vào `Assets/Audio/Resources/SampleLibrary.asset` (`AudioLibrarySync`).

## 1. Kiểm kê

Trước đợt này: 82 nhóm, 265 tệp mp3 (Freesound CC0, 7,8 MB). Sau: 148 nhóm, 265 mp3 + 226 wav (11,1 MB wav; Unity nén Vorbis khi nhập).
"Mỏng" = 1–2 biến thể cho tiếng phát lặp nhiều (tai nhận ra lặp).

### 1a. Nhóm đã có

| Nhu cầu | Nhóm (số tệp trước → sau) | Đánh giá |
|---|---|---|
| B-AUD-2 bước chân | step_grass 12, step_sand 10, step_concrete 12, step_metal 12, step_water 10, step_wood 6 → 10, land 2 → 6 | Đủ. Thêm: step_snow 8, step_dirt 8, foley_gear 6 (mới, tổng hợp) |
| B-AUD-3 súng | gun_556 3, gun_762 4, gun_lmg 3, gun_12g 3, gun_bolt 4, gun_suppressed 3, gun_minigun 2, gun_9mm 2 → 5, gun_45 2 → 4, gun_magnum 1 → 4, gun_distant 4 → 6 | gun_minigun, gun_suppressed vẫn mỏng. Lớp cơ khí, thump, đuôi theo môi trường: mới (mục 1b) |
| B-AUD-4 động cơ | eng_tank 3, eng_jeep 2, eng_boat 2, eng_heli 2, eng_ship 2, eng_plane 2, eng_diesel 1, eng_spin 1 | **Mỏng, chưa lấp**: thiếu tách idle / tăng ga / tải, thiếu tiếng xích tăng, cánh quạt gần. Cần bộ ngoài (mục 3) |
| B-AUD-5 xe, chi viện | gun_cannon 3, flare 2, siren 1, whistle_incoming 1 → 3 | Thêm launcher_fire, missile_launch, lock_*, cockpit_warn_* (mới) |
| B-AUD-6 phản hồi trúng | impact_flesh 2 | Thêm hit_body, hit_head, kill_body, kill_head, hit_armor, hurt (mới) |
| B-AUD-7 đạn bay | bullet_crack 4 | Thêm bullet_whiz 6 (cận âm), bullet_snap 4 (< 1 m) |
| B-AUD-8 thế giới | ricochet 1 → 7, impact_water 1 → 4, impact_dirt/concrete/metal/wood 2, crumble 3, shell_brass 3, grenade_pin 7, place 7, wrench 7, inject 1 → 3, smoke_hiss 1, explosion_* 2, flashbang 2 | impact_* 2 tệp mỗi loại vẫn mỏng cho tiếng phát liên tục; smoke_hiss 1 |
| B-AUD-9 nạp đạn | mech_mag 19, mech_bolt 12, mech_pump 6, mech_dryfire 2, mech_swap 2 | Đủ. Thêm mech_charge, mech_slide_release, mech_shell_insert, mech_lmg_cover |
| B-AUD-10 môi trường | amb_ocean 2, amb_rain 2, amb_fire 2, amb_jungle 2, amb_night 2, amb_surf 1, amb_wind 1, amb_lava 1, one_drip 7, one_thunder 2 | **Mỏng, chưa lấp**: gió chỉ 1 vòng lặp (cần gió nhẹ/mạnh/trên cao), thiếu mưa trên mái, chim ban ngày, côn trùng tách khỏi đêm, tuyết |
| B-AUD-12 vang | ir_forest, ir_urban, ir_indoor (1 mỗi loại) | Unity dùng SFX Reverb của mixer, chưa dùng IR; không thêm |
| B-AUD-14 nhạc | (không có) | **Thiếu**. Chỉ có ui_streak (stinger). Nhạc nền cần bộ ngoài hoặc tổng hợp lúc chạy như web |
| B-AUD-15 bộ đàm | radio 2 | Thêm radio_squelch_open 4, radio_squelch_close 4, radio_static (vòng lặp), ping_* 5 |
| B-AUD-19 UI | (không có) | Thêm ui_* 15 nhóm, gồm ui_gacha_buildup |
| (Island đã bỏ) | surv_* 15 nhóm | Không bổ sung |

### 1b. Nhóm mới (tự tổng hợp, CC0)

id = 900 000 000 + mã; tệp `<nhóm>_<id>_<n>.wav`. Mỗi công thức ghi `// TS:` chỗ lấy từ bản web trong `scripts/audio/recipes.mjs`.

| Nhóm | Biến thể | Dùng cho | Ghi chú |
|---|---|---|---|
| mech_fire_ar / smg / lmg / dmr / pistol / shotgun / bolt | 4/4/4/4/4/3/3 | B-AUD-3a | Lớp cơ khí của mình lúc bắn (guns.ts 870–877 + playShotMechanics 1846–1878) |
| mech_charge, mech_slide_release, mech_shell_insert, mech_lmg_cover | 4, 3, 6, 2 | B-AUD-9 | |
| gun_thump_light / mid / heavy | 4 mỗi nhóm | B-AUD-3b | Trong 40 m; light = pistol/smg, mid = ar, heavy = lmg/dmr/sniper/shotgun/launcher |
| gun_tail_open, gun_tail_open_heavy, gun_tail_forest, gun_tail_urban, gun_tail_hilltop, gun_tail_indoor | 4, 3, 3, 3, 3, 3 | B-AUD-3c,e,f | renderTail của web; hilltop/indoor đã áp hold/fade/cut của ENV_SHAPE; open_heavy dùng cho dội đồi xa |
| bullet_whiz, bullet_snap | 6, 4 | B-AUD-7 | |
| ricochet (+4 tổng hợp, +2 dẫn xuất) | | B-AUD-8 | |
| hit_body, hit_head, kill_body, kill_head, hit_armor, hurt | 3, 3, 2, 2, 3, 3 | B-AUD-6 | |
| grenade_bounce, grenade_throw, mine_beep, knife_swing, shell_soft | 4, 3, 2, 4, 3 | B-AUD-8 | |
| launcher_fire, missile_launch | 3, 3 | B-AUD-5 | |
| lock_seek, lock_locked, cockpit_warn_aimed / locked / missile | 1 mỗi nhóm | B-AUD-5 | Một bíp; code tự lặp theo nhịp |
| radio_squelch_open, radio_squelch_close, radio_static | 4, 4, 1 | B-AUD-15 | Đã lọc 300–3400 Hz + méo nhẹ; radio_static là vòng lặp liền 2,0 s |
| ping_spot / enemy / danger / order / spotted | 1 mỗi nhóm | B-AUD-15 | |
| ui_tick, ui_click, ui_clack, ui_flip | 3 mỗi nhóm | B-AUD-19 | |
| ui_pulse | 5 | B-AUD-19 | **Theo thứ tự**: phần tử i có độ dồn k = i/4. Lấy bằng `GetGroupEntries("ui_pulse")[i]`, đừng `Pick` ngẫu nhiên |
| ui_gacha_buildup | 4 | B-AUD-19 | **Theo thứ tự**: phần tử i ứng với độ hiếm cao nhất i (0–3), dài 0,6 + 0,22·i s như GachaScreen.tsx |
| ui_streak | 5 | B-AUD-6/14 | **Theo thứ tự**: phần tử i là bậc i+1 |
| ui_epic, ui_legendary, ui_count, ui_medal, ui_buy, ui_zone_tick, ui_countdown, ui_countdown_go | 1 mỗi nhóm | B-AUD-8/19 | |
| step_snow, step_dirt, foley_gear | 8, 8, 6 | B-AUD-2 | |

Biến thể dẫn xuất (`<nhóm>_<id Freesound>_v<n>.wav`, giữ id bản gốc nên lọc theo `ids` vẫn chọn được): gun_magnum +3, gun_9mm +3,
gun_45 +2, ricochet +2, impact_water +3, land +4, step_wood +4, gun_distant +2, whistle_incoming +2, inject +2. Cao độ đổi trong ±10%
(đổi cả thời lượng), EQ shelf/peaking ±3 dB, vài bản rút đuôi. Mức đỉnh giữ như bản gốc.

**Mức âm lượng:** tiếng tổng hợp chuẩn hoá đỉnh −1 dBFS; Unity nhập với `normalize` bật (mặc định của AudioImporter), nên độ to tương đối
giữa các nhóm phải đặt trong code (bảng `voice(..., level)` của web là mốc).

## 2. Công cụ sinh

```
node scripts/audio/generate.mjs           # sinh lại, cập nhật sample_index.json + scripts/audio/manifest.json
node scripts/audio/generate.mjs --check   # dựng lại trong bộ nhớ, so sha256 từng tệp và index; sai thì thoát 1
```

- Seed mỗi biến thể = FNV-1a của `"<nhóm>#<i>"` (tổng hợp) hoặc tên tệp (dither của dẫn xuất); dither TPDF dùng PRNG có seed. Hai lần
  chạy liên tiếp ra tệp giống từng byte (đã kiểm bằng `--check`).
- Tiếng tổng hợp chỉ cần Node (đã chạy trên Node 20.20). Dẫn xuất cần `ffmpeg` để giải mã mp3; bản ffmpeg ghi trong manifest. Đổi bản
  Node/ffmpeg có thể lệch vài LSB → `--check` báo KHÁC; khi đó chạy lại để sinh mới là đủ.
- Generator sở hữu mọi mục `.wav` trong sample_index.json: chạy lại sẽ bỏ mục .wav cũ rồi thêm mục mới; mục .mp3 không đụng. Đổi tên
  hay bớt công thức thì tệp .wav cũ trên đĩa phải xoá tay (cùng .meta).
- Đề xuất ngoài vùng: thêm `"sfx:gen": "node scripts/audio/generate.mjs"` và `"sfx:check": "... --check"` vào `package.json`.

## 3. Bộ âm thanh ngoài đề xuất (chưa tải)

Lệnh mạng bị chặn khi làm việc này nên **chưa mở lại các trang để kiểm**; tên, giấy phép, dung lượng dưới đây theo hiểu biết đến
thời điểm viết, phải kiểm trên trang trước khi tải. Quy tắc cũ của dự án là chỉ CC0 (assets/AUDIO-WISHLIST.md mục 1); quyết định mới
của chủ dự án cho phép bộ có giấy phép dùng trong game. Bảng ghi rõ loại giấy phép để chủ dự án chọn.

| Ưu tiên | Bộ | URL | Giấy phép | Dung lượng (ước) | Lấp nhóm |
|---|---|---|---|---|---|
| 1 | Freesound, chỉ tệp CC0, tìm theo bộ lọc giấy phép | https://freesound.org/search/?f=license:%22Creative+Commons+0%22 | CC0 | tuỳ chọn | eng_* (idle/rev riêng, xích tăng "tank tracks", "rotor"), amb_wind (gió nhẹ/mạnh), "rain on roof", "birds morning", "crickets", "snow footsteps", impact_* thêm biến thể. Đi qua `pnpm sfx` + `audio_clean.py` như 265 tệp hiện có |
| 2 | Kenney: Impact Sounds, Interface Sounds, UI Audio | https://kenney.nl/assets/impact-sounds , https://kenney.nl/assets/interface-sounds , https://kenney.nl/assets/ui-audio | CC0 | ~1–5 MB mỗi bộ | Biến thể impact_* (gỗ, kim loại, đất), UI dự phòng. Tiếng kiểu game, kém thật hơn Freesound |
| 3 | OpenGameArt "100 CC0 SFX" (rubberduck) | https://opengameart.org/content/100-cc0-sfx | CC0 | ~10 MB | Tiếng va chạm, UI phụ |
| 4 | Sonniss GDC Game Audio Bundle (các năm) | https://sonniss.com/gameaudiogdc | Royalty-free, dùng thương mại trong game, không cần ghi công; **không phải CC0**, cấm phân phối lại dạng thư viện | 20–30+ GB mỗi năm | Chất lượng cao nhất cho súng nhiều lớp, động cơ xe/trực thăng/tàu, môi trường. Cần hỏi: repo công khai có tính là phân phối lại không (nên để tệp gốc ngoài git, chỉ commit bản đã cắt) |
| 5 | 99Sounds (thư viện miễn phí) | https://99sounds.org | Royalty-free, dùng thương mại; không phải CC0 | 100 MB–1 GB mỗi bộ | Môi trường, tiếng nền |

Không đề xuất: BBC Sound Effects (RemArc, chỉ phi thương mại), Zapsplat bản miễn phí (bắt ghi công, hạn chế phân phối), các tệp CC-BY
không theo dõi được tác giả.

Nhóm vẫn mỏng sau đợt này, cần bộ ngoài: eng_* (B-AUD-4), amb_wind / mưa mái / chim / côn trùng (B-AUD-10), nhạc nền (B-AUD-14),
gun_minigun, gun_suppressed, impact_* (2 tệp mỗi loại), smoke_hiss, siren.
