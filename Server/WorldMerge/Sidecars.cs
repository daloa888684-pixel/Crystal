using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.WorldMerge;

internal static class Sidecars
{
    private static readonly string[] DirectRoleFiles = { "Server.MirExtra.json", "Server.MirMapVisits.json", "Server.MirDungeon.json", ChatBanStore.FileName };
    private const string ItemDetailsFile = "Server.MirItemDetails.json";
    private static readonly string[] DirectItemFiles = { ItemDetailsFile, "Server.MirItemTooltip.json" };
    private static readonly string[] WrappedRoleFiles = { "Server.MirScriptVars.json", "Server.MirPlayerAttr.json", "Server.MirGomRates.json" };
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly Encoding Text = new UTF8Encoding(false, true);
    internal const string NameClaims = "Server.MirMergeNames.json";
    private static readonly string RecycleProfiles = Path.Combine("Envir", "RecyclePlayers");

    internal static bool IsRecycleProfile(string path) =>
        Paths.Equals(Path.GetDirectoryName(path), RecycleProfiles) &&
        Paths.Equals(Path.GetExtension(path), ".ini") &&
        int.TryParse(Path.GetFileNameWithoutExtension(path), NumberStyles.None, CultureInfo.InvariantCulture, out int id) &&
        id > 0;

    internal static bool IsManaged(string path) => Paths.Equals(path, NameClaims) || IsRecycleProfile(path) ||
        DirectRoleFiles.Concat(DirectItemFiles).Concat(WrappedRoleFiles).Contains(path, Paths) ||
        path.StartsWith(Path.Combine("Envir", "NameLists") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".script-war.json", StringComparison.OrdinalIgnoreCase);

    internal static void Apply(string rootA, string rootB, string output, ZoneData main, ZoneData secondary, ZoneMerge merge)
    {
        var rolesA = NumberKeys(merge.Main.Roles);
        var rolesB = NumberKeys(merge.Secondary.Roles);
        var itemsA = NumberKeys(merge.Main.Items);
        var itemsB = NumberKeys(merge.Secondary.Items);
        foreach (string file in DirectRoleFiles.Concat(DirectItemFiles))
        {
            if (!File.Exists(Path.Combine(rootA, file)) && !File.Exists(Path.Combine(rootB, file))) continue;
            bool itemFile = DirectItemFiles.Contains(file);
            var combined = new JsonObject();
            AddEntries(combined, Read(rootA, file), itemFile ? itemsA : rolesA, merge.Report, file, "主区",
                file == ItemDetailsFile ? merge.Main : null);
            AddEntries(combined, Read(rootB, file), itemFile ? itemsB : rolesB, merge.Report, file, "副区",
                file == ItemDetailsFile ? merge.Secondary : null);
            Write(output, file, combined);
        }
        foreach (string file in WrappedRoleFiles)
        {
            if (!File.Exists(Path.Combine(rootA, file)) && !File.Exists(Path.Combine(rootB, file))) continue;
            JsonObject a = Read(rootA, file), b = Read(rootB, file);
            var combined = new JsonObject();
            AddEntries(combined, a["Players"] as JsonObject ?? new(), rolesA, merge.Report, file, "主区");
            AddEntries(combined, b["Players"] as JsonObject ?? new(), rolesB, merge.Report, file, "副区");
            a.Remove("Players");
            b.Remove("Players");
            MergeObjects(a, b, merge.Report, file);
            a["Players"] = combined;
            Write(output, file, a);
        }

        MergeRecycleProfiles(rootA, rootB, output, merge);
        MergeLists(rootA, rootB, output, merge);
        foreach (string file in ZoneData.Files(rootA, "Conquests", "*.script-war.json"))
        {
            var state = Read(rootA, file);
            if (state["OwnerId"] is JsonValue owner)
                state["OwnerId"] = ZoneMap.Ref(merge.Main.Guilds, owner.GetValue<int>(), "攻城脚本所有者");
            if (state["Applicants"] is JsonArray applicants)
                for (int i = 0; i < applicants.Count; i++)
                    applicants[i] = ZoneMap.Ref(merge.Main.Guilds, applicants[i]!.GetValue<int>(), "攻城申请行会");
            Write(output, file, state);
        }
        foreach (string file in ZoneData.Files(rootB, "Conquests", "*.script-war.json"))
            merge.Report.Decisions.Add($"{file} 副区攻城排期和申请归档。");

        var claims = new MergeNamesDocument();
        ImportNames(rootA, merge.Main, claims);
        ImportNames(rootB, merge.Secondary, claims);
        foreach (MergeName name in merge.Report.Names)
        {
            if (name.Kind == "角色")
            {
                int id = secondary.Roles.Single(role => Paths.Equals(role.Name, name.After)).Index;
                claims.Roles[id] = new MergeNameClaim { Original = name.Before };
            }
            else if (name.Kind == "行会")
            {
                int id = secondary.Guilds.Single(guild => Paths.Equals(guild.Name, name.After)).GuildIndex;
                claims.Guilds[id] = new MergeNameClaim { Original = name.Before };
            }
        }
        if (output != null) File.WriteAllText(Path.Combine(output, NameClaims), JsonSerializer.Serialize(claims, ZoneMergeTool.Json));
    }

