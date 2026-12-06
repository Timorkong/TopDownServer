# Luban Config Project

This directory owns the source config data for Luban. It lives in the server
repository and exports to both server and client.

## Directory Layout

- `luban.conf`: Luban project configuration.
- `Datas/`: Excel source files and table declarations.
- `Tools/Luban/`: Luban tool files, including `Luban.dll`.
- `install_luban_tool.sh`: downloads the official Luban release tool into `Tools/Luban/`.
- `generate_tables.py`: scans data Excel files and generates `Datas/__tables__.xlsx`.
- `gen_client.sh`: macOS/Linux generation script.
- `gen_client.bat`: Windows generation script.

Generated files are written into the Unity project:

- Server C#: `Server/Generated/Config`
- Server JSON: `Server/Config/Json`
- Client C#: `Client/Packages/com.topdown.data/Runtime/Generated`
- Client JSON: `Client/Assets/Data/Table`

The Unity runtime required by generated C# code lives in:

- `Assets/Plugins/Luban/Runtime`

## Setup

1. Install .NET SDK 8.0 or newer.
2. Download the Luban tool:

   ```bash
   sh install_luban_tool.sh
   ```

   Or manually copy the official Luban tool files into `Tools/Luban/`.

3. Confirm this file exists:

   ```text
   Tools/Luban/Luban.dll
   ```

4. Create your data Excel files under `Datas/`.
5. Run:

   ```bash
   sh Luban/gen_client.sh
   ```

## Data Excel Convention

`gen_client.sh` and `gen_client.bat` automatically run `generate_tables.py`
before Luban. You only need to add a data workbook such as `Datas/skill.xlsx`.

The generated table declaration uses these rules:

- `skill.xlsx` -> bean `Skill`, table `TbSkill`.
- `game_const.xlsx` -> bean `GameConst`, table `TbGameConst`.
- If the `##var` row contains `id`, the table is generated as `mode=map` and
  `index=id`.
- If there is no `id` field, the table is generated as `mode=singleton`.
- `read_schema_from_file` is always `1`, so each data workbook defines both
  the record structure and the data.

| ##var | id | name | damage | cooldown |
| --- | --- | --- | --- | --- |
| ##type | int | string | int | float |
| ##group | c | c | c | c |
| ## | Skill id | Display name | Base damage | Cooldown seconds |
| | 1001 | Slash | 120 | 1.2 |

`Datas/__tables__.xlsx` is generated automatically and should not be edited by
hand. `Datas/__beans__.xlsx` is not required by this setup.

After generation, runtime code can load `cfg.Tables` from the generated JSON
files inside `Client/Assets/Data/Table`.

Run the export test with:

```bash
sh Luban/test_export.sh
```
