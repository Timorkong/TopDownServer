#!/usr/bin/env python3
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile
import html


ROOT = Path(__file__).resolve().parent
DATAS = ROOT / "Datas"


def column_name(index: int) -> str:
    name = ""
    while index:
        index, remainder = divmod(index - 1, 26)
        name = chr(65 + remainder) + name
    return name


def cell_xml(row_index: int, column_index: int, value: object) -> str:
    if value is None or value == "":
        return ""

    ref = f"{column_name(column_index)}{row_index}"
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
            cell_xml(row_index, column_index, value)
            for column_index, value in enumerate(row, start=1)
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


def main() -> None:
    DATAS.mkdir(parents=True, exist_ok=True)

    save_workbook(
        DATAS / "skill.xlsx",
        [
            ["##var", "id", "name", "damage", "cooldown"],
            ["##type", "int", "string", "int", "float"],
            ["##group", "c", "c", "c", "c"],
            ["##", "Skill id", "Display name", "Base damage", "Cooldown seconds"],
            ["", 1001, "Slash", 120, 1.2],
            ["", 1002, "Whirlwind", 90, 2.5],
            ["", 1003, "Heavy Strike", 240, 4.0],
        ],
    )

    save_workbook(
        DATAS / "item.xlsx",
        [
            ["##var", "id", "name", "price", "icon"],
            ["##type", "int", "string", "int", "string"],
            ["##group", "c", "c", "c", "c"],
            ["##", "Item id", "Display name", "Shop price", "Icon path"],
            ["", 2001, "Small Potion", 50, "Icons/Items/potion_small"],
            ["", 2002, "Iron Sword", 350, "Icons/Items/iron_sword"],
            ["", 2003, "Leather Armor", 280, "Icons/Items/leather_armor"],
        ],
    )

    save_workbook(
        DATAS / "game_const.xlsx",
        [
            ["##var", "initial_gold", "max_level", "start_scene"],
            ["##type", "int", "int", "string"],
            ["##group", "c", "c", "c"],
            ["##", "Initial player gold", "Maximum player level", "First scene name"],
            ["", 100, 60, "Main"],
        ],
    )


if __name__ == "__main__":
    main()
