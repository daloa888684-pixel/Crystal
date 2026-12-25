using System.Text;
using Server.MirObjects;

namespace Server.MirEnvir
{
    /// <summary>
    /// 新 GOM 写法的文本、ini 读写和 IP / 账号名单（claude/gom-file-triggers）。
    /// 脚本命令的解析和执行在 NPCSegment.GomFile.cs，这里放文件读写、路径检查、缓存这些不依赖 NPC 的部分。
    ///
    /// 路径规则（防止脚本写到服务端目录外面）：
    ///   - 所有文件都算在服务端 Envir 目录里面。GOM 写法的 ..\QuestDiary\a.txt 当成 Envir\QuestDiary\a.txt，
    ///     IPList.txt 当成 Envir\IPList.txt（和 GOM 的 Mir200\Envir 一样）。
    ///   - 不能写绝对路径（D:\、/home/...），路径中间的 .. 跳出 Envir 也不行。
    ///   - 只能读写 Configs\GomTriggers.ini 里 AllowedExtensions 列的扩展名（默认 .txt .ini .lst .csv .log .cfg）。
    ///   - 文件超过 MaxFileKB 不读不写。
    /// 编码：读的时候自动认 UTF-8 和 GBK（GOM 老文件多是 GBK），改写时保持原编码；新建的文件用 UTF-8。
    /// 配置文件 Configs\GomTriggers.ini，第一次用到时自动生成，改了不用重启。
    /// </summary>
    public static class GomTextFiles
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        public static string ConfigFile => Path.Combine(Settings.ConfigPath, "GomTriggers.ini");

        #region 配置 Configs\GomTriggers.ini

        //触发开关（写了页面才会跑，关掉 = 写了页面也不跑）
        public static bool StartupOn = true, KillPlayOn = true, GetExpOn = true, RevivalOn = true,
            PlayReconnectionOn = true, PlayOffLineOn = true, DropItemBeforeOn = true;
        internal static bool PersonStatsOn, PersonCombatOn;
        internal static int PersonCombatSeconds = 10;

