using Client.MirGraphics;
using Client.MirGraphics.Shanda;
using System.Text;
using System.Text.RegularExpressions;
using static Client.ResourcePaths;

namespace Client;

internal sealed record ResourceChoice(bool Enabled = false, string Original = "", string Version = "");

// 只在进入游戏前绑定一次，补丁无权指定本机路径或切换版本。
internal sealed record VersionProfile(string Game, string Original, string Patch,
    string Title, bool PreferOriginalMaps, Size CellSize)
{
    internal const string VersionFile = "版本.ini";
    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal string PatchId => Path.GetFileName(Patch) ?? "";

    private sealed class Options(string path, int defaultLine = 1)
    {
        private readonly Dictionary<string, (string Value, int Line)> entries = new();
        internal string Value(string key, string fallback = "") =>
            entries.TryGetValue(key, out var item) ? item.Value : fallback;

        internal InvalidDataException Error(string key, string cause, int? line = null) =>
            new($"配置报错｜{path}｜第 {line ?? (entries.TryGetValue(key, out var row) ? row.Line : defaultLine)} 行｜{cause}");

        internal void Read(string section, params string[] keys)
        {
            try
            {
                if (!File.Exists(path)) return;
                if (new FileInfo(path).Length > 65536) throw Error("", "设置文件超过 64 KB");
                int number = 0;
                foreach (string text in File.ReadLines(path, Utf8))
                {
                    number++;
                    string row = text.Trim();
                    if (row.Length == 0 || row[0] is ';' or '#' || row == $"[{section}]") continue;
                    int i = row.IndexOf('=');
                    if (i < 1) throw Error("", "需要填写“项目=值”", number);
                    string key = row[..i].Trim();
                    if (!keys.Contains(key)) throw Error(key, $"不支持设置“{key}”", number);
                    if (!entries.TryAdd(key, (row[(i + 1)..].Trim(), number)))
                        throw Error(key, $"重复设置“{key}”", number);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                throw Error("", $"无法读取，请检查权限和 UTF-8 编码。{e.Message}");
            }
        }
    }

    internal static bool ValidId(string id) => id is { Length: > 0 and <= 48 } &&
        char.IsAsciiLetterOrDigit(id[0]) && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_') &&
        ValidPart(id);

    private static string LocalPath(string game) => Resolve(game, LocalFile) ??
        throw new InvalidDataException($"配置报错｜{Path.Combine(game, LocalFile)}｜第 1 行｜请选择普通文件");

    internal static ResourceChoice ReadChoice(string game) => ReadChoice(new Options(LocalPath(game)));

    private static ResourceChoice ReadChoice(Options options)
    {
        options.Read("共用图库", "启用", "盛大目录", "版本");
        bool enabled = options.Value("启用", "否") switch
        {
            "是" => true, "否" => false,
            _ => throw options.Error("启用", "启用只允许是或否")
        };
        return new(enabled, options.Value("盛大目录"), options.Value("版本"));
    }

    internal static VersionProfile Load(string game, Action<string> report, RealmEntry realm = null)
    {
        try
        {
            if (!File.Exists(Path.Combine(game, LocalFile)) && realm is not { Version.Length: > 0 }) return null;
            var local = new Options(LocalPath(game));
            var choice = File.Exists(Path.Combine(game, LocalFile)) ? ReadChoice(local) : new ResourceChoice();
            if (realm is not { Version.Length: > 0 }) return Bind(game, choice, local);

            var realmFile = new Options(Path.Combine(game, RealmEntry.FileName), realm.Line);
            return Bind(game, new ResourceChoice(true, choice.Enabled ? choice.Original : "", realm.Version), realmFile);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            string message = e is InvalidDataException ? e.Message :
                $"配置报错｜{Path.Combine(game, LocalFile)}｜第 1 行｜{e.Message}";
            report(message + "，本次使用引擎自带图库。");
            return null;
        }
    }

    internal static void Save(string game, ResourceChoice choice)
    {
        string path = LocalPath(game);
        var options = new Options(path);
        if (choice.Original.Any(char.IsControl) || choice.Version.Any(char.IsControl))
            throw options.Error("", "设置内容不能换行");
        Bind(game, choice, options);
        string text = $"[共用图库]\r\n启用={(choice.Enabled ? "是" : "否")}\r\n盛大目录={choice.Original}\r\n版本={choice.Version}\r\n";
        Write(path, Utf8.GetBytes(text));
    }

    private static VersionProfile Bind(string game, ResourceChoice choice, Options local)
    {
        if (!choice.Enabled) return null;
        string original = null;
        string id = choice.Version;
        if (choice.Original.Length != 0)
        {
            original = LocalDirectory(choice.Original);
            if (original == null || Inside(game, original) || Inside(original, Path.TrimEndingDirectorySeparator(game)))
                throw local.Error("盛大目录", "盛大目录必须是独立的本机目录，不能与本客户端重叠或经由链接");
            string data = Resolve(original, "Data");
            if (!Directory.Exists(data) || !Directory.EnumerateFiles(data).Any(file =>
                ShandaLibrary.Accepts(file) && Resolve(data, Path.GetFileName(file)) != null &&
                File.Exists(Resolve(data, Path.ChangeExtension(Path.GetFileName(file),
                    file.EndsWith(".wzl", IgnoreCase) ? ".wzx" : ".wix")))))
                throw local.Error("盛大目录", "Data 中没有配对的 WZL/WZX 或 WIL/WIX 图库");
        }
        else if (id.Length == 0)
        {
            throw local.Error("版本", "只用导出的图片时，请选择已转换的版本补丁。");
        }
        if (id.Length == 0) return new(game, original, null, "不选补丁", false, new(48, 32));
        if (!ValidId(id)) throw local.Error("版本", "版本文件夹名称无效");
        string patch = Resolve(game, Path.Combine(Patches, id));
        string folder = Resolve(patch, "Data");
        if (!Directory.Exists(folder) || !Files(folder).Any(AllowedPatch))
            throw local.Error("版本", $"版本 {id} 的 Data 文件夹没有可用的 .Lib 图库");

        return ReadVersion(game, original, patch, id, local);
    }

    internal static string Description(string game, string id)
    {
        var local = new Options(LocalPath(game));
        string patch = ValidId(id) ? Resolve(game, Path.Combine(Patches, id)) : null;
        if (!Directory.Exists(patch)) throw local.Error("版本", "找不到所选版本，请重新选择");
        var profile = ReadVersion(game, null, patch, id, local);
        return $"{profile.Title}　格子 {profile.CellSize.Width}×{profile.CellSize.Height}。保存后下次进入游戏生效。";
    }

    private static VersionProfile ReadVersion(string game, string original, string patch, string id, Options local)
    {
        string path = Resolve(patch, VersionFile) ?? throw local.Error("版本", $"{id} 的版本设置不能使用链接");
        var version = new Options(path);
        version.Read("版本", "名称", "地图", "格子");
        bool maps = version.Value("地图", "引擎") switch
        {
            "引擎" => false, "盛大" => true,
            _ => throw version.Error("地图", "地图只允许引擎或盛大")
        };
        Size cell = version.Value("格子", "48x32") switch
        {
            "48x32" => new(48, 32), "60x40" => new(60, 40),
            _ => throw version.Error("格子", "格子只允许 48x32 或 60x40")
        };
        return new(game, original, patch, version.Value("名称", id), maps, cell);
    }

    internal static IEnumerable<string> Versions(string game)
    {
        string root = Resolve(game, Patches);
        if (!Directory.Exists(root)) yield break;
        foreach (string path in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            string id = Path.GetFileName(path);
            if (ValidId(id) && Resolve(root, id) != null) yield return id;
        }
    }

    private string DataKey(string file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(file, Game));
        return Inside(Path.Combine(Game, "Data"), path) ? Path.GetRelativePath(Game, path) : null;
    }

    internal string PatchDirectory(string directory) => Resolve(Patch, DataKey(directory));

    // 首次进图和切换地图都使用 .\Map\ 下的逻辑文件名。只替换读取位置，保留场景名。
    internal string ExternalMap(string file)
    {
        if (!PreferOriginalMaps || string.IsNullOrEmpty(file) ||
            !file.StartsWith(Settings.MapPath, IgnoreCase) || !file.EndsWith(".map", IgnoreCase))
            return null;

        string relative = Path.Combine("Map", file[Settings.MapPath.Length..]);
        string patch = Resolve(Patch, relative);
        if (File.Exists(patch)) return patch;
        string original = Resolve(Original, relative);
        return File.Exists(original) ? original : null;
    }

    private static bool AllowedPatch(string file) => file.EndsWith(".Lib", IgnoreCase) &&
        ShandaLibrary.Accepts(Path.ChangeExtension(file, ".wzl"));

    internal ResourceRoute Route(string file, Action<string> log)
    {
        string key = DataKey(file);
        if (key == null || !AllowedPatch(key)) return null;
        string enginePatch = Resolve(Patch, key);
        // 只有本身就采用盛大编号的地图槽位在这里绑定。界面及未核对图号的库只看引擎名。
        if (!string.Equals(Path.GetDirectoryName(key), @"Data\Map\ShandaMir2", IgnoreCase))
            return enginePatch == null ? null : new ResourceRoute(enginePatch);
        string name = Path.GetFileNameWithoutExtension(key);
        if (!Regex.IsMatch(name, @"^(?:(?:SmTiles|Tiles|Objects)[0-9]*|AniTiles1)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return new(enginePatch);
        return OriginalRoute(name, log, enginePatch);
    }

    internal ResourceRoute OriginalRoute(string name, Action<string> log, string enginePatch = null)
    {
        if (!ValidPart(name) || name.Contains('.') || !AllowedPatch(name + ".Lib")) return null;
        string stem = Path.Combine("Data", name);
        if (Original == null) return new(enginePatch, Resolve(Patch, stem + ".Lib"));
        string original = null;
        foreach (string ext in new[] { ".wzl", ".wil" })
        {
            string image = Resolve(Original, stem + ext);
            string index = Resolve(Original, stem + (ext == ".wzl" ? ".wzx" : ".wix"));
            if (File.Exists(image) != File.Exists(index))
                log($"图库与索引未配对｜{image}｜{index}");
            if (!File.Exists(image) || !File.Exists(index)) continue;
            if (original == null) original = image;
            else log($"两种图库同时存在，优先使用 {original}，跳过 {image}");
        }
        if (original == null && !Directory.Exists(Resolve(Original, "Data")))
            log($"图库目录不可用｜{Original}｜无法读取 Data，缺少的分卷回退到引擎图库。");
        return new(enginePatch, Resolve(Patch, stem + ".Lib"), original);
    }
}