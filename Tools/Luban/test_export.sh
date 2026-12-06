#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
LUBAN_DIR="$ROOT_DIR/Luban"
CLIENT_ROOT="$ROOT_DIR/Client"
CODE_DIR="$CLIENT_ROOT/Assets/Scripts/Generated/Config"
DATA_DIR="$CLIENT_ROOT/Assets/Data/Table"
LUBAN_DLL="$LUBAN_DIR/Tools/Luban/Luban.dll"

python3 "$LUBAN_DIR/create_sample_excels.py"
python3 "$LUBAN_DIR/generate_tables.py"

python3 - "$LUBAN_DIR/Datas" <<'PY'
import sys
from pathlib import Path
from zipfile import ZipFile
import xml.etree.ElementTree as ET

datas = Path(sys.argv[1])
required_files = [
    "__tables__.xlsx",
    "skill.xlsx",
    "item.xlsx",
    "game_const.xlsx",
]

missing = [name for name in required_files if not (datas / name).is_file()]
if missing:
    raise SystemExit(f"Missing Excel files: {', '.join(missing)}")

namespace = {"x": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}

def read_sheet(path: Path) -> list[list[str]]:
    with ZipFile(path) as archive:
        xml = archive.read("xl/worksheets/sheet1.xml")
    root = ET.fromstring(xml)
    rows = []
    for row in root.findall(".//x:row", namespace):
        values = []
        for cell in row.findall("x:c", namespace):
            inline = cell.find("x:is/x:t", namespace)
            value = cell.find("x:v", namespace)
            values.append(inline.text if inline is not None else value.text if value is not None else "")
        rows.append(values)
    return rows

tables = read_sheet(datas / "__tables__.xlsx")

expected_tables = {"TbSkill", "TbItem", "TbGameConst"}
actual_tables = {row[0] for row in tables[1:] if row}
if not expected_tables.issubset(actual_tables):
    raise SystemExit(f"Table declarations mismatch: {sorted(actual_tables)}")

print("Excel structure test passed.")
PY

if [ ! -f "$LUBAN_DLL" ]; then
  echo "Luban.dll not found: $LUBAN_DLL"
  echo "Run sh Luban/install_luban_tool.sh first, then rerun this test."
  exit 1
fi

sh "$LUBAN_DIR/gen_client.sh"

python3 - "$CODE_DIR" "$DATA_DIR" <<'PY'
import json
import sys
from pathlib import Path

code_dir = Path(sys.argv[1])
data_dir = Path(sys.argv[2])

if not code_dir.is_dir():
    raise SystemExit(f"Generated code directory not found: {code_dir}")
if not data_dir.is_dir():
    raise SystemExit(f"Generated data directory not found: {data_dir}")

code_text = "\n".join(path.read_text(encoding="utf-8", errors="ignore") for path in code_dir.rglob("*.cs"))
for token in ["class Skill", "class Item", "class GameConst", "class Tables"]:
    if token not in code_text:
        raise SystemExit(f"Generated code missing token: {token}")

data_text = "\n".join(path.read_text(encoding="utf-8", errors="ignore") for path in data_dir.rglob("*.json"))
for token in ["Slash", "Small Potion", "Main"]:
    if token not in data_text:
        raise SystemExit(f"Generated JSON missing token: {token}")

for path in data_dir.rglob("*.json"):
    json.loads(path.read_text(encoding="utf-8"))

print("Luban export test passed.")
PY
