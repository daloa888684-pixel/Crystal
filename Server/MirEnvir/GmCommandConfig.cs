using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir
{
    internal static partial class GmCommandConfig
    {
        private sealed record Command(string Key, string[] Defaults, int Level, bool PreserveLegacyAccess = false);
        private sealed record Binding(string Name, int Level, Command Command);
        private sealed record Snapshot(
            Dictionary<string, Binding> Active,
            Dictionary<string, Binding> ByKey,
            Dictionary<string, int> AccountLevels,
            Dictionary<string, PlayerCommandSetting> PlayerCommands,
            Dictionary<string, PlayerCommandSetting> PlayerAliases);

        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly Command[] Commands =
        {
            new("LOGIN", new[] { "LOGIN" }, 0),
            new("ANNOUNCE", new[] { "!" }, 1),
            new("VIEWWHISPER", new[] { "VIEWWHISPER" }, 10),
            new("RELOADCOMMANDS", new[] { "RELOADCOMMANDS" }, 10),
            new("KILL", new[] { "KILL" }, 1),
            new("CHANGEGENDER", new[] { "CHANGEGENDER" }, 1, true),
            new("LEVEL", new[] { "LEVEL" }, 1, true),
            new("LEVELHERO", new[] { "LEVELHERO" }, 1, true),
            new("MAKE", new[] { "MAKE" }, 1, true),
            new("CLEARBAG", new[] { "CLEARBAG" }, 1, true),
            new("SUPERMAN", new[] { "SUPERMAN" }, 1, true),
            new("GAMEMASTER", new[] { "GAMEMASTER" }, 1, true),
            new("OBSERVER", new[] { "OBSERVER" }, 1),
            new("RECALL", new[] { "RECALL" }, 1),
            new("OBSERVE", new[] { "OBSERVE" }, 1, true),
            new("BACKUPPLAYER", new[] { "BACKUPPLAYER" }, 1),
            new("ARCHIVEPLAYER", new[] { "ARCHIVEPLAYER" }, 1),
            new("LOADPLAYER", new[] { "LOADPLAYER" }, 1),
            new("RESTOREPLAYER", new[] { "RESTOREPLAYER" }, 1),
            new("MOVE", new[] { "MOVE" }, 1, true),
            new("MAPMOVE", new[] { "MAPMOVE" }, 1, true),
            new("GOTO", new[] { "GOTO" }, 1),
            new("MOB", new[] { "MOB" }, 1, true),
            new("RECALLMOB", new[] { "RECALLMOB" }, 1, true),
            new("BINDUSEITEM", new[] { "BINDUSEITEM" }, 1),
            new("SHOWUSEITEMINFO", new[] { "SHOWUSEITEMINFO" }, 1),
            new("RELOADDROPS", new[] { "RELOADDROPS" }, 1),
            new("RELOADNPCS", new[] { "RELOADNPCS" }, 1),
            new("CLEARIPBLOCKS", new[] { "CLEARIPBLOCKS" }, 1),
            new("GIVEGOLD", new[] { "GIVEGOLD" }, 1, true),
            new("GIVEPEARLS", new[] { "GIVEPEARLS" }, 1, true),
            new("GIVECREDIT", new[] { "GIVECREDIT" }, 1, true),
            new("GIVESKILL", new[] { "GIVESKILL" }, 1, true),
            new("FIND", new[] { "FIND" }, 1, true),
            new("CREATEGUILD", new[] { "CREATEGUILD" }, 1, true),
            new("RECHARGEADD", new[] { "RECHARGEADD", "补单" }, 1),
            new("RECHARGEQUERY", new[] { "RECHARGEQUERY", "充值查询" }, 1),
            new("RECHARGELIST", new[] { "RECHARGELIST", "充值记录" }, 1),
            new("RECHARGERELOAD", new[] { "RECHARGERELOAD", "充值重载" }, 1),
            new("TRIGGER", new[] { "TRIGGER" }, 1),
            new("SETFLAG", new[] { "SETFLAG" }, 1, true),
            new("LISTFLAGS", new[] { "LISTFLAGS" }, 1, true),
            new("CLEARFLAGS", new[] { "CLEARFLAGS" }, 1, true),
            new("CLEARMOB", new[] { "CLEARMOB" }, 1),
            new("CHANGECLASS", new[] { "CHANGECLASS" }, 1, true),
            new("HAIR", new[] { "HAIR" }, 1, true),
            new("DECO", new[] { "DECO" }, 1, true),
            new("ADJUSTPKPOINT", new[] { "ADJUSTPKPOINT" }, 1, true),
            new("AWAKENING", new[] { "AWAKENING" }, 1, true),
            new("REMOVEAWAKENING", new[] { "REMOVEAWAKENING" }, 1, true),
            new("STARTWAR", new[] { "STARTWAR" }, 1),
            new("INFO", new[] { "INFO" }, 1, true),
            new("CLEARQUESTS", new[] { "CLEARQUESTS" }, 1, true),
            new("SETQUEST", new[] { "SETQUEST" }, 1, true),
            new("STARTCONQUEST", new[] { "STARTCONQUEST" }, 1, true),
            new("RESETCONQUEST", new[] { "RESETCONQUEST" }, 1, true),
            new("REVIVE", new[] { "REVIVE" }, 1),
            new("DELETESKILL", new[] { "DELETESKILL" }, 1),
            new("SETLIGHT", new[] { "SETLIGHT" }, 1),
            new("SETREBIRTH", new[] { "SETREBIRTH", "设转生" }, 1),
            new("MERGERENAME", new[] { "MERGERENAME", "合区人物改名" }, 1),
            new("MERGEGUILDRENAME", new[] { "MERGEGUILDRENAME", "合区行会改名" }, 1),
            new("GIVETITLE", new[] { "GIVETITLE", "给称号" }, 1),
            new("GIVEFASHION", new[] { "GIVEFASHION", "给时装" }, 1),
            new("GIVEWING", new[] { "GIVEWING", "给翅膀" }, 1),
            new("TAKETITLE", new[] { "TAKETITLE", "收称号" }, 1),
            new("TAKEFASHION", new[] { "TAKEFASHION", "收时装" }, 1),
            new("TAKEWING", new[] { "TAKEWING", "收翅膀" }, 1),
            new("RELOADREBIRTH", new[] { "RELOADREBIRTH", "重载转生称号" }, 1),
            new("SETSTRENGTHEN", new[] { "SETSTRENGTHEN", "设强化" }, 1),
            new("RELOADSTRENGTHEN", new[] { "RELOADSTRENGTHEN", "重载强化" }, 1),
            new("RELOADDUNGEON", new[] { "RELOADDUNGEON", "重载副本" }, 1),
            new("ENTERDUNGEON", new[] { "ENTERDUNGEON", "进入副本" }, 1),
            new("结束副本", new[] { "结束副本" }, 1),
            new("副本列表", new[] { "副本列表" }, 1),
            new("清副本次数", new[] { "清副本次数" }, 1),
            new("RELOADPK", new[] { "RELOADPK", "重载PK" }, 1),
            new("RELOADCOMBATPOWER", new[] { "RELOADCOMBATPOWER", "重载战力" }, 1),
            new("SETITEMSTAT", new[] { "SETITEMSTAT", "设属性" }, 1),
            new("STATBUFF", new[] { "STATBUFF", "属性BUFF" }, 1),
            new("RELOADNEWSTATS", new[] { "RELOADNEWSTATS", "重载属性" }, 1),
            new("RELOADEXTRAEQUIP", new[] { "RELOADEXTRAEQUIP", "重载装备栏" }, 1),
            new("RELOADCURRENCIES", new[] { "RELOADCURRENCIES", "重载货币" }, 1),
            new("RELOADBAGSLOTS", new[] { "RELOADBAGSLOTS", "重载专属栏" }, 1),
            new("RELOADITEMBOX", new[] { "RELOADITEMBOX", "重载物品框" }, 1),
            new("ITEMADD", new[] { "ITEMADD", "看附加", "查附加" }, 1),
            new("PLAYERATTR", new[] { "PLAYERATTR", "人物属性" }, 1),
            new("ADDCUSTOMBUFF", new[] { "ADDCUSTOMBUFF", "加BUFF" }, 1),
            new("DELCUSTOMBUFF", new[] { "DELCUSTOMBUFF", "删BUFF" }, 1),
            new("RELOADCUSTOMBUFF", new[] { "RELOADCUSTOMBUFF", "重载BUFF" }, 1),
            new("RELOADMAINBUTTON", new[] { "RELOADMAINBUTTON", "重载主界面按钮" }, 1),
            new("RESETMAINBUTTONSTATE", new[] { "RESETMAINBUTTONSTATE", "清除主界面按钮状态" }, 1),
            new("重载倍率", new[] { "重载倍率" }, 1),
            new("设倍率", new[] { "设倍率" }, 1),
            new("地图倍率", new[] { "地图倍率" }, 1),
            new("TESTSTATUS", new[] { "TESTSTATUS" }, 1),
            new("RELOADCUSTOMSETS", new[] { "RELOADCUSTOMSETS", "重载套装" }, 1),
        };
        private static readonly HashSet<string> Reserved = new(
            ("RECYCLE 回收 一键回收 自动回收 BOSS BOSS刷新 BOSS时间 BOSS窗口 BOSSWINDOW BOSS文字 BOSSTEXT " +
             "CLEARBUFFS ALLOWGUILD ENABLEGROUPRECALL GROUPRECALL RECALLMEMBER RECALLLOVER TIME ROLL MAP " +
             "LEAVEGUILD AUTOPICKUP 自动拾取 ALLOWTRADE RIDE DIE SORTBAG 整理背包 ADDINVENTORY ADDSTORAGE " +
             "SUMMONHERO ALLOWOBSERVE TOGGLETRANSFORM GATES CHANGEFLAG CHANGEFLAGCOLOUR SETTIMER " +
             "转生 REBIRTH 转生信息 REBIRTHINFO 称号 时装 翅膀 TITLE FASHION WING " +
             "强化 STRENGTHEN 离开副本 LEAVEDUNGEON 副本 DUNGEON PK值 PKINFO " +
             "战力 战斗力 COMBATPOWER 新属性 NEWSTATS 交易货币 TRADECURRENCY 倍率").Split(' '), IgnoreCase);
        private static readonly Dictionary<string, Command> KnownNames = Commands
            .SelectMany(command => command.Defaults.Select(name => (name, command)))
            .ToDictionary(entry => entry.name, entry => entry.command, IgnoreCase);
        private static readonly Dictionary<string, Command> KnownKeys = Commands.ToDictionary(command => command.Key, IgnoreCase);
        private static readonly object ConfigurationLock = new();
        private static readonly Dictionary<string, PlayerCommandSetting> PlayerDefinitions =
            new[] { "BOSS", "战力", "新属性", "PK值", "倍率", "回收", "一键回收", "ALLOWTRADE" }
                .ToDictionary(name => name, name => new PlayerCommandSetting(name, "", 0), IgnoreCase);
        private static Snapshot _current = MakeSnapshot(new(IgnoreCase), new(IgnoreCase), Array.Empty<string>());

        private static string ConfigFile => Path.Combine(Settings.ConfigPath, "Command.ini");

        internal static bool Load(IEnumerable<string> customNames, out string message)
        {
            lock (ConfigurationLock)
            {
                try
                {
                    EnsureConfigFile();
                    _current = ReadSnapshot(File.ReadLines(ConfigFile), customNames);
                    message = $"已重载 Configs\\Command.ini（{Commands.Length} 条命令）。";
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
                {
                    message = $"读取 Configs\\Command.ini 失败，继续使用当前配置。{error.Message}";
                    return false;
                }
            }
        }

        internal static IReadOnlyList<ManagedGameCommand> GetConfigured(IEnumerable<string> customNames)
        {
            lock (ConfigurationLock)
            {
                var snapshot = File.Exists(ConfigFile) ? ReadSnapshot(File.ReadLines(ConfigFile), customNames) : _current;
                return Commands.Select(command =>
                {
                    var binding = snapshot.ByKey[command.Key];
                    string[] names = snapshot.Active.Where(entry => entry.Value.Command == command)
                        .Select(entry => entry.Key).ToArray();
                    return new ManagedGameCommand(command.Key, binding.Name, binding.Level,
                        command.PreserveLegacyAccess && binding.Level == command.Level, names);
                }).ToArray();
            }
        }

        internal static void Update(string key, string name, int level, IEnumerable<string> customNames)
        {
            lock (ConfigurationLock)
            {
                if (!KnownKeys.TryGetValue(key, out var command))
                    throw new FormatException($"找不到命令 {key}。");
                if (!IsCommandName(command, name) || level < (command.Key == "LOGIN" ? 0 : 1) || level > 10)
                    throw new FormatException("命令名或最低管理员等级无效。");

                SaveSetting("Commands", command.Key, $"{name},{level.ToString(CultureInfo.InvariantCulture)}", customNames);
            }
        }

        private static void SaveSetting(string section, string key, string setting, IEnumerable<string> customNames)
        {
            string path = ConfigFile;
            bool exists = File.Exists(path);
            var original = exists ? File.ReadAllLines(path) : DefaultConfigLines().ToArray();
            var lines = original.ToList();
            string heading = $"[{section}]";
            int start = lines.FindIndex(line => IgnoreCase.Equals(line.Trim(), heading));
            if (start < 0)
            {
                lines.Add("");
                lines.Add(heading);
                start = lines.Count - 1;
            }
            int end = lines.FindIndex(start + 1, line => line.TrimStart().StartsWith('['));
            if (end < 0) end = lines.Count;
            int index = lines.FindIndex(start + 1, end - start - 1, line =>
            {
                string text = line.TrimStart();
                return !text.StartsWith(';') && !text.StartsWith('#') &&
                    IgnoreCase.Equals(text.Split('=', 2)[0].Trim(), key);
            });
            string value = $"{key}={setting}";
            if (index < 0) lines.Insert(end, value);
            else lines[index] = value;

            var validated = ReadSnapshot(lines, customNames);
            string pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Settings.ConfigPath);
                File.WriteAllLines(pending, lines);
                if (exists && !File.ReadLines(path).SequenceEqual(original))
                    throw new IOException("命令配置已被其他程序修改，请刷新列表后再保存。");
                File.Move(pending, path, overwrite: exists);
                _current = validated;
            }
            finally
            {
                if (File.Exists(pending)) File.Delete(pending);
            }
        }

        private static void EnsureConfigFile()
        {
            if (File.Exists(ConfigFile)) return;
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, DefaultConfigLines());
        }

        private static IEnumerable<string> DefaultConfigLines()
        {
            yield return "; 指令内部名=聊天命令名,最低 GM 等级。其他已有别名保留，改名后原别名停用。";
            yield return "[Commands]";
            foreach (var command in Commands)
                yield return $"{command.Key}={command.Defaults[0]},{command.Level}";
            yield return string.Empty;
            yield return "[AccountLevels]";
            yield return "; GM 账号名=1..10。原有 GM 默认 10。这里的等级不会授予 GM 身份。";
            yield return string.Empty;
            yield return "[PlayerCommands]";
            yield return "; 原玩家命令=追加别名,最低人物等级。留空别名或设 0 沿用原规则。";
        }

        private static Snapshot ReadSnapshot(IEnumerable<string> lines, IEnumerable<string> customNames)
        {
            var commands = new Dictionary<string, (string Name, int Level)>(IgnoreCase);
            var accounts = new Dictionary<string, int>(IgnoreCase);
            var players = new Dictionary<string, PlayerCommandSetting>(IgnoreCase);
            string section = string.Empty;
            int lineNumber = 0;
            foreach (string raw in lines)
            {
                lineNumber++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    section = line[1..^1].Trim().ToUpperInvariant();
                    if (section is not ("COMMANDS" or "ACCOUNTLEVELS" or "PLAYERCOMMANDS"))
                        throw new FormatException($"第 {lineNumber} 行：未知分组 {section}");
                    continue;
                }

                var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
                if (pair.Length != 2 || pair[0].Length == 0)
                    throw new FormatException($"第 {lineNumber} 行：缺少键或值");

                if (section == "COMMANDS" && KnownKeys.TryGetValue(pair[0], out var command))
                {
                    var values = pair[1].Split(',', 2, StringSplitOptions.TrimEntries);
                    if (values.Length == 2 && IsCommandName(command, values[0]) &&
                        int.TryParse(values[1], NumberStyles.None, CultureInfo.InvariantCulture, out int level) &&
                        level >= (command.Key == "LOGIN" ? 0 : 1) && level <= 10 &&
                        commands.TryAdd(pair[0], (values[0], level))) continue;
                }

                if (section == "PLAYERCOMMANDS" && PlayerDefinitions.TryGetValue(pair[0], out var definition))
                {
                    var fields = pair[1].Split(',', 2, StringSplitOptions.TrimEntries);
                    if (fields.Length == 2 && IsPlayerAlias(fields[0]) &&
                        ushort.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out ushort level) &&
                        players.TryAdd(definition.Name, definition with { Alias = fields[0], MinimumRoleLevel = level })) continue;
                }

                if (section == "ACCOUNTLEVELS" && int.TryParse(pair[1], NumberStyles.None,
                        CultureInfo.InvariantCulture, out int accountLevel) && accountLevel is >= 1 and <= 10 &&
                        accounts.TryAdd(pair[0], accountLevel)) continue;

                throw new FormatException($"第 {lineNumber} 行：无效或重复的设置 {pair[0]}");
            }
            return MakeSnapshot(commands, accounts, customNames, players);
        }

        private static Snapshot MakeSnapshot(Dictionary<string, (string Name, int Level)> overrides,
            Dictionary<string, int> accounts, IEnumerable<string> customNames, Dictionary<string, PlayerCommandSetting> players = null)
        {
            var custom = new HashSet<string>(customNames, IgnoreCase);
            var active = new Dictionary<string, Binding>(IgnoreCase);
            var byKey = new Dictionary<string, Binding>(IgnoreCase);
            foreach (var entry in Commands)
            {
                var values = overrides.GetValueOrDefault(entry.Key, (Name: entry.Defaults[0], Level: entry.Level));
                var binding = new Binding(values.Name, values.Level, entry);
                byKey.Add(entry.Key, binding);
                if (IgnoreCase.Equals(binding.Name, entry.Defaults[0]))
                {
                    foreach (string name in entry.Defaults) active.Add(name, binding);
                    continue;
                }

                if (Reserved.Contains(binding.Name) || custom.Contains(binding.Name) ||
                    KnownNames.TryGetValue(binding.Name, out Command known) && known != entry ||
                    !active.TryAdd(binding.Name, binding))
                    throw new FormatException($"命令名 {binding.Name} 已被使用");
            }
            var configuredPlayers = new Dictionary<string, PlayerCommandSetting>(PlayerDefinitions, IgnoreCase);
            var playerAliases = new Dictionary<string, PlayerCommandSetting>(IgnoreCase);
            if (players != null)
            {
                foreach (var row in players.Values)
                {
                    if (row.Alias.Length > 0 && (IsReservedPlayerAlias(row.Alias) || active.ContainsKey(row.Alias) ||
                        custom.Contains(row.Alias) || !playerAliases.TryAdd(row.Alias, row)))
                        throw new FormatException($"玩家命令名 {row.Alias} 已被使用");
                    configuredPlayers[row.Name] = row;
                }
            }
            return new Snapshot(active, byKey, accounts, configuredPlayers, playerAliases);
        }

        private static bool IsCommandName(Command command, string name) =>
            name == "!" ? command.Key == "ANNOUNCE" :
            name.Length is > 0 and <= 32 && name.All(character => char.IsLetterOrDigit(character) || character == '_');

        private static int Level(PlayerObject player) => player.IsGM
            ? _current.AccountLevels.GetValueOrDefault(player.Account.AccountID, 10)
            : 0;

        internal static bool CanViewWhisper(PlayerObject player) => Level(player) >= _current.ByKey["VIEWWHISPER"].Level;

        internal static bool Resolve(PlayerObject player, string name, out string command)
        {
            command = name;
            if (!_current.Active.TryGetValue(name, out Binding binding))
            {
                if (!KnownNames.ContainsKey(name) && !KnownKeys.ContainsKey(name)) return true;
                player.ReceiveChat($"命令不存在：@{name}。", ChatType.System);
                return false;
            }

            if (Level(player) < binding.Level &&
                !(binding.Command.PreserveLegacyAccess && !player.IsGM && binding.Level == binding.Command.Level))
            {
                M2ConsoleOptions.GmDecision(player.Info?.Index ?? 0, binding.Command.Key, false);
                string detail = player.IsGM ? $"需要 GM 等级 {binding.Level}。" : "你不是 GM。";
                player.ReceiveChat($"权限不足：@{name}。{detail}", ChatType.System);
                return false;
            }

            command = binding.Command.Key;
            if (player.IsGM) M2ConsoleOptions.GmDecision(player.Info?.Index ?? 0, command, true);
            return true;
        }
    }
}
