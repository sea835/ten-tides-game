#!/bin/zsh
# Chạy MỘT mức mạng với nhiều hạt giống (song song tối đa JOBS=3), rồi in số gộp. Một hạt giống 60 s dao động ±5–8 điểm phần trăm
# (CPU máy, thứ tự gói), nên so trước/sau phải gộp nhiều hạt giống.
# usage: scripts/unity/netsim/multi.sh <thư-mục-ra> <mức> <giây> <hạt giống...>     vd: multi.sh /tmp/o p150 60 1 2 3 4 5 6
set -e
ROOT=${0:A:h:h:h:h}
OUT=$1; P=$2; SECS=$3; SEEDS=("${@:4}")
JOBS=${JOBS:-3}
EXTRA=${EXTRA:-}   # tham số thêm cho headless.ts, vd EXTRA="--clock legacy"
export PATH=$HOME/.nvm/versions/node/v24.18.1/bin:$PATH
mkdir -p "$OUT"
cd "$ROOT/apps/server"
run() { npx tsx ../../scripts/unity/netsim/headless.ts --profile "$P" --secs "$SECS" --seed "$1" ${=EXTRA} --json "$OUT/${P//\//_}_s$1.json" > "$OUT/${P//\//_}_s$1.log" 2>&1 || echo "LỖI seed $1, xem $OUT/${P//\//_}_s$1.log"; }
i=0
for S in $SEEDS; do
  run $S &
  i=$((i+1))
  (( i % JOBS == 0 )) && wait
done
wait
npx tsx ../../scripts/unity/netsim/agg.ts "$OUT" "${P//\//_}"
