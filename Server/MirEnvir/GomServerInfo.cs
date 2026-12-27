using System.Globalization;
using System.Text;

namespace Server.MirEnvir
{
    /// <summary>
    /// 老 GOM 脚本要用、引擎里没有的两份小资料，都放在新文件里，改完几秒内自动重读：
    ///   Configs\GomServerInfo.ini  QQ、电话、网址这些对话变量
    ///   Configs\GomIds.txt         GOM 的技能号、物品号对应哪个技能、哪件物品
    /// </summary>
    internal static class GomServerInfo
    {
        private static MessageQueue MessageQueue => MessageQueue.Instance;
        internal static string InfoFile => Path.Combine(Settings.ConfigPath, "GomServerInfo.ini");
        internal static string IdFile => Path.Combine(Settings.ConfigPath, "GomIds.txt");

        private static readonly Dictionary<string, string> Info = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<Spell, List<int>> _spells = new();
        private static HashSet<int> _spellIds = new();
        private static Dictionary<int, List<int>> _items = new();
        private static long _nextInfoCheck, _nextIdCheck;
        private static DateTime _infoTime, _idTime;
        private static bool _idsBound, _triedBound;
        private static HashSet<int> _itemOwned = new(); //对照表里已经有主的物品号

        #region 对话变量

        private static readonly (string Key, string Default, string Note)[] InfoKeys =
        {
            ("GameGoldName", "元宝", "<$GAMEGOLDNAME> 元宝叫什么"), ("QQ", "", "<$QQ> 客服 QQ"), ("Phone", "", "<$PHONE> 客服电话"),
            ("WebSite", "", "<$WEBSITE> 网站"), ("BbsSite", "", "<$BBSSITE> 论坛"), ("ClientDownload", "", "<$CLIENTDOWNLOAD> 客户端下载地址"),
        };

        /// <summary>没填就是空。</summary>
        internal static string Text(string key)
        {
            long now = Environment.TickCount64;
            lock (Info)
            {
                if (now >= _nextInfoCheck)
                {
                    _nextInfoCheck = now + 5000;
                    ReadInfo();
                }
                return Info.GetValueOrDefault(key, string.Empty);
            }
        }

