#!/usr/bin/env python3
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile
import html
import re
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parent
DATAS = ROOT / "Datas"
TABLES = DATAS / "__tables__.xlsx"

NAMESPACE = {"x": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}
TABLE_HEADER = [
    "##var",
    "full_name",
    "value_type",
    "read_schema_from_file",
    "input",
    "index",
    "mode",
    "group",
    "comment",
    "tags",
    "patch_input",
    "output",
]


def column_name(index: int) -> str:
    name = ""
    while index:
        index, remainder = divmod(index - 1, 26)
        name = chr(65 + remainder) + name
    return name


def column_index(cell_ref: str) -> int:
    letters = re.match(r"[A-Z]+", cell_ref)
    if letters is None:
        return 1

    index = 0
    for char in letters.group(0):
        index = index * 26 + ord(char) - ord("A") + 1
    return index


def pascal_case(name: str) -> str:
    parts = re.split(r"[^0-9A-Za-z]+", name)
    result = "".join(part[:1].upper() + part[1:] for part in parts if part)
    if not result:
        raise ValueError(f"Cannot infer config type name from file name: {name}")
    if result[0].isdigit():
        result = f"Cfg{result}"
    return result


def cell_xml(row_index: int, column_index_value: int, value: object) -> str:
    if value is None or value == "":
        return ""

    ref = f"{column_name(column_index_value)}{row_index}"
    if isinstance(value, bool):
        return f'<c r="{ref}" t="b"><v>{1 if value else 0}</v></c>'
    if isinstance(value, (int, float)):
        return f'<c r="{ref}"><v>{value}</v></c>'

    text = html.escape(str(value), quote=False)
    return f'<c r="{ref}" t="inlineStr"><is><t>{text}</t></is></c>'


def save_workbook(path: Path, rows: list[list[object]]) -> None:
    sheet_name = html.escape(path.stem[:31], quote=True)
    sheet_rows = []
    for row_index, row in enumerate(rows, start=1):
        cells = "".join(
            cell_xml(row_index, column_index_value, value)
            for column_index_value, value in enumerate(row, start=1)
        )
        sheet_rows.append(f'<row r="{row_index}">{cells}</row>')

    worksheet = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" '
        'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
        f"<sheetData>{''.join(sheet_rows)}</sheetData>"
        "</worksheet>"
    )

    workbook = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" '
        'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
        f'<sheets><sheet name="{sheet_name}" sheetId="1" r:id="rId1"/></sheets>'
        "</workbook>"
    )

    with ZipFile(path, "w", ZIP_DEFLATED) as archive:
        archive.writestr(
            "[Content_Types].xml",
            '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
            '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
            '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
            '<Default Extension="xml" ContentType="application/xml"/>'
            '<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>'
            '<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>'
            "</Types>",
        )
        archive.writestr(
            "_rels/.rels",
            '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
            '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
            '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>'
            "</Relationships>",
        )
        archive.writestr(
            "xl/_rels/workbook.xml.rels",
            '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
            '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
            '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>'
            "</Relationships>",
        )
        archive.writestr("xl/workbook.xml", workbook)
        archive.writestr("xl/worksheets/sheet1.xml", worksheet)


def read_shared_strings(archive: ZipFile) -> list[str]:
    try:
        xml = archive.read("xl/sharedStrings.xml")
    except KeyError:
        return []

    root = ET.fromstring(xml)
    strings = []
    for item in root.findall("x:si", NAMESPACE):
        parts = [text.text or "" for text in item.findall(".//x:t", NAMESPACE)]
        strings.append("".join(parts))
    return strings


def read_xlsx_rows(path: Path) -> list[list[str]]:
    with ZipFile(path) as archive:
        shared_strings = read_shared_strings(archive)
        worksheet = archive.read("xl/worksheets/sheet1.xml")

    root = ET.fromstring(worksheet)
    rows = []
    for row in root.findall(".//x:row", NAMESPACE):
        values = []
        for cell in row.findall("x:c", NAMESPACE):
            ref = cell.attrib.get("r", "")
            while len(values) < column_index(ref) - 1:
                values.append("")

            cell_type = cell.attrib.get("t")
            inline = cell.find("x:is/x:t", NAMESPACE)
            raw = cell.find("x:v", NAMESPACE)
            value = inline.text if inline is not None else raw.text if raw is not None else ""

            if cell_type == "s" and value != "":
                value = shared_strings[int(value)]

            values.append(value or "")
        rows.append(values)
    return rows


def find_marker_row(rows: list[list[str]], marker: str) -> list[str] | None:
    for row in rows:
        if row and row[0] == marker:
            return row
    return None


def discover_table_row(path: Path) -> list[object]:
    rows = read_xlsx_rows(path)
    var_row = find_marker_row(rows, "##var")
    type_row = find_marker_row(rows, "##type")
    if var_row is None:
        raise ValueError(f"{path.relative_to(DATAS)} missing ##var row")
    if type_row is None:
        raise ValueError(f"{path.relative_to(DATAS)} missing ##type row")

    fields = [value for value in var_row[1:] if value]
    if not fields:
        raise ValueError(f"{path.relative_to(DATAS)} has no fields in ##var row")

    bean_name = pascal_case(path.stem)
    table_name = f"Tb{bean_name}"
    index = "id" if "id" in fields else ""
    mode = "map" if index else "singleton"
    input_path = path.relative_to(DATAS).as_posix()

    return [
        table_name,
        table_name,
        bean_name,
        1,
        input_path,
        index,
        mode,
        "c",
        f"{bean_name} config table",
        "",
        "",
        "",
    ]


def data_excels() -> list[Path]:
    return sorted(
        path
        for path in DATAS.rglob("*.xlsx")
        if not path.name.startswith("__") and not path.name.startswith("~$")
    )


def main() -> None:
    DATAS.mkdir(parents=True, exist_ok=True)
    rows = [TABLE_HEADER]
    seen_table_names = set()

    for path in data_excels():
        row = discover_table_row(path)
        table_name = str(row[0])
        if table_name in seen_table_names:
            raise SystemExit(f"Duplicate inferred table name: {table_name}")
        seen_table_names.add(table_name)
        rows.append(row)

    if len(rows) == 1:
        raise SystemExit("No data Excel files found under Luban/Datas")

    save_workbook(TABLES, rows)
    print(f"Generated {TABLES.relative_to(ROOT)} with {len(rows) - 1} tables.")


if __name__ == "__main__":
    main()