        public static int MaxFileKB = 10240;
        public static HashSet<string> AllowedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".ini", ".lst", ".csv", ".log", ".cfg" };

        private static DateTime _configTime = DateTime.MinValue;
        private static bool _configLoaded;
        private static long _nextConfigCheck;

        public static void EnsureConfig()
        {
            long now = Environment.TickCount64;
            if (_configLoaded && now < _nextConfigCheck) return;
            _nextConfigCheck = now + 5000; //最多 5 秒看一次文件有没有改

            try
            {
                if (!File.Exists(ConfigFile))
                {
                    if (_configLoaded) return;
                    WriteDefaultConfig();
                }

                DateTime time = File.GetLastWriteTimeUtc(ConfigFile);
                if (_configLoaded && time == _configTime) return;

                var reader = new InIReader(ConfigFile);
                StartupOn = ReadOnOff(reader, "Startup");
                KillPlayOn = ReadOnOff(reader, "KillPlay");
                GetExpOn = ReadOnOff(reader, "GetExp");
                RevivalOn = ReadOnOff(reader, "Revival");
                PlayReconnectionOn = ReadOnOff(reader, "PlayReconnection");
                PlayOffLineOn = ReadOnOff(reader, "PlayOffLine");
                DropItemBeforeOn = ReadOnOff(reader, "DropItemBefore");
                PersonStatsOn = ReadOnOff(reader, "StatsChanged", defaultValue: false);
                PersonCombatOn = ReadOnOff(reader, "CombatState", defaultValue: false);
                PersonCombatSeconds = Math.Clamp(reader.ReadInt32("Triggers", "CombatSeconds", 10, false), 1, 120);

                MaxFileKB = Math.Max(1, reader.ReadInt32("Files", "MaxFileKB", 10240, false));
                string ext = reader.ReadString("Files", "AllowedExtensions", ".txt,.ini,.lst,.csv,.log,.cfg", false);
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string e in ext.Split(new[] { ',', ' ', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string x = e.Trim();
                    if (x.Length == 0) continue;
                    if (!x.StartsWith(".")) x = "." + x;
                    if (IsDangerousExtension(x)) continue; //程序和脚本文件不管配置怎么写都不让碰
                    set.Add(x);
                }
                if (set.Count == 0) set.Add(".txt");
                AllowedExtensions = set;

                _configTime = File.GetLastWriteTimeUtc(ConfigFile); //InIReader 会把缺的键补写进去，按读完后的时间记
                _configLoaded = true;
            }
            catch (Exception ex)
            {
                _configLoaded = true;
                MessageQueue.Enqueue("GomTriggers.ini 读取出错，用默认值：" + ex.Message);
            }
        }

        /// <summary>1/0、True/False、开/关 都认（InIReader.ReadBoolean 只认 True/False，读不懂还会改写文件）。</summary>
        private static bool ReadOnOff(InIReader reader, string key, bool defaultValue = true)
        {
            string v = (reader.ReadString("Triggers", key, null, false) ?? string.Empty).Trim().ToLowerInvariant();
            switch (v)
            {
                case "0": case "false": case "关": case "off": case "no": return false;
                case "1": case "true": case "开": case "on": case "yes": return true;
            }
            return defaultValue;
        }

        private static void WriteDefaultConfig()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(ConfigFile, new[]
            {
                "; 新 GOM 写法的文本读写、名单和常用触发点（claude/gom-file-triggers）。说明见 GOM文本名单和触发点说明.md",
                "; 改完不用重启，几秒内自动重读。",
                "",
                "[Triggers]",
                "; 1 = 开，0 = 关。没写页面的触发不占性能，一般不用关。",
                "; [@_Startup] / [@Startup]：开服后跑一次（写在 00Robot.txt 或 00Default.txt）",
                "Startup=1",
                "; [@_KillPlay] / [@KillPlay]：杀死玩家",
                "KillPlay=1",
                "; [@_GetExp] / [@GetExp]：获得经验时（当场跑，能改这次的经验）",
                "GetExp=1",
                "; [@_Revival] / [@Revival]：复活",
                "Revival=1",
                "; [@_PlayReconnection] / [@PlayReconnection]：小退（回选人界面）",
                "PlayReconnection=1",
                "; [@_PlayOffLine] / [@PlayOffLine]：大退（关游戏、掉线、被踢）",
                "PlayOffLine=1",
                "; [@_DropItemBefore] / [@HumDropBagItem]：往地上丢背包物品前（能阻止）；英雄是 [@_HeroDropItemBefore] / [@HeroDropBagItem]",
                "DropItemBefore=1",
                "; 高频人物属性和战斗通知，默认关闭。",
                "StatsChanged=0",
                "CombatState=0",
                "CombatSeconds=10",
                "",
                "[Files]",
                "; 脚本读写文本只能在服务端 Envir 目录里面，不能写绝对路径。",
                "; 单个文件超过多少 KB 就不读不写（防止脚本把文件越写越大拖慢服务器）",
                "MaxFileKB=10240",
                "; 能读写的扩展名，逗号分开。程序和脚本文件（.exe .dll .bat 等）写了也不认。",
                "AllowedExtensions=.txt,.ini,.lst,.csv,.log,.cfg",
            }, new UTF8Encoding(false));
        }

        private static bool IsDangerousExtension(string ext)
        {
            switch (ext.ToLowerInvariant())
            {
                case ".exe": case ".dll": case ".bat": case ".cmd": case ".com": case ".ps1": case ".vbs": case ".js":
                case ".msi": case ".scr": case ".sh": case ".pdb": case ".json": case ".mirdb": case ".mirdb.bak":
                    return true;
            }
            return false;
        }

        #endregion

        #region 路径

        /// <summary>把脚本里写的路径换成 Envir 里面的完整路径。不合规返回 false，error 是给服务端日志的说明。</summary>
        public static bool TryResolve(string raw, out string full, out string error)
        {
            full = null;
            error = null;
            EnsureConfig();

            string path = (raw ?? string.Empty).Trim();
            if (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"') path = path.Substring(1, path.Length - 2).Trim();
            if (path.Length == 0) { error = "文件名是空的"; return false; }

            path = path.Replace('\\', '/');
            if (path.IndexOf(':') >= 0 || path.StartsWith("/") || path.StartsWith("~"))
            {
                error = "不能写绝对路径（" + raw + "），文件都放在服务端 Envir 目录里，写成 ..\\QuestDiary\\文件.txt 或 QuestDiary\\文件.txt";
                return false;
            }
            if (path.IndexOf('\0') >= 0) { error = "路径里有非法字符"; return false; }

            //开头的 ..\ 和 .\ 去掉：GOM 的 ..\QuestDiary 就是 Envir\QuestDiary
            while (true)
            {
                if (path.StartsWith("../")) path = path.Substring(3);
                else if (path.StartsWith("./")) path = path.Substring(2);
                else if (path.StartsWith("/")) path = path.Substring(1);
                else break;
            }
            if (path.Length == 0 || path == ".." || path == ".") { error = "没写文件名（" + raw + "）"; return false; }

            string root = Path.GetFullPath(Settings.EnvirPath);
            string rootSep = root.EndsWith(Path.DirectorySeparatorChar.ToString()) ? root : root + Path.DirectorySeparatorChar;
            string candidate;
            try
            {
                candidate = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
            }
            catch (Exception ex)
            {
                error = "路径写法不对（" + raw + "）：" + ex.Message;
                return false;
            }

            StringComparison cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!candidate.StartsWith(rootSep, cmp))
            {
                error = "路径跳出了 Envir 目录（" + raw + "），不允许";
                return false;
            }

            string ext = Path.GetExtension(candidate);
            if (string.IsNullOrEmpty(ext) || IsDangerousExtension(ext) || !AllowedExtensions.Contains(ext))
            {
                error = "扩展名 " + (string.IsNullOrEmpty(ext) ? "（没有）" : ext) + " 不让读写（" + raw + "），能用的在 Configs\\GomTriggers.ini 的 AllowedExtensions";
                return false;
            }

            full = candidate;
            return true;
        }

        #endregion

        #region 读写和缓存

        private class Entry
        {
            public List<string> Lines;
            public DateTime Time;
            public long Length;
            public Encoding Encoding;
            public bool Bom;
        }

        private static readonly Dictionary<string, Entry> _cache = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly object _lock = new object();
        private static Encoding _gbk;
        private static readonly UTF8Encoding Utf8Strict = new UTF8Encoding(false, true);
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private static Encoding Gbk
        {
            get
            {
                if (_gbk != null) return _gbk;
                try
                {
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                    _gbk = Encoding.GetEncoding("GB18030");
                }
                catch
                {
                    _gbk = Utf8NoBom;
                }
                return _gbk;
            }
        }

        /// <summary>读全部行（文件不存在 = 空列表）。返回的是缓存里的副本，可以随便改。失败返回 null。</summary>
        public static List<string> ReadLines(string full, out string error)
        {
            Entry e = Load(full, out error);
            return e == null ? null : new List<string>(e.Lines);
        }

        /// <summary>只读不改时用，省一次复制。调用方不能改返回的列表。</summary>
        public static IReadOnlyList<string> PeekLines(string full, out string error)
        {
            Entry e = Load(full, out error);
            return e?.Lines;
        }

        private static Entry Load(string full, out string error)
        {
            error = null;
            lock (_lock)
            {
                try
                {
                    if (!File.Exists(full))
                    {
                        _cache.Remove(full);
                        return new Entry { Lines = new List<string>(), Encoding = Utf8NoBom };
                    }

                    var info = new FileInfo(full);
                    if (info.Length > MaxFileKB * 1024L)
                    {
                        error = "文件太大（" + (info.Length / 1024) + "KB，上限 " + MaxFileKB + "KB）：" + full;
                        return null;
                    }

                    if (_cache.TryGetValue(full, out Entry cached) && cached.Time == info.LastWriteTimeUtc && cached.Length == info.Length)
                        return cached;

                    byte[] bytes = File.ReadAllBytes(full);
                    var entry = new Entry { Time = info.LastWriteTimeUtc, Length = info.Length };
                    string text;

                    if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                    {
                        entry.Encoding = Utf8NoBom;
                        entry.Bom = true;
                        text = Utf8NoBom.GetString(bytes, 3, bytes.Length - 3);
                    }
                    else
                    {
                        try
                        {
                            text = Utf8Strict.GetString(bytes);
                            entry.Encoding = Utf8NoBom;
                        }
                        catch (DecoderFallbackException)
                        {
                            entry.Encoding = Gbk;
                            text = Gbk.GetString(bytes);
                        }
                    }

                    entry.Lines = SplitLines(text);
                    _cache[full] = entry;
                    return entry;
                }
                catch (Exception ex)
                {
                    error = "读文件出错（" + full + "）：" + ex.Message;
                    return null;
                }
            }
        }

        public static List<string> SplitLines(string text)
        {
            var list = new List<string>((text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'));
            if (list.Count > 0 && list[list.Count - 1].Length == 0) list.RemoveAt(list.Count - 1); //最后一个换行后面不算一行
            return list;
        }

        /// <summary>整个文件写回去（保持原来的编码，换行用 \r\n）。目录没有会自动建。</summary>
        public static bool WriteLines(string full, List<string> lines, out string error, bool atomic = false)
        {
            error = null;
            lock (_lock)
            {
                try
                {
                    Encoding enc = Utf8NoBom;
                    bool bom = false;
                    if (_cache.TryGetValue(full, out Entry old)) { enc = old.Encoding; bom = old.Bom; }
                    else if (File.Exists(full))
                    {
                        Entry loaded = Load(full, out _);
                        if (loaded != null) { enc = loaded.Encoding; bom = loaded.Bom; }
                    }

                    var sb = new StringBuilder();
                    foreach (string line in lines) sb.Append(line ?? string.Empty).Append("\r\n");
                    byte[] body = enc.GetBytes(sb.ToString());

                    if (body.Length > MaxFileKB * 1024L)
                    {
                        error = "写完会超过 " + MaxFileKB + "KB，没写：" + full;
                        return false;
                    }

                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    string writePath = atomic ? $"{full}.{Guid.NewGuid():N}.tmp" : full;
                    try
                    {
                        using (var fs = new FileStream(writePath, atomic ? FileMode.CreateNew : FileMode.Create, FileAccess.Write, FileShare.Read))
                        {
                            if (bom) fs.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
                            fs.Write(body, 0, body.Length);
                        }
                        if (atomic) File.Move(writePath, full, true);
                    }
                    finally
                    {
                        if (atomic && File.Exists(writePath)) File.Delete(writePath);
                    }

                    var info = new FileInfo(full);
                    _cache[full] = new Entry { Lines = new List<string>(lines), Time = info.LastWriteTimeUtc, Length = info.Length, Encoding = enc, Bom = bom };
                    return true;
                }
                catch (Exception ex)
                {
                    error = "写文件出错（" + full + "）：" + ex.Message;
                    return false;
                }
            }
        }

        #endregion

        #region 文本行

        /// <summary>名单比较用：去掉前后空白，忽略大小写。</summary>
        public static bool SameLine(string a, string b) => string.Equals((a ?? string.Empty).Trim(), (b ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

        public static bool IsComment(string line)
        {
            string t = (line ?? string.Empty).TrimStart();
            return t.StartsWith(";") || t.StartsWith("//");
        }

        public static string[] Words(string line) => (line ?? string.Empty).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>AddTextList：没有这一行才加到末尾。返回 false = 出错。</summary>
        public static bool AddLine(string full, string text, out string error, bool atomic = false)
        {
            lock (_lock)
            {
                var lines = ReadLines(full, out error);
                if (lines == null) return false;
                if (lines.Any(l => SameLine(l, text))) return true;
                lines.Add(text);
                return WriteLines(full, lines, out error, atomic);
            }
        }

        /// <summary>DelTextList：删掉所有相同的行。</summary>
        public static bool DelLine(string full, string text, out string error, bool atomic = false)
        {
            lock (_lock)
            {
                var lines = ReadLines(full, out error);
                if (lines == null) return false;
                int removed = lines.RemoveAll(l => SameLine(l, text));
                if (removed == 0) return true;
                return WriteLines(full, lines, out error, atomic);
            }
        }

        /// <summary>AddTextListEx：写到第 row 行（从 0 数），那行原来有字就盖掉；行数不够先补空行。</summary>
        public static bool SetLine(string full, string text, int row, out string error)
        {
            var lines = ReadLines(full, out error);
            if (lines == null) return false;
            while (lines.Count <= row) lines.Add(string.Empty);
            lines[row] = text;
            return WriteLines(full, lines, out error);
        }

        /// <summary>DelText：删第 row 行（从 0 数）。keepEmpty = 留一个空行，后面的行号不变。</summary>
        public static bool DelRow(string full, int row, bool keepEmpty, out string error)
        {
            var lines = ReadLines(full, out error);
            if (lines == null) return false;
            if (row < 0 || row >= lines.Count) return true;
            if (keepEmpty) lines[row] = string.Empty;
            else lines.RemoveAt(row);
            return WriteLines(full, lines, out error);
        }

        /// <summary>CHECKTEXTLIST：一个参数 = 有一行和它相同（忽略大小写）；两个参数 = 有一行前两段分别和它们相同（区分大小写）。注释行（; //）不算。</summary>
        public static bool ContainsLine(IReadOnlyList<string> lines, string a, string b)
        {
            foreach (string line in lines)
            {
                if (IsComment(line)) continue;
                if (b == null)
                {
                    if (SameLine(line, a)) return true;
                    continue;
                }
                string[] w = Words(line);
                if (w.Length >= 2 && string.Equals(w[0], a, StringComparison.Ordinal) && string.Equals(w[1], b, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        #endregion

        #region ini

        private static bool IsSection(string line, out string name)
        {
            name = null;
            string t = (line ?? string.Empty).Trim();
            if (t.Length < 2 || t[0] != '[' || t[t.Length - 1] != ']') return false;
            name = t.Substring(1, t.Length - 2).Trim();
            return true;
        }

        private static bool IsKey(string line, string key, out string value)
        {
            value = null;
            if (IsComment(line)) return false;
            int eq = line.IndexOf('=');
            if (eq <= 0) return false;
            if (!string.Equals(line.Substring(0, eq).Trim(), key.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
            value = line.Substring(eq + 1).Trim();
            return true;
        }

        /// <summary>找到区段的头一行和结束位置（下一个区段的行号，或文件末尾）。没有返回 -1。</summary>
        private static int FindSection(IReadOnlyList<string> lines, string section, out int end)
        {
            end = -1;
            int start = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                if (!IsSection(lines[i], out string name)) continue;
                if (start >= 0) { end = i; return start; }
                if (string.Equals(name, section.Trim(), StringComparison.OrdinalIgnoreCase)) start = i;
            }
            if (start >= 0) end = lines.Count;
            return start;
        }

        public static bool IniRead(string full, string section, string key, out string value, out string error)
        {
            value = null;
            var lines = PeekLines(full, out error);
            if (lines == null) return false;
            int start = FindSection(lines, section, out int end);
            if (start < 0) return true;
            for (int i = start + 1; i < end; i++)
                if (IsKey(lines[i], key, out value)) return true;
            value = null;
            return true;
        }

        public static bool IniWrite(string full, string section, string key, string value, out string error)
        {
            var lines = ReadLines(full, out error);
            if (lines == null) return false;
            string newLine = key.Trim() + "=" + (value ?? string.Empty);

            int start = FindSection(lines, section, out int end);
            if (start < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add(string.Empty);
                lines.Add("[" + section.Trim() + "]");
                lines.Add(newLine);
                return WriteLines(full, lines, out error);
            }

            int last = start;
            for (int i = start + 1; i < end; i++)
            {
                if (IsKey(lines[i], key, out _))
                {
                    lines[i] = newLine;
                    return WriteLines(full, lines, out error);
                }
                if (lines[i].Trim().Length > 0) last = i;
            }

            lines.Insert(last + 1, newLine);
            return WriteLines(full, lines, out error);
        }

        public static bool IniDeleteKey(string full, string section, string key, out string error)
        {
            var lines = ReadLines(full, out error);
            if (lines == null) return false;
            int start = FindSection(lines, section, out int end);
            if (start < 0) return true;
            bool changed = false;
            for (int i = end - 1; i > start; i--)
            {
                if (!IsKey(lines[i], key, out _)) continue;
                lines.RemoveAt(i);
                changed = true;
            }
            return !changed || WriteLines(full, lines, out error);
        }

        public static bool IniDeleteSection(string full, string section, out string error)
        {
            var lines = ReadLines(full, out error);
            if (lines == null) return false;
            int start = FindSection(lines, section, out int end);
            if (start < 0) return true;
            lines.RemoveRange(start, end - start);
            return WriteLines(full, lines, out error);
        }

        #endregion

        #region IP 和账号名单

        public static string PlayerIP(PlayerObject player) => player?.Connection?.IPAddress ?? string.Empty;

        public static string PlayerAccount(PlayerObject player) => player?.Info?.AccountInfo?.AccountID ?? string.Empty;

        /// <summary>IP 比较：一样，或名单里写了 * 通配（192.168.1.*）。</summary>
        public static bool IpMatch(string pattern, string ip)
        {
            pattern = (pattern ?? string.Empty).Trim();
            ip = (ip ?? string.Empty).Trim();
            if (pattern.Length == 0 || ip.Length == 0) return false;
            if (pattern == "*") return true;
            if (pattern.IndexOf('*') < 0) return string.Equals(pattern, ip, StringComparison.OrdinalIgnoreCase);

            string[] p = pattern.Split('.');
            string[] v = ip.Split('.');
            if (p.Length != v.Length) return false;
            for (int i = 0; i < p.Length; i++)
            {
                if (p[i] == "*") continue;
                if (!string.Equals(p[i], v[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        /// <summary>名单里每行第一段是不是这个值（ip=true 时认通配）。</summary>
        public static bool ListHasValue(IReadOnlyList<string> lines, string value, bool ip)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (string line in lines)
            {
                if (IsComment(line)) continue;
                string[] w = Words(line);
                if (w.Length == 0) continue;
                if (ip ? IpMatch(w[0], value) : SameLine(w[0], value)) return true;
            }
            return false;
        }

        /// <summary>名单里有没有一行 “名字(或账号) IP” 和这个人对得上。</summary>
        public static bool ListHasPair(IReadOnlyList<string> lines, string name, string ip)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ip)) return false;
            foreach (string line in lines)
            {
                if (IsComment(line)) continue;
                string[] w = Words(line);
                if (w.Length < 2) continue;
                if (SameLine(w[0], name) && IpMatch(w[1], ip)) return true;
            }
            return false;
        }

        #endregion
    }
}
