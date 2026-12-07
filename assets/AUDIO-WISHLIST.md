# Kế hoạch âm thanh thật (CC0)

Cập nhật 07/12/2026. Thay bản cũ cùng ngày (bản cũ trộn nguồn không phải CC0 và nhiều ứng viên sai loại, xem mục 6).

Mục tiêu: thay phần *chất liệu* của tiếng (phát súng, cơ khí, bước chân, động cơ, môi trường) bằng ghi âm thật, **giữ** hệ thống
Web Audio hiện có trong `apps/client/src/game/sound/`: giới hạn số tiếng, crack siêu thanh, tiếng vọng (`echoTaps`), âm học theo
vị trí (`environment.ts`). Chưa có tệp thì vẫn phát tiếng tổng hợp như bây giờ.

## 1. Giấy phép: chỉ CC0

- Theo quyết định chung của dự án (`REALISM-R3-PLAN.md`): **chỉ CC0**. Không dùng CC-BY, Sonniss, Voxengo, OpenAIR, Mixkit, Pixabay,
  BBC, Zapsplat hay "royalty-free".
- Nguồn dùng: **Freesound.org, chỉ các tệp ghi CC0**. Cả 175 bản chọn bên dưới đã được kiểm giấy phép trên chính trang của từng tệp
  (07/12/2026), tất cả là `publicdomain/zero/1.0`.
- Giấy phép Freesound do **người đăng tự khai**, như BlendSwap. Loại các tệp mà mô tả cho thấy lấy từ nguồn khác:
  - **Loại**: trích từ game, phim, hoặc trộn từ tệp không rõ giấy phép.
  - **Còn giữ**: vài tệp `qubodup` trích từ video của cơ quan chính phủ Mỹ. Tác phẩm của chính phủ Mỹ thuộc phạm vi công cộng, nhưng
    trước khi phát hành phải mở link video gốc để chắc chắn đó là video của chính phủ.
- Kenney (CC0) cũng dùng được, nhưng tiếng kiểu game, kém thật hơn Freesound nên không chọn.
- `assets/CREDITS.md` vẫn ghi nguồn, tác giả, link của từng tệp. CC0 không bắt buộc ghi, nhưng dự án ghi để tra lại.

## 2. Cách đã kiểm ("verify")

Mỗi bản chọn đã qua bốn bước (công cụ nằm trong thư mục tạm, chạy lại được):

1. **Thông tin trang**: giấy phép, định dạng gốc (ưu tiên WAV/FLAC/AIFF; ≥ 44,1 kHz), mô tả, tag.
   - Loại: tổng hợp, "made in Audacity", sci-fi, airsoft, trích từ game, "layered" từ tệp khác.
   - Giữ: ghi âm thật, có ghi thiết bị (Zoom, Tascam, Sound Devices, Rode, Schoeps…).
2. **Phân tích tín hiệu** trên bản xem trước HQ:
   - đỉnh (dBFS) và tỉ lệ mẫu bị cắt đỉnh
   - nền nhiễu và SNR
   - tần số 99% năng lượng (bắt tệp bị lọc mất dải cao)
   - độ tương quan hai kênh (stereo giả)
   - độ ổn định mức (cho vòng lặp)
3. **Xem phổ** (spectrogram) từng bản.
   - Đã loại: tệp bão hoà toàn dải, tệp có vạch ù cố định hoặc vết khử nhiễu kiểu "musical noise", tệp chỉ có nhiễu.
4. **So vai trò**: đúng loại tiếng cho nhóm trong game (ví dụ S686 là súng hai nòng, không lấy tiếng súng bơm cho phát bắn).

**Giới hạn:**
- Chưa ai nghe bằng tai. Trước khi đưa vào game cần nghe qua trang `assets/audio-preview.html` (mỗi bản có nút phát, đánh dấu ưng / không ưng).
- Phổ nhìn trên bản xem trước MP3 128 kbps (mất dải trên ~16 kHz). Bản gốc tốt hơn.

## 3. Đưa vào game

- **Tải bản gốc:** Freesound bắt đăng nhập mới tải được bản gốc.
  - Người dùng đăng nhập, tải tay, đặt vào `assets/cache/audio/fs_<id>.<đuôi gốc>`. Thư mục này không vào git, giống các tài nguyên
    khác trong cache.
  - Bản xem trước MP3 chỉ để nghe thử, **không** làm nguồn chính thức.
  - Nếu muốn tải tự động, cần OAuth2 của Freesound API: token đặt qua biến môi trường, không ghi vào repo.