    private static void MergeRecycleProfiles(string main, string secondary, string output, ZoneMerge merge)
    {
        var written = new HashSet<int>();
        int mainCount = AddProfiles(main, merge.Main, "主区");
        int secondaryCount = AddProfiles(secondary, merge.Secondary, "副区");
        if (mainCount + secondaryCount != 0)
            merge.Report.Counts.Add(new MergeCount("角色回收设置", mainCount, secondaryCount, written.Count));

        int AddProfiles(string source, ZoneMap zone, string side)
        {
            int count = 0;
            foreach (string relative in ZoneData.Files(source, RecycleProfiles, "*.ini").Where(IsRecycleProfile))
            {
                int previousId = int.Parse(Path.GetFileNameWithoutExtension(relative), CultureInfo.InvariantCulture);
                if (!zone.Roles.TryGetValue(previousId, out int id))
                {
                    merge.Report.Decisions.Add($"{side} {relative} 找不到角色 {previousId}，原设置保存在完整备份。");
                    continue;
                }

                if (!written.Add(id)) throw new InvalidDataException($"同一合区角色存在多份回收设置：{side} {relative}。");
                count++;
                if (output == null) continue;
                string target = Path.Combine(output, RecycleProfiles, id.ToString(CultureInfo.InvariantCulture) + ".ini");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(Path.Combine(source, relative), target, overwrite: false);
                File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
            }

            return count;
        }
    }

    private static void ImportNames(string root, ZoneMap map, MergeNamesDocument output)
    {
        string path = Path.Combine(root, NameClaims);
        if (!File.Exists(path)) return;
        var previous = JsonSerializer.Deserialize<MergeNamesDocument>(File.ReadAllText(path, Text)) ??
            throw new InvalidDataException("旧合区改名记录无效。");
        foreach (var (id, claim) in previous.Roles)
            if (map.Roles.TryGetValue(id, out int number)) output.Roles.Add(number, claim);
        foreach (var (id, claim) in previous.Guilds)
            if (map.Guilds.TryGetValue(id, out int number)) output.Guilds.Add(number, claim);
    }

    private static Dictionary<string, string> NumberKeys<T>(Dictionary<T, T> source) where T : IFormattable =>
        source.ToDictionary(pair => pair.Key.ToString(null, CultureInfo.InvariantCulture),
            pair => pair.Value.ToString(null, CultureInfo.InvariantCulture), StringComparer.Ordinal);

    private static JsonObject Read(string root, string file)
    {
        string path = Path.Combine(root, file);
        if (!File.Exists(path)) return new JsonObject();
        return JsonNode.Parse(File.ReadAllText(path, Text)) as JsonObject ??
            throw new InvalidDataException($"存档结构无效 {file}。");
    }

    private static void Write(string output, string file, JsonObject data)
    {
        if (output == null) return;
        string path = Path.Combine(output, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, data.ToJsonString(ZoneMergeTool.Json), Text);
    }

    private static void AddEntries(JsonObject result, JsonObject source, Dictionary<string, string> ids,
        MergeReport report, string file, string side, ZoneMap boundOwners = null)
    {
        foreach (var (key, value) in source)
        {
            if (ids.TryGetValue(key, out string next))
            {
                JsonNode clone = value?.DeepClone();
                if (boundOwners != null)
                {
                    if (clone is not JsonObject details)
                        throw new InvalidDataException($"{side} {file} 的物品 {key} 资料结构无效。");
                    const string field = nameof(ItemInstanceStore.Details.BoundCharacter);
                    if (details.TryGetPropertyValue(field, out JsonNode binding))
                    {
                        if (binding is not JsonValue number || !number.TryGetValue(out int owner) || owner < -1 || owner == 0)
                            throw new InvalidDataException($"{side} {file} 的物品 {key} 绑定角色编号无效。");
                        if (owner > 0)
                            details[field] = ZoneMap.Ref(boundOwners.Roles, owner, $"{side} {file} 的物品 {key} 绑定角色");
                    }
                    const string accountField = nameof(ItemInstanceStore.Details.BoundAccount);
                    if (details.TryGetPropertyValue(accountField, out JsonNode bindingAccount) && bindingAccount != null)
                    {
                        if (bindingAccount is not JsonValue number || !number.TryGetValue(out int owner) || owner < 1)
                            throw new InvalidDataException($"{side} {file} 的物品 {key} 绑定账号编号无效。");
                        details[accountField] = ZoneMap.Ref(boundOwners.Accounts, owner, $"{side} {file} 的物品 {key} 绑定账号");
                    }
                }
                result.Add(next, clone);
                continue;
            }
            report.Decisions.Add($"{side} {file} 中找不到编号 {key} 的归属，原始记录保存在完整备份。");
        }
    }

