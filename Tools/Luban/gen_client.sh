#!/usr/bin/env bash
# 导出 Luban 配置表：同时写入客户端（C# + JSON）和服务端（C# + JSON）。
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
SERVER_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
CLIENT_ROOT="${CLIENT_DIR:-$(cd "$SERVER_ROOT/../Client" 2>/dev/null && pwd || true)}"
LUBAN_DLL="$SCRIPT_DIR/Tools/Luban/Luban.dll"
CONF_ROOT="$SCRIPT_DIR"

SERVER_CODE="$SERVER_ROOT/Generated/Config"
SERVER_DATA="$SERVER_ROOT/Config/Json"
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT
mkdir -p "$TMP_DIR/code" "$TMP_DIR/data"

if [ ! -f "$LUBAN_DLL" ]; then
  echo "Luban.dll not found: $LUBAN_DLL" >&2
  exit 1
fi

python3 "$CONF_ROOT/generate_tables.py"

VALIDATOR_ROOT="${CLIENT_ROOT:-$SERVER_ROOT}"
dotnet "$LUBAN_DLL" \
  -t client \
  -c cs-simple-json \
  -d json \
  --conf "$CONF_ROOT/luban.conf" \
  -x outputCodeDir="$TMP_DIR/code" \
  -x outputDataDir="$TMP_DIR/data" \
  -x pathValidator.rootDir="$VALIDATOR_ROOT" \
  "$@"

mkdir -p "$SERVER_CODE" "$SERVER_DATA"
rm -f "$SERVER_CODE"/*.cs
cp "$TMP_DIR/code"/*.cs "$SERVER_CODE"/
cp "$TMP_DIR/data"/*.json "$SERVER_DATA"/
echo "server code: $SERVER_CODE"
echo "server data: $SERVER_DATA"

if [ -n "$CLIENT_ROOT" ] && [ -d "$CLIENT_ROOT" ]; then
  CLIENT_CODE="$CLIENT_ROOT/Packages/com.topdown.data/Runtime/Generated"
  CLIENT_DATA="$CLIENT_ROOT/Assets/Data/Table"
  mkdir -p "$CLIENT_CODE" "$CLIENT_DATA"
  rm -f "$CLIENT_CODE"/*.cs
  cp "$TMP_DIR/code"/*.cs "$CLIENT_CODE"/
  cp "$TMP_DIR/data"/*.json "$CLIENT_DATA"/
  echo "client code: $CLIENT_CODE"
  echo "client data: $CLIENT_DATA"
else
  echo "client repo not found; skipped client output (set CLIENT_DIR)"
fi
