#!/usr/bin/env bash
# 导出 proto：C# 生成到 Unity 的 Data 包，同时输出 descriptor set。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SERVER_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
CLIENT_ROOT="${CLIENT_DIR:-$(cd "$SERVER_ROOT/../Client" && pwd)}"
SRC_DIR="$SCRIPT_DIR/src"
OUT_CS_DIR="$CLIENT_ROOT/Packages/com.topdown.data/Runtime/ProtoGenerated"
OUT_SERVER_DIR="$SERVER_ROOT/Generated"
OUT_PB_DIR="$SCRIPT_DIR/out"

PROTOC="${PROTOC:-}"
if [ -z "$PROTOC" ]; then
  if command -v protoc >/dev/null 2>&1; then
    PROTOC="$(command -v protoc)"
  elif [ -x /opt/homebrew/bin/protoc ]; then
    PROTOC="/opt/homebrew/bin/protoc"
  else
    echo "protoc not found. Install with: brew install protobuf" >&2
    exit 1
  fi
fi

shopt -s nullglob
protos=("$SRC_DIR"/*.proto)
shopt -u nullglob

if [ ${#protos[@]} -eq 0 ]; then
  echo "No .proto files found in $SRC_DIR" >&2
  exit 1
fi

mkdir -p "$OUT_CS_DIR" "$OUT_SERVER_DIR" "$OUT_PB_DIR"
rm -f "$OUT_CS_DIR"/*.cs

"$PROTOC" -I "$SRC_DIR" \
  --csharp_out="$OUT_CS_DIR" \
  --descriptor_set_out="$OUT_PB_DIR/topdown.pb" \
  "${protos[@]}"

"$PROTOC" -I "$SRC_DIR" --csharp_out="$OUT_SERVER_DIR" "${protos[@]}"

echo "protoc: $("$PROTOC" --version)"
echo "C# output: $OUT_CS_DIR"
ls -1 "$OUT_CS_DIR"/*.cs
echo "server C#: $OUT_SERVER_DIR"
echo "descriptor: $OUT_PB_DIR/topdown.pb"
