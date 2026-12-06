using Luban.SimpleJSON;

namespace TopDown.Server;

/// <summary>加载 Luban 生成的配置表（服务端逻辑/校验用）。</summary>
public sealed class ConfigService
{
    public cfg.Tables Tables { get; private set; }

    public bool Load(string directory)
    {
        try
        {
            string full = Path.GetFullPath(directory);
            if (!Directory.Exists(full))
            {
                Console.WriteLine("[Config] directory not found: " + full);
                return false;
            }

            Tables = new cfg.Tables(name => JSON.Parse(File.ReadAllText(Path.Combine(full, name + ".json"))));
            Console.WriteLine("[Config] loaded hero=" + Tables.TbHero.DataList.Count +
                              " item=" + Tables.TbItem.DataList.Count +
                              " gameconst=" + (Tables.TbGameConst.Data != null ? 1 : 0));
            return true;
        }
        catch (Exception exception)
        {
            Console.WriteLine("[Config] load failed: " + exception);
            Tables = null;
            return false;
        }
    }

    public cfg.Hero GetHero(int id)
    {
        return Tables?.TbHero.GetOrDefault(id);
    }

    public cfg.Item GetItem(int id)
    {
        return Tables?.TbItem.GetOrDefault(id);
    }

    public cfg.GameConst GetGameConst()
    {
        return Tables?.TbGameConst.Data;
    }
}
