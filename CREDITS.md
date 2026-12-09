# Nguồn tài nguyên (bản Unity)

Bảng chi tiết từng tệp của bản web vẫn ở `assets/CREDITS.md` (đồ hoạ) và `assets/SOUND-CREDITS.md` (tiếng, Freesound CC0).
Tệp này ghi phần âm thanh thêm riêng cho Unity trong `apps/unity/Assets/Audio/Sfx`.

## Âm thanh

| Loại tệp | Nguồn | Tác giả | Giấy phép |
|---|---|---|---|
| `*.mp3` | Freesound.org, xem `assets/SOUND-CREDITS.md` (id trong tên tệp = id Freesound) | nhiều tác giả | CC0 |
| `*_9000xxxxx_<n>.wav` (id 900 000 000 trở lên) | Tự tổng hợp bằng `scripts/audio/generate.mjs` + `recipes.mjs`, chuyển từ tiếng tổng hợp Web Audio của bản web (`apps/client/src/game/sound/`) | Ten Tides | CC0 |
| `ambience/*.wav` (chim, hải âu, tiếng phòng) | Tự tổng hợp bằng `scripts/audio/ambience.mjs` (danh sách + sha256: `scripts/audio/ambience-manifest.json`) | Ten Tides | CC0 |
| `*_<id>_v<n>.wav` (id Freesound) | Biến thể dẫn xuất (đổi cao độ, EQ, rút đuôi) từ tệp Freesound cùng id, bằng `scripts/audio/derive.mjs` | tác giả bản gốc (xem `assets/SOUND-CREDITS.md`), biến đổi: Ten Tides | CC0 (theo bản gốc) |

Danh sách đầy đủ từng tệp sinh ra, kèm sha256, ở `scripts/audio/manifest.json`. Chưa dùng bộ âm thanh ngoài nào khác;
các bộ đề xuất (chưa tải) ở `docs/AUDIO-ASSETS.md` mục 3.
