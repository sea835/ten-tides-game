# Nguồn tài nguyên (bản Unity)

Bảng chi tiết từng tệp của bản web vẫn ở `assets/CREDITS.md` (đồ hoạ) và `assets/SOUND-CREDITS.md` (tiếng, Freesound CC0).
Tệp này ghi phần âm thanh thêm riêng cho Unity trong `apps/unity/Assets/Audio/Sfx`.

## Âm thanh

| Loại tệp | Nguồn | Tác giả | Giấy phép |
|---|---|---|---|
| `*.mp3` | Freesound.org, xem `assets/SOUND-CREDITS.md` (id trong tên tệp = id Freesound) | nhiều tác giả | CC0 |
| `*_9000xxxxx_<n>.wav` (id 900 000 000 trở lên) | Tự tổng hợp bằng `scripts/audio/generate.mjs` + `recipes.mjs`, chuyển từ tiếng tổng hợp Web Audio của bản web (`apps/client/src/game/sound/`) | Ten Tides | CC0 |
| `ambience/*.wav` (chim, hải âu, tiếng phòng) | Tự tổng hợp bằng `scripts/audio/ambience.mjs` (danh sách + sha256: `scripts/audio/ambience-manifest.json`) | Ten Tides | CC0 |
| `*_<id>_v<n>.wav` (id Freesound) | Biến thể dẫn xuất (đổi cao độ, EQ, bão hoà, đuôi nổ nhiễu tổng hợp, rút đuôi; gồm bản riêng của 6 khẩu lát cắt) từ tệp Freesound cùng id, bằng `scripts/audio/derive.mjs` | tác giả bản gốc (xem `assets/SOUND-CREDITS.md`), biến đổi: Ten Tides | CC0 (theo bản gốc) |

Danh sách đầy đủ từng tệp sinh ra, kèm sha256, ở `scripts/audio/manifest.json`. Chưa dùng bộ âm thanh ngoài nào khác;
các bộ đề xuất (chưa tải) ở `docs/AUDIO-ASSETS.md` mục 3.

## Địa danh Điện Biên

Mô hình và ảnh bề mặt ở `apps/unity/Assets/Scripts/Map/LandmarkArt` tự dựng bằng `scripts/blender/landmarks.py` (Ten Tides, CC0).
Không dùng ảnh hay mô hình của bên ngoài. Tài liệu công khai chỉ dùng để tham khảo hình dáng:

- Hầm chỉ huy Đờ Cát (vòm sắt, ván gỗ, bao cát): https://mia.vn/cam-nang-du-lich/ham-do-cat-dien-bien-phu-22158 ,
  https://vietlongtravel.com/news/vietnam-travel-guides/command-bunker-of-general-de-castries
- Đồi A1 (hố bộc phá gần đỉnh, chiến hào, xác xe tăng M24): https://special.nhandan.vn/ngay-6/5/1954-quan-ta-lam-chu-cac-cu-diem-A1-C2/index.html ,
  https://tracesofwar.com/sights/86339/A1-Hill-Eliane-2.htm
- Sân bay Mường Thanh (xác máy bay vận tải C-47): https://migflug.com/afterburner/dien-bien-phu-1954-airlift-civil-air-transport-earthquake-mcgoon/
- Ghi sắt đục lỗ trên đường băng dựng theo mẫu ghi dã chiến phổ biến thời đó; chưa tìm được nguồn nói riêng về mặt đường băng Mường Thanh.

## Mô hình súng (bản Unity)

Súng dựng từ đầu (M249, DP-28, Kar98k, S686, S1897, SCAR, RPG-7, Igla, TOW) và ống ngắm liền của AWM: tự dựng bằng
`scripts/assets/guns.sh` (`guns_new.py`, `guns_bake.py`), Ten Tides, CC0. Không dùng mô hình hay ảnh bên ngoài.
