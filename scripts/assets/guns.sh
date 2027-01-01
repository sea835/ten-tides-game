#!/bin/sh
# Dựng lại vật liệu súng (m416 ump45 sks awm), băng đạn p92 và 9 khẩu dựng từ đầu (scar m249 dp28 kar98k s686 s1897 rpg7 igla tow).
# Nguồn của súng cũ luôn là GLB của mốc W25 nên chạy lại ra cùng kết quả.
# Dùng: scripts/assets/guns.sh [id...]
set -eu
root=$(cd "$(dirname "$0")/../.." && pwd)
blender=${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
[ $# -gt 0 ] || set -- m416 ump45 sks awm scar p92 m249 dp28 kar98k s686 s1897 rpg7 igla tow
for id in "$@"; do
  case $id in
    scar|m249|dp28|kar98k|s686|s1897|rpg7|igla|tow) src=- ;;
    *) src=$tmp/gun_$id.glb; git -C "$root" cat-file --filters "af21740:apps/unity/Assets/Models/Guns/gun_$id.glb" > "$src" ;;
  esac
  "$blender" -b --disable-autoexec --factory-startup --python-exit-code 1 -P "$root/scripts/assets/guns_bake.py" -- "$id" "$src" "$root/apps/unity/Assets"
done
python3 -I "$root/scripts/assets/guns_unity.py" "$root"
