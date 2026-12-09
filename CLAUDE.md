# Ten Tides — luật dự án (cho Claude Code, Kiro và mọi agent)

Ten Tides là game bắn súng nhiều người chơi. Đang chuyển hẳn từ bản web (`apps/client`, React/Three, ĐÃ NGỪNG, chỉ đọc để tham chiếu)
sang **Unity native** (`apps/unity`, Unity 6000.3.30f1, URP 17). Server Colyseus `apps/server` (Node 24) vẫn dùng chung.
Chỉ port **chế độ bắn súng (battle room)**; chế độ đảo/cốt truyện bỏ.

Tài liệu chính: `docs/NEXT-PLAN.md` (việc tiếp theo, **§E = trạng thái bàn giao mới nhất**), `UNITY-PORT-PLAN.md` (lịch sử đợt),
`docs/PARITY-CHECKLIST.md` (so web), `docs/SERVER-RULES-1209.md`, `docs/NET-REAL.md`.
Skill: `~/.claude/skills/tentides-delegate/SKILL.md` (giao việc, chạy song song, gộp) và `~/.claude/skills/tentides-unity-verify/SKILL.md` (nghiệm thu).

## Luật cứng của chủ dự án (không được vi phạm)
1. **Không tạo pull request. Hỏi chủ dự án trước khi push.** Chỉ commit khi chủ dự án nói "commit đi"; commit kết thúc bằng
   `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` (nếu Claude commit). Agent thợ (Kiro worker) không bao giờ commit.
2. **Không bỏ qua hay tắt test để cho xanh.** Chạy typecheck và `pnpm test` (và các cổng bên dưới) trước khi báo xong.
3. Báo cáo trung thực, bằng **tiếng Việt**. Lỗi thì nói lỗi, kèm log; bước nào bỏ qua thì nói rõ.
4. Bí mật: `BLENDSWAP_KEY`, token Freesound chỉ trong env; mật khẩu Supabase không bao giờ ghi vào tệp repo; không lôi bí mật từ lịch sử git.
   Kiro dùng `kiro-cli login` (key ksk_ trong Keychain `kiro-api-key` không dùng, không in ra). Secrets GitHub do chủ dự án tự thêm.
5. Không tiêu tiền/credit trả phí khi chưa được đồng ý. Gói miễn phí được dùng.
6. Mở tệp `.blend` luôn với `--disable-autoexec`.
7. Chỉ kill tiến trình do chính mình khởi động. Không lách khi bị classifier/MCP chặn.
8. Không bao giờ dùng `--dangerously-skip-permissions` cho agy. Giữ lại 20% quota Gemini 5h.
9. `assets/audio-preview.html` không phải của ta: luôn loại khỏi commit và base commit.
10. **Không LOD nhân vật, không giảm hoạt ảnh nhân vật ở bất kỳ khoảng cách nào** (IK chân bật mọi khoảng cách).
11. Web client đóng băng (chỉ đọc). Server được sửa, nhưng mỗi đợt chỉ MỘT agent được giao vùng server.
12. **Credit Kiro: dừng mọi việc Kiro khi đạt 60% hạn mức tháng, rồi tắt Unity (cả Editor chính lẫn bản headless)** (`kiro_usage.py`, canh tự động bằng `kiro_guard.sh`; tệp `~/tt-work/KIRO_STOP` = đã chạm ngưỡng).

## Quyết định của chủ dự án (2026-12-09)
Gói miễn phí OK; nguồn âm thanh/bộ mẫu nào cũng được (miễn hợp lệ, miễn phí); có tai nghe; công cụ test miễn phí, 1–2 máy;
chạy >10 agent Kiro song song (thực tế giới hạn tài khoản ~16 phiên); server đổi được; đi hẳn Unity native; hiệu ứng mạnh BẬT; nhạc để sau.

