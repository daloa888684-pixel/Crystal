using Client.MirObjects;

namespace Client.MirGraphics;

// 跟本次启用的版本一起创建和释放。只在第一次需要时打开原版分卷。
internal sealed partial class ShandaResources : IDisposable
{
    private readonly VersionProfile profile;
    private readonly Action<string> log;
    private readonly Dictionary<string, MLibrary> libraries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, ShandaActor> monsters = new(), npcs = new();
    private readonly Dictionary<string, ShandaMonsterLayout> layouts = new(StringComparer.OrdinalIgnoreCase);
    private ShandaMonsterLayout defaultLayout = ShandaMonsterLayout.Common360;

    internal ShandaResources(VersionProfile profile, IEnumerable<string> args, Action<string> log)
    {
        this.profile = profile;
        this.log = log;
        const string option = "-monlayout=";
        foreach (string arg in args)
        {
            if (!arg.StartsWith(option, StringComparison.OrdinalIgnoreCase)) continue;
            string[] parts = arg[option.Length..].Split(':');
            if (parts[^1] is not ("280" or "360") || parts.Length > 2 ||
                parts.Length == 2 && (!parts[0].StartsWith("Mon", StringComparison.OrdinalIgnoreCase) ||
                  parts[0].Length < 4 || parts[0][3] == '0' || !parts[0][3..].All(char.IsAsciiDigit)))
            {
                log($"启动参数报错｜{arg}｜怪物排法请写 -monlayout=280 或 -monlayout=Mon1:360。");
                continue;
            }

            var layout = parts[^1] == "280" ? ShandaMonsterLayout.Short280 : ShandaMonsterLayout.Common360;
            if (parts.Length == 1) defaultLayout = layout;
            else layouts[parts[0]] = layout;
        }
    }

    internal MLibrary Library(string name)
    {
        if (!libraries.TryGetValue(name, out var library))
        {
            var route = profile.OriginalRoute(name, log);
            if (route == null) return null;
            // 合图库仅使用相同编号的补丁和原版，不混入引擎单只怪物的动作。
            library = new MLibrary(null, route, log);
            if (!library.HasOriginal)
            {
                library.Dispose();
                library = null;
            }
            // 记住整卷不可用的结果。换版本后重新探测，避免每帧都访问失联的目录。
            libraries[name] = library;
        }
        return library;
    }

    internal ShandaActor Monster(int image)
    {
        if (!ShandaLooks.IsOriginal(image)) return null;
        if (monsters.TryGetValue(image, out var sprite)) return sprite;
        string name = ShandaLooks.MonsterLibrary(image);
        var layout = layouts.GetValueOrDefault(name, defaultLayout);
        if (!ShandaMonsterFrames.TryCreate(image, layout, out var table)) return null;
        var library = Library(name);
        return monsters[image] = library == null ? null : new ShandaActor(library, table.Frames,
            layout == ShandaMonsterLayout.Short280 ? 280 : 360);
    }

    internal ShandaActor Npc(int image)
    {
        if (!ShandaLooks.IsOriginal(image)) return null;
        if (npcs.TryGetValue(image, out var sprite)) return sprite;
        // 暂按每个 NPC 60 张，未核实的动作不借用下一位的图。
        const int count = 60;
        int start = ShandaLooks.ScriptNumber(image) * count;
        var frames = new FrameSet { [MirAction.Standing] = new Frame(start, 4, 0, 450) };
        var library = Library("Npc");
        return npcs[image] = library == null ? null : new ShandaActor(library, frames, count);
    }

    public void Dispose()
    {
        foreach (var library in libraries.Values) library?.Dispose();
        libraries.Clear();
        npcs.Clear();
        monsters.Clear();
        players.Clear();
    }
}
