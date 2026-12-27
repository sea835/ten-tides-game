#!/bin/bash
# Dựng assets/cache/characters/soldier.glb (và soldier_arms.glb: tay góc nhìn thứ nhất) từ MakeHuman (CC0) bằng MPFB trong Blender.
# Cần: các gói CC0 đã tải vào assets/cache/characters/makehuman/ (xem assets/ASSET-WISHLIST.md, mục nhân vật).
# MPFB và tài nguyên cài vào một hồ sơ Blender riêng (assets/cache/characters/blender_user), không đụng Blender của máy.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
C="$ROOT/assets/cache/characters"
M="$C/makehuman"
export BLENDER_USER_RESOURCES="$C/blender_user"
B="${BLENDER:-blender}"
DATA="$BLENDER_USER_RESOURCES/extensions/.user/user_default/mpfb/data"
if [ ! -d "$BLENDER_USER_RESOURCES/extensions/user_default/mpfb" ]; then
  "$B" -b --factory-startup --command extension install-file -r user_default -e "$M"/add-on-mpfb-v*.zip
fi
if [ ! -d "$DATA/clothes/male_casualsuit05" ]; then
  mkdir -p "$DATA"
  for z in makehuman_system_assets skins01 skins02 skins03 hats02 pants01 shoes01 gloves01 shirts01; do unzip -q -o "$M/${z}_cc0.zip" -d "$DATA"; done
fi
"$B" -b --factory-startup -P "$ROOT/scripts/assets/soldier_mpfb.py" -- "$C/soldier.blend"
"$B" -b --factory-startup "$C/soldier.blend" -P "$ROOT/scripts/assets/soldier_rig.py" -- "$C/soldier.glb" 1024
"$B" -b --factory-startup -P "$ROOT/scripts/assets/soldier_fp.py" -- "$ROOT/apps/unity/Assets/Models/Soldier/soldier_arms.glb" "$ROOT/apps/unity/Assets/Textures/Soldier"