- **Làm sạch** (tiếng súng và tiếng ngắn): `scripts/assets/audio_clean.py`.
  - Tách một phát; cắt trước phát, tiếng lên đạn hay tiếng người phía sau.
  - Giảm nhiễu phổ theo hồ sơ nhiễu của chính tệp (nhiễu nền, ù điện, gió đều).
  - Dìm tiếng lạ trong đuôi trên dải > 1,5 kHz (click, vỏ đạn, phát của người khác).
  - `--dark S`: làm tối đuôi khi có chim, côn trùng.
  - Lọc cao 30 Hz, fade. Chuẩn hoá theo mức 99,9% về −1 dBFS rồi nén mềm (tanh) phần vượt −3 dBFS về trần −0,3 dBFS.
    Chuẩn hoá theo đỉnh tuyệt đối thì một gai nhọn (đỉnh clip, gai do lọc cao trên đoạn clip phẳng) kéo nhỏ cả bản.
  - `--keep`: tiếng nổ và phát có đỉnh bị clip rồi trũng. Bắt đầu ở tiếng mạnh đầu tiên, giữ cả rền và vọng, không tách.
  - `--gap G [--all]`: tiếng rời (bước chân, thay đạn, rút chốt). Gom tiếng cách nhau chưa tới G s im thành một cụm.
    Tách cụm khi có tiếng mới to hơn 6 dB hoặc cụm dài quá `--max`. Bỏ mảnh dưới 0,1 s; `--all` ghi tối đa 6 cụm to nhất.
  - `--loop N`: động cơ, còi. Lấy đoạn N s đều nhất trong 6 dB của đoạn to nhất, crossfade 0,3 s đuôi vào đầu, không giảm nhiễu.
  - `--detone D`: hạ vạch âm sắc hẹp (tiếng rít đạn pháo) D dB, phần nổ băng rộng giữ nguyên.
  - Có tự kiểm: `python3 scripts/assets/audio_clean.py --test`.
  - Đã chạy trên bản xem trước, nghe so sánh trong trang nghe thử. Sẽ chạy lại trên bản gốc.
  - **Lỗi vòng 1 đã sửa:**
    - Bộ dò không thấy tiếng nào trong 60 ms đầu tệp, nên 23/34 bản súng mất phần đầu phát. Đó là cái "thọt, không đanh" khi nghe.
    - Điểm cắt giờ lùi về mẫu đầu tiên của phát.
    - Hai bản (.45 `740897`, Mossberg `159710`) có đỉnh clip phẳng rồi trũng nên bị tưởng là hai phát và cắt nhầm sau cú nổ.
  - Tuỳ chọn riêng từng bản (vòng 2):

    | Bản | Tuỳ chọn | Lý do |
    | :--- | :--- | :--- |
    | Glock `828786` | `--max 0.85` | Vết nối có âm sắc |
    | Colt 1911 `740897` | `--keep` | Một phát đỉnh clip, không phải hai |
    | Mossberg `159710` | `--keep --max 1.05 --dark 0.38` | Như trên; tiếng bơm và chim hót phía sau |
    | SCAR `702225` | `--max 0.66` | Phát thứ hai |
    | Kar98k `802675` | `--max 0.6` | Tiếng dội hoặc phát khác |
    | Blaser `431838` | `--max 0.45` | Âm dư ở cuối (góp ý vòng 1) |
    | Glock giảm thanh `828790` | `--shot 2` | Phát đã được ưng |
    | Pháo `486026` | `--keep --max 1.5 --detone 15` | Chỉ phần nổ, tiếng rít quá to (góp ý vòng 1) |

    `--whole` (giữ nguyên dòng): loạt liên thanh `538302`, `520935`, `339976`, `611449`, `239596` (3 s); bắn xa có crack và vọng `815476`, `541164`.
  - Cắt các âm bị chê dài (vòng 1):

    | Nhóm | Cách cắt |
    | :--- | :--- |
    | `mech_mag`, `mech_bolt`, `grenade_pin 876008` | `--gap 0.15 --all`, tối đa 0,8–1,2 s mỗi tiếng |
    | `step_grass`, `step_sand` / `step_water` / `step_concrete`, `step_wood`, `step_metal` | `--gap 0.1 --all`, tối đa 0,5 / 0,6 / 0,35 s |
    | `impact_metal 182263`, `inject 465495` | `--gap`, một tiếng, tối đa 0,4 / 1,5 s |
    | `explosion_frag 530163`, `explosion_far 251401`, `475780` | `--keep`, tối đa 3 / 4 / 6 s |
    | `eng_tank`, `eng_diesel`, `eng_jeep 573177`, `eng_boat`, `eng_heli` | `--loop 4` |
    | `siren 72831` | `--loop 6` |
- **`assets/sources.json`** thêm mục `sounds` (tham số làm sạch đi theo từng mẫu):
  ```json
  { "id": "gun_556_a", "freesound": 427596, "clean": { "max": 2.5 }, "mono": true, "loop": false }
  ```
- **`scripts/assets/build.ts`**: đọc cache rồi dùng `ffmpeg` để:
  - chạy `audio_clean.py` với tham số trong `sources.json` (cắt, lọc, chuẩn hoá như trên); mức to/nhỏ cuối cùng do game quyết định
  - đưa về mono cho mọi tiếng 3D; stereo chỉ cho IR và nền môi trường
  - nén **Opus trong WebM** (64 kbps mono, 96 kbps stereo)
  - vòng lặp đã được `--loop` nối liền; build chỉ kiểm lại vết nối
  - ghi ra `assets/out/audio/<id>.<hash>.webm` và thêm vào `manifest.json`
  - ghi `assets/CREDITS.md`
- **Đẩy lên CDN** cùng các tài nguyên khác: `wrangler pages deploy assets/out --project-name tentides-assets`.
- **Client** (`sound/engine.ts`): một `SampleBank`.
  - Tải theo chế độ chơi, giải mã bằng `decodeAudioData`.
  - Các hàm `play*` dùng mẫu nếu đã có, không có thì dùng tiếng tổng hợp như cũ.
  - IR thay đáp ứng xung tự dựng dùng chung trong `guns.ts` (`reverbSend`, hiện chỉ một IR cho mọi nơi).
    Thêm bốn `ConvolverNode` (rừng, phố, trong nhà, hang) trộn theo môi trường quanh người nghe (`acousticAt`).
    Hồi âm nhạc trong `Soundscape.tsx` không đổi.
  - **Cần kiểm trên Safari/iOS** khả năng giải mã Opus/WebM. Nếu không được thì xuất thêm AAC (`.m4a`), chọn bằng `canPlayType`.
- **Ngân sách ước tính sau khi cắt và nén:**

  | Nhóm | Dung lượng |
  | :--- | :--- |
  | Tiếng ngắn (khoảng 130 tệp) | 1,5–2,5 MB |
  | IR | ~0,4 MB |
  | Vòng lặp động cơ | ~2,5 MB |
  | Nền môi trường stereo (cắt 20–30 s) | ~2–3 MB |
  | **Tổng** | **~7–9 MB** |

## 4. Bản chọn theo nhóm

- Vai trò "chính" là bản dùng trước; "phụ" là bản để xoay vòng (round-robin) hoặc thay thế.
- Các tệp nhiều phát hoặc nhiều bước chân (ví dụ chuỗi bước chân 5 đi + 5 chạy) sẽ được cắt thành nhiều mẫu.
- Một bản cho nhiều khẩu: game đổi cao độ, tốc độ theo từng khẩu như hiện nay.

### Ưu tiên A: hồi âm, súng, cơ khí, nổ, bước chân, va chạm

