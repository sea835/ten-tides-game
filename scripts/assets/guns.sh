#!/bin/sh
# Dựng lại vật liệu 4 súng (m416 ump45 sks awm) và băng đạn p92. Nguồn luôn là GLB của mốc W25 nên chạy lại ra cùng kết quả.
# Dùng: scripts/assets/guns.sh [id...]
set -eu
root=$(cd "$(dirname "$0")/../.." && pwd)
blender=${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
[ $# -gt 0 ] || set -- m416 ump45 sks awm p92
for id in "$@"; do
  git -C "$root" cat-file --filters "af21740:apps/unity/Assets/Models/Guns/gun_$id.glb" > "$tmp/gun_$id.glb"
  "$blender" -b --disable-autoexec --factory-startup --python-exit-code 1 -P "$root/scripts/assets/guns_bake.py" -- "$id" "$tmp/gun_$id.glb" "$root/apps/unity/Assets"
done
python3 -I "$root/scripts/assets/guns_unity.py" "$root"
