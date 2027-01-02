using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir
{
    /// <summary>
    /// 新 GOM 对照第 9、10 项（claude/gom-move-magic-pet）：
    ///   传送和放物品：MoveMapPlay GUILDMAPMOVE GUILDMOVE GROUPMAPMOVE GROUPMOVE ChangeMapDesc THROWITEM CLEARITEMMAP
    ///   技能和宝宝：ClearSkillWaitTime SetSkillDecCD GetSkillDecCD GetSkillCD SKILLLEVEL CHANGETRANPOINT DELNOJOBSKILL CLEARSKILL
    ///             ChangeSlaveLevel ChangeSlaveAbility GetSlaveAbility ChangeSlavePowerRate MOVESLAVE KillCallMob
    /// 脚本解析在 Server\MirObjects\NPC\NPCSegment.GomMovePet.cs，这里是执行逻辑。只改服务端。
    /// 说明见 crystal/传送放物和技能宝宝说明.md。
    /// </summary>
    public static class GomMovePet
    {
        private static Envir Envir => Envir.Main;
        private static MessageQueue MessageQueue => MessageQueue.Instance;

        private static readonly object Lock = new object();

        #region 地图、名字查找

        /// <summary>地图：文件名（如 0、3）优先，其次游戏里显示的名字。写 * 或空表示玩家所在地图。</summary>
        public static Map FindMap(string name, PlayerObject player)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0 || name == "*") return player?.CurrentMap;

            Map map = Envir.GetMapByNameAndInstance(name);
            if (map != null) return map;

            foreach (Map m in Envir.MapList)
            {
                if (m?.Info == null) continue;
                if (string.Equals(m.Info.GameTitle, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Info.Title, name, StringComparison.OrdinalIgnoreCase))
                    return m;
            }
            return null;
        }

        /// <summary>物品：英文内部名（空格可省）或汉化后的中文名。</summary>
        public static ItemInfo FindItem(string name)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0) return null;

            ItemInfo info = Envir.GetItemInfo(name);
            if (info != null) return info;

            string noSpace = name.Replace(" ", string.Empty);
            foreach (ItemInfo i in Envir.ItemInfoList)
            {
                if (i == null) continue;
                if (string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
                string display = DisplayNames.Item(i.Name, i.BaseName);
                if (string.Equals(display, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(display.Replace(" ", string.Empty), noSpace, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return null;
        }

        public static string ItemDisplayName(ItemInfo info) => info == null ? string.Empty : DisplayNames.Item(info.Name, info.BaseName);

        public static bool IsGoldName(string name)
        {
            name = (name ?? string.Empty).Trim().Trim('"');
            return name == "金币" || string.Equals(name, "Gold", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>技能：雄哥引擎技能编号（Magic 数据库里的编号）、英文名或中文名。</summary>
        public static UserMagic FindMagic(PlayerObject player, string name)
        {
            if (player?.Info?.Magics == null) return null;
            name = (name ?? string.Empty).Trim().Trim('"', '[', ']');
            if (name.Length == 0) return null;

            bool isNumber = int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number);
            Spell spell = Spell.None;
            bool isEnum = !isNumber && Enum.TryParse(name, true, out spell);

            //GOM 老编号：雄哥引擎里没有这个编号时，认 GOM 说明书清冷却例子里的 26 烈火剑法、27 野蛮冲撞
            if (isNumber && !Enum.IsDefined(typeof(Spell), (byte)Math.Clamp(number, 0, 255)))
            {
                if (number == 26) { isNumber = false; isEnum = true; spell = Spell.FlamingSword; }
                else if (number == 27) { isNumber = false; isEnum = true; spell = Spell.ShoulderDash; }
            }

            foreach (UserMagic magic in player.Info.Magics)
            {
                if (magic == null) continue;
                if (isNumber && (int)magic.Spell == number) return magic;
                if (isEnum && magic.Spell == spell) return magic;
                if (magic.Info == null) continue;
                if (string.Equals(magic.Info.Name, name, StringComparison.OrdinalIgnoreCase)) return magic;
                if (string.Equals(DisplayNames.Magic(magic.Info.Name), name, StringComparison.OrdinalIgnoreCase)) return magic;
            }
            return null;
        }

        public static string MagicDisplayName(UserMagic magic) => magic?.Info == null ? string.Empty : DisplayNames.Magic(magic.Info.Name);

        /// <summary>宝宝名字匹配：* 是全部；认英文内部名、汉化名，名字里的空格可省。</summary>
        public static bool PetNameMatch(MonsterObject pet, string name)
        {
            if (pet?.Info == null) return false;
            name = (name ?? string.Empty).Trim().Trim('"');
            if (name.Length == 0 || name == "*") return true;
            string noSpace = name.Replace(" ", string.Empty);
            return string.Equals(pet.Info.Name, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pet.Info.Name.Replace(" ", string.Empty), noSpace, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pet.Info.GameName.Replace(" ", string.Empty), noSpace, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pet.Info.LegacyGameName?.Replace(" ", string.Empty), noSpace, StringComparison.OrdinalIgnoreCase);
        }

        public static List<MonsterObject> LivePets(PlayerObject player, string name)
        {
            var list = new List<MonsterObject>();
            if (player?.Pets == null) return list;
            foreach (MonsterObject pet in player.Pets)
            {
                if (pet == null || pet.Dead || pet.Node == null) continue;
                if (PetNameMatch(pet, name)) list.Add(pet);
            }
            return list;
        }

        /// <summary>+ - = 三种写法；其它当 =。</summary>
        public static long ApplyOp(string op, long current, long value)
        {
            switch ((op ?? "=").Trim())
            {
                case "+": return current + value;
                case "-": return current - value;
                default: return value;
            }
        }

        public static bool IsOp(string text)
        {
            text = (text ?? string.Empty).Trim();
            return text == "+" || text == "-" || text == "=";
        }

        #endregion

        #region 传送

        private static bool MovePlayer(PlayerObject p, Map map, int x, int y)
        {
            if (p == null || p.Node == null || p.Dead || map == null) return false;
            if (x > 0 && y > 0) return p.Teleport(map, new Point(x, y));
            return p.TeleportRandom(200, 0, map);
        }

        /// <summary>MoveMapPlay：把一张图里的人全部传到另一张图。返回传走的人数。</summary>
        public static int MoveMapPlayers(Map from, Map to, int x, int y)
        {
            if (from == null || to == null) return 0;
            int moved = 0;
            foreach (PlayerObject p in from.Players.ToList())
                if (MovePlayer(p, to, x, y)) moved++;
            return moved;
        }

        public static List<PlayerObject> OnlineGuildMembers(GuildObject guild)
        {
            var list = new List<PlayerObject>();
            if (guild?.Ranks == null) return list;
            foreach (GuildRank rank in guild.Ranks)
            {
                if (rank?.Members == null) continue;
                foreach (GuildMember member in rank.Members)
                {
                    PlayerObject p = member.Player as PlayerObject ?? Envir.GetPlayer(member.Name);
                    if (p == null || p.Node == null || p.MyGuild != guild || list.Contains(p)) continue;
                    list.Add(p);
                }
            }
            return list;
        }

        public static bool IsGuildLeader(PlayerObject player)
        {
            return player?.MyGuild != null && player.MyGuildRank != null && player.MyGuild.Ranks.Count > 0 && player.MyGuildRank == player.MyGuild.Ranks[0];
        }

        /// <summary>GUILDMAPMOVE / GUILDMOVE：掌门把在线会员（含自己）传过去。返回 null 表示成功，否则是原因。</summary>
        public static string GuildMove(PlayerObject leader, Map map, int x, int y, int minLevel, out int moved)
        {
            moved = 0;
            if (leader?.MyGuild == null) return "你没有行会";
            if (!IsGuildLeader(leader)) return "只有行会掌门才可以使用";
            foreach (PlayerObject p in OnlineGuildMembers(leader.MyGuild))
            {
                if (p.Level < minLevel) continue;
                if (MovePlayer(p, map, x, y)) moved++;
            }
            return null;
        }

        /// <summary>GROUPMAPMOVE / GROUPMOVE：队长把队员（含自己）传过去；minLevel=0 不查等级。传过去的人列在 movedList。</summary>
        public static string GroupMove(PlayerObject leader, Map map, int x, int y, int minLevel, List<PlayerObject> movedList)
        {
            if (leader?.GroupMembers == null || leader.GroupMembers.Count == 0) return "你没有组队";
            if (leader.GroupMembers[0] != leader) return "只有队长才可以使用";
            foreach (PlayerObject p in leader.GroupMembers.ToList())
            {
                if (minLevel > 0 && p.Level < minLevel) continue;
                if (MovePlayer(p, map, x, y)) movedList?.Add(p);
            }
            return null;
        }

        #endregion

        #region 地图显示名 ChangeMapDesc

        private static readonly Dictionary<string, string> TempTitles = new(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, string> _savedTitles;

        public static string MapDescFile => Path.Combine(Settings.ConfigPath, "GomMapDesc.txt");

        private static Dictionary<string, string> SavedTitles
        {
            get
            {
                if (_savedTitles != null) return _savedTitles;
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (File.Exists(MapDescFile))
                    {
                        foreach (string raw in File.ReadAllLines(MapDescFile, Encoding.UTF8))
                        {
                            string line = raw.Trim();
                            if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                            int eq = line.IndexOf('=');
                            if (eq <= 0) continue;
                            string key = line.Substring(0, eq).Trim();
                            string value = line.Substring(eq + 1).Trim();
                            if (key.Length > 0 && value.Length > 0) dict[key] = value;
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageQueue.Enqueue("ChangeMapDesc：读 " + MapDescFile + " 出错：" + ex.Message);
                }
                _savedTitles = dict;
                return dict;
            }
        }

        /// <summary>MapInfo.GameTitle 先问这里：有临时名用临时名，有保存的名字用保存的，都没有返回 null。</summary>
        public static string MapTitleOverride(MapInfo info)
        {
            if (info == null) return null;
            lock (Lock)
            {
                if (TempTitles.Count > 0 && TempTitles.TryGetValue(info.FileName ?? string.Empty, out string t)) return t;
                Dictionary<string, string> saved = SavedTitles;
                if (saved.Count > 0 && saved.TryGetValue(info.FileName ?? string.Empty, out string s)) return s;
            }
            return null;
        }

        /// <summary>改地图显示名。newName 写 * 表示恢复原名（同时去掉保存的名字）。save=true 写进 Configs\GomMapDesc.txt，重启后还在。</summary>
        public static string ChangeMapDesc(Map map, string newName, bool save)
        {
            if (map?.Info == null) return "找不到地图";
            newName = (newName ?? string.Empty).Trim().Trim('"');
            if (newName.Length == 0) return "新名字是空的";

            string key = map.Info.FileName ?? string.Empty;
            lock (Lock)
            {
                Dictionary<string, string> saved = SavedTitles;
                if (newName == "*")
                {
                    TempTitles.Remove(key);
                    if (saved.Remove(key)) return WriteSaved(saved);
                    return null;
                }

                if (save)
                {
                    TempTitles.Remove(key);
                    saved[key] = newName;
                    return WriteSaved(saved);
                }

                TempTitles[key] = newName;
            }
            return null;
        }

        private static string WriteSaved(Dictionary<string, string> saved)
        {
            try
            {
                Directory.CreateDirectory(Settings.ConfigPath);
                var lines = new List<string>
                {
                    "; 脚本 ChangeMapDesc 新名字 1 保存的地图显示名（claude/gom-move-magic-pet）",
                    "; 格式：地图文件名=显示名。可以手改，改完重启服务端生效；删掉一行就恢复原名。"
                };
                lines.AddRange(saved.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + k.Value));
                File.WriteAllLines(MapDescFile, lines, new UTF8Encoding(false));
                return null;
            }
            catch (Exception ex)
            {
                return "保存 " + MapDescFile + " 出错：" + ex.Message;
            }
        }

        #endregion

        #region 地上放物品、清物品

        /// <summary>
        /// THROWITEM：在 map 的 (x,y) 周围 range 格内放物品。count 件；seconds&gt;0 时这么多秒后消失（0 用服务端默认）。
        /// ownerOnly：只有 owner 和他的队友能先捡，1 分钟后谁都能捡。separate：可叠加物品也一件一组。返回 null 表示成功。
        /// </summary>
        public static string ThrowItem(Map map, int x, int y, int range, string itemName, int count, int seconds,
            bool notice, PlayerObject owner, bool ownerOnly, bool separate, out int placed) =>
            ThrowItem(map, x, y, range, itemName, count, seconds, notice, owner, ownerOnly, separate, out placed, null);

        internal static string ThrowItem(Map map, int x, int y, int range, string itemName, int count, int seconds,
            bool notice, PlayerObject owner, bool ownerOnly, bool separate, out int placed, ItemInstanceStore.Origin origin)
        {
            placed = 0;
            if (map == null) return "找不到地图";
            if (count <= 0) count = 1;
            if (count > 500) count = 500; //防止写错一下子刷满地图
            range = Math.Clamp(range, 0, 100);
            if (x <= 0 || y <= 0 || x >= map.Width || y >= map.Height) return string.Format("坐标 {0},{1} 不在地图里", x, y);

            MapObject anchor = (MapObject)owner ?? map.Players.FirstOrDefault() ?? Envir.Players.FirstOrDefault() ?? map.NPCs.FirstOrDefault() as MapObject;
            if (anchor == null) return "没有可用的放物对象（服务器上没有在线玩家）";

            bool gold = IsGoldName(itemName);
            ItemInfo info = gold ? null : FindItem(itemName);
            if (!gold && info == null) return "找不到物品 " + itemName;

            var objects = new List<ItemObject>();
            if (gold)
            {
                uint left = (uint)count;
                while (left > 0)
                {
                    uint pile = Math.Min(left, Math.Max(1u, Settings.MaxDropGold));
                    left -= pile;
                    objects.Add(new ItemObject(anchor, pile, new Point(x, y)));
                }
            }
            else
            {
                int left = count;
                while (left > 0)
                {
                    UserItem item = Envir.CreateFreshItem(info);
                    if (item == null) return "生成物品失败 " + itemName;
                    ushort stack = (ushort)Math.Max(1, (int)info.StackSize);
                    ushort n = (!separate && stack > 1) ? (ushort)Math.Min(left, stack) : (ushort)1;
                    item.Count = n;
                    left -= n;
                    objects.Add(new ItemObject(anchor, item, new Point(x, y)));
                }
            }

            foreach (ItemObject ob in objects)
            {
                ob.CurrentMap = map;
                ob.CurrentLocation = RandomPoint(map, x, y, range);
                if (seconds > 0) ob.ExpireTime = Envir.Time + seconds * 1000L;
                if (ownerOnly && owner != null)
                {
                    ob.Owner = owner;
                    ob.OwnerTime = Envir.Time + Settings.Minute;
                }
                if (!ob.Drop(Math.Max(range, 1) + 2)) continue;
                if (origin != null && ob.Item != null)
                    ItemInstanceStore.Set(ob.Item, new ItemInstanceStore.Details(DropOrigin: origin));
                placed++;
            }

            if (placed > 0 && notice)
            {
                string what = gold ? count + " 金币" : ItemDisplayName(info) + (count > 1 ? " x" + count : string.Empty);
                string msg = string.Format("{0}({1},{2}) 地上出现了 {3}", map.Info.GameTitle, x, y, what);
                foreach (PlayerObject p in Envir.Players)
                    p.ReceiveChat(msg, ChatType.System2);
            }

            return placed > 0 ? null : "附近没有空地可以放";
        }

        private static Point RandomPoint(Map map, int x, int y, int range)
        {
            if (range <= 0) return new Point(x, y);
            for (int i = 0; i < 10; i++)
            {
                int rx = x + Envir.Random.Next(-range, range + 1);
                int ry = y + Envir.Random.Next(-range, range + 1);
                if (rx < 0 || ry < 0 || rx >= map.Width || ry >= map.Height) continue;
                if (!map.ValidPoint(rx, ry)) continue;
                return new Point(rx, ry);
            }
            return new Point(x, y);
        }

        /// <summary>CLEARITEMMAP：清掉 (x,y) 周围 range 格里名字是 itemName 的地上物品（空或 * 为全部，金币写 金币）。返回清掉几堆。</summary>
        public static int ClearItems(Map map, int x, int y, int range, string itemName)
        {
            if (map == null) return 0;
            itemName = (itemName ?? string.Empty).Trim().Trim('"');
            bool all = itemName.Length == 0 || itemName == "*";
            bool gold = !all && IsGoldName(itemName);
            ItemInfo info = (all || gold) ? null : FindItem(itemName);
            if (!all && !gold && info == null) return 0;

            if (range < 0) range = 0;
            int x0 = Math.Max(0, x - range), x1 = Math.Min(map.Width - 1, x + range);
            int y0 = Math.Max(0, y - range), y1 = Math.Min(map.Height - 1, y + range);

            var remove = new List<ItemObject>();
            for (int cx = x0; cx <= x1; cx++)
            {
                for (int cy = y0; cy <= y1; cy++)
                {
                    Cell cell = map.Cells[cx, cy];
                    if (cell?.Objects == null) continue;
                    foreach (MapObject ob in cell.Objects)
                    {
                        if (ob.Race != ObjectType.Item || ob is not ItemObject item) continue;
                        if (all) remove.Add(item);
                        else if (gold) { if (item.Item == null && item.Gold > 0) remove.Add(item); }
                        else if (item.Item?.Info == info) remove.Add(item);
                    }
                }
            }

            foreach (ItemObject item in remove)
            {
                if (item.Node == null) continue;
                item.CurrentMap.RemoveObject(item);
                item.Despawn();
            }
            return remove.Count;
        }

        #endregion

        #region 技能

        private sealed class DelayRestore
        {
            public PlayerObject Player;
            public Spell Spell;
            public long At;
        }

        private static readonly List<DelayRestore> PendingRestores = new();
        private static readonly ConditionalWeakTable<UserMagic, StrongBox<long>> SkillDecMs = new();

        /// <summary>MagicInfo.GetDelay 调用：减去 SetSkillDecCD 设的秒数，不低于 0。</summary>
        public static long ApplySkillDec(UserMagic magic, long delay)
        {
            if (delay <= 0) return 0; // 先截断基础冷却，避免再减极大毫秒数时下溢。
            if (magic != null && SkillDecMs.TryGetValue(magic, out StrongBox<long> box) && box.Value != 0)
                delay -= box.Value;
            return Math.Max(0, delay);
        }

        public static long GetSkillDecSeconds(UserMagic magic)
        {
            return magic != null && SkillDecMs.TryGetValue(magic, out StrongBox<long> box) ? box.Value / 1000 : 0;
        }

        // 技能值用更宽的中间数计算，最后按各自的存储范围截断。
        private static long SkillValue(string op, long current, long amount, long max)
        {
            Int128 result = op switch
            {
                "+" => (Int128)current + amount,
                "-" => (Int128)current - amount,
                _ => amount,
            };
            return (long)Int128.Clamp(result, 0, max);
        }

        public static void SetSkillDec(PlayerObject player, UserMagic magic, string op, long seconds)
        {
            if (magic == null) return;
            StrongBox<long> box = SkillDecMs.GetValue(magic, _ => new StrongBox<long>(0));
            long sec = SkillValue(op, box.Value / 1000, seconds, long.MaxValue / 1000);
            box.Value = sec * 1000;
            SendDelay(player, magic);
        }

        private static void SendDelay(PlayerObject player, UserMagic magic)
        {
            if (player == null || magic == null) return;
            player.Enqueue(new S.MagicDelay { ObjectID = player.ObjectID, Spell = magic.Spell, Delay = magic.GetDelay() });
        }

        /// <summary>
        /// ClearSkillWaitTime：技能冷却清零。服务端立刻能放；客户端先把这个技能的冷却设成 0，
        /// 过一个冷却时长后再把真正的冷却发回去（这样不用改客户端，冷却图标也不会一直不转）。
        /// </summary>
        public static void ClearCooldown(PlayerObject player, UserMagic magic, int mode = 0)
        {
            if (player == null || magic == null) return;
            long delay = magic.GetDelay();
            magic.CastTime = int.MinValue; //和原版"冷却已好"的写法一致（见 PlayerObject 登录时的处理）

            //烈火剑法、反击（CounterAttack）另有自己的计时，一起清掉
            if (magic.Spell == Spell.FlamingSword)
            {
                player.FlamingSwordTime = 0;
                if (mode == 2 && !player.FlamingSword)
                {
                    //GOM 参数 2 = 2：立即可施放 → 直接把烈火点亮（不扣蓝），下一刀就是烈火
                    player.FlamingSword = true;
                    player.FlamingSwordTime = Envir.Time + 10000;
                    player.Enqueue(new S.SpellToggle { ObjectID = player.ObjectID, Spell = Spell.FlamingSword, CanUse = true });
                }
            }
            else if (magic.Spell == Spell.CounterAttack && !player.CounterAttack)
            {
                player.CounterAttackTime = 0;
            }
            player.Enqueue(new S.MagicDelay { ObjectID = player.ObjectID, Spell = magic.Spell, Delay = 0 });
            lock (Lock)
            {
                PendingRestores.RemoveAll(r => r.Player == player && r.Spell == magic.Spell);
                PendingRestores.Add(new DelayRestore { Player = player, Spell = magic.Spell, At = Envir.Time + delay + 500 });
            }
        }

        /// <summary>SKILLLEVEL：等级 0~3（雄哥引擎技能最高 3 级）。返回调整后的等级。</summary>
        public static int SetSkillLevel(PlayerObject player, UserMagic magic, string op, long value)
        {
            if (player == null || magic == null) return -1;
            int level = (int)SkillValue(op, magic.Level, value, 3);
            if (level != magic.Level)
            {
                magic.Level = (byte)level;
                magic.Experience = 0;
                player.RefreshStats();
                SendDelay(player, magic);
            }
            player.Enqueue(new S.MagicLeveled { ObjectID = player.ObjectID, Spell = magic.Spell, Level = magic.Level, Experience = magic.Experience });
            return level;
        }

        /// <summary>CHANGETRANPOINT：技能修炼点（经验），0~65535。</summary>
        public static int SetTrainPoint(PlayerObject player, UserMagic magic, string op, long value)
        {
            if (player == null || magic == null) return -1;
            int exp = (int)SkillValue(op, magic.Experience, value, ushort.MaxValue);
            magic.Experience = (ushort)exp;
            player.Enqueue(new S.MagicLeveled { ObjectID = player.ObjectID, Spell = magic.Spell, Level = magic.Level, Experience = magic.Experience });
            return exp;
        }

        /// <summary>技能属于哪个职业：按技能编号段（战 1-30 法 31-60 道 61-90 刺客 91-120 弓 121-150）。其它（自定义、地图技能）返回 null，不算任何职业。</summary>
        public static MirClass? SpellClass(Spell spell)
        {
            int n = (int)spell;
            if (spell is Spell.SunChaserSword or Spell.SkySplitter || n >= 1 && n <= 30) return MirClass.Warrior;
            if (n >= 31 && n <= 60) return MirClass.Wizard;
            if (n >= 61 && n <= 90) return MirClass.Taoist;
            if (n >= 91 && n <= 120) return MirClass.Assassin;
            if (n >= 121 && n <= 150) return MirClass.Archer;
            return null;
        }

        /// <summary>DELNOJOBSKILL（onlyOtherJobs=true）/ CLEARSKILL（false）。返回删了几个。</summary>
        public static int RemoveSkills(PlayerObject player, bool onlyOtherJobs)
        {
            if (player?.Info?.Magics == null) return 0;
            int removed = 0;
            for (int j = player.Info.Magics.Count - 1; j >= 0; j--)
            {
                UserMagic magic = player.Info.Magics[j];
                if (onlyOtherJobs)
                {
                    MirClass? cls = magic == null ? null : SpellClass(magic.Spell);
                    if (cls == null || cls.Value == player.Class) continue;
                }
                player.Info.Magics.RemoveAt(j);
                player.Enqueue(new S.RemoveMagic { PlaceId = j });
                removed++;
            }
            if (removed > 0) player.RefreshStats();
            return removed;
        }

        #endregion

        #region 宝宝

        private sealed class SlaveMod
        {
            public readonly Dictionary<int, int> Values = new();
            public int PowerRate = 100;
            public long PowerExpire;
        }

        private static readonly ConditionalWeakTable<MonsterObject, SlaveMod> SlaveMods = new();
        private static readonly List<WeakReference<MonsterObject>> PowerTimed = new();

        /// <summary>ChangeSlaveAbility / GetSlaveAbility 支持的属性号（照 GOM 编号）。</summary>
        public static bool IsSupportedAbility(int type) => (type >= 1 && type <= 12) || type == 14 || type == 15;

        public static string AbilityName(int type)
        {
            switch (type)
            {
                case 1: return "当前血";
                case 2: return "最大血";
                case 3: return "防御下限";
                case 4: return "防御上限";
                case 5: return "魔御下限";
                case 6: return "魔御上限";
                case 7: return "攻击下限";
                case 8: return "攻击上限";
                case 9: return "魔法下限";
                case 10: return "魔法上限";
                case 11: return "道术下限";
                case 12: return "道术上限";
                case 14: return "移动速度";
                case 15: return "攻击速度";
                default: return "属性" + type;
            }
        }

        private static Stat? AbilityStat(int type)
        {
            switch (type)
            {
                case 2: return Stat.HP;
                case 3: return Stat.MinAC;
                case 4: return Stat.MaxAC;
                case 5: return Stat.MinMAC;
                case 6: return Stat.MaxMAC;
                case 7: return Stat.MinDC;
                case 8: return Stat.MaxDC;
                case 9: return Stat.MinMC;
                case 10: return Stat.MaxMC;
                case 11: return Stat.MinSC;
                case 12: return Stat.MaxSC;
                default: return null;
            }
        }

        public static int GetAbility(MonsterObject pet, int type)
        {
            if (pet == null) return 0;
            switch (type)
            {
                case 1: return pet.HP;
                case 14: return pet.MoveSpeed;
                case 15: return pet.AttackSpeed;
            }
            Stat? stat = AbilityStat(type);
            return stat.HasValue ? pet.Stats[stat.Value] : 0;
        }

        /// <summary>MonsterObject.RefreshAll 最后调用：把脚本改过的宝宝属性、攻击倍数重新套上（等级、BUFF 变化后不会丢）。</summary>
        public static void ApplySlave(MonsterObject monster)
        {
            if (monster == null || !SlaveMods.TryGetValue(monster, out SlaveMod mod)) return;

            if (mod.PowerRate != 100)
            {
                foreach (Stat s in new[] { Stat.MinDC, Stat.MaxDC, Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC })
                    monster.Stats[s] = (int)Math.Min(int.MaxValue, (long)monster.Stats[s] * mod.PowerRate / 100);
            }

            foreach (KeyValuePair<int, int> kv in mod.Values)
            {
                switch (kv.Key)
                {
                    case 14:
                        monster.MoveSpeed = (ushort)Math.Clamp(kv.Value, 100, ushort.MaxValue);
                        break;
                    case 15:
                        monster.AttackSpeed = (ushort)Math.Clamp(kv.Value, 100, ushort.MaxValue);
                        break;
                    default:
                        Stat? stat = AbilityStat(kv.Key);
                        if (stat.HasValue) monster.Stats[stat.Value] = kv.Key == 2 ? Math.Max(1, kv.Value) : kv.Value;
                        break;
                }
            }

            if (monster.HP > monster.Stats[Stat.HP]) monster.HP = monster.Stats[Stat.HP];
        }

        private static void Refresh(MonsterObject pet)
        {
            pet.RefreshAll();
            if (pet.HP > pet.Stats[Stat.HP]) pet.HP = pet.Stats[Stat.HP];
            pet.BroadcastHealthChange();
        }

        /// <summary>ChangeSlaveAbility：属性号 值。1 当前血直接改，其它记住（等级变了也保持）。</summary>
        public static void SetAbility(MonsterObject pet, int type, int value)
        {
            if (pet == null || !IsSupportedAbility(type)) return;
            if (type == 1)
            {
                pet.HP = Math.Clamp(value, 1, Math.Max(1, pet.Stats[Stat.HP]));
                pet.BroadcastHealthChange();
                return;
            }
            SlaveMod mod = SlaveMods.GetValue(pet, _ => new SlaveMod());
            mod.Values[type] = value;
            Refresh(pet);
        }

        /// <summary>ChangeSlaveLevel：宝宝等级 0~7。</summary>
        public static void SetPetLevel(MonsterObject pet, string op, long value)
        {
            if (pet == null) return;
            int level = (int)Math.Clamp(ApplyOp(op, pet.PetLevel, value), 0, 7);
            pet.PetLevel = (byte)level;
            if (pet.MaxPetLevel < level) pet.MaxPetLevel = (byte)level;
            pet.PetExperience = 0;
            Refresh(pet);
            pet.RefreshNameColour();
        }

        /// <summary>ChangeSlavePowerRate：攻击倍数（100 = 1 倍），seconds 秒后恢复，0 = 一直有效。</summary>
        public static void SetPowerRate(MonsterObject pet, string op, long rate, long seconds)
        {
            if (pet == null) return;
            SlaveMod mod = SlaveMods.GetValue(pet, _ => new SlaveMod());
            mod.PowerRate = (int)Math.Clamp(ApplyOp(op, mod.PowerRate, rate), 0, 100000);
            mod.PowerExpire = seconds > 0 ? Envir.Time + seconds * 1000 : 0;
            if (mod.PowerExpire > 0)
            {
                lock (Lock)
                {
                    PowerTimed.RemoveAll(w => !w.TryGetTarget(out MonsterObject m) || m == pet);
                    PowerTimed.Add(new WeakReference<MonsterObject>(pet));
                }
            }
            Refresh(pet);
        }

        public static int GetPowerRate(MonsterObject pet) => pet != null && SlaveMods.TryGetValue(pet, out SlaveMod mod) ? mod.PowerRate : 100;

        /// <summary>MOVESLAVE：index=0 全部宝宝，&gt;0 第几只（按召唤顺序，从 1 数）。移到主人所在地图的坐标。</summary>
        public static int MoveSlaves(PlayerObject player, int index, int x, int y)
        {
            if (player?.Pets == null || player.CurrentMap == null) return 0;
            int moved = 0;
            List<MonsterObject> pets = player.Pets.Where(p => p != null && !p.Dead && p.Node != null).ToList();
            for (int i = 0; i < pets.Count; i++)
            {
                if (index > 0 && i != index - 1) continue;
                if (pets[i].Teleport(player.CurrentMap, new Point(x, y))) moved++;
            }
            return moved;
        }

        /// <summary>KillCallMob：杀宝宝。vanish=true 直接消失（不播死亡、不跑死亡脚本）。count&lt;=0 为全部同名。</summary>
        public static int KillPets(PlayerObject player, string name, int count, bool vanish)
        {
            int killed = 0;
            foreach (MonsterObject pet in LivePets(player, name))
            {
                if (count > 0 && killed >= count) break;
                if (vanish)
                {
                    pet.HP = 0;
                    pet.Dead = true;
                    pet.DeadTime = 0;
                    pet.OperateTime = 0;
                    // 静默撤回不经过 Die。只结算一次，下一轮 Process 统一收尾并发 ObjectRemove。
                    Envir.MonsterCount--;
                    pet.CurrentMap.MonsterCount--;
                }
                else
                {
                    pet.Die();
                }
                killed++;
            }
            return killed;
        }

        #endregion

        /// <summary>Envir 主循环每轮调用：技能冷却显示还原、宝宝攻击倍数到时。</summary>
        public static void Process()
        {
            if (PendingRestores.Count == 0 && PowerTimed.Count == 0) return;
            long now = Envir.Time;

            List<DelayRestore> due = null;
            List<MonsterObject> expired = null;
            lock (Lock)
            {
                for (int i = PendingRestores.Count - 1; i >= 0; i--)
                {
                    if (PendingRestores[i].At > now) continue;
                    (due ??= new List<DelayRestore>()).Add(PendingRestores[i]);
                    PendingRestores.RemoveAt(i);
                }

                for (int i = PowerTimed.Count - 1; i >= 0; i--)
                {
                    if (!PowerTimed[i].TryGetTarget(out MonsterObject m) || m.Dead || m.Node == null || !SlaveMods.TryGetValue(m, out SlaveMod mod) || mod.PowerExpire == 0)
                    {
                        PowerTimed.RemoveAt(i);
                        continue;
                    }
                    if (mod.PowerExpire > now) continue;
                    mod.PowerRate = 100;
                    mod.PowerExpire = 0;
                    PowerTimed.RemoveAt(i);
                    (expired ??= new List<MonsterObject>()).Add(m);
                }
            }

            if (due != null)
            {
                foreach (DelayRestore r in due)
                {
                    if (r.Player?.Node == null || r.Player.Info?.Magics == null) continue;
                    UserMagic magic = r.Player.Info.Magics.FirstOrDefault(m => m != null && m.Spell == r.Spell);
                    if (magic != null) SendDelay(r.Player, magic);
                }
            }

            if (expired != null)
                foreach (MonsterObject m in expired) Refresh(m);
        }
    }
}
