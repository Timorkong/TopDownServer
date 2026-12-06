#!/usr/bin/env bash
set -euo pipefail

TOOL_DIR="$(cd "$(dirname "$0")" && pwd)/Tools/Luban"
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

mkdir -p "$TOOL_DIR"

RELEASE_JSON="$TMP_DIR/release.json"
curl -fsSL "https://api.github.com/repos/focus-creative-games/luban/releases/latest" -o "$RELEASE_JSON"

ASSET_URL="$(python3 - "$RELEASE_JSON" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as file:
    release = json.load(file)

for asset in release.get("assets", []):
    name = asset.get("name", "")
    if name == "Luban.zip":
        print(asset["browser_download_url"])
        break
else:
    for asset in release.get("assets", []):
        name = asset.get("name", "")
        if name == "Luban.7z":
            print(asset["browser_download_url"])
            break
    else:
        print("No Luban.zip or Luban.7z asset found in latest release.", file=sys.stderr)
        sys.exit(1)
PY
)"

ARCHIVE="$TMP_DIR/${ASSET_URL##*/}"
echo "Downloading $ASSET_URL"
curl -fL "$ASSET_URL" -o "$ARCHIVE"

case "$ARCHIVE" in
  *.zip)
    unzip -q "$ARCHIVE" -d "$TOOL_DIR"
    ;;
  *.7z)
    if command -v 7z >/dev/null 2>&1; then
      7z x "$ARCHIVE" "-o$TOOL_DIR" -y >/dev/null
    elif command -v 7zz >/dev/null 2>&1; then
      7zz x "$ARCHIVE" "-o$TOOL_DIR" -y >/dev/null
    elif command -v bsdtar >/dev/null 2>&1; then
      bsdtar -xf "$ARCHIVE" -C "$TOOL_DIR"
    else
      echo "Downloaded Luban.7z, but no 7z, 7zz, or bsdtar extractor is available."
      echo "Install an extractor or download/extract the archive manually into $TOOL_DIR."
      exit 1
    fi
    ;;
  *)
    echo "Unsupported Luban archive: $ARCHIVE"
    exit 1
    ;;
esac

if [ ! -f "$TOOL_DIR/Luban.dll" ]; then
  python3 - "$TOOL_DIR" <<'PY'
import shutil
from pathlib import Path
import sys

tool_dir = Path(sys.argv[1])
for dll in tool_dir.rglob("Luban.dll"):
    source_dir = dll.parent
    if source_dir == tool_dir:
        sys.exit(0)
    for child in source_dir.iterdir():
        target = tool_dir / child.name
        if target.exists():
            continue
        shutil.move(str(child), str(target))
    print(f"Moved Luban tool files from {source_dir} to {tool_dir}")
    break
else:
    sys.exit(1)
PY
fi

echo "Installed Luban tool to $TOOL_DIR"