| Nhóm (ID trong game) | Dùng cho | Vai trò | Bản chọn (Freesound) | Người đăng | Định dạng gốc |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `ir_forest` | Hồi âm rừng/ngoài trời (`acousticAt` → forest/open) | chính | [717940](https://freesound.org/s/717940/) outdoors_220917_117N | choomaque-crispydinner | Wave 44.1 kHz/32b stereo |
|  |  | phụ | [463610](https://freesound.org/s/463610/) Winter Forest 01.wav | greybrother01 | Wave 48 kHz/16b stereo |
| `ir_urban` | Hồi âm phố, tường (`urban`) | chính | [816877](https://freesound.org/s/816877/) IR_Residential Area.5-Storey Residential Buildings 2_EM | newlocknew | Wave 48 kHz/32b stereo |
|  |  | phụ | [732133](https://freesound.org/s/732133/) GARAGE 1.5s MS TAKE 1 IR REVERB | djericmark | Wave 48 kHz/24b stereo |
| `ir_indoor` | Hồi âm trong nhà (`indoor`) | chính | [466020](https://freesound.org/s/466020/) Living Room Impulse | Fission9 | Wave 48 kHz/24b stereo |
|  |  | phụ | [252847](https://freesound.org/s/252847/) 20141025 Kijjaz - IR New Office 01.aiff | kijjaz | AIFF 96 kHz/24b stereo |
|  |  | sảnh | [707235](https://freesound.org/s/707235/) IR empty entrance hall with doors and windows.flac | arseniiv | Flac 48 kHz/24b stereo |
|  |  | cầu thang bê tông | [585738](https://freesound.org/s/585738/) IR_Garage_Stairs_Stereo.wav | Nox_Sound | Wave 48 kHz/24b stereo |
| `ir_cave` | Hang, đường hầm | chính | [395210](https://freesound.org/s/395210/) Capricorn IR #1.wav | franeknflute | Wave 48 kHz/24b stereo |
|  |  | phụ | [395209](https://freesound.org/s/395209/) Capricorn IR #2.wav | franeknflute | Wave 48 kHz/24b stereo |
|  |  | đường hầm | [345344](https://freesound.org/s/345344/) Doerener Tunnel 02.wav | BeatsBasteln | Wave 44.1 kHz/24b stereo |
|  |  | hầm thép | [846029](https://freesound.org/s/846029/) Balloon Pop, 300m Long Steel Tunnel (192khz IR Sample / Impulse Response) | modusmogulus | Wave 192 kHz/16b stereo |
| `gun_9mm` | P92, Vector | chính | [427592](https://freesound.org/s/427592/) 9mm pistol shot | michorvath | Wave 44.1 kHz/16b mono |
|  |  | phụ | [828786](https://freesound.org/s/828786/) Glock 19X | areniporgen | Wave 48 kHz/32b stereo |
| `gun_45` | UMP45 | chính | [734062](https://freesound.org/s/734062/) Heckler & Koch USP45 | areniporgen | Wave 48 kHz/24b stereo |
|  |  | phụ | [740897](https://freesound.org/s/740897/) Colt 1911 | areniporgen | Wave 48 kHz/24b stereo |
| `gun_magnum` | Deagle | chính (.357) | [683175](https://freesound.org/s/683175/) 357 Magnum Revolver Gunshot with Tail | Shark_Anthony | Mp3 44.1 kHz, 128 kbps stereo (nén có mất) |
| `gun_556` | M416, SCAR-L, M249 (từng phát) | chính | [427596](https://freesound.org/s/427596/) AR15 rifle shot | michorvath | Wave 44.1 kHz/16b mono |
|  |  | phụ | [427598](https://freesound.org/s/427598/) AR15 pistol shot | michorvath | Wave 44.1 kHz/16b mono |
|  |  | SCAR | [702225](https://freesound.org/s/702225/) FN SCAR-H | areniporgen | Wave 48 kHz/32b stereo |
| `gun_762` | AKM, DP-28, SKS | chính (AK, đầu cầu thang) | [812210](https://freesound.org/s/812210/) Kalashnikov 1 (indoor) | mahecic | Wave 48 kHz/32b stereo |
|  |  | phụ (AK) | [812211](https://freesound.org/s/812211/) Kalashnikov 2 (indoor) | mahecic | Wave 48 kHz/32b stereo |
|  |  | phụ (AK) | [156073](https://freesound.org/s/156073/) AK-47 | duesto | Wave 44.1 kHz/16b stereo |
|  |  | DMR | [696023](https://freesound.org/s/696023/) Izhmash Saiga MK-106.wav | areniporgen | Wave 48 kHz/32b stereo |
| `gun_lmg` | Tham chiếu loạt liên thanh, ụ súng máy | M60 | [538302](https://freesound.org/s/538302/) Authentic M60 Firing.mp3 | FranklinRook1984 | Mp3 44.1 kHz, 320 kbps mono (nén có mất) |
|  |  | AK loạt | [520935](https://freesound.org/s/520935/) ak 47 - burst.mp3 | ninebilly | Mp3 48 kHz, 320 kbps stereo (nén có mất) |
|  |  | M2 .50 | [339976](https://freesound.org/s/339976/) Telskuf_IRAQ_Gun.aif | ikbenraar | AIFF 48 kHz/16b stereo |
| `gun_12g` | S686, S1897 | chính | [702672](https://freesound.org/s/702672/) Remington 870 | areniporgen | Wave 48 kHz/32b stereo |
|  |  | phụ | [159710](https://freesound.org/s/159710/) Mossberg 500A - 1 shot and pump | AnthonyChan0 | Wave 48 kHz/24b stereo |
|  |  | phụ | [569309](https://freesound.org/s/569309/) Saiga 12k Gunshot(12ga).mp3 | Kobrakon47 | Mp3 48 kHz, 160 kbps stereo (nén có mất) |
| `gun_bolt` | Kar98k, AWM | Kar98k | [802675](https://freesound.org/s/802675/) Mauser 98k Shooting | Walking.With.Microphones | Wave 48 kHz/24b stereo |
|  |  | AWM (Tac-50, đanh to) | [737570](https://freesound.org/s/737570/) MacMillan Tac-50A1-R2 Suppressed | areniporgen | Wave 48 kHz/32b stereo |
|  |  | AWM phụ (.308, hạ cao độ) | [696023](https://freesound.org/s/696023/) Izhmash Saiga MK-106.wav | areniporgen | Wave 48 kHz/32b stereo |
|  |  | AWM phụ | [431838](https://freesound.org/s/431838/) Blaser R8 close shots (clipped).wav | moosegravy | Wave 48 kHz/24b stereo |
| `gun_suppressed` | Lắp giảm thanh | súng ngắn | [828790](https://freesound.org/s/828790/) SIG Sauer P226 (Suppressed) | areniporgen | Wave 48 kHz/32b stereo |
|  |  | súng ngắn | [827945](https://freesound.org/s/827945/) Springfield Armory 1911 Operator (Suppressed) | areniporgen | Wave 48 kHz/32b stereo |
|  |  | bắn tỉa | [737570](https://freesound.org/s/737570/) MacMillan Tac-50A1-R2 Suppressed | areniporgen | Wave 48 kHz/32b stereo |
| `gun_distant` | Lớp tiếng súng xa | chính (AK xa) | [201669](https://freesound.org/s/201669/) AK47 down the block.aif | Franki-01234 | AIFF 48 kHz/16b stereo |
|  |  | MP5 xa | [201671](https://freesound.org/s/201671/) MP5 submachine gun down the street.aif | Franki-01234 | AIFF 48 kHz/16b stereo |
|  |  | bắn tỉa xa, có vọng | [815476](https://freesound.org/s/815476/) Sniper Shot Echoey | qubodup | Wave 48 kHz/16b mono |
|  |  | phụ | [541164](https://freesound.org/s/541164/) Distant Gunshot | Resaural | Wave 44.1 kHz/16b stereo |
| `gun_minigun` | Minigun | chính (M61 quay nhanh) | [611449](https://freesound.org/s/611449/) M61A2 Minigun | Seidhepriest | Wave 44.1 kHz/32b mono |
|  |  | Gatling chậm, cuối có tiếng nòng quay dừng | [239596](https://freesound.org/s/239596/) Gatling Gun Close.wav | mikewest | Wave 48 kHz/24b stereo |
| `gun_cannon` | Cối 82mm, pháo tăng/tàu | pháo (bỏ tiếng rít) | [486026](https://freesound.org/s/486026/) R12-28-Cannon Shot and Whistling.wav | craigsmith | Wave 48 kHz/24b mono |
|  |  | cối | [161970](https://freesound.org/s/161970/) Firing Mortar at Shooting Range | qubodup | Flac 44.1 kHz/24b mono |
|  |  | pháo | [239137](https://freesound.org/s/239137/) Artillery Gunfire | qubodup | Flac 48 kHz/16b stereo |
| `mech_dryfire` | `playDryFire` | chính | [725402](https://freesound.org/s/725402/) A rifle being dry fired once | serøutōnin--deprivəd | Wave 44.1 kHz/16b mono |
|  |  | phụ (nền nhiễu) | [151068](https://freesound.org/s/151068/) Beretta M9 hammer click | vabadus | Wave 44.1 kHz/16b mono |
| `mech_mag` | `playReload` (tháo/lắp băng) | AR15 | [263513](https://freesound.org/s/263513/) AR15 Various Sounds | wadaltmon | Wave 44.1 kHz/16b stereo |
|  |  | AR15 | [393732](https://freesound.org/s/393732/) AR15 M4 Gun Hardware Magazine Movement Sounds | jackthemurray | Wave 44.1 kHz/16b stereo |
|  |  | 1911 | [508242](https://freesound.org/s/508242/) 1911 .45 Inserting Magazine Chambering Round.wav | shelbyshark | Wave 44.1 kHz/16b stereo |
|  |  | súng ngắn | [456195](https://freesound.org/s/456195/) Handgun / Pistol Removing Mag and Inserting Mag Foley | e9118586020 | Ogg 44.1 kHz, 320 kbps stereo (nén có mất) |
| `mech_bolt` | `playBolt`, kéo khoá nòng/trượt | khoá nòng | [802673](https://freesound.org/s/802673/) Mauser 98k - bolt-action mechanism sound | Walking.With.Microphones | Wave 48 kHz/24b stereo |
|  |  | Glock | [393734](https://freesound.org/s/393734/) Glock 19 Handgun Pistol Slide Cocking Sounds | jackthemurray | Wave 44.1 kHz/16b stereo |
|  |  | Glock | [55340](https://freesound.org/s/55340/) glock.wav | hiramjustus | Wave 44.1 kHz/16b mono |
|  |  | .22 | [204204](https://freesound.org/s/204204/) 22 Bolt.wav | Danwardvs | Wave 44.1 kHz/16b mono |
| `mech_pump` | `playPump`, nạp đạn S1897 | chính | [613801](https://freesound.org/s/613801/) Shotgun Rack Sample.wav | Krovi | Wave 48 kHz/24b mono |
|  |  | phụ | [449614](https://freesound.org/s/449614/) SXP_SHOTGUN_RACK_01 | dasBUTCHER84 | Wave 48 kHz/16b mono |
|  |  | phụ | [387190](https://freesound.org/s/387190/) Pump Action Shotgun | awrmacd | AIFF 96 kHz/24b stereo |
|  |  | nạp đạn | [500293](https://freesound.org/s/500293/) Shotgun Shell Load | Bratish | Wave 44.1 kHz/32b mono |
| `mech_swap` | `playWeaponSwap` | chính | [415304](https://freesound.org/s/415304/) Police 357 Pistol Unholster | nioczkus | AIFF 96 kHz/16b stereo |
|  |  | phụ | [388819](https://freesound.org/s/388819/) Holster Pistol | nioczkus | AIFF 44.1 kHz/16b stereo |
| `shell_brass` | `playShellDrop` | vỏ 9mm | [778028](https://freesound.org/s/778028/) Small_Bullet_Very_Soft_Hit_07 | BlondPanda | Wave 48 kHz/24b mono |
|  |  | vỏ 12G | [773860](https://freesound.org/s/773860/) 12 guage shotgun shell drop | MrGungus | Wave 44.1 kHz/16b mono |
|  |  | vỏ 12G sàn gỗ | [620929](https://freesound.org/s/620929/) empty shotgun shells/casings hitting ground bouncing | Metrolynn | Wave 44.1 kHz/16b stereo |
| `grenade_pin` | `playPinPull`, `playSpoon` | chốt | [876008](https://freesound.org/s/876008/) Grenade with Pin Handling | loganzsound | Wave 96 kHz/24b mono |
|  |  | mỏ vịt rơi | [259553](https://freesound.org/s/259553/) small metal object fall  | nicktermer | Wave 44.1 kHz/16b stereo |
| `bullet_crack` | `playBulletWhiz` (crack/whiz) | crack+rít | [438572](https://freesound.org/s/438572/) G35-08-Rifle Shots in Distance.wav | craigsmith | Wave 48 kHz/24b mono |
|  |  | đạn tới | [52357](https://freesound.org/s/52357/) gun shot.aif | trip2000 | AIFF 44.1 kHz/16b stereo |
|  |  | lớp crack (roi) | [794514](https://freesound.org/s/794514/) Whipcrack In Forest Near Construction Site | modusmogulus | Wave 44.1 kHz/16b stereo |
|  |  | whiz (roi) | [789222](https://freesound.org/s/789222/) Fly-by whiz SFX (subsonic) | modusmogulus | Wave 44.1 kHz/32b stereo |
| `ricochet` | `playRicochet` | chính | [523403](https://freesound.org/s/523403/) 22 caliber with ricochet.wav | C-V | Wave 48 kHz/24b stereo |
| `explosion_frag` | `playExplosion` (lựu đạn, mìn) | chính | [530163](https://freesound.org/s/530163/) Heavy explosion in forest debris tree falling.flac | wyskoj | Flac 192 kHz/16b stereo |
|  |  | lớp nổ đanh | [609588](https://freesound.org/s/609588/) Firecracker Explosion | unfa | Flac 96 kHz/24b stereo |
| `explosion_far` | `playExplosion` (pháo, xa) | chính | [251401](https://freesound.org/s/251401/) Dynamite explosion in the mountain | felix.blume | Wave 96 kHz/24b stereo |
|  |  | lớn | [475780](https://freesound.org/s/475780/) Big dynamite explosion in an open mine (Chile) | felix.blume | Wave 96 kHz/24b stereo |
| `explosion_debris` | Lớp mảnh vỡ rơi | đá rơi | [567251](https://freesound.org/s/567251/) Stones Falling | iwanPlays | Wave 44.1 kHz/16b stereo |
|  |  | đá | [105287](https://freesound.org/s/105287/) Stein Aufschlag mit langem Decay 10.wav | mbezzola | Wave 44.1 kHz/24b stereo |
| `flashbang` | `playFlashbang` | chính | [693421](https://freesound.org/s/693421/) CTS 7290.wav | areniporgen | Wave 48 kHz/32b mono |
|  |  | phụ | [462363](https://freesound.org/s/462363/) EXPLODE_FIRECRACKER.wav | keng-wai-chane-chick-te | Wave 96 kHz/24b mono |
| `smoke_hiss` | `playSmoke` | chính | [348767](https://freesound.org/s/348767/) road flare ignite burns.wav | frankelmedico | Wave 44.1 kHz/24b stereo |
| `step_grass` | `step_grass` | chính | [530384](https://freesound.org/s/530384/) Footsteps_Boots_Gritty_Ground_Stones_Leaves_Mono.wav | Nox_Sound | Wave 48 kHz/24b mono |
|  |  | phụ | [521587](https://freesound.org/s/521587/) Hiking Boot Footsteps on Grass | Fission9 | Wave 48 kHz/24b mono |
| `step_sand` | `step_sand` | chính | [564893](https://freesound.org/s/564893/) Footsteps_Mountain_Boots_Wet_Sand_Sequence_Mono.wav | Nox_Sound | Wave 48 kHz/24b mono |
|  |  | sỏi | [521588](https://freesound.org/s/521588/) Hiking Boot Footsteps on Gravel | Fission9 | Wave 48 kHz/24b mono |
| `step_concrete` | `step_rock`/bê tông | chính | [813622](https://freesound.org/s/813622/) Footsteps - Stone, Rock, Concrete, Cement | SecureSubset | Wave 48 kHz/24b mono |
|  |  | phụ | [521590](https://freesound.org/s/521590/) Hiking Boot Footsteps on Stone | Fission9 | Wave 48 kHz/24b mono |
| `step_wood` | Sàn gỗ, cầu tàu | chính | [533044](https://freesound.org/s/533044/) Footsteps_Boots_Wood_Mono.wav | Nox_Sound | Wave 48 kHz/24b mono |
| `step_metal` | Sàn sắt, boong tàu | chính | [834029](https://freesound.org/s/834029/) Footsteps On Metal | IENBA | Wave 48 kHz/24b mono |
|  |  | phụ | [39473](https://freesound.org/s/39473/) 0129_Walking on Metal 1.wav | hello_flowers | Wave 44.1 kHz/16b mono |
| `step_water` | Lội nước nông | chính | [861369](https://freesound.org/s/861369/) Splashing Footsteps Shallow Water | ChristopherJngs | Wave 44.1 kHz/16b mono |
|  |  | phụ | [369580](https://freesound.org/s/369580/) Slow Water Footsteps | Adielees9 | Wave 96 kHz/24b stereo |
| `land` | `playLand` | chính | [572459](https://freesound.org/s/572459/) jump_land.wav | nhill2003 | Wave 48 kHz/16b mono |
|  |  | phụ | [646664](https://freesound.org/s/646664/) Landing On The Ground [5] | SoundDesignForYou | Wave 48 kHz/24b stereo |
| `impact_dirt` | `playImpact` đất | chính | [52284](https://freesound.org/s/52284/) gun shot.aif | trip2000 | AIFF 44.1 kHz/16b mono |
|  |  | phụ | [319222](https://freesound.org/s/319222/) Single Rock hit Dirt.wav | worthahep88 | Wave 48 kHz/16b stereo |
| `impact_concrete` | `playImpact` bê tông/đá | chính | [321477](https://freesound.org/s/321477/) Concrete Hit  | dslrguide | Wave 48 kHz/24b stereo |
|  |  | phụ | [321478](https://freesound.org/s/321478/) Concrete Hit 2 | dslrguide | Wave 48 kHz/24b stereo |
| `impact_metal` | `playImpact` kim loại, `playArmorHit` | chính | [406562](https://freesound.org/s/406562/) hit - metallic 01.wav | Anthousai | Wave 96 kHz/24b stereo |
|  |  | phụ | [182263](https://freesound.org/s/182263/) Foley bullet hit metal 02.wav | martian | Wave 44.1 kHz/16b mono |
| `impact_wood` | `playImpact` gỗ | chính | [319226](https://freesound.org/s/319226/) Single rock hitting wood.wav | worthahep88 | Wave 48 kHz/16b stereo |
|  |  | phụ | [547414](https://freesound.org/s/547414/) wood hit | Ian_G | Wave 44.1 kHz/16b stereo |
| `impact_water` | `playImpact` nước | chính | [404829](https://freesound.org/s/404829/) Water splash | nilbul | Wave 44.1 kHz/16b stereo |
| `impact_flesh` | `playHurt`, `playKnifeHit` | chính | [179222](https://freesound.org/s/179222/) Knife Stab.wav | Mixedupmoviestuff | Wave 44.1 kHz/24b stereo |
|  |  | phụ | [35213](https://freesound.org/s/35213/) slashkut.wav | Abyssmal | Wave 44.1 kHz/16b stereo |
| `crumble` | `playCrumble` | đá | [567251](https://freesound.org/s/567251/) Stones Falling | iwanPlays | Wave 44.1 kHz/16b stereo |
|  |  | gạch | [325268](https://freesound.org/s/325268/) Brick on soil.wav | deleted_user_2104797 | Wave 48 kHz/24b mono |
|  |  | gỗ gãy | [109359](https://freesound.org/s/109359/) wood breaking.aiff | SoundCollectah | AIFF 48 kHz/16b stereo |

### Ưu tiên B: động cơ, môi trường, khí tài

| Nhóm (ID trong game) | Dùng cho | Vai trò | Bản chọn (Freesound) | Người đăng | Định dạng gốc |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `eng_tank` | `tankEngine` | chạy qua | [438121](https://freesound.org/s/438121/) G15-25-M-4 Tank Slow Drive By.wav | craigsmith | Wave 48 kHz/24b mono |
|  |  | nổ máy + chạy | [675211](https://freesound.org/s/675211/) S23-32 Army tank starts drives.wav | craigsmith | Wave 48 kHz/24b mono |
|  |  | APC | [405086](https://freesound.org/s/405086/) truck large diesel or military tank APC armored personnel carrier accelerate big rev and pull away then other distant engine rev and another one close pass by Saravena, Colombia 2016.flac | kyles | Flac 48 kHz/24b mono |
| `eng_diesel` | Xe tải/diesel chờ | chính | [128160](https://freesound.org/s/128160/) Diesel Truck Idling Front.wav | ibirdfilm | Wave 48 kHz/24b stereo |
| `eng_jeep` | Jeep (`motors.ts`) | chính | [573177](https://freesound.org/s/573177/) Old car start idle revs pulls away rumble 180607.wav | TRP | Wave 48 kHz/24b stereo |
|  |  | nổ máy chờ | [450822](https://freesound.org/s/450822/) truck pickup break medium gravel nice and idle, shift to park.wav | kyles | Wave 48 kHz/24b mono |
| `eng_boat` | Xuồng (`motors.ts`) | chờ | [637742](https://freesound.org/s/637742/) outboard motor boat idle or slow rattly3 quieter.flac | kyles | Flac 48 kHz/24b mono |
|  |  | chạy | [529873](https://freesound.org/s/529873/) motorboat on a river sound effect | Garuda1982 | Wave 44.1 kHz/16b stereo |
| `eng_heli` | Trực thăng (`air.ts`) | chính | [348991](https://freesound.org/s/348991/) Powerful helicopter sound Bell 407 OK-ALB | bzamecnik | Wave 44.1 kHz/16b stereo |
|  |  | bay qua | [467225](https://freesound.org/s/467225/) Helicopter flyby | derjuli | Wave 48 kHz/16b stereo |
| `eng_ship` | Tàu chiến (`naval.ts`) | chính | [253606](https://freesound.org/s/253606/) ship engine.wav | monotraum | Wave 48 kHz/24b stereo |
|  |  | phụ | [477132](https://freesound.org/s/477132/) propulsion jet engine | mycompasstv | AIFF 48 kHz/16b stereo |
| `eng_plane` | Máy bay cánh quạt (`naval.ts`) | chính | [251971](https://freesound.org/s/251971/) Propeller Plane | clif_creates | Wave 48 kHz/24b mono |
|  |  | phụ | [403316](https://freesound.org/s/403316/) A small propeller plane.wav | straget | Wave 48 kHz/24b stereo |
| `eng_spin` | Quay nòng minigun (`streaks.ts`) | nền quay (đổi cao độ) | [465592](https://freesound.org/s/465592/) Hard Drive 7200RPM Spin Up, Idle and Spin Down (wav) | conath | Wave 44.1 kHz/16b stereo |
| `amb_ocean` | Sóng biển nền (`Soundscape.tsx`) | chính | [550915](https://freesound.org/s/550915/) BGSaSc Water Beach Ocean Waves Constant Splashing Rocks Many Small Waves Greece 16 | Profispiesser | Wave 48 kHz/32b stereo |
|  |  | phụ | [648860](https://freesound.org/s/648860/) Sea Waves Against Rocks | emainta | Wave 48 kHz/24b stereo |
| `amb_surf` | Sóng vỗ bờ | chính | [121102](https://freesound.org/s/121102/) surf and pebbles on beach.wav | odilonmarcenaro | Wave 44.1 kHz/16b stereo |
| `amb_wind` | Gió | chính | [167684](https://freesound.org/s/167684/) Strong wind blowing in the plain in Anatolia (Turkey) | felix.blume | Wave 96 kHz/24b stereo |
| `amb_rain` | Mưa | chính | [378052](https://freesound.org/s/378052/) sfx_rain_heavy_thunder-01.wav | bajko | Wave 48 kHz/24b stereo |
|  |  | phụ | [171981](https://freesound.org/s/171981/) AMB_M_City_Rain_Heavy.wav | conleec | Wave 48 kHz/32b mono |
| `amb_fire` | Lửa trại | chính | [187079](https://freesound.org/s/187079/) Nighttime Bonfire 2 | samararaine | Wave 44.1 kHz/16b stereo |
|  |  | phụ (có vạch ù trầm) | [62487](https://freesound.org/s/62487/) 1103campfire1.wav | moxobna | Wave 44.1 kHz/16b stereo |
| `amb_lava` | Dung nham | chính | [415608](https://freesound.org/s/415608/) Mud Volcano Field - Salton Sea | RTB45 | Wave 44.1 kHz/16b stereo |
| `amb_jungle` | Rừng nhiệt đới ban ngày | chính | [737513](https://freesound.org/s/737513/) Amazon Jungle in the Morning at Rainforest Tambopata National Reserve | alberto_cendra_woodman | Wave 48 kHz/24b stereo |
|  |  | lớp chim | [376827](https://freesound.org/s/376827/) The screaming piha (Pajaro Minero) is singing and whistling in the tropical forest of Gran Sabana (Venezuela). | felix.blume | Wave 48 kHz/24b stereo |
| `amb_night` | Dế, ếch ban đêm | chính | [32655](https://freesound.org/s/32655/) FrogsAndCrickets_ExcerptB_JMA_24Bit_48k.wav | greysound | Wave 48 kHz/24b stereo |
|  |  | phụ | [704381](https://freesound.org/s/704381/) Northern California Crickets | ellie.vanderlip | Wave 44.1 kHz/16b stereo |
| `one_drip` | Nhỏ giọt trong hang | chính | [273870](https://freesound.org/s/273870/) water drop 1.aif | beskhu | AIFF 44.1 kHz/16b stereo |
|  |  | phụ | [257349](https://freesound.org/s/257349/) small water drops | arseniiv | Flac 44.1 kHz/24b mono |
| `one_thunder` | Sấm | chính | [534023](https://freesound.org/s/534023/) Thunderclap | Fission9 | Wave 96 kHz/24b stereo |
|  |  | phụ | [840628](https://freesound.org/s/840628/) Closeup Thunder Strike 01 | loganzsound | Wave 44.1 kHz/24b stereo |
| `heal` | `playHeal` | xé vải | [591195](https://freesound.org/s/591195/) Cloth Rip Fast | Rudmer_Rotteveel | Wave 44.1 kHz/16b stereo |
|  |  | velcro | [267713](https://freesound.org/s/267713/) Velcro | WeeJee_vdH | Wave 48 kHz/24b stereo |
| `inject` | `playInject` | chính | [465495](https://freesound.org/s/465495/) syringe.wav | taure | Wave 44.1 kHz/24b stereo |
| `place` | `playPlace` | hộp gỗ | [481903](https://freesound.org/s/481903/) R26-06-Large Wood Object Put onto Wood Floor.wav | craigsmith | Wave 48 kHz/24b mono |
|  |  | túi/bao cát | [434781](https://freesound.org/s/434781/) Luggage Drop 1.wav | stephenbist | Wave 48 kHz/16b stereo |
| `wrench` | `playWrench` | chính | [591528](https://freesound.org/s/591528/) Ratchet Wrench Slow Multiple | Rudmer_Rotteveel | Wave 44.1 kHz/16b stereo |
|  |  | phụ | [193058](https://freesound.org/s/193058/) ratchet.wav | Nomadyag | Wave 48 kHz/16b stereo |
| `siren` | `playSiren` | chính | [72831](https://freesound.org/s/72831/) Tornado siren in Streamwood IL.wav | audible-edge | Wave 48 kHz/24b mono |
| `flare` | `playFlares` | bắn | [450836](https://freesound.org/s/450836/) flare fire real dull crack.wav | kyles | Wave 48 kHz/24b mono |
|  |  | cháy | [348767](https://freesound.org/s/348767/) road flare ignite burns.wav | frankelmedico | Wave 44.1 kHz/24b stereo |
| `whistle_incoming` | `playMortarWhistle` | chính | [555998](https://freesound.org/s/555998/) Whistling Firework | magnuswaker | Wave 96 kHz/24b stereo |
|  |  | phụ | [486026](https://freesound.org/s/486026/) R12-28-Cannon Shot and Whistling.wav | craigsmith | Wave 48 kHz/24b mono |
| `radio` | `playRadio` | nhả nút | [760245](https://freesound.org/s/760245/) Walkie-talkie end of transmission | LukaCafuka | Wave 48 kHz/32b stereo |
|  |  | squelch | [524205](https://freesound.org/s/524205/) Radio Sign Off / Squelch | JovianSounds | Wave 44.1 kHz/24b stereo |

### Ưu tiên C: sinh tồn

| Nhóm (ID trong game) | Dùng cho | Vai trò | Bản chọn (Freesound) | Người đăng | Định dạng gốc |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `surv_chop` | Chặt cây | chính | [452554](https://freesound.org/s/452554/) axe chop into wood little debris.wav | kyles | Wave 48 kHz/24b mono |
|  |  | phụ | [537435](https://freesound.org/s/537435/) Wood Chop 8.wav | wavecal22 | Wave 44.1 kHz/24b stereo |
| `surv_treefall` | Cây đổ | chính | [515313](https://freesound.org/s/515313/) timber tree falling 1 | matt_beer | Wave 44.1 kHz/16b stereo |
|  |  | phụ | [139952](https://freesound.org/s/139952/) A Tree Falling Down.wav | ecfike | Wave 44.1 kHz/16b stereo |
| `surv_dig` | Đào | chính | [651292](https://freesound.org/s/651292/) Digging in wet course sand (1) | f3bbbo | Wave 44.1 kHz/24b stereo |
|  |  | phụ | [651293](https://freesound.org/s/651293/) Digging in wet course sand (2) | f3bbbo | Wave 44.1 kHz/24b stereo |
| `surv_hammer` | Đóng búa | chính | [17012](https://freesound.org/s/17012/) hammering 2.wav | cognito perceptu | Wave 44.1 kHz/16b stereo |
|  |  | phụ | [138038](https://freesound.org/s/138038/) hamer.wav | escortmarius | Wave 44.1 kHz/16b mono |
| `surv_splash` | Nhảy xuống nước | chính | [186748](https://freesound.org/s/186748/) Splash-eau-goudron1.wav | rombart | Wave 48 kHz/24b stereo |
|  |  | phụ | [524512](https://freesound.org/s/524512/) Water Splash in Lake 02.wav | vero.marengere | Wave 48 kHz/24b stereo |
| `surv_swim` | Bơi | chính | [434978](https://freesound.org/s/434978/) Water Splash | felix.blume | Wave 96 kHz/24b stereo |
|  |  | phụ | [316598](https://freesound.org/s/316598/) Water_Paddle_soft_023.wav | EpicWizard | Wave 96 kHz/16b mono |
| `surv_slash` | Chém | chính | [179222](https://freesound.org/s/179222/) Knife Stab.wav | Mixedupmoviestuff | Wave 44.1 kHz/24b stereo |
|  |  | phụ | [35213](https://freesound.org/s/35213/) slashkut.wav | Abyssmal | Wave 44.1 kHz/16b stereo |
| `surv_clang` | Va kim loại | chính | [406562](https://freesound.org/s/406562/) hit - metallic 01.wav | Anthousai | Wave 96 kHz/24b stereo |
| `surv_bite` | Thú cắn | chính | [398756](https://freesound.org/s/398756/) apple - bite 01.wav | Anthousai | Wave 96 kHz/24b stereo |
| `surv_eat` | Ăn | chính | [275015](https://freesound.org/s/275015/) Bite (Apple) | wadaltmon | Wave 44.1 kHz/16b stereo |
|  |  | phụ | [392883](https://freesound.org/s/392883/) Hard Candy / Bone Crunch | clif_creates | Wave 48 kHz/24b mono |
| `surv_drink` | Uống | chính | [320139](https://freesound.org/s/320139/) Drink Sip and Swallow | OwlStorm | Wave 44.1 kHz/16b stereo |
| `surv_rustle` | Xào xạc bụi cây | chính | [106114](https://freesound.org/s/106114/) bushmovement.wav | j1987 | Wave 44.1 kHz/16b stereo |
|  |  | phụ | [106130](https://freesound.org/s/106130/) leafpilehit.wav | j1987 | Wave 44.1 kHz/16b stereo |
| `surv_dice` | Xúc xắc | chính | [629982](https://freesound.org/s/629982/) Dice Rolling on Table | Flem0527 | Wave 44.1 kHz/24b stereo |
|  |  | lắc | [629983](https://freesound.org/s/629983/) Dice Shaking in Hand | Flem0527 | Wave 44.1 kHz/24b stereo |
## 5. Còn thiếu hoặc chưa đạt (giữ tiếng tổng hợp hoặc ghép lớp)

| Nhóm | Tình trạng | Hướng xử lý |
| :--- | :--- | :--- |
| `gun_rocket` (RPG-7, IGLA, TOW) | Chưa có ghi âm phóng tên lửa thật CC0 đạt chuẩn. Có tệp ghép từ động cơ phản lực, tệp méo băng từ, tệp pháo hoa bị cắt đỉnh. | Giữ tiếng tổng hợp; thêm lớp đánh lửa pháo hoa (`587173`, cần cắt phần cắt đỉnh). |
| `gun_smg` riêng | Không có bản ghi tiểu liên gần đạt chuẩn (chỉ có bản bắn đạn mã tử ở xa `201671`). | Vector dùng phát 9mm, UMP45 dùng phát .45 (mỗi phát một mẫu, game tự lặp theo tốc độ bắn). |
| `eng_spin` | Không có tiếng quay nòng minigun thật riêng. | Cuối bản Gatling `239596` có tiếng nòng quay dừng (cắt riêng được); hoặc ổ cứng quay `465592` hạ cao độ. |
| `inject` | Chỉ có tiếng ống tiêm hút nước, không có bút tiêm tự động. | Dùng `465495` (chỉ phần bấm), hoặc giữ tổng hợp. |
| `surv_punch`, `surv_climb` | Cú đấm trên Freesound hầu hết là tiếng thiết kế; leo cây không có. | Đấm: ghép bắp cải hoặc thịt (`179222`) với tiếng vải; leo: ghép tiếng lá (`106114`) với cọ vỏ cây. Tạm giữ tổng hợp. |
| `impact_concrete` (đạn) | Không có tiếng đạn găm bê tông thật CC0. | Dùng rìu gõ tấm bê tông `321477` + lớp mảnh vụn `567251`. |
| `gun_magnum` | Desert Eagle `151071` bị loại ở vòng 1 (thọt, không đanh). Không có Desert Eagle thật CC0 khác đạt: `330634` đã bị hạ cao độ bằng plugin, `683186` có vạch cộng hưởng lạ. | Dùng .357 Magnum `683175` (bản gốc MP3 128 kbps), game hạ cao độ cho Deagle. |
| AWM (.300/.338) | Không có .300/.338 thật CC0. | Dùng Tac-50 `737570` (người duyệt đề xuất ở vòng 1: đanh, to); Saiga .308 `696023` hạ cao độ làm phụ. |
| `gun_suppressed` bắn tỉa | `737570` là súng thật có giảm thanh nhưng vẫn to vì đạn siêu thanh (đúng thực tế). | Giữ theo đánh giá vòng 1; game hạ mức nếu cần. |
| `gun_lmg`, `gun_762` phụ, `gun_12g` phụ | Vài bản gốc là MP3 (320/160 kbps). | Chỉ dùng làm phụ; bản chính đều là WAV. |

## 6. Bản cũ: những gì đã bỏ và vì sao

- **Nguồn không phải CC0**: Sonniss (giấy phép riêng), OpenAIR (CC-BY), Voxengo, Mixkit. Còn Still North, Signature Sounds,
  Kaino.dev thì không tìm được văn bản giấy phép gốc.
- **Tiếng súng của `db465`**: trang ghi rõ *"Physically Synthesized… custom Python program"*, tức là tiếng tổng hợp chứ không phải
  ghi âm.
- **Ứng viên sai loại**, ví dụ:
  - xung đơn 1 mẫu và tiếng khoá nhựa làm IR
  - tiếng ăn bánh quy làm bước chân cát
  - "Piano & Rain" làm mưa
  - quạt mini làm trực thăng
  - chim bị làm méo
  - biển giả bằng vòi nước
  - súng điện từ làm nổ lựu đạn
  - đồng xu rơi làm rút chốt
  - SCAR-H cho SCAR-L, Mossberg (súng bơm) cho S686
- **Thiết kế trong Audacity hoặc trộn từ tệp khác**:
  - `morganpurkis` (nhiều tệp)
  - các IR "Artificial" của `Fission9`
  - IR mô phỏng số `Tim_Verberne`
  - "Tank fire Mixed" của `GaryQ`
- **Vòng duyệt 1 (người nghe loại):**
  - Desert Eagle `151071`: thọt, không đanh.
  - AK `163457`, `520934`: thọt, bí. Thay bằng AK thật `812210`, `812211`, `156073`.
  - Súng xa `438572`: đục, dở. Bản chính giờ là AK xa `201669`, cùng bộ ghi đạn mã tử với `201671`, thêm `815476`.
    `438572` vẫn dùng cho `bullet_crack`.
  - Minigun `85246`: ồn, dồn khúc cuối. Thay bằng M61A2 `611449` và Gatling `239596`.
  - Jeep phụ `438049`: còn `573177`, `450822`.
  - Ứng viên thay thế bị loại vì là âm dựng: AK của `serøutōnin--deprivəd` ("supposed to replicate"),
    `SuperPhat 404562` (ghép nhiều lớp), `Sclolex 210531`, `morganpurkis 370304` (Audacity).
- **Thư mục `assets/src/audio`, `apps/client/public/real/audio`**: không theo quy trình tài nguyên của dự án. Đã thay bằng
  `sources.json` → `assets/cache` → `assets/out` → CDN.

## 7. Việc tiếp theo

1. ~~Vòng 1~~: đã duyệt 175 bản, 6 không ưng, góp ý đã xử lý (xem mục 3, 5, 6).
   Vòng 2: `assets/audio-preview.html` chỉ còn 74 bản đã đổi. Nghe xong bấm **Xuất danh sách** (tệp `audio-review-2.txt`) gửi lại.
2. ~~Tích hợp~~: đã vào game. Mục `sounds` trong `sources.json` (167 âm, tham số cắt từng âm) → `pnpm sfx` (`scripts/assets/sfx.py`) →
   265 tệp MP3 trong `apps/client/public/sfx/` (6,2 MB, phát kèm game) + `sound/sampleIndex.ts`. Bộ nạp `sound/samples.ts`: nạp lười,
   nhóm hay dùng nạp ngay khi bật âm thanh; chưa nạp xong thì tiếng tổng hợp cũ phát thay. Đang dùng **bản nghe thử HQ** (OGG ~192 kbps)
   của Freesound, không phải bản gốc.
3. Còn lại: nghe thử trong trận và chỉnh độ to từng nhóm; muốn chất lượng cao hơn thì tải bản gốc (cần tài khoản Freesound) vào
   `assets/cache/audio/o_<id>.ogg` rồi chạy lại `pnpm sfx`.
