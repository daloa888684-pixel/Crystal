using System.Globalization;
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 新 GOM 写法的判断流程和人物判断（claude/gom-check-flow）。完整说明见 GOM判断流程和人物判断说明.md。
    ///
    /// 判断流程
    ///   #OR                       下面的条件满足任意一个就成立（写在 #IF 的位置）
    ///   #IF(n)                    下面的条件满足任意 n 个就成立
    ///   NOT 命令 …                任何一条判断前加 NOT 取反
    ///   While 变量 比较符 数 … EndWhile    #ACT 里的循环（比较符 ? 表示 &lt;=），次数上限见 Configs/GomScript.ini
    ///   Loopgoto @页面 次数 / EndLoop      把一个页面连着跑若干次；EndLoop 提前结束
    ///   RandomGoto 母 子:@页面|子:@页面…   按写的顺序逐个按 子/母 的几率试，中了就跳过去，最多跳一个
    ///   MessageBox 文字 @确定 [@取消]      在对话框里显示文字和 确定/取消 两个按钮（不是单独弹窗）
    ///
    /// 人物判断
    ///   CHECKHP / CHECKMP 比较符 当前值 [比较符 最大值]
    ///   CHECKHPPER / CHECKMPPER 比较符 百分比 [0=百分比 1=千分比 2=万分比]
    ///   CHECKEXP 比较符 经验
    ///   CHECKDC / CHECKMC / CHECKSC 比较符 下限 [比较符 上限]
    ///   CHECKSKILL 技能名 [比较符 等级] [0|1] [存等级的变量] [存强化等级的变量]
    ///   CHECKMAGICNAME 技能名
    ///   CHECKUSEITEM 位置
    ///   CHECKITEMW 物品名 [数量]
    ///   CHECKITEMTYPE 位置 类型
    ///   CHECKITEMDURA 位置 比较符 持久 [0=当前 1=最大]
    ///   INSAFEZONE
    /// </summary>
    public partial class NPCSegment
    {
        /// <summary>0 = 原版写法（全部条件都要满足）；#OR = 1；#IF(n) = n（满足任意 n 个）。</summary>
        public int CheckNeed;

        private const string GomTag = "GOM写法";

        #region 配置 Configs/GomScript.ini（第一次用时读，文件改了自动重读）

        private static int _gomWhileLimit = 3000, _gomLoopLimit = 10000, _gomLoopDepth = 8;
        private static DateTime _gomConfigTime = DateTime.MinValue;
        private static bool _gomConfigLoaded;

        private static string GomConfigFile => Path.Combine(Settings.ConfigPath, "GomScript.ini");

        private static void GomEnsureConfig()
        {
            try
            {
                if (!File.Exists(GomConfigFile))
                {
                    if (_gomConfigLoaded) return;
                    Directory.CreateDirectory(Settings.ConfigPath);
                    File.WriteAllLines(GomConfigFile, new[]
                    {
                        "; 新 GOM 写法的判断流程命令（claude/gom-check-flow）。说明见 GOM判断流程和人物判断说明.md",
                        "; 改完不用重启，下次用到时自动重读。",
                        "; WhileLimit=一个 While 循环最多转几圈（GOM 默认 3000），到了就当条件不成立往下走，并在服务端日志提示",
                        "; LoopGotoLimit=Loopgoto 一次最多跑几遍页面",
                        "; LoopGotoDepth=Loopgoto 里再套 Loopgoto 最多几层",
                        "[Script]",
                        "WhileLimit=3000",
                        "LoopGotoLimit=10000",
                        "LoopGotoDepth=8",
                    }, new UTF8Encoding(false));
                }

                DateTime time = File.GetLastWriteTimeUtc(GomConfigFile);
                if (_gomConfigLoaded && time == _gomConfigTime) return;

                var reader = new InIReader(GomConfigFile);
                _gomWhileLimit = Math.Max(1, reader.ReadInt32("Script", "WhileLimit", 3000));
                _gomLoopLimit = Math.Max(1, reader.ReadInt32("Script", "LoopGotoLimit", 10000));
                _gomLoopDepth = Math.Max(1, reader.ReadInt32("Script", "LoopGotoDepth", 8));
                _gomConfigTime = time;
            }
            catch (Exception ex)
            {
                MessageQueue.Enqueue("读取 GomScript.ini 失败：" + ex.Message);
            }
            _gomConfigLoaded = true;
        }

        #endregion

        #region 解析

        private string GomPageKey => Page?.Key ?? Key ?? string.Empty;

        private void GomParseError(string text)
        {
            MessageQueue.Enqueue(string.Format("{0}：{1}（页面 {2}）", GomTag, text, GomPageKey));
        }

        /// <summary>NOT 命令 …：把后面那条判断照常解析，再把它标成取反。后面的命令没认出来时，这一行当作不成立。</summary>
        private bool ParseGomNot(string[] parts, string line)
        {
            if (!string.Equals(parts[0], "NOT", StringComparison.OrdinalIgnoreCase)) return false;

            string rest = line.TrimStart();
            rest = rest.Length > 3 ? rest.Substring(3).Trim() : string.Empty;

            int before = CheckList.Count;
            if (rest.Length > 0) ParseCheck(rest);

            if (CheckList.Count == before)
            {
                GomParseError("NOT 后面的命令没认出来：" + rest + "，这一行按不成立算");
                CheckList.Add(new NPCChecks(CheckType.GomCheck, "BAD"));
                return true;
            }

            for (int i = before; i < CheckList.Count; i++)
                if (CheckList[i].Type != CheckType.OldGom || CheckList[i].Params[0] != "BAD") CheckList[i].Not = !CheckList[i].Not; //参数写错的老 GOM 命令，加了 NOT 也按不成立算
            return true;
        }

        private static bool GomIsOp(string op)
        {
            return op == "?" || ScriptVars.IsCompareOp(op);
        }

        private static bool GomCompare(string op, long left, long right)
        {
            if (op == "?") op = "<="; //GOM 的 While 里 ? 表示 <=
            return ScriptVars.Compare(op, left, right);
        }

        private bool ParseGomCheck(string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            string err = null;
            string[] p = parts;

            switch (cmd)
            {
                case "CHECKHP":
                case "CHECKMP":
                case "CHECKDC":
                case "CHECKMC":
                case "CHECKSC":
                    //CHECKHP > 29 [< 41]
                    if (p.Length < 3) err = "写法是 " + cmd + " 比较符 数值 [比较符 数值]";
                    else if (!GomIsOp(p[1])) err = "比较符 " + p[1] + " 不对，能用 = != > < >= <=";
                    else if (p.Length >= 5 && !GomIsOp(p[3])) err = "第二个比较符 " + p[3] + " 不对，能用 = != > < >= <=";
                    else
                    {
                        if (p.Length >= 5) CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2], p[3], p[4]));
                        else CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2]));
                        return true;
                    }
                    break;

                case "CHECKHPPER":
                case "CHECKMPPER":
                    //CHECKHPPER > 30 [模式]
                    if (p.Length < 3) err = "写法是 " + cmd + " 比较符 百分比 [0=百分比 1=千分比 2=万分比]";
                    else if (!GomIsOp(p[1])) err = "比较符 " + p[1] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2], p.Length > 3 ? p[3] : "0")); return true; }
                    break;

                case "CHECKEXP":
                    if (p.Length < 3) err = "写法是 CHECKEXP 比较符 经验";
                    else if (!GomIsOp(p[1])) err = "比较符 " + p[1] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2])); return true; }
                    break;

                case "CHECKSKILL":
                    //CHECKSKILL 技能名 [比较符 等级] [0|1] [存等级变量] [存强化等级变量]
                    if (p.Length < 2) err = "写法是 CHECKSKILL 技能名 [比较符 等级]";
                    else if (p.Length >= 3 && !GomIsOp(p[2])) err = "比较符 " + p[2] + " 不对，能用 = != > < >= <=";
                    else if (p.Length == 3) err = "CHECKSKILL 写了比较符没写等级";
                    else
                    {
                        CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1],
                            p.Length > 2 ? p[2] : string.Empty, p.Length > 3 ? p[3] : string.Empty,
                            p.Length > 4 ? p[4] : "0", p.Length > 5 ? p[5] : string.Empty, p.Length > 6 ? p[6] : string.Empty));
                        return true;
                    }
                    break;

                case "CHECKMAGICNAME":
                    if (p.Length < 2) err = "写法是 CHECKMAGICNAME 技能名";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, "CHECKSKILL", p[1], string.Empty, string.Empty, "0", string.Empty, string.Empty)); return true; }
                    break;

                case "CHECKUSEITEM":
                    if (p.Length < 2) err = "写法是 CHECKUSEITEM 位置";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1])); return true; }
                    break;

                case "CHECKTAKEOFFITEM":
                    if (p.Length != 2) err = "写法是 CHECKTAKEOFFITEM 物品名";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1])); return true; }
                    break;

                case "CHECKTAKEONITEM":
                    if (p.Length != 2) err = "写法是 CHECKTAKEONITEM 物品名";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, "CHECKITEMW", p[1], "1")); return true; }
                    break;

                case "CHECKITEMW":
                    if (p.Length < 2) err = "写法是 CHECKITEMW 物品名 [数量]";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p.Length > 2 ? p[2] : "1")); return true; }
                    break;

                case "CHECKITEMTYPE":
                    if (p.Length < 3) err = "写法是 CHECKITEMTYPE 位置 类型";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2])); return true; }
                    break;

                case "CHECKITEMDURA":
                    if (p.Length < 4) err = "写法是 CHECKITEMDURA 位置 比较符 持久 [0=当前 1=最大]";
                    else if (!GomIsOp(p[2])) err = "比较符 " + p[2] + " 不对，能用 = != > < >= <=";
                    else { CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd, p[1], p[2], p[3], p.Length > 4 ? p[4] : "0")); return true; }
                    break;

                case "INSAFEZONE":
                    CheckList.Add(new NPCChecks(CheckType.GomCheck, cmd));
                    return true;

                default:
                    return false;
            }

            //命令认出来了但写错：报错，并且这一行按不成立算（不像原版那样直接跳过这一行）
            GomParseError(err);
            CheckList.Add(new NPCChecks(CheckType.GomCheck, "BAD"));
            return true;
        }

        private bool ParseGomAct(List<NPCActions> acts, string[] parts, string line)
        {
            string cmd = parts[0].ToUpperInvariant();
            string[] p = parts;
            if (ParseEtRoutingAct(acts, cmd, parts)) return true;

            switch (cmd)
            {
                case "ETWHILE":
                    if (p.Length is < 4 or > 5 || !GomIsOp(p[2]))
                    {
                        GomParseError("写法是 ETWHILE 变量 比较符 数值 [步长]");
                        acts.Add(new NPCActions(ActionType.GomFlow, "WHILE", "0", "<", "0", "0"));
                    }
                    else acts.Add(new NPCActions(ActionType.GomFlow, "WHILE", p[1], p[2], p[3], p.Length == 5 ? p[4] : "0"));
                    return true;

                case "ETEXITWHILE":
                    if (p.Length != 4 || !GomIsOp(p[2]))
                        GomParseError("写法是 ETEXITWHILE 变量 比较符 数值");
                    else acts.Add(new NPCActions(ActionType.GomFlow, "ETEXITWHILE", p[1], p[2], p[3]));
                    return true;

                case "ETLOOPGOTO":
                    if (p.Length is not (2 or 3) || !GameConvenience.IsLabel(p[1]))
                        GomParseError("写法是 ETLOOPGOTO @页面 [次数]");
                    else acts.Add(new NPCActions(ActionType.GomFlow, "ETLOOPGOTO", p[1], p.Length == 3 ? p[2] : "1"));
                    return true;

                case "WHILE":
                    if (p.Length < 4 || !GomIsOp(p[2]))
                    {
                        GomParseError("写法是 While 变量 比较符 数值（比较符 ? 表示 <=），这个循环不会执行");
                        acts.Add(new NPCActions(ActionType.GomFlow, "WHILE", "0", "<", "0")); //占位，保证和 EndWhile 配对
                        return true;
                    }
                    acts.Add(new NPCActions(ActionType.GomFlow, "WHILE", p[1], p[2], p[3]));
                    return true;

                case "ETENDWHILE":
                case "ENDWHILE":
                    acts.Add(new NPCActions(ActionType.GomFlow, "ENDWHILE"));
                    return true;

                case "LOOPGOTO":
                    if (p.Length < 2) { GomParseError("写法是 Loopgoto @页面 次数"); return true; }
                    acts.Add(new NPCActions(ActionType.GomFlow, "LOOPGOTO", p[1], p.Length > 2 ? p[2] : "1"));
                    return true;

                case "ENDLOOP":
                    acts.Add(new NPCActions(ActionType.GomFlow, "ENDLOOP"));
                    return true;

                case "RANDOMGOTO":
                    {
                        //RandomGoto 100 10:@触发1|50:@触发2|100:@触发3（中间有空格也行）
                        if (p.Length < 3) { GomParseError("写法是 RandomGoto 母 子:@页面|子:@页面…"); return true; }
                        var list = new List<string> { "RANDOMGOTO", p[1] };
                        foreach (var pair in GomRandomPairs(p))
                        {
                            list.Add(pair.Key);
                            list.Add(pair.Value);
                        }
                        if (list.Count == 2) { GomParseError("RandomGoto 里没有 子:@页面"); return true; }
                        acts.Add(new NPCActions(ActionType.GomFlow, list.ToArray()));
                        return true;
                    }

                case "MESSAGEBOX":
                    {
                        //MessageBox 文字 @确定 [@取消]：从最后往前收 @ 开头的词当页面，其余是文字
                        int end = p.Length;
                        var pages = new List<string>();
                        while (end > 1 && p[end - 1].StartsWith("@") && pages.Count < 2)
                        {
                            pages.Insert(0, p[end - 1]);
                            end--;
                        }
                        string text = string.Join(" ", p, 1, Math.Max(0, end - 1));
                        if (text.Length == 0 && pages.Count == 0) { GomParseError("写法是 MessageBox 文字 @确定 @取消"); return true; }
                        acts.Add(new NPCActions(ActionType.GomFlow, "MESSAGEBOX", text, pages.Count > 0 ? pages[0] : string.Empty, pages.Count > 1 ? pages[1] : string.Empty));
                        return true;
                    }
            }

            return false;
        }

        /// <summary>RandomGoto 的 子:@页面 列表（parts[2] 以后，用 | / 或空格隔开）。NPCScript 解析跳转页面时也用。</summary>
        public static List<KeyValuePair<string, string>> GomRandomPairs(string[] parts)
        {
            var list = new List<KeyValuePair<string, string>>();
            for (int i = 2; i < parts.Length; i++)
            {
                foreach (string item in parts[i].Split(new[] { '|', '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = item.IndexOfAny(new[] { ':', '：' });
                    if (colon <= 0 || colon >= item.Length - 1) continue;
                    string page = item.Substring(colon + 1).Trim();
                    if (!page.StartsWith("@")) page = "@" + page;
                    list.Add(new KeyValuePair<string, string>(item.Substring(0, colon).Trim(), page));
                }
            }
            return list;
        }

        #endregion

        #region 判断

        private bool GomLong(string text, out long value)
        {
            return long.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private bool GomCmp(string op, long left, string rightText, string what)
        {
            if (!GomLong(rightText, out long right))
            {
                GomParseError(what + " 的数值 \"" + rightText + "\" 不是整数");
                return false;
            }
            return GomCompare(op, left, right);
        }

        private bool RunGomCheck(PlayerObject player, List<string> p)
        {
            switch (p[0])
            {
                case "BAD":
                    return false;

                case "CHECKHP":
                case "CHECKMP":
                case "CHECKDC":
                case "CHECKMC":
                case "CHECKSC":
                    {
                        long first, second;
                        switch (p[0])
                        {
                            case "CHECKHP": first = player.HP; second = player.Stats[Stat.HP]; break;
                            case "CHECKMP": first = player.MP; second = player.Stats[Stat.MP]; break;
                            case "CHECKDC": first = player.Stats[Stat.MinDC]; second = player.Stats[Stat.MaxDC]; break;
                            case "CHECKMC": first = player.Stats[Stat.MinMC]; second = player.Stats[Stat.MaxMC]; break;
                            default: first = player.Stats[Stat.MinSC]; second = player.Stats[Stat.MaxSC]; break;
                        }
                        if (!GomCmp(p[1], first, p[2], p[0])) return false;
                        if (p.Count >= 5 && !GomCmp(p[3], second, p[4], p[0])) return false;
                        return true;
                    }

                case "CHECKHPPER":
                case "CHECKMPPER":
                    {
                        long cur = p[0] == "CHECKHPPER" ? player.HP : player.MP;
                        long max = p[0] == "CHECKHPPER" ? player.Stats[Stat.HP] : player.Stats[Stat.MP];
                        long scale = p[3].Trim() == "1" ? 1000 : p[3].Trim() == "2" ? 10000 : 100;
                        if (!GomLong(p[2], out long want)) { GomParseError(p[0] + " 的百分比 \"" + p[2] + "\" 不是整数"); return false; }
                        if (max <= 0) { cur = 0; max = 1; }
                        //当前/最大 和 want/scale 比：交叉相乘，不丢小数
                        return GomCompare(p[1], cur * scale, want * max);
                    }

                case "CHECKEXP":
                    return GomCmp(p[1], player.Experience, p[2], "CHECKEXP");

                case "CHECKSKILL":
                    {
                        UserMagic magic = GomFindMagic(player, p[1]);
                        bool enhanced = p[4].Trim() == "1";
                        long level = magic == null ? 0 : enhanced ? 0 : magic.Level; //雄哥引擎没有强化技能，强化等级一律按 0

                        if (magic != null)
                        {
                            if (p[5].Length > 0 && ScriptVars.TryParseTarget(p[5], out ScriptVars.VarRef v1) && !v1.IsString) ScriptVars.SetInt(player, v1, magic.Level);
                            if (p[6].Length > 0 && ScriptVars.TryParseTarget(p[6], out ScriptVars.VarRef v2) && !v2.IsString) ScriptVars.SetInt(player, v2, 0);
                        }

                        if (magic == null) return false; //没学过：不管怎么比都不成立
                        if (p[2].Length == 0) return true;
                        return GomCmp(p[2], level, p[3], "CHECKSKILL");
                    }

                case "CHECKUSEITEM":
                    {
                        int slot = GomSlot(player, p[1]);
                        return slot >= 0 && player.Info.Equipment[slot] != null;
                    }

                case "CHECKTAKEOFFITEM":
                    if (!ScriptTriggers.TryGetArg(player, ScriptTriggers.EtTakeOffMark, out _)) return false;
                    ScriptTriggers.TryGetArg(player, "ITEMCODE", out string takeOffCode);
                    ScriptTriggers.TryGetArg(player, "ITEMNAME", out string takeOffName);
                    return string.Equals(p[1], takeOffCode, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p[1], takeOffName, StringComparison.OrdinalIgnoreCase);

                case "CHECKITEMW":
                    {
                        if (!GomLong(p[2], out long need) || need < 1) need = 1;
                        long have = 0;
                        bool takes = TakesWorn();
                        for (int at = 0; at < player.Info.Equipment.Length; at++)
                        {
                            UserItem item = player.Info.Equipment[at];
                            if (item != null && GomItemNameMatch(item, p[1]) && (!takes || player.CanTakeWorn(at))) have += Math.Max((ushort)1, item.Count);
                        }
                        return have >= need;
                    }

                case "CHECKITEMTYPE":
                    {
                        int slot = GomSlot(player, p[1]);
                        if (slot < 0 || player.Info.Equipment[slot] == null) return false;
                        ItemType? type = GomItemType(p[2]);
                        if (type == null) { GomParseError("CHECKITEMTYPE 的类型 \"" + p[2] + "\" 认不出"); return false; }
                        return player.Info.Equipment[slot].Info.Type == type.Value;
                    }

                case "CHECKITEMDURA":
                    {
                        int slot = GomSlot(player, p[1]);
                        if (slot < 0 || player.Info.Equipment[slot] == null) return false;
                        UserItem item = player.Info.Equipment[slot];
                        long dura = p[4].Trim() == "1" ? item.MaxDura : item.CurrentDura;
                        return GomCmp(p[2], dura, p[3], "CHECKITEMDURA");
                    }

                case "INSAFEZONE":
                    return player.InSafeZone;
            }

            return false;
        }

        /// <summary>按技能名找：认枚举名（Thrusting）、数据库技能名、底板汉化后的中文名。</summary>
        private static UserMagic GomFindMagic(PlayerObject player, string name)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            bool isEnum = Enum.TryParse(name, true, out Spell spell) && !int.TryParse(name, out _);

            foreach (UserMagic magic in player.Info.Magics)
            {
                if (magic == null) continue;
                if (isEnum && magic.Spell == spell) return magic;
                if (magic.Info == null) continue;
                if (string.Equals(magic.Info.Name, name, StringComparison.OrdinalIgnoreCase)) return magic;
                if (string.Equals(DisplayNames.Magic(magic.Info.Name), name, StringComparison.OrdinalIgnoreCase)) return magic;
            }
            return null;
        }

        private static bool GomItemNameMatch(UserItem item, string name)
        {
            if (item?.Info == null) return false;
            name = (name ?? string.Empty).Trim().Trim('"');
            return string.Equals(item.Info.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Info.FriendlyName, name, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 装备位置。数字按 GOM 的位置号：0衣服 1武器 2照明物 3项链 4头盔 5右手镯 6左手镯 7右戒指 8左戒指 9护身符 10腰带 11鞋子 12宝石
        /// 13斗笠 14军鼓 15马牌(坐骑) 16盾牌（13/14/16 要在装备栏扩展里配了同名的位置才有）。
        /// 文字按雄哥引擎的位置名：武器、衣服、头盔…，以及装备栏扩展的位置名（扩展1、斗笠…）。
        /// </summary>
        public static int GomSlot(PlayerObject player, string text)
        {
            text = (text ?? string.Empty).Trim().Trim('"');
            int slot;

            if (int.TryParse(text, out int gom))
            {
                switch (gom)
                {
                    case 0: slot = (int)EquipmentSlot.Armour; break;
                    case 1: slot = (int)EquipmentSlot.Weapon; break;
                    case 2: slot = (int)EquipmentSlot.Torch; break;
                    case 3: slot = (int)EquipmentSlot.Necklace; break;
                    case 4: slot = (int)EquipmentSlot.Helmet; break;
                    case 5: slot = (int)EquipmentSlot.BraceletR; break;
                    case 6: slot = (int)EquipmentSlot.BraceletL; break;
                    case 7: slot = (int)EquipmentSlot.RingR; break;
                    case 8: slot = (int)EquipmentSlot.RingL; break;
                    case 9: slot = (int)EquipmentSlot.Amulet; break;
                    case 10: slot = (int)EquipmentSlot.Belt; break;
                    case 11: slot = (int)EquipmentSlot.Boots; break;
                    case 12: slot = (int)EquipmentSlot.Stone; break;
                    case 13: slot = StrengthenSystem.ParseSlot("斗笠"); break;
                    case 14: slot = StrengthenSystem.ParseSlot("军鼓"); break;
                    case 15: slot = (int)EquipmentSlot.Mount; break;
                    case 16: slot = StrengthenSystem.ParseSlot("盾牌"); break;
                    case 17: slot = ExtraEquipTable.Current.FirstSlotFor(ItemType.FashionArmour); break;
                    case 18: slot = ExtraEquipTable.Current.FirstSlotFor(ItemType.FashionWeapon); break;
                    default: slot = -1; break;
                }
            }
            else slot = StrengthenSystem.ParseSlot(text);

            if (slot < 0 || player?.Info?.Equipment == null || slot >= player.Info.Equipment.Length) return -1;
            return slot;
        }

        /// <summary>物品类型：GOM 的 StdMode 数字、雄哥引擎类型英文名（Weapon）、或中文（武器 衣服 头盔 项链 手镯 戒指 护身符 腰带 鞋子 宝石 照明物 坐骑）。</summary>
        public static ItemType? GomItemType(string text)
        {
            text = (text ?? string.Empty).Trim().Trim('"');
            if (int.TryParse(text, out int std))
            {
                switch (std)
                {
                    case 5: case 6: return ItemType.Weapon;
                    case 10: case 11: return ItemType.Armour;
                    case 66: case 67: return ItemType.FashionArmour;
                    case 68: case 69: return ItemType.FashionWeapon;
                    case 15: return ItemType.Helmet;
                    case 19: case 20: case 21: return ItemType.Necklace;
                    case 22: case 23: return ItemType.Ring;
                    case 24: case 26: return ItemType.Bracelet;
                    case 25: return ItemType.Amulet;
                    case 28: return ItemType.Mount;
                    case 30: return ItemType.Torch;
                    case 52: return ItemType.Boots;
                    case 53: return ItemType.Stone;
                    case 54: return ItemType.Belt;
                    default: return null;
                }
            }

            switch (text)
            {
                case "武器": return ItemType.Weapon;
                case "衣服": case "盔甲": return ItemType.Armour;
                case "头盔": return ItemType.Helmet;
                case "项链": return ItemType.Necklace;
                case "手镯": return ItemType.Bracelet;
                case "戒指": return ItemType.Ring;
                case "护身符": return ItemType.Amulet;
                case "腰带": return ItemType.Belt;
                case "鞋子": case "靴子": return ItemType.Boots;
                case "宝石": return ItemType.Stone;
                case "照明物": case "火把": return ItemType.Torch;
                case "坐骑": case "马牌": return ItemType.Mount;
            }

            if (Enum.TryParse(text, true, out ItemType t) && Enum.IsDefined(typeof(ItemType), t)) return t;
            return null;
        }

        #endregion

        #region 动作

        /// <summary>
        /// While / EndWhile / Loopgoto / EndLoop / RandomGoto / MessageBox。
        /// i 是 Act 循环里的下标，While 和 EndWhile 靠改它来跳；whileCount 记每个 While 本次转了几圈。
        /// </summary>
        private void RunGomFlowAct(PlayerObject player, IList<NPCActions> acts, ref int i, List<string> p, ref Dictionary<int, int> whileCount)
        {
            switch (p[0])
            {
                case "WHILE":
                    {
                        GomEnsureConfig();
                        whileCount ??= new Dictionary<int, int>();
                        whileCount.TryGetValue(i, out int turns);

                        bool ok = false;
                        bool et = p.Count == 5;
                        string left = et ? EtHumanValue(player, p[1]) : ScriptVars.ResolveValue(player, p[1]).Trim();
                        string right = et ? EtHumanValue(player, p[3]) : ScriptVars.ResolveValue(player, p[3]).Trim();
                        if (!GomLong(left, out long l)) GomParseError("While 的变量 " + p[1] + " 的值 \"" + left + "\" 不是整数，循环不执行");
                        else if (!GomLong(right, out long r)) GomParseError("While 的数值 \"" + right + "\" 不是整数，循环不执行");
                        else if (turns >= _gomWhileLimit) GomParseError("While 转满 " + _gomWhileLimit + " 圈还没结束，强制跳出（上限在 Configs/GomScript.ini 的 WhileLimit）");
                        else ok = GomCompare(p[2], l, r);

                        if (ok)
                        {
                            whileCount[i] = turns + 1;
                            return;
                        }

                        whileCount.Remove(i);
                        int end = GomMatchEndWhile(acts, i);
                        i = end < 0 ? acts.Count : end; //没写 EndWhile：后面的都不执行
                    }
                    break;

                case "ENDWHILE":
                    {
                        int start = GomMatchWhile(acts, i);
                        if (start < 0) break;
                        var header = acts[start].Params;
                        if (header.Count == 5 && !StepEtWhile(player, header))
                        {
                            whileCount?.Remove(start);
                            break;
                        }
                        i = start - 1;
                    }
                    break;

                case "ETEXITWHILE":
                    {
                        int start = GomMatchWhile(acts, i);
                        if (start < 0 || acts[start].Params.Count != 5 ||
                            !GomLong(EtHumanValue(player, p[1]), out long left) ||
                            !GomLong(EtHumanValue(player, p[3]), out long right) || !GomCompare(p[2], left, right)) break;
                        whileCount?.Remove(start);
                        int end = GomMatchEndWhile(acts, start);
                        i = end >= 0 ? end : acts.Count;
                    }
                    break;

                case "ETLOOPGOTO":
                    GomLoopGoto(player, p[1], EtHumanValue(player, p[2]), et: true);
                    break;

                case "GOTOLABEL":
                case "GOTOLABELEX":
                case "HCALL":
                    RouteEtLabel(player, p);
                    break;

                case "LOOPGOTO":
                    GomLoopGoto(player, p[1], p[2]);
                    break;

                case "ENDLOOP":
                    if (player.NPCData.TryGetValue("GomLoopDepth", out object depthObj) && depthObj is int depth && depth > 0)
                        player.NPCData["GomEndLoop" + depth] = true;
                    break;

                case "RANDOMGOTO":
                    {
                        if (!GomLong(p[1], out long total) || total <= 0) { GomParseError("RandomGoto 的随机数(母) \"" + p[1] + "\" 不对"); break; }
                        for (int k = 2; k + 1 < p.Count; k += 2)
                        {
                            if (!GomLong(p[k], out long chance)) continue;
                            if (chance <= 0) continue;
                            if (chance < total && Envir.Random.Next(0, (int)Math.Min(total, int.MaxValue)) >= chance) continue;

                            string page = p[k + 1];
                            ScriptRun.Queue(player, new DelayedAction(DelayedType.NPC, -1, player.NPCObjectID, player.NPCScriptID, "[" + page + "]"));
                            break;
                        }
                    }
                    break;

                case "MESSAGEBOX":
                    {
                        if (p[1].Length > 0)
                            foreach (string row in p[1].Split(new[] { "\\" }, StringSplitOptions.None))
                                player.NPCSpeech.Add(row);
                        player.NPCSpeech.Add(" ");

                        var sb = new StringBuilder("        ");
                        if (p[2].Length > 0) sb.Append("<确定/").Append(p[2]).Append('>');
                        if (p[3].Length > 0) sb.Append("        <取消/").Append(p[3]).Append('>');
                        if (p[2].Length == 0 && p[3].Length == 0) sb.Append("<确定/@exit>");
                        player.NPCSpeech.Add(sb.ToString());
                    }
                    break;
            }
        }

        private bool StepEtWhile(PlayerObject player, IReadOnlyList<string> header)
        {
            string name = header[1];
            bool temporary = IsEtTemporaryVar(name) && char.ToUpperInvariant(name[0]) == 'N';
            ScriptVars.VarRef variable = default;
            if (!temporary && (!SLVarRef(player, name, out variable) || variable.IsString)) return true;
            if (!GomLong(EtHumanValue(player, name), out long value) ||
                !GomLong(EtHumanValue(player, header[4]), out long step)) return false;
            try
            {
                long next = checked(value + step);
                if (temporary) SetEtHumanValue(player, name, next.ToString(System.Globalization.CultureInfo.InvariantCulture));
                else ScriptVars.SetInt(player, variable, next);
                return true;
            }
            catch (OverflowException)
            {
                GomParseError("ETWHILE 的循环变量已超出整数范围");
                return false;
            }
        }

        private static bool GomFlowIs(NPCActions act, string name)
        {
            return act.Type == ActionType.GomFlow && act.Params.Count > 0 && act.Params[0] == name;
        }

        private static int GomMatchEndWhile(IList<NPCActions> acts, int whileIndex)
        {
            int level = 0;
            for (int k = whileIndex + 1; k < acts.Count; k++)
            {
                if (GomFlowIs(acts[k], "WHILE")) level++;
                else if (GomFlowIs(acts[k], "ENDWHILE"))
                {
                    if (level == 0) return k;
                    level--;
                }
            }
            return -1;
        }

        private static int GomMatchWhile(IList<NPCActions> acts, int endIndex)
        {
            int level = 0;
            for (int k = endIndex - 1; k >= 0; k--)
            {
                if (GomFlowIs(acts[k], "ENDWHILE")) level++;
                else if (GomFlowIs(acts[k], "WHILE"))
                {
                    if (level == 0) return k;
                    level--;
                }
            }
            return -1;
        }

        /// <summary>Loopgoto @页面 次数：当场把这个页面（同一个 NPC 脚本里）连着跑若干次，跑完接着执行下一行。</summary>
        private void GomLoopGoto(PlayerObject player, string pageName, string countText, bool et = false)
        {
            GomEnsureConfig();

            if (!GomLong(countText, out long count) || et && count <= 0) count = 1;
            if (count <= 0) return; //写了 0 或负数就是一次也不跑
            if (count > _gomLoopLimit)
            {
                GomParseError("Loopgoto 次数 " + count + " 超过上限 " + _gomLoopLimit + "，只跑 " + _gomLoopLimit + " 次（上限在 Configs/GomScript.ini 的 LoopGotoLimit）");
                count = _gomLoopLimit;
            }

            int depth = player.NPCData.TryGetValue("GomLoopDepth", out object d) && d is int di ? di : 0;
            if (depth >= _gomLoopDepth)
            {
                GomParseError("Loopgoto 套了超过 " + _gomLoopDepth + " 层，这次不跑（上限在 Configs/GomScript.ini 的 LoopGotoDepth）");
                return;
            }

            string name = pageName.Trim().Trim('[', ']');
            if (!name.StartsWith("@")) name = "@" + name;
            string key = "[" + name + "]";

            NPCScript script;
            try { script = NPCScript.Get(player.NPCScriptID); }
            catch (KeyNotFoundException) { script = null; }
            NPCPage page = et ? script?.FindEtFlowPage(key) : script?.NPCPages.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            if (page == null)
            {
                GomParseError("Loopgoto 找不到页面 " + key + "（要和 Loopgoto 写在同一个 NPC 脚本里）");
                return;
            }

            depth++;
            string endKey = "GomEndLoop" + depth;
            player.NPCData["GomLoopDepth"] = depth;
            player.NPCData.Remove(endKey);

            try
            {
                for (long n = 0; n < count; n++)
                {
                    ScriptRun.Step(); // 空页转圈也要数
                    NPCScript.RunSegments(page, segment => segment.Check(player));

                    if (player.NPCData.ContainsKey(endKey)) break;
                }
            }
            finally
            {
                player.NPCData.Remove(endKey);
                if (depth <= 1) player.NPCData.Remove("GomLoopDepth");
                else player.NPCData["GomLoopDepth"] = depth - 1;
            }
        }

        #endregion
    }
}