## Cổng kiểm tra (chạy hết sau mỗi lần gộp)
```
export PATH=~/.nvm/versions/node/v24.18.1/bin:$PATH
dotnet test apps/unity/CoreTests~/CoreTests.csproj                # Core thuần C#, net8
dotnet build ~/.claude/skills/tentides-unity-verify/ns21/ns21.csproj   # Core biên dịch được netstandard2.1 (xem skill verify)
pnpm typecheck && pnpm test                                      # TS: server/protocol
node scripts/audio/generate.mjs --check                          # nếu đụng âm thanh tự sinh
npx tsx scripts/unity/check-strings.ts                           # bảng chuỗi vi/en (hoặc lệnh trong package.json)
bash ~/.claude/skills/tentides-unity-verify/scripts/runtests.sh '{"mode":"EditMode"}'   # Editor chính qua MCP 127.0.0.1:8080
bash ~/.claude/skills/tentides-unity-verify/scripts/live_match.sh <ảnh.png> storm night  # trận thật, server ws://localhost:2567
```
Mốc hiện tại (10/12, sau wave D): EditMode 1310/1310, Core 580, pnpm 779 pass/1 skip, chuỗi 1096 khoá. Số test chỉ được tăng.

## Quy ước mã Unity
- Core (`Assets/Scripts/Core`) là C# thuần, không phụ thuộc UnityEngine; phải biên dịch netstandard2.1; test trong `CoreTests~`.
- Lớp "hub" là `sealed partial`: AudioEngine, AudioDirector, WeaponController, WeaponFxPool, CameraDirector, HudView.
  Thêm tính năng = tệp mới `<Lớp>.<Chủ đề>.cs` + vài dòng hook, KHÔNG viết lại tệp hub.
- Không `Shader.Find` lúc chạy: dùng `ShaderLibrary.Find/ResolveLit` (test Hygiene bắt). Shader mới → thêm vào ExtraNames rồi
  `ShaderLibrarySetup.Install()`.
- Chuỗi UI mới (vi + en): agent ghi `apps/unity/Localization/pending/<agent>.csv` (key,vi,en,source=tệp:dòng); người gộp nhập vào
  `apps/unity/Localization/strings.csv` rồi xoá thư mục pending. Cặp vi+en đã có thì dùng lại khoá (vd `common.action.close`).
- Sau khi gộp âm thanh: chạy AudioLibrarySync (`tentides-unity-verify/scripts/cs/audio_library_sync.cs` qua `run.py`) và
  `generate.mjs --check`.
- asmdef không được vòng; thêm tham chiếu thì kiểm cả hai chiều.

## Quy trình điều phối (orchestrator)
1. Chọn việc từ `docs/NEXT-PLAN.md` §E/§C, viết spec mỗi agent với **vùng tệp không chồng nhau** (kiểm từng cặp).
2. `zsh ~/.claude/skills/tentides-delegate/scripts/make_base.sh` → hash base (chụp cả phần chưa commit).
3. Mỗi agent: `zsh ~/.claude/skills/tentides-delegate/scripts/launch_agent.sh <wave-dir> <base> <tên> claude-sonnet-5.5 &`
   (cách nhau ~15 s; worktree `/private/tmp/claude-501/tt-wt/<tên>` — agent thợ chỉ được ghi ở đó và repo; mất khi khởi động lại máy nên gộp trước; tối đa 3 Unity headless cùng lúc tự xếp hàng qua slot lock).
4. Agent xong (`DONE <tên>` / `KIRO exit`): đọc báo cáo cuối `out.txt`, xem `git -C <wt> diff --stat`, rồi
   `zsh ~/.claude/skills/tentides-delegate/scripts/merge_wt.sh <wt>` (3-way, từ chối khi xung đột). Xung đột: tự giải (hợp các dòng
   hook / tham chiếu asmdef), ghi tệp đã giải vào CẢ cây chính và worktree, chạy lại merge.
5. Chạy hết cổng + trận thật. Hỏng do chéo agent → sửa ở cây chính (không tắt test).
6. Gộp xong: sao lưu `git -C <wt> diff --binary > <wave-dir>/<tên>.patch`, `git worktree remove --force <wt>`, `git branch -D oc/<tên>`.
7. Cập nhật `docs/NEXT-PLAN.md` §E và `UNITY-PORT-PLAN.md`; báo chủ dự án bằng tiếng Việt; chờ "commit đi".