    private static void MergeObjects(JsonObject main, JsonObject secondary, MergeReport report, string location)
    {
        foreach (var (key, value) in secondary)
        {
            if (!main.TryGetPropertyValue(key, out var current))
            {
                string equivalent = main.Select(pair => pair.Key).FirstOrDefault(existing => Paths.Equals(existing, key));
                if (equivalent == null)
                {
                    main.Add(key, value?.DeepClone());
                    continue;
                }
                current = main[equivalent];
            }
            if (current is JsonObject a && value is JsonObject b)
                MergeObjects(a, b, report, $"{location}/{key}");
            else if (!JsonNode.DeepEquals(current, value))
                report.Decisions.Add($"{location}/{key} 使用主区值 {current?.ToJsonString()}。副区值 {value?.ToJsonString()}。");
        }
    }

    private static void MergeLists(string rootA, string rootB, string output, ZoneMerge merge)
    {
        var files = new Dictionary<string, string>(Paths);
        foreach (string root in new[] { rootA, rootB })
            foreach (var (relative, kind) in DeclaredLists(root)) files[relative] = kind;
        foreach (var (file, type) in files.OrderBy(pair => pair.Key, Paths))
        {
            var lines = new HashSet<string>(Paths);
            var combined = new List<string>();
            foreach (var (root, zone) in new[] { (rootA, merge.Main), (rootB, merge.Secondary) })
            {
                string path = Path.Combine(root, file);
                if (!File.Exists(path)) continue;
                foreach (string line in ReadLines(path))
                {
                    var names = type switch { "账号" => zone.AccountNames, "行会" => zone.GuildNames, "角色" => zone.RoleNames, _ => null };
                    string trimmed = line.Trim();
                    string changed = names != null && names.TryGetValue(trimmed, out string name) && name != trimmed
                        ? line.Replace(trimmed, name, StringComparison.Ordinal) : line;
                    if (lines.Add(changed)) combined.Add(changed);
                }
            }
            if (output == null) continue;
            string target = Path.Combine(output, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllLines(target, combined, Text);
        }
        if (files.Count > 0) merge.Report.Decisions.Add($"文本名单共处理 {files.Count} 个文件，重复行合并。");
    }

    internal static Dictionary<string, string> DeclaredLists(string root)
    {
        var files = new Dictionary<string, string>(Paths);
        string listRoot = Path.Combine(root, "Envir", "NameLists");
        if (Directory.Exists(listRoot))
            foreach (string full in Directory.GetFiles(listRoot, "*.txt", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, full);
                files.TryAdd(relative, ListKind(relative));
            }
        foreach (var (path, value) in Read(root, "合区名单类型.json"))
        {
            if (Path.IsPathRooted(path) || path.Contains(':') || path.Split('/', '\\').Contains("..") ||
                !path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"名单路径必须是区目录内的相对文本路径 {path}。");
            string kind = value?.GetValue<string>();
            if (kind is not ("角色" or "账号" or "行会" or "原文")) throw new InvalidDataException($"未知名单类型 {kind}。");
            files[path.Replace('/', Path.DirectorySeparatorChar)] = kind;
        }
        return files;
    }

    internal static string[] ReadLines(string path)
    {
        try { return File.ReadAllLines(path, Text); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return File.ReadAllLines(path, Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));
        }
    }

    private static string ListKind(string path)
    {
        string name = Path.GetFileName(path);
        if (Regex.IsMatch(name, "账号|帐号|account", RegexOptions.IgnoreCase)) return "账号";
        if (Regex.IsMatch(name, "行会|公会|guild", RegexOptions.IgnoreCase)) return "行会";
        return "角色";
    }
}
