using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 脚本持久变量（996/GOM 写法）：
    ///   U 变量 = 个人整数   T 变量 = 个人字符串   G 变量 = 全局整数   A 变量 = 全局字符串（字母可在 Configs\ScriptVars.ini 改）
    ///   另有命名变量：VAR / CALCVAR / CHKVAR HUMAN|GLOBAL 名字
    /// 数据存在服务端目录 Server.MirScriptVars.json，和账号库同一时机保存，不改 Server.MirADB 的格式（旧存档照常加载）。
    /// </summary>
    public static partial class ScriptVars
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string ConfigFile => Path.Combine(Settings.ConfigPath, "ScriptVars.ini");
        public static readonly string FilePath = Path.Combine(".", "Server.MirScriptVars.json");

        //[变量] 配置
        public static bool Enabled = true;
        public static char PlayerIntLetter = 'U', PlayerStrLetter = 'T', GlobalIntLetter = 'G', GlobalStrLetter = 'A';
        public static int MaxIndex = 9999;

        public enum VarScope : byte { Player, Global }

        public struct VarRef
        {
            public VarScope Scope;
            public bool IsString;
            public string Key; //存储用的键，比如 U12、@杀怪数
            public string Display; //报错时显示
            public bool Temporary; //N1、S1 这种下线就没的，记在人身上，不存档
        }

        public class VarBag
        {
            public Dictionary<string, long> Int { get; set; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Str { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            [System.Text.Json.Serialization.JsonIgnore]
            public bool IsEmpty => Int.Count == 0 && Str.Count == 0;

            public void Normalize()
            {
                Int = new Dictionary<string, long>(Int ?? new Dictionary<string, long>(), StringComparer.OrdinalIgnoreCase);
                Str = new Dictionary<string, string>(Str ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase);
            }
        }

        public class VarFile
        {
            public int Version { get; set; } = 1;
            public VarBag Global { get; set; } = new VarBag();
            public Dictionary<int, VarBag> Players { get; set; } = new Dictionary<int, VarBag>();
        }

        private static VarFile _data = new VarFile();
        private static readonly object Lock = new object();
        private static readonly Regex VarRegex = new Regex(@"^([A-Za-z])(\d{1,6})$", RegexOptions.Compiled);
        private static readonly Regex EtNamedVarRegex = new(@"^([NS])\$([\p{L}\p{N}_]{1,64})$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex TokenRegex = new Regex(@"<\$([A-Za-z]+)(?:\(([^()<>]*)\))?>", RegexOptions.Compiled);

        #region 配置

        public static void LoadConfig()
        {
            M2GlobalEditing = false;
            M2PlayerIntEditing = false;
            M2PlayerStrEditing = false;
            M2PlayerStrMaxLength = DefaultM2TextLength;
            try
            {
                if (!File.Exists(ConfigFile)) WriteDefaultConfig();

                var reader = new InIReader(ConfigFile);
                Enabled = reader.ReadBoolean("Vars", "Enabled", true);
                PlayerIntLetter = ReadLetter(reader, "PlayerInt", 'U');
                PlayerStrLetter = ReadLetter(reader, "PlayerStr", 'T');
                GlobalIntLetter = ReadLetter(reader, "GlobalInt", 'G');
                GlobalStrLetter = ReadLetter(reader, "GlobalStr", 'A');
                MaxIndex = Math.Max(0, reader.ReadInt32("Vars", "MaxIndex", 9999));

                ScriptTriggers.LoadConfig(reader);
                M2GlobalEditing = reader.ReadBoolean("Vars", "M2GlobalEditing", false, false);
                M2PlayerIntEditing = reader.ReadBoolean("Vars", "M2PlayerIntEditing", false, false);
                string maxText = reader.ReadString("Vars", "M2PlayerStrMaxLength", DefaultM2TextLength.ToString(CultureInfo.InvariantCulture), false);
                if (int.TryParse(maxText, out int limit) && limit is >= 1 and <= MaxM2TextLength)
                {
                    M2PlayerStrMaxLength = limit;
                    M2PlayerStrEditing = reader.ReadBoolean("Vars", "M2PlayerStrEditing", false, false);
                }
                else MessageQueue.Enqueue("M2 文字变量长度上限不在 1 到 32767 之间，已保持只读。");
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("读取 ScriptVars.ini 失败：" + ex.Message);
            }
        }

        private static char ReadLetter(InIReader reader, string key, char def)
        {
            string s = (reader.ReadString("Vars", key, def.ToString()) ?? string.Empty).Trim();
            if (s.Length == 0 || s == "0") return '\0'; //留空或 0 = 关闭这种变量
            return char.ToUpperInvariant(s[0]);
        }

        private static void WriteDefaultConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 脚本持久变量和触发点配置（改完重启服务端生效）。说明见 脚本变量与触发点说明.md",
                "; [Vars] 持久变量：Enabled=总开关",
                ";   PlayerInt=个人整数变量的字母(默认 U)  PlayerStr=个人字符串(默认 T)",
                ";   GlobalInt=全局整数(默认 G)  GlobalStr=全局字符串(默认 A)",
                ";   某个字母留空或写 0 = 不接管这个字母，脚本里的这个字母继续当原版临时变量用（%A0 这种）。",
                ";   MaxIndex=变量编号上限（U0 ~ U9999）",
                "; [Triggers] 触发点开关，1=开 0=关。页面写在 Envir\\NPCs\\00Default.txt 里。",
                ";   KillMob=杀怪  PickUp=捡物品  Equip=穿装备  Unequip=脱装备  Logout=下线",
                ";   Attack=普通攻击  Magic=施法（这两个很频繁，默认关，开了可能卡服）",
                "[Vars]",
                "Enabled=True",
                "PlayerInt=U",
                "PlayerStr=T",
                "GlobalInt=G",
                "GlobalStr=A",
                "M2GlobalEditing=False",
                "M2PlayerIntEditing=False",
                "; 角色文字变量后台权限及长度上限（默认值待调），只限制 M2 新值。",
                "M2PlayerStrEditing=False",
                $"M2PlayerStrMaxLength={DefaultM2TextLength}",
                "MaxIndex=9999",
                "[Triggers]",
                "KillMob=True",
                "PickUp=True",
                "Equip=True",
                "Unequip=True",
                "Logout=True",
                "Attack=False",
                "Magic=False",
            }, new UTF8Encoding(false));
        }

        #endregion

        #region 存档

        private static readonly JsonStore<VarFile> Store = new(FilePath, Envir.Area.脚本变量, file =>
        {
            if (file.Version != 1 || file.Global == null || file.Players == null || file.Players.Values.Any(bag => bag == null))
                throw new InvalidDataException("脚本变量的版本或分组无效");
            file.Global.Normalize();
            foreach (var bag in file.Players.Values) bag.Normalize();
        });

        public static void Load()
        {
            lock (Lock) _data = Store.Load();
        }

        internal static DurableStore.Extra Capture(bool recovery)
        {
            lock (Lock) return Store.Capture(() => Serialize(_data.Global, _data.Players), recovery);
        }

        private static void CommitM2Variables(VarBag global, Dictionary<int, VarBag> players)
        {
            Envir.Main.CheckSidecarEdit();
            Store.CheckEditorBackup();
            var original = (_data.Global, _data.Players);
            (_data.Global, _data.Players) = (global, players);
            try { Envir.Main.SaveVariableBatch(); }
            catch
            {
                (_data.Global, _data.Players) = original;
                throw;
            }
        }

        private static string Serialize(VarBag global, Dictionary<int, VarBag> players)
        {
            var file = new VarFile
            {
                Version = _data.Version,
                Global = global,
                Players = players.Where(x => x.Value != null && !x.Value.IsEmpty).ToDictionary(x => x.Key, x => x.Value)
            };
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            return JsonSerializer.Serialize(file, options);
        }

        private static VarBag Bag(PlayerObject player, VarScope scope)
        {
            if (scope == VarScope.Global) return _data.Global;
            if (player?.Info == null) return null;

            if (!_data.Players.TryGetValue(player.Info.Index, out VarBag bag) || bag == null)
            {
                bag = new VarBag();
                _data.Players[player.Info.Index] = bag;
            }
            return bag;
        }

        #endregion

        #region 变量名解析

        /// <summary>U12 / T3 / G0 / A5 这种编号变量。字母没被接管时返回 false（留给原版临时变量）。</summary>
        public static bool TryParseVar(string token, out VarRef var)
        {
            var = default;
            if (!Enabled || string.IsNullOrEmpty(token)) return false;

            string name = token.Trim();
            if (name.Length > 2 && name[1] == '$')
            {
                Match named = EtNamedVarRegex.Match(name);
                if (!named.Success) return false;
                var = Named(null, VarScope.Player, named.Groups[2].Value, char.ToUpperInvariant(name[0]) == 'S');
                return true;
            }

            Match m = VarRegex.Match(name);
            if (!m.Success) return false;

            char letter = char.ToUpperInvariant(m.Groups[1].Value[0]);
            if (!int.TryParse(m.Groups[2].Value, out int index) || index < 0 || index > MaxIndex) return false;

            if (letter == PlayerIntLetter) var.Scope = VarScope.Player;
            else if (letter == PlayerStrLetter) { var.Scope = VarScope.Player; var.IsString = true; }
            else if (letter == GlobalIntLetter) var.Scope = VarScope.Global;
            else if (letter == GlobalStrLetter) { var.Scope = VarScope.Global; var.IsString = true; }
            else return false;

            var.Key = letter + index.ToString(CultureInfo.InvariantCulture);
            var.Display = var.Key;
            return true;
        }

        private static readonly Regex TemporaryRegex = new(@"^(?:[A-Za-z]\d|[NSPDMIJ]\d{2,4})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>能存结果的变量：编号变量，或者 N1、S1、P1、D1、M1 这种临时变量。S 放文字，N、P、D、M、I、J 只放整数。</summary>
        public static bool TryParseTarget(string token, out VarRef var)
        {
            if (TryParseVar(token, out var)) return true;
            string name = (token ?? string.Empty).Trim();
            if (!TemporaryRegex.IsMatch(name)) return false;
            var = new VarRef { Scope = VarScope.Player, Key = name.ToUpperInvariant(), Display = name, Temporary = true, IsString = !HoldsNumber(name) };
            return true;
        }

        private static bool HoldsNumber(string name) => char.ToUpperInvariant(name[0]) is 'N' or 'P' or 'D' or 'M' or 'I' or 'J';

        private static string Temporary(PlayerObject player, VarRef var)
        {
            foreach (var entry in player.NPCVar)
                if (string.Equals(entry.Key, var.Key, StringComparison.OrdinalIgnoreCase)) return entry.Value ?? string.Empty;
            return var.IsString ? string.Empty : "0";
        }

        private static void SetTemporary(PlayerObject player, VarRef var, string value)
        {
            int index = player.NPCVar.FindIndex(entry => string.Equals(entry.Key, var.Key, StringComparison.OrdinalIgnoreCase));
            if (index < 0) player.NPCVar.Add(new KeyValuePair<string, string>(var.Key, value));
            else player.NPCVar[index] = new KeyValuePair<string, string>(player.NPCVar[index].Key, value);
        }

        public static bool TryParseScope(string word, out VarScope scope)
        {
            scope = VarScope.Player;
            switch ((word ?? string.Empty).ToUpperInvariant())
            {
                case "HUMAN":
                case "PLAYER":
                case "个人":
                    scope = VarScope.Player;
                    return true;
                case "GLOBAL":
                case "全局":
                    scope = VarScope.Global;
                    return true;
            }
            return false;
        }

        /// <summary>命名变量（VAR/CALCVAR/CHKVAR）。类型看声明，没声明过按整数。</summary>
        public static VarRef Named(PlayerObject player, VarScope scope, string name, bool? isString = null)
        {
            var var = new VarRef { Scope = scope, Key = "@" + name, Display = (scope == VarScope.Global ? "GLOBAL " : "HUMAN ") + name };

            if (isString.HasValue)
            {
                var.IsString = isString.Value;
            }
            else
            {
                lock (Lock)
                {
                    VarBag bag = Bag(player, scope);
                    var.IsString = bag != null && bag.Str.ContainsKey(var.Key);
                }
            }
            return var;
        }

        #endregion

        #region 读写

        public static long GetInt(PlayerObject player, VarRef var)
        {
            if (var.Temporary) return player != null && long.TryParse(Temporary(player, var), out long held) ? held : 0;
            lock (Lock)
            {
                VarBag bag = Bag(player, var.Scope);
                if (bag == null) return 0;
                if (!var.IsString) return bag.Int.TryGetValue(var.Key, out long v) ? v : 0;
                return bag.Str.TryGetValue(var.Key, out string s) && long.TryParse(s, out long sv) ? sv : 0;
            }
        }

        public static string GetString(PlayerObject player, VarRef var)
        {
            if (var.Temporary) return player == null ? var.IsString ? string.Empty : "0" : Temporary(player, var);
            lock (Lock)
            {
                VarBag bag = Bag(player, var.Scope);
                if (bag == null) return var.IsString ? string.Empty : "0";
                if (var.IsString) return bag.Str.TryGetValue(var.Key, out string s) ? s ?? string.Empty : string.Empty;
                return (bag.Int.TryGetValue(var.Key, out long v) ? v : 0).ToString(CultureInfo.InvariantCulture);
            }
        }

        public static void SetInt(PlayerObject player, VarRef var, long value)
        {
            if (var.Scope == VarScope.Player) ClassicGomDice.Wrote(player, var.Key); //骰子点数（claude/gom-cmd2-player）
            if (var.Temporary)
            {
                if (player != null) SetTemporary(player, var, value.ToString(CultureInfo.InvariantCulture));
                return;
            }
            lock (Lock)
            {
                VarBag bag = Bag(player, var.Scope);
                if (bag == null) return;
                if (var.IsString) bag.Str[var.Key] = value.ToString(CultureInfo.InvariantCulture);
                else if (value == 0) bag.Int.Remove(var.Key); //0 不占存档
                else bag.Int[var.Key] = value;
            }
        }

        public static void SetString(PlayerObject player, VarRef var, string value)
        {
            if (var.Scope == VarScope.Player) ClassicGomDice.Wrote(player, var.Key);
            if (var.Temporary)
            {
                if (player != null) SetTemporary(player, var, value ?? string.Empty);
                return;
            }
            lock (Lock)
            {
                VarBag bag = Bag(player, var.Scope);
                if (bag == null) return;
                value ??= string.Empty;
                if (var.IsString)
                {
                    if (value.Length == 0 && !var.Key.StartsWith("@")) bag.Str.Remove(var.Key);
                    else bag.Str[var.Key] = value;
                }
                else
                {
                    long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v);
                    if (v == 0) bag.Int.Remove(var.Key);
                    else bag.Int[var.Key] = v;
                }
            }
        }

        /// <summary>VAR 声明：没有值时写入默认值，有值不动。</summary>
        public static void Declare(PlayerObject player, VarRef var, string defaultValue)
        {
            lock (Lock)
            {
                VarBag bag = Bag(player, var.Scope);
                if (bag == null) return;

                if (var.IsString)
                {
                    bag.Int.Remove(var.Key);
                    if (!bag.Str.ContainsKey(var.Key)) bag.Str[var.Key] = defaultValue ?? string.Empty;
                }
                else
                {
                    if (bag.Str.TryGetValue(var.Key, out string old))
                    {
                        bag.Str.Remove(var.Key);
                        if (long.TryParse(old, out long ov) && ov != 0) bag.Int[var.Key] = ov;
                    }
                    if (!bag.Int.ContainsKey(var.Key) && long.TryParse(defaultValue, out long dv) && dv != 0) bag.Int[var.Key] = dv;
                }
            }
        }

        [ThreadStatic] private static HashSet<string> _filled;

        /// <summary>这一条命令里已经换成内容的参数（角色名、玩家输入的字、别的变量的值）。内容碰巧叫 A9 也照字面用，不再当变量读。</summary>
        internal readonly struct FilledScope : IDisposable
        {
            private readonly HashSet<string> _previous;

            internal FilledScope(IReadOnlyList<string> written, IReadOnlyList<string> values)
            {
                _previous = _filled;
                _filled = null;
                for (int i = 0; i < values.Count && i < written.Count; i++)
                    if (!string.Equals(written[i], values[i], StringComparison.Ordinal) && IsWhole(written[i]))
                        (_filled ??= new HashSet<string>(ReferenceEqualityComparer.Instance)).Add(values[i]);
            }

            public void Dispose() => _filled = _previous;

            /// <summary>整个参数就是一个 &lt;$…&gt; 或 %… 才算。U&lt;$STR(N1)&gt; 是作者自己拼的变量名，照旧取值。</summary>
            private static bool IsWhole(string text)
            {
                if (text.StartsWith('%')) return text.Skip(1).All(letter => letter == '_' || char.IsLetterOrDigit(letter));
                if (!text.StartsWith("<$", StringComparison.Ordinal)) return false;
                int depth = 0;
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '<') depth++;
                    else if (text[i] == '>' && --depth == 0) return i == text.Length - 1;
                }
                return false;
            }
        }

        internal static bool IsFilled(string value) => _filled != null && _filled.Contains(value);

        /// <summary>值里如果是变量名（U2、G3、%A0 已在外面换过），换成变量的值。引号里的文字原样用。</summary>
        public static string ResolveValue(PlayerObject player, string value)
        {
            if (value == null) return string.Empty;
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') return value.Substring(1, value.Length - 2);
            if (IsFilled(value)) return value;
            if (TryParseVar(value, out VarRef other)) return GetString(player, other);
            return value;
        }

        #endregion

        #region 文字替换 <$STR(U1)> <$HUMAN(名字)> <$GLOBAL(名字)> 和触发参数

        /// <summary>把一段文字里的变量标记换成值。NPCSegment.ReplaceValue 一开始调用。</summary>
        public static string ReplaceTokens(PlayerObject player, string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf("<$", StringComparison.Ordinal) < 0) return text;

            return TokenRegex.Replace(text, m =>
            {
                string name = m.Groups[1].Value.ToUpperInvariant();
                string arg = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;

                switch (name)
                {
                    case "NATIONNAME":
                        return NationName(NationOf(player));
                    case "NATIONPEOPLE":
                        return NationPeople(player).ToString(CultureInfo.InvariantCulture);
                    case "STR":
                        string eventVariable = arg?.ToUpperInvariant();
                        if (eventVariable is ("S0" or "S1" or "S2" or "N0" or "M0") &&
                            ScriptTriggers.TryGetArg(player, eventVariable, out string triggerValue))
                            return triggerValue;
                        if (arg != null && TryParseVar(arg, out VarRef var)) return GetString(player, var);
                        if (player != null && arg != null && VarRegex.IsMatch(arg))
                        {
                            foreach (var entry in player.NPCVar)
                                if (string.Equals(entry.Key, arg, StringComparison.OrdinalIgnoreCase)) return entry.Value;
                            if (TryParseTarget(arg, out VarRef unset)) return GetString(player, unset); //还没存过：数字是 0，文字是空的
                        }
                        break;
                    case "HUMAN":
                    case "GLOBAL":
                        if (!string.IsNullOrEmpty(arg) && Enabled)
                        {
                            TryParseScope(name, out VarScope scope);
                            return GetString(player, Named(player, scope, arg));
                        }
                        break;
                    default:
                        if (arg == null && ScriptTriggers.TryGetArg(player, name, out string value)) return value;
                        break;
                }
                return m.Value;
            });
        }

        #endregion

        #region 检查和动作（NPCSegment 调用）

        public static bool Compare(string op, long left, long right)
        {
            switch (op)
            {
                case "=": case "==": return left == right;
                case "!=": case "<>": return left != right;
                case ">": return left > right;
                case "<": return left < right;
                case ">=": return left >= right;
                case "<=": return left <= right;
            }
            throw new ArgumentException(op);
        }

        public static bool IsCompareOp(string op)
        {
            switch (op)
            {
                case "=": case "==": case "!=": case "<>": case ">": case "<": case ">=": case "<=":
                    return true;
            }
            return false;
        }

        /// <summary>检查：p[0]=比较符，p[1]=变量写法（编号变量名，或 "HUMAN 名字"/"GLOBAL 名字"），p[2]=值</summary>
        public static bool Check(PlayerObject player, IList<string> p, string pageKey)
        {
            if (!Enabled || p.Count < 3) return false;
            if (!TryGetVarFromSpec(player, p[1], out VarRef var)) return false;

            string op = p[0];
            string right = ResolveValue(player, p[2]);

            if (var.IsString)
            {
                string left = GetString(player, var);
                switch (op)
                {
                    case "=": case "==": return string.Equals(left, right, StringComparison.Ordinal);
                    case "!=": case "<>": return !string.Equals(left, right, StringComparison.Ordinal);
                }
                //字符串变量用大小比较时，两边都是数字就按数字比
                if (long.TryParse(left, out long l1) && long.TryParse(right, out long r1)) return Compare(op, l1, r1);
                return false;
            }

            if (!long.TryParse(right.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long rv))
            {
                MessageQueue.Enqueue(string.Format("脚本变量检查：{0} 的比较值 \"{1}\" 不是整数（页面 {2}）", var.Display, right, pageKey));
                return false;
            }

            return Compare(op, GetInt(player, var), rv);
        }

        /// <summary>动作：p[0]=操作(= + - * / % DECLARE)，p[1]=变量写法，p[2]=值</summary>
        public static void Act(PlayerObject player, IList<string> p, string pageKey)
        {
            if (!Enabled || p.Count < 3) return;

            string op = p[0];

            if (op.StartsWith("DECLARE"))
            {
                //DECLARE:INT / DECLARE:STR
                if (!TryGetVarFromSpec(player, p[1], out VarRef dv, op.EndsWith("STR"))) return;
                Declare(player, dv, ResolveValue(player, p[2]));
                return;
            }

            if (!TryGetVarFromSpec(player, p[1], out VarRef var)) return;

            string value = ResolveValue(player, p[2]);

            if (var.IsString)
            {
                if (op == "=")
                {
                    SetString(player, var, value);
                    return;
                }

                string current = GetString(player, var);

                //字符串变量里存的是数字（或还是空的）时按数字加减乘除；否则 + 是在后面接文字
                if ((current.Length == 0 || long.TryParse(current, out _)) && long.TryParse(value, out long sr))
                {
                    long.TryParse(current, out long sl);
                    try { SetString(player, var, Calculate(op, sl, sr).ToString(CultureInfo.InvariantCulture)); }
                    catch (OverflowException) { ScriptPoint.RejectNumber(TooLarge); }
                    catch (DivideByZeroException) { ScriptPoint.RejectNumber(DividedByZero); }
                    catch (Exception) { MessageQueue.Enqueue(string.Format("脚本变量：{0} 不能做 {1} 运算（页面 {2}）", var.Display, op, pageKey)); }
                    return;
                }

                if (op == "+") SetString(player, var, current + value);
                else MessageQueue.Enqueue(string.Format("脚本变量：字符串变量 {0} 里不是数字，不能做 {1} 运算（页面 {2}）", var.Display, op, pageKey));
                return;
            }

            if (!long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long right))
            {
                MessageQueue.Enqueue(string.Format("脚本变量：给整数变量 {0} 的值 \"{1}\" 不是整数（页面 {2}）", var.Display, value, pageKey));
                return;
            }

            if (op == "=")
            {
                SetInt(player, var, right);
                return;
            }

            try
            {
                SetInt(player, var, Calculate(op, GetInt(player, var), right));
            }
            catch (OverflowException)
            {
                ScriptPoint.RejectNumber(TooLarge);
            }
            catch (DivideByZeroException)
            {
                ScriptPoint.RejectNumber(DividedByZero);
            }
            catch (ArgumentException)
            {
                MessageQueue.Enqueue(string.Format("脚本变量：不认识的运算符 {0}（页面 {1}）", op, pageKey));
            }
        }

        internal const string DividedByZero = "除数是 0，算不出来。这一段停在这里，变量没有改";
        internal const string TooLarge = "算出来的数太大，存不下。这一段停在这里，变量没有改";

        public static long Calculate(string op, long left, long right)
        {
            switch (op)
            {
                case "+": return checked(left + right);
                case "-": return checked(left - right);
                case "*": return checked(left * right);
                case "/": return left / right;
                case "%": return left % right;
            }
            throw new ArgumentException(op);
        }

        /// <summary>变量写法：编号变量 "U1"，或命名变量 "HUMAN 名字" / "GLOBAL 名字"（中间一个空格）。</summary>
        private static bool TryGetVarFromSpec(PlayerObject player, string spec, out VarRef var, bool? isString = null)
        {
            var = default;
            if (string.IsNullOrWhiteSpace(spec)) return false;

            int space = spec.IndexOf(' ');
            if (space > 0 && TryParseScope(spec.Substring(0, space), out VarScope scope))
            {
                string name = spec.Substring(space + 1).Trim();
                if (name.Length == 0) return false;
                var = Named(player, scope, name, isString);
                return true;
            }

            return TryParseVar(spec, out var);
        }

        #endregion

        #region 排行用（claude/script-lang）

        /// <summary>某个个人变量在所有角色存档里的数字值（角色编号 → 值）。值为 0、没值、不是数字的跳过。</summary>
        public static List<KeyValuePair<int, long>> PlayerNumericValues(VarRef var)
        {
            var list = new List<KeyValuePair<int, long>>();
            if (!Enabled || var.Scope != VarScope.Player) return list;

            lock (Lock)
            {
                foreach (var pair in _data.Players)
                {
                    VarBag bag = pair.Value;
                    if (bag == null) continue;

                    long v = 0;
                    if (bag.Int.TryGetValue(var.Key, out long iv)) v = iv;
                    else if (bag.Str.TryGetValue(var.Key, out string sv) && long.TryParse((sv ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long pv)) v = pv;

                    if (v != 0) list.Add(new KeyValuePair<int, long>(pair.Key, v));
                }
            }
            return list;
        }

        /// <summary>把所有角色（含不在线的）的某个个人变量清掉，返回清了几个角色。</summary>
        public static int ClearAllPlayers(VarRef var)
        {
            int count = 0;
            if (!Enabled || var.Scope != VarScope.Player) return count;

            lock (Lock)
            {
                foreach (VarBag bag in _data.Players.Values)
                {
                    if (bag == null) continue;
                    bool hit = bag.Int.Remove(var.Key);
                    if (bag.Str.TryGetValue(var.Key, out _))
                    {
                        hit = true;
                        if (var.Key.StartsWith("@")) bag.Str[var.Key] = string.Empty; //命名字符串变量保留声明
                        else bag.Str.Remove(var.Key);
                    }
                    if (hit) count++;
                }
            }
            return count;
        }

        #endregion
            #region 按角色编号读写别人的变量（claude/gom-vars-fetch：GETHUMVAR / SETHUMVAR / CALCHUMVAR）

        //存档本来就按角色编号存，所以不在线的角色也能读写。只认个人变量（U/T、HUMAN 名字），全服变量用普通写法就行。

        private static VarBag BagByIndex(int charIndex, bool create)
        {
            if (!_data.Players.TryGetValue(charIndex, out VarBag bag) || bag == null)
            {
                if (!create) return null;
                bag = new VarBag();
                _data.Players[charIndex] = bag;
            }
            return bag;
        }

        /// <summary>变量写法（"U1"、"T1"、"HUMAN 名字"）转成别人的变量。命名变量的类型看对方存档里有没有声明成字符串。</summary>
        public static bool TryGetOtherVar(int charIndex, string spec, out VarRef var)
        {
            var = default;
            if (!Enabled || string.IsNullOrWhiteSpace(spec)) return false;

            int space = spec.IndexOf(' ');
            if (space > 0 && TryParseScope(spec.Substring(0, space), out VarScope scope))
            {
                string name = spec.Substring(space + 1).Trim();
                if (name.Length == 0) return false;
                var = new VarRef { Scope = scope, Key = "@" + name, Display = (scope == VarScope.Global ? "GLOBAL " : "HUMAN ") + name };
                lock (Lock)
                {
                    VarBag bag = scope == VarScope.Global ? _data.Global : BagByIndex(charIndex, false);
                    var.IsString = bag != null && bag.Str.ContainsKey(var.Key);
                }
                return true;
            }

            return TryParseVar(spec, out var);
        }

        internal static bool TryReadNamedPlayerInt(int charIndex, string name, out long number)
        {
            lock (Lock)
            {
                number = 0;
                VarBag bag = BagByIndex(charIndex, false);
                return bag != null && bag.Int.TryGetValue("@" + name, out number);
            }
        }

        public static string GetStringByIndex(int charIndex, VarRef var)
        {
            lock (Lock)
            {
                VarBag bag = var.Scope == VarScope.Global ? _data.Global : BagByIndex(charIndex, false);
                if (bag == null) return var.IsString ? string.Empty : "0";
                if (var.IsString) return bag.Str.TryGetValue(var.Key, out string s) ? s ?? string.Empty : string.Empty;
                return (bag.Int.TryGetValue(var.Key, out long v) ? v : 0).ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>写别人的变量。整数变量写不是整数的值返回 false，不改。</summary>
        public static bool SetStringByIndex(int charIndex, VarRef var, string value)
        {
            value ??= string.Empty;
            lock (Lock)
            {
                VarBag bag = var.Scope == VarScope.Global ? _data.Global : BagByIndex(charIndex, true);
                if (var.IsString)
                {
                    if (value.Length == 0 && !var.Key.StartsWith("@")) bag.Str.Remove(var.Key);
                    else bag.Str[var.Key] = value;
                    return true;
                }

                string t = value.Trim();
                if (t.Length == 0) t = "0";
                if (!long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v)) return false;
                if (v == 0) bag.Int.Remove(var.Key);
                else bag.Int[var.Key] = v;
                return true;
            }
        }

        #endregion
    }
}
