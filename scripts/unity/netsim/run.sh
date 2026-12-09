#!/bin/zsh
# Chạy kịch bản headless B-NET-3 cho nhiều mức mạng, rồi in bảng Markdown.
# usage: scripts/unity/netsim/run.sh [thư-mục-ra] [giây=60] [mức...]    (mặc định: off p50 p100 p150 p200 p200l5)
# Cần Node 24 (nvm). Mỗi mức mất ~secs+10 giây; chạy tuần tự để các lần đo không tranh CPU của nhau.
set -e
ROOT=${0:A:h:h:h:h}
OUT=${1:-${TMPDIR:-/tmp}/netsim-out}
SECS=${2:-60}
PROFILES=("${@:3}")
[[ ${#PROFILES[@]} -eq 0 ]] && PROFILES=(off p50 p100 p150 p200 p200l5)
export PATH=$HOME/.nvm/versions/node/v24.18.1/bin:$PATH
mkdir -p "$OUT"
cd "$ROOT/apps/server"
for P in $PROFILES; do
  echo ">> $P (${SECS}s)"
  npx tsx ../../scripts/unity/netsim/headless.ts --profile "$P" --secs "$SECS" --json "$OUT/${P//\//_}.json" > "$OUT/${P//\//_}.log" 2>&1 || { echo "LỖI ở $P, xem $OUT/${P//\//_}.log"; exit 1; }
done
npx tsx ../../scripts/unity/netsim/table.ts "$OUT" ${(@)PROFILES//\//_}
