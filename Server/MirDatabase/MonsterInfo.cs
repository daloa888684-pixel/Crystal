using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirDatabase
{
    public class MonsterInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        protected static Envir EditEnvir
        {
            get { return Envir.Edit; }
        }

        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public int Index;
        public string Name = string.Empty;

        public Monster Image;
        public byte AI, Effect, ViewRange = 7, CoolEye;
        public ushort Level;

        public byte Light;

        public ushort AttackSpeed = 2500, MoveSpeed = 1800;
        public uint Experience;

        public string DropPath = "";
        
        public List<DropInfo> Drops = new List<DropInfo>();

        public bool CanTame = true, CanPush = true, AutoRev = true, Undead = false;
        public bool CanRecall = false;
        public bool IsBoss = false;

        public bool HasSpawnScript;
        public bool HasDieScript;

        public Stats Stats;

        public MonsterInfo()
        {
            Stats = new Stats();
        }

        public MonsterInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();
            Name = reader.ReadString();

            Image = (Monster) reader.ReadUInt16();
            AI = reader.ReadByte();
            Effect = reader.ReadByte();

            if (Envir.LoadVersion < 62)
            {
                Level = (ushort)reader.ReadByte();
            }
            else
            {
                Level = reader.ReadUInt16();
            }

            ViewRange = reader.ReadByte();
            CoolEye = reader.ReadByte();

            if (Envir.LoadVersion > 84)
            {
                Stats = new Stats(reader);
            }

            if (Envir.LoadVersion <= 84)
            {
                Stats = new Stats();
                Stats[Stat.HP] = (int)reader.ReadUInt32(); //Monster form prevented greater than ushort, so this should never overflow.
            }

            if (Envir.LoadVersion < 62)
            {
                Stats[Stat.MinAC] = reader.ReadByte();
                Stats[Stat.MaxAC] = reader.ReadByte();
                Stats[Stat.MinMAC] = reader.ReadByte();
                Stats[Stat.MaxMAC] = reader.ReadByte();
                Stats[Stat.MinDC] = reader.ReadByte();
                Stats[Stat.MaxDC] = reader.ReadByte();
                Stats[Stat.MinMC] = reader.ReadByte();
                Stats[Stat.MaxMC] = reader.ReadByte();
                Stats[Stat.MinSC] = reader.ReadByte();
                Stats[Stat.MaxSC] = reader.ReadByte();
            }
            else
            {
                if (Envir.LoadVersion <= 84)
                {
                    Stats[Stat.MinAC] = reader.ReadUInt16();
                    Stats[Stat.MaxAC] = reader.ReadUInt16();
                    Stats[Stat.MinMAC] = reader.ReadUInt16();
                    Stats[Stat.MaxMAC] = reader.ReadUInt16();
                    Stats[Stat.MinDC] = reader.ReadUInt16();
                    Stats[Stat.MaxDC] = reader.ReadUInt16();
                    Stats[Stat.MinMC] = reader.ReadUInt16();
                    Stats[Stat.MaxMC] = reader.ReadUInt16();
                    Stats[Stat.MinSC] = reader.ReadUInt16();
                    Stats[Stat.MaxSC] = reader.ReadUInt16();
                }
            }

            if (Envir.LoadVersion <= 84)
            {
                Stats[Stat.Accuracy] = reader.ReadByte();
                Stats[Stat.Agility] = reader.ReadByte();
            }

            Light = reader.ReadByte();

            AttackSpeed = reader.ReadUInt16();
            MoveSpeed = reader.ReadUInt16();

            Experience = reader.ReadUInt32();

            CanPush = reader.ReadBoolean();
            CanTame = reader.ReadBoolean();

            if (Envir.LoadVersion < 18) return;
            AutoRev = reader.ReadBoolean();
            Undead = reader.ReadBoolean();

            if (Envir.LoadVersion < 89) return;

            DropPath = reader.ReadString();

            if (Envir.LoadVersion >= 115)
            {
                CanRecall = reader.ReadBoolean();
            }

            if (Envir.LoadVersion >= 116)
            {
                IsBoss = reader.ReadBoolean();
            }
        }

        /// <summary>方括号编号只去掉末尾一组，其他怪物沿用原来的去数字和减号规则。</summary>
        public string BaseGameName => DisplayNames.NumberedBase(Name) ?? OriginalBaseName;

        internal string OriginalBaseName => Regex.Replace(Name, @"[\d-]", string.Empty);

        /// <summary>玩家看到的怪物名（开启汉化时为中文）。</summary>
        public string GameName => DisplayNames.Monster(Name, BaseGameName);

        // 用于兼容已经写进脚本、配置的旧显示名，不发给客户端。
        public string LegacyGameName => DisplayNames.NumberedBase(Name) == null
            ? null : DisplayNames.Monster(Name, OriginalBaseName);

        public bool MatchesGameName(string name, StringComparison comparison = StringComparison.OrdinalIgnoreCase) =>
            !string.IsNullOrEmpty(name) && (string.Equals(GameName, name, comparison) ||
                string.Equals(LegacyGameName, name, comparison));

        public ClientMonsterInfo ClientInformation
        {
            get
            {
                Stats tooltipStats = new Stats();
                tooltipStats[Stat.HP] = Stats[Stat.HP];
                tooltipStats[Stat.MinAC] = Stats[Stat.MinAC];
                tooltipStats[Stat.MaxAC] = Stats[Stat.MaxAC];
                tooltipStats[Stat.MinMAC] = Stats[Stat.MinMAC];
                tooltipStats[Stat.MaxMAC] = Stats[Stat.MaxMAC];
                tooltipStats[Stat.MinDC] = Stats[Stat.MinDC];
                tooltipStats[Stat.MaxDC] = Stats[Stat.MaxDC];
                tooltipStats[Stat.MinMC] = Stats[Stat.MinMC];
                tooltipStats[Stat.MaxMC] = Stats[Stat.MaxMC];
                tooltipStats[Stat.MinSC] = Stats[Stat.MinSC];
                tooltipStats[Stat.MaxSC] = Stats[Stat.MaxSC];

                return new ClientMonsterInfo
                {
                    Index = Index,
                    Name = Name,
                    GameName = GameName,
                    Image = Image,
                    AI = AI,
                    Effect = Effect,
                    ViewRange = ViewRange,
                    CoolEye = CoolEye,
                    Level = Level,
                    Light = Light,
                    AttackSpeed = AttackSpeed,
                    MoveSpeed = MoveSpeed,
                    Experience = Experience,
                    CanTame = CanTame,
                    CanPush = CanPush,
                    AutoRev = AutoRev,
                    Undead = Undead,
                    Stats = tooltipStats
                };
            }
        }

        public void Save(BinaryWriter writer)
        {
            writer.Write(Index);
            writer.Write(Name);

            writer.Write((ushort) Image);
            writer.Write(AI);
            writer.Write(Effect);
            writer.Write(Level);
            writer.Write(ViewRange);
            writer.Write(CoolEye);

            Stats.Save(writer);


            writer.Write(Light);

            writer.Write(AttackSpeed);
            writer.Write(MoveSpeed);

            writer.Write(Experience);

            writer.Write(CanPush);
            writer.Write(CanTame);
            writer.Write(AutoRev);
            writer.Write(Undead);

            writer.Write(DropPath);
            writer.Write(CanRecall);
            writer.Write(IsBoss);
        }

        public static void FromText(string text)
        {
            string[] data = text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

            if (data.Length < 28) return; //28

            MonsterInfo info = new MonsterInfo {Name = data[0]};
            ushort image;
            if (!ushort.TryParse(data[1], out image)) return;
            info.Image = (Monster) image;

            if (!byte.TryParse(data[2], out info.AI)) return;
            if (!byte.TryParse(data[3], out info.Effect)) return;
            if (!ushort.TryParse(data[4], out info.Level)) return;
            if (!byte.TryParse(data[5], out info.ViewRange)) return;

            //if (!int.TryParse(data[6], out info.HP)) return;

            //if (!ushort.TryParse(data[7], out info.MinAC)) return;
            //if (!ushort.TryParse(data[8], out info.MaxAC)) return;
            //if (!ushort.TryParse(data[9], out info.MinMAC)) return;
            //if (!ushort.TryParse(data[10], out info.MaxMAC)) return;
            //if (!ushort.TryParse(data[11], out info.MinDC)) return;
            //if (!ushort.TryParse(data[12], out info.MaxDC)) return;
            //if (!ushort.TryParse(data[13], out info.MinMC)) return;
            //if (!ushort.TryParse(data[14], out info.MaxMC)) return;
            //if (!ushort.TryParse(data[15], out info.MinSC)) return;
            //if (!ushort.TryParse(data[16], out info.MaxSC)) return;
            //if (!byte.TryParse(data[17], out info.Accuracy)) return;
            //if (!byte.TryParse(data[18], out info.Agility)) return;
            if (!byte.TryParse(data[19], out info.Light)) return;

            if (!ushort.TryParse(data[20], out info.AttackSpeed)) return;
            if (!ushort.TryParse(data[21], out info.MoveSpeed)) return;

            if (!uint.TryParse(data[22], out info.Experience)) return;
            
            if (!bool.TryParse(data[23], out info.CanTame)) return;
            if (!bool.TryParse(data[24], out info.CanPush)) return;

            if (!bool.TryParse(data[25], out info.AutoRev)) return;
            if (!bool.TryParse(data[26], out info.Undead)) return;
            if (!byte.TryParse(data[27], out info.CoolEye)) return;

            //int count;

            //if (!int.TryParse(data[27], out count)) return;

            //if (28 + count * 3 > data.Length) return;

            info.Index = ++EditEnvir.MonsterIndex;
            EditEnvir.MonsterInfoList.Add(info);
        }
        public string ToText()
        {
            return "";// string.Format("{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19},{20},{21},{22},{23},{24},{25},{26},{27}", Name, (ushort)Image, AI, Effect, Level, ViewRange,
              //  HP, 
                //MinAC, MaxAC, MinMAC, MaxMAC, MinDC, MaxDC, MinMC, MaxMC, MinSC, MaxSC, 
               // Accuracy, Agility, Light, AttackSpeed, MoveSpeed, Experience, CanTame, CanPush, AutoRev, Undead, CoolEye);
        }

        public override string ToString()
        {
            return string.Format("{0}: {1}", Index, Name);
            //return string.Format("{0}", Name);
        }
    }

    public class DropRewardInfo
    {
        public List<ItemInfo> Items;
        public uint Gold;
        internal List<DropInfo> Sources; //和 Items 一一对应：这件是哪一行爆率出的
    }

    public class GroupDropInfo : List<DropInfo>
    {
        public bool Random;
        public bool First;
    }

    public class DropInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        protected static MessageQueue MessageQueue
        {
            get { return MessageQueue.Instance; }
        }

        public int Chance;
        public ItemInfo Item;
        public uint Gold;
        public GroupDropInfo GroupedDrop;

        public byte Type;
        public bool QuestRequired;
        public string Page; //物品|@页面：中了几率再问脚本掉不掉（claude/gom-cmd5-small）

        /// <summary>几率写法是 1/数字。别的写法这一行不用，不能去掉头两个字就当数字读。</summary>
        internal static bool TryChance(string text, out int chance)
        {
            chance = 0;
            return text.Length > 2 && char.IsAsciiDigit(text[0]) && text[1] == '/' &&
                int.TryParse(text.AsSpan(2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out chance) && chance > 0;
        }

        /// <summary>老 GOM 的组：“#CHILD 1/300 RANDOM”等于“1/300 GROUP*”，不写 RANDOM 等于 GROUP。单独一行的圆括号等于大括号。</summary>
        private static List<string> ParseGomGroups(List<string> lines)
        {
            var result = new List<string>();
            foreach (string line in lines)
            {
                string text = line.Trim();
                var child = Regex.Match(text, @"^#CHILD\s+(\d+/\d+)(\s+RANDOM)?\s*(\()?\s*$", RegexOptions.IgnoreCase);
                if (child.Success)
                {
                    result.Add(child.Groups[1].Value + (child.Groups[2].Success ? " GROUP*" : " GROUP"));
                    if (child.Groups[3].Success) result.Add("{");
                }
                else result.Add(text == "(" ? "{" : text == ")" ? "}" : line);
            }
            return result;
        }

        public static List<string> CheckEditorText(Envir world, string file, string text)
        {
            var errors = new List<string>();
            var groups = new Stack<int>();
            int pending = 0, number = 0;
            void Report(int row, string reason) => errors.Add($"第 {row} 行，{reason}");

            using var reader = new StringReader(text);
            while (reader.ReadLine() is { } raw)
            {
                number++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(';')) continue;
                var insert = Regex.Match(line, @"^#INSERT \[(.*?)\]$", RegexOptions.IgnoreCase);
                if (insert.Success)
                {
                    string include = Path.Combine(Settings.DropPath, insert.Groups[1].Value);
                    if (!File.Exists(include)) Report(number, "找不到引用文件");
                    else if (Path.GetFullPath(include).Equals(Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
                        Report(number, "不能引用自身");
                    continue;
                }
                foreach (string part in ParseGomGroups([line]))
                {
                    if (pending != 0)
                    {
                        int start = pending;
                        pending = 0;
                        if (part == "{") { groups.Push(start); continue; }
                        Report(start, "组后面缺少左括号");
                    }
                    if (part == "}")
                    {
                        if (groups.Count == 0) Report(number, "多余的右括号");
                        else groups.Pop();
                        continue;
                    }
                    var drop = FromLine(part, world);
                    if (drop == null) Report(number, "请检查几率、物品名或金币数量");
                    else if (drop.GroupedDrop != null) pending = number;
                }
            }
            if (pending != 0) Report(pending, "组后面缺少左括号");
            foreach (int row in groups) Report(row, "组缺少右括号");
            return errors;
        }

        public static DropInfo FromLine(string s) => FromLine(s, Envir);

        private static DropInfo FromLine(string s, Envir world)
        {
            string[] parts = s.Split(new[] {' '}, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 2)
            {
                return null;
            }

            DropInfo info = new DropInfo();

            if (!TryChance(parts[0], out info.Chance)) return null;

            if (string.Compare(parts[1], "Gold", StringComparison.OrdinalIgnoreCase) == 0)
            {
                if (parts.Length < 3) return null;
                if (!uint.TryParse(parts[2], out info.Gold) || info.Gold == 0) return null;
            }
            else if (parts[1].ToUpper().StartsWith("GROUP"))
            {
                info.GroupedDrop = new GroupDropInfo
                {
                    Random = parts[1].EndsWith("*"),
                    First = parts[1].EndsWith("^")
                };
            }
            else
            {
                int page = parts[1].IndexOf("|@", StringComparison.Ordinal);
                if (page > 0) (parts[1], info.Page) = (parts[1][..page], parts[1][(page + 1)..]);
                info.Item = world.GetItemInfo(parts[1]);
                if (info.Item == null) return null;

                if (parts.Length > 2)
                {
                    string dropRequirement = parts[2];
                    if (dropRequirement.ToUpper() == "Q")
                    {
                        info.QuestRequired = true;
                    }
                }
            }

            return info;
        }

        public static void Load(List<DropInfo> list, string name, string path, byte type = 0, bool createIfNotExists = true)
        {
            if (!File.Exists(path))
            {
                if (createIfNotExists)
                {
                    string[] contents = new[]
                        {
                        ";Pots + Other", string.Empty, string.Empty,
                        ";Weapons", string.Empty, string.Empty,
                        ";Armour", string.Empty, string.Empty,
                        ";Helmets", string.Empty, string.Empty,
                        ";Necklace", string.Empty, string.Empty,
                        ";Bracelets", string.Empty, string.Empty,
                        ";Rings", string.Empty, string.Empty,
                        ";Shoes", string.Empty, string.Empty,
                        ";Belts", string.Empty, string.Empty,
                        ";Stone",
                    };

                    File.WriteAllLines(path, contents);
                }

                return;
            }

            var lines = File.ReadAllLines(path).ToList();

            lines = ParseGomGroups(ParseInsert(lines, name, path));

            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i].StartsWith(";") || string.IsNullOrWhiteSpace(lines[i])) continue;

                DropInfo drop = DropInfo.FromLine(lines[i]);

                if (drop == null)
                {
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotLoadDropLine), name, lines[i]));
                    continue;
                }

                if (drop.GroupedDrop != null && !ParseGroup(drop, name, lines, i + 1)) continue;

                drop.Type = type;

                list.Add(drop);
            }

            list.Sort((drop1, drop2) =>
            {
                if (drop1.Gold > 0 && drop2.Gold == 0)
                    return 1;
                if (drop1.Gold == 0 && drop2.Gold > 0)
                    return -1;

                if (drop1.Item == null || drop2.Item == null) return 0;

                return drop1.Item.Type.CompareTo(drop2.Item.Type);
            });
        }

        /// <summary>宝箱、黑铁盒、分解的爆率不问脚本，带“|@页面”的行报错不用，不然限量会变成不限量（claude/gom-cmd5-small）。</summary>
        internal static void RefusePages(List<DropInfo> list, string file)
        {
            foreach (var group in list.Where(drop => drop.GroupedDrop != null)) RefusePages(group.GroupedDrop, file);
            list.RemoveAll(drop =>
            {
                if (drop.Page == null) return false;
                MessageQueue.Enqueue($"爆率文件 {file}.txt：「{drop.Item.Name}|{drop.Page}」不能带页面，这一行不用。带页面的只能写在怪物和钓鱼的爆率里，还有脚本 DROP 用的爆率文件");
                return true;
            });
        }

        /// <summary>读一组。写得不对时整组不用，里面的行也不能当成单独的爆率。</summary>
        private static bool ParseGroup(DropInfo parentDrop, string name, List<string> lines, int startLine)
        {
            bool start = false, finish = false;
            string next = lines.Skip(startLine).Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0 && !line.StartsWith(';'));
            if (next != "{")
            {
                MessageQueue.Enqueue($"爆率文件 {name}：有一组后面没有跟着大括号，从这里到下一个空行都不用");
                for (int j = startLine; j < lines.Count && lines[j].Trim() is not ("" or "}"); j++) lines[j] = "";
                return false;
            }

            var drops = new List<DropInfo>();

            for (int j = startLine; j < lines.Count; j++)
            {
                var line = lines[j].Trim();
                lines[j] = "";

                if (line.Trim() == ("{"))
                {
                    start = true;
                    continue;
                }

                if (line.Trim() == ("}"))
                {
                    finish = true;
                    break;
                }

                if (line.StartsWith(";") || string.IsNullOrWhiteSpace(line)) continue;

                var drop = DropInfo.FromLine(line);

                if (drop == null)
                {
                    MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.CouldNotLoadDropLine), name, line));
                    continue;
                }

                if (drop.GroupedDrop != null && !ParseGroup(drop, name, lines, j + 1)) continue;

                drops.Add(drop);
            }

            if (start && finish)
            {
                parentDrop.GroupedDrop.AddRange(drops);
                return true;
            }
            MessageQueue.Enqueue($"爆率文件 {name}：有一组的大括号没有收尾，这一组不用");
            return false;
        }

        private static List<string> ParseInsert(List<string> lines, string name, string file)
        {
            string self = Path.GetFullPath(file);
            int own = lines.Count;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Regex regex = new Regex($"#INSERT \\[(.*?)\\]", RegexOptions.IgnoreCase);

            List<string> newLines = new List<string>();

            for (int i = 0; i < lines.Count; i++)
            {
                var match = regex.Match(lines[i]);

                if (!match.Success) continue;

                var subPath = match.Groups[1].Value;

                string path = Path.Combine(Settings.DropPath, subPath);

                if (!File.Exists(path))
                {
                    MessageQueue.Enqueue($"爆率文件 {name}：#INSERT 找不到 {subPath}，这一行不用");
                    continue;
                }
                string full = Path.GetFullPath(path);
                if (!used.Add(full) && i >= own || string.Equals(full, self, StringComparison.OrdinalIgnoreCase))
                {
                    MessageQueue.Enqueue($"爆率文件 {name}：#INSERT {subPath} 绕成了圈，这一行不用");
                    continue;
                }
                newLines = File.ReadAllLines(path).ToList();

                lines.AddRange(newLines);
            }

            lines.RemoveAll(str => str.ToUpper().StartsWith("#INSERT"));

            return lines;
        }

        /// <param name="killer">写了“物品|@页面”的，中了几率还要问这个人的脚本；没有人就不掉（claude/gom-cmd5-small）。</param>
        public DropRewardInfo AttemptDrop(int itemDropRatePercentOffset = 0, int goldDropRatePercentOffset = 0, double mapMultiplier = 1, Server.MirObjects.PlayerObject killer = null, Server.MirObjects.MapObject from = null)
        {
            var reward = Roll(itemDropRatePercentOffset, goldDropRatePercentOffset, mapMultiplier);
            for (int i = (reward?.Items.Count ?? 0) - 1; i >= 0; i--)
                if (reward.Sources[i].Page != null && !ScriptTriggers.AllowDrop(killer, reward.Sources[i], from))
                {
                    reward.Items.RemoveAt(i);
                    reward.Sources.RemoveAt(i);
                }
            return reward;
        }

        // 先按原规则选出组内物品，再剔除任务行和需要执行脚本的物品。不为被剔除的行另抽一件。
        internal DropRewardInfo CorpseDrop(int itemBonus, int goldBonus, double multiplier)
        {
            if (QuestRequired || Page != null) return null;
            var result = Roll(itemBonus, goldBonus, multiplier);
            if (result == null) return null;
            for (int i = result.Items.Count - 1; i >= 0; i--)
            {
                if (!result.Sources[i].QuestRequired && result.Sources[i].Page == null) continue;
                result.Items.RemoveAt(i);
                result.Sources.RemoveAt(i);
            }
            return result;
        }

        private DropRewardInfo Roll(int itemDropRatePercentOffset, int goldDropRatePercentOffset, double mapMultiplier)
        {
            int rate = (int)(Chance / (Settings.DropRate));

            if (itemDropRatePercentOffset > 0)
            {
                rate -= (int)((long)rate * Math.Min(itemDropRatePercentOffset, 100) / 100);
            }

            if (rate < 1) rate = 1;
            if (mapMultiplier <= 0) return null;
            if (mapMultiplier != 1) rate = Math.Clamp((int)Math.Min(int.MaxValue, Math.Ceiling(rate / mapMultiplier)), 1, int.MaxValue);

            if (Envir.Random.Next(rate) != 0)
            {
                return null;
            }

            uint gold = 0;
            var items = new List<ItemInfo>();
            var sources = new List<DropInfo>();

            if (Gold > 0)
            {
                int lowerGoldRange = (int)(Gold / 2);
                int upperGoldRange = (int)(Gold + Gold / 2);

                if (goldDropRatePercentOffset > 0)
                {
                    lowerGoldRange += (lowerGoldRange * goldDropRatePercentOffset) / 100;
                }

                if (lowerGoldRange > upperGoldRange) lowerGoldRange = upperGoldRange;

                gold = (uint)Envir.Random.Next(lowerGoldRange, upperGoldRange);
            }
            else if (Item != null)
            {
                items.Add(Item);
                sources.Add(this);
            }
            else if (GroupedDrop != null)
            {
                var tempItems = new List<ItemInfo>();
                var tempSources = new List<DropInfo>();

                foreach (var item in GroupedDrop)
                {
                    var reward = item.Roll(itemDropRatePercentOffset, goldDropRatePercentOffset, mapMultiplier);

                    if (reward != null)
                    {
                        gold += reward.Gold;

                        tempItems.AddRange(reward.Items);
                        tempSources.AddRange(reward.Sources);

                        if (GroupedDrop.First)
                        {
                            break;
                        }
                    }
                }

                if (GroupedDrop.Random)
                {
                    if (tempItems.Count > 0)
                    {
                        int pick = Envir.Random.Next(tempItems.Count);
                        items.Add(tempItems[pick]);
                        sources.Add(tempSources[pick]);
                    }
                }
                else
                {
                    items.AddRange(tempItems);
                    sources.AddRange(tempSources);
                }
            }

            return new DropRewardInfo
            {
                Gold = gold,
                Items = items,
                Sources = sources
            };
        }
    }
}
