#!/usr/bin/env bash
# Sinh lớp C# cho client Unity từ schema của packages/protocol (pnpm schema:unity).
# schema-codegen cần API compiler của TypeScript, TS 7 của repo không còn: cài riêng TS 6 + đúng bản @colyseus/schema của server
# vào node_modules/.cache (một lần) rồi chạy từ đó.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
VER="$(node -p "require('$ROOT/packages/protocol/node_modules/@colyseus/schema/package.json').version")"
TOOL="$ROOT/node_modules/.cache/schema-codegen-$VER"
if [ ! -x "$TOOL/node_modules/.bin/schema-codegen" ]; then
  mkdir -p "$TOOL"
  npm install --silent --no-save --prefix "$TOOL" "@colyseus/schema@$VER" "typescript@6"
fi
OUT="$ROOT/apps/unity/Assets/Scripts/Net/Schema"
mkdir -p "$OUT"
rm -f "$OUT"/*.cs
"$TOOL/node_modules/.bin/schema-codegen" "$ROOT/packages/protocol/src/index.ts" --csharp --namespace TenTides.Net.Schema --output "$OUT"
# *Message là interface TS (gửi JSON, kiểu union) chứ không phải schema: codegen dịch hỏng sang C#, bỏ đi; client tự khai báo khi cần.
rm -f "$OUT"/*Message.cs