        private static void ReadInfo()
        {
            try
            {
                if (!File.Exists(InfoFile))
                {
                    Directory.CreateDirectory(Settings.ConfigPath);
                    File.WriteAllLines(InfoFile, new[] { "; 老 GOM 脚本里的服务器资料变量。没填就显示空，改完几秒内生效。", "[Info]" }
                        .Concat(InfoKeys.SelectMany(k => new[] { "; " + k.Note, k.Key + "=" + k.Default })), new UTF8Encoding(true));
                }
                DateTime time = File.GetLastWriteTimeUtc(InfoFile);
                if (time == _infoTime) return;
                var lines = GomTextFiles.ReadLines(InfoFile, out string error);
                if (lines == null)
                {
                    MessageQueue.Enqueue("服务器资料：" + error);
                    return;
                }
                _infoTime = time;
                Info.Clear();
                foreach (string line in lines)
                {
                    int at = line.IndexOf('=');
                    if (at > 0 && !GomTextFiles.IsComment(line)) Info[line[..at].Trim()] = line[(at + 1)..].Trim();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Enqueue("服务器资料：GomServerInfo.ini 读取失败 " + ex.Message);
            }
        }

        #endregion

        #region 技能号和物品号

        //1 到 33 是传奇一直没变过的编号。后面的各个版本不一样，让用的人自己填，不猜
        private static readonly Spell[] ClassicSpells =
        {
            Spell.FireBall, Spell.Healing, Spell.Fencing, Spell.SpiritSword, Spell.GreatFireBall, Spell.Poisoning, Spell.Slaying,
            Spell.Repulsion, Spell.HellFire, Spell.Lightning, Spell.ThunderBolt, Spell.Thrusting, Spell.SoulFireBall, Spell.SoulShield,
            Spell.BlessedArmour, Spell.TrapHexagon, Spell.SummonSkeleton, Spell.Hiding, Spell.MassHiding, Spell.ElectricShock,
            Spell.Teleport, Spell.FireWall, Spell.FireBang, Spell.ThunderStorm, Spell.HalfMoon, Spell.FlamingSword, Spell.ShoulderDash,
            Spell.Revelation, Spell.MassHealing, Spell.SummonShinsu, Spell.MagicShield, Spell.TurnUndead, Spell.IceStorm,
        };

        internal static IReadOnlyList<int> SpellIds(Spell spell)
        {
            EnsureIds();
            return _spells.TryGetValue(spell, out var ids) ? ids : Array.Empty<int>();
        }

        internal static bool KnowsSpell(int id)
        {
            EnsureIds();
            return _spellIds.Contains(id);
        }

        /// <summary>
        /// 物品的 GOM 编号。对照表里没有这件时用引擎自己的编号，和 [@PickUpItem编号] 一样；
        /// 但这个号在对照表里已经给了别的物品，就没有编号，不然扔便宜货也会响贵重物品的页。
        /// </summary>
        internal static IReadOnlyList<int> ItemIds(ItemInfo info)
        {
            EnsureIds();
            return _items.TryGetValue(info.Index, out var ids) ? ids : _itemOwned.Contains(info.Index) ? Array.Empty<int>() : new[] { info.Index };
        }

        /// <summary>对照表里写了 0 号物品时，[@DropItem0] 就只指那一件；没写就是扔什么都触发。</summary>
        internal static bool ZeroIsAnyItem
        {
            get
            {
                EnsureIds();
                return !_items.Values.Any(ids => ids.Contains(0));
            }
        }

        private static void EnsureIds()
        {
            long now = Environment.TickCount64;
            bool database = Envir.Main.ItemInfoList.Count > 0; //数据库读进来之前认不出名字，读完再对一次
            if (now < _nextIdCheck && _triedBound == database) return;
            _nextIdCheck = now + 5000;
            _triedBound = database;
            try
            {
                if (!File.Exists(IdFile)) WriteDefaultIds();
                DateTime time = File.GetLastWriteTimeUtc(IdFile);
                if (time == _idTime && _idsBound == database) return;
                if (!ReadIds(database)) return; //没读成：留着旧表，几秒后再试
                _idTime = time;
                _idsBound = database;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Enqueue("编号对照：GomIds.txt 读取失败 " + ex.Message);
            }
        }

        private static bool ReadIds(bool report)
        {
            var spells = new Dictionary<int, Spell>();
            for (int i = 0; i < ClassicSpells.Length; i++) spells[i + 1] = ClassicSpells[i];
            var items = new Dictionary<int, List<int>>();
            var known = new HashSet<int>(spells.Keys);

            var lines = GomTextFiles.ReadLines(IdFile, out string error);
            if (lines == null)
            {
                MessageQueue.Enqueue("编号对照：GomIds.txt 没读成，先用原来的对照表，几秒后再试。" + error);
                if (_spells.Count > 0) return false;
                lines = new List<string>(); //第一次就没读成：至少认得 1 到 33 号
                error ??= string.Empty;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == ';' || line.StartsWith("//", StringComparison.Ordinal)) continue;
                string[] c = line.Split(new[] { ' ', '\t' }, 3, StringSplitOptions.RemoveEmptyEntries);
                string bad = null;
                if (c.Length < 3 || !int.TryParse(c[1], NumberStyles.None, CultureInfo.InvariantCulture, out int id)) bad = "要写成 技能 58 流星火雨 或 物品 120 屠龙";
                else if (c[0] == "技能")
                {
                    known.Add(id);
                    if (FindSpell(c[2].Trim()) is { } spell) spells[id] = spell;
                    else bad = $"找不到技能“{c[2]}”";
                }
                else if (c[0] == "物品")
                {
                    ItemInfo info = Envir.Main.GetItemInfo(c[2].Trim(), out _);
                    if (info == null) bad = $"找不到物品“{c[2]}”，或者有重名";
                    else if (items.TryGetValue(info.Index, out var ids)) ids.Add(id);
                    else items[info.Index] = new List<int> { id };
                }
                else bad = "第一列要写 技能 或 物品";
                if (bad != null && report) MessageQueue.Enqueue($"编号对照：GomIds.txt 第 {i + 1} 行没用上，{bad}：{line}");
            }
            _spells = spells.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.Select(p => p.Key).ToList());
            _spellIds = known;
            _items = items;
            _itemOwned = items.Values.SelectMany(ids => ids).ToHashSet();
            return error == null;
        }

        internal static Spell? FindSpell(string name)
        {
            foreach (var magic in Envir.Main.MagicInfoList)
                if (name.Equals(magic.Name, StringComparison.OrdinalIgnoreCase) || name.Equals(DisplayNames.Magic(magic.Name), StringComparison.OrdinalIgnoreCase)) return magic.Spell;
            return Enum.TryParse(name, true, out Spell spell) && Enum.IsDefined(spell) && !char.IsDigit(name[0]) ? spell : null;
        }

        private static void WriteDefaultIds()
        {
            Directory.CreateDirectory(Settings.ConfigPath);
            File.WriteAllLines(IdFile, new[]
            {
                "; GOM 版本里的技能号、物品号，对应引擎里的哪个技能、哪件物品。改完几秒内生效。",
                "; 用在 [@MagSelfFunc技能号]、[@MagTagFunc技能号]、[@MagTagFuncEx技能号]、[@MagMonFunc技能号]、[@DropItem物品号]。",
                ";",
                "; 技能 1 到 33（火球术到冰咆哮）引擎已经认识，不用写。34 以后各个版本编号不一样，照版本 Magic.DB 里的 MagID 填：",
                ";技能 58 流星火雨",
                ";",
                "; 物品号照版本 StdItems.DB 里的 Idx 填。没写的物品用引擎自己的编号：",
                ";物品 120 屠龙",
            }, new UTF8Encoding(true));
        }

        #endregion
    }
}
