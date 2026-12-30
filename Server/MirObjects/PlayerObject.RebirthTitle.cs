using System.Drawing;
using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    /// <summary>
    /// 转生 + 称号 + 时装 + 翅膀（feature-rebirth-title）。
    /// 配置见 Server\MirEnvir\RebirthTitle.cs 和服务端 Configs\RebirthTitle.ini / Titles.txt / Fashion.txt / Wings.txt。
    /// </summary>
    public partial class PlayerObject
    {
        public Stats ExtraStats = new Stats();

        public CharacterExtra Extra => Info == null ? null : CharacterExtraStore.Get(Info);

        public int RebirthLevel => Extra?.Rebirth ?? 0;

        private long _prayerSetRefreshAt;
        private HashSet<ItemSet> _lastEquipmentSets;

        internal void TrackEquipmentSetEvents(HashSet<ItemSet> active)
        {
            var previous = _lastEquipmentSets;
            _lastEquipmentSets = active;
            if (!safeZoneTriggersReady || previous == null) return;

            foreach (var set in previous)
                if (!active.Contains(set)) ScriptTriggers.OnEtSetChanged(this, set, false);
            foreach (var set in active)
                if (!previous.Contains(set)) ScriptTriggers.OnEtSetChanged(this, set, true);
        }

        internal bool UpdatePrayerSet(bool qualified)
        {
            _prayerSetRefreshAt = 0;
            var extra = Extra;
            if (extra == null) return false;
            if (!qualified || EquipmentSetRules.PrayerSeconds == 0)
            {
                extra.PrayerExpiresUtc = null;
                return qualified;
            }

            DateTime now = DateTime.UtcNow;
            extra.PrayerExpiresUtc ??= now.AddSeconds(EquipmentSetRules.PrayerSeconds);
            TimeSpan remaining = extra.PrayerExpiresUtc.Value - now;
            if (remaining <= TimeSpan.Zero) return false;

            _prayerSetRefreshAt = Envir.Time + Math.Max(1L, (long)remaining.TotalMilliseconds);
            return true;
        }

        #region 属性 / 外观 / 光环

        public override void RefreshExtraStats()
        {
            ExtraStats = ComputeExtraStats();
            Stats.Add(ExtraStats);
        }

        private Stats ComputeExtraStats()
        {
            Stats total = new Stats();
            CharacterExtra x = Extra;
            if (x == null) return total;

            if (RebirthTitleConfig.RebirthEnabled && x.Rebirth > 0)
            {
                if (RebirthTitleConfig.RebirthCumulativeStats)
                {
                    for (int i = 1; i <= x.Rebirth; i++)
                    {
                        RebirthRule rule = RebirthTitleConfig.GetRule(i);
                        if (rule != null) total.Add(rule.Stats);
                    }
                }
                else
                {
                    RebirthRule rule = RebirthTitleConfig.GetRule(x.Rebirth);
                    if (rule != null) total.Add(rule.Stats);
                }
            }

            for (byte kind = 0; kind < 3; kind++)
            {
                if (!RebirthTitleConfig.KindEnabled(kind)) continue;
                Dictionary<short, ExtraLookInfo> list = RebirthTitleConfig.GetList(kind);

                if (RebirthTitleConfig.KindOnlyActiveStats(kind))
                {
                    short active = x.GetActive(kind);
                    if (active > 0 && x.Owned(kind).Contains(active) && list.TryGetValue(active, out ExtraLookInfo info))
                        total.Add(info.Stats);
                }
                else
                {
                    foreach (short index in x.Owned(kind))
                        if (list.TryGetValue(index, out ExtraLookInfo info))
                            total.Add(info.Stats);
                }
            }

            return total;
        }

        private ExtraLookInfo GetActiveLook(byte kind)
        {
            CharacterExtra x = Extra;
            if (x == null || !RebirthTitleConfig.KindEnabled(kind)) return null;
            short active = x.GetActive(kind);
            if (active <= 0 || !x.Owned(kind).Contains(active)) return null;
            return RebirthTitleConfig.GetList(kind).TryGetValue(active, out ExtraLookInfo info) ? info : null;
        }

        private ItemInfo FashionItem(ItemType type)
        {
            int slot = ExtraEquipTable.Current.FirstSlotFor(type);
            if (slot < 0 || Info.Equipment == null || slot >= Info.Equipment.Length) return null;
            UserItem item = Info.Equipment[slot];
            if (item?.Info?.Type != type || item.Info.Shape < 0 ||
                item.CurrentDura == 0 && item.Info.Durability > 0) return null;
            return item.Info;
        }

        protected override void ApplyLookOverrides()
        {
            if (Info == null) return;
            if (!ScriptFashionShown) return;

            // 实物只覆盖外观。原武器、衣服仍各占原位，授权时装优先。
            if (FashionItem(ItemType.FashionArmour) is { } dress) Looks_Armour = dress.Shape;
            if (FashionItem(ItemType.FashionWeapon) is { } weapon) Looks_Weapon = weapon.Shape;

            ExtraLookInfo fashion = GetActiveLook(1);
            if (fashion != null)
            {
                if (fashion.Armour >= 0) Looks_Armour = fashion.Armour;
                //只有拿着武器时才替换武器外观
                if (fashion.Weapon >= 0 && Looks_Weapon >= 0) Looks_Weapon = fashion.Weapon;
            }

            ExtraLookInfo wing = GetActiveLook(2);
            if (wing != null && wing.Wing > 0) Looks_Wings = wing.Wing;
        }

        protected override LevelEffects GetExtraLevelEffects()
        {
            if (Info == null || !RebirthTitleConfig.RebirthEnabled) return LevelEffects.None;
            RebirthRule rule = RebirthTitleConfig.GetRule(RebirthLevel);
            if (rule == null) return LevelEffects.None;
            switch (rule.Effect)
            {
                case 1: return LevelEffects.Rebirth1;
                case 2: return LevelEffects.Rebirth2;
                case 3: return LevelEffects.Rebirth3;
                default: return LevelEffects.None;
            }
        }

        #endregion

        #region 发给客户端

        public byte ExtraRebirthTag => (byte)(RebirthTitleConfig.RebirthEnabled && RebirthTitleConfig.RebirthShowOverHead ? Math.Min(255, RebirthLevel) : 0);

        public short ExtraTitleIndex => RebirthTitleConfig.TitleShowOverHead ? (GetActiveLook(0)?.Index ?? 0) : (short)0;
        public string ExtraTitleName => RebirthTitleConfig.TitleShowOverHead ? (GetActiveLook(0)?.Name ?? string.Empty) : string.Empty;
        public Color ExtraTitleColour => GetActiveLook(0)?.Colour ?? Color.White;

        private S.ObjectExtraUpdate GetExtraUpdate()
        {
            bool hidden = MapParameters.HideNames(CurrentMap);
            return new S.ObjectExtraUpdate
            {
                ObjectID = ObjectID,
                RebirthLevel = MapParameters.FreeForAll(CurrentMap) ? (byte)0 : ExtraRebirthTag,
                TitleIndex = hidden ? (short)0 : ExtraTitleIndex,
                TitleName = hidden ? string.Empty : ExtraTitleName,
                TitleColour = ExtraTitleColour,
                RankName = RankNameForDisplay(hidden),
            };
        }

        public void SendUserExtraInfo(bool openDialog)
        {
            CharacterExtra x = Extra;
            if (x == null) return;

            S.UserExtraInfo p = new S.UserExtraInfo
            {
                RebirthLevel = (byte)Math.Min(255, x.Rebirth),
                MaxRebirth = (byte)(RebirthTitleConfig.RebirthEnabled ? Math.Min(255, RebirthTitleConfig.MaxRebirth) : 0),
                ExtraStats = new Stats(ExtraStats),
                OpenDialog = openDialog,
            };

            ExtraLookInfo fashion = GetActiveLook(1);
            if (fashion != null)
            {
                p.FashionArmour = fashion.Armour;
                p.FashionWeapon = fashion.Weapon;
            }
            ExtraLookInfo wing = GetActiveLook(2);
            if (wing != null) p.FashionWing = wing.Wing;

            for (byte kind = 0; kind < 3; kind++)
            {
                if (!RebirthTitleConfig.KindEnabled(kind)) continue;
                Dictionary<short, ExtraLookInfo> list = RebirthTitleConfig.GetList(kind);
                foreach (short index in x.Owned(kind).OrderBy(i => i))
                {
                    if (!list.TryGetValue(index, out ExtraLookInfo info)) continue;
                    string stats = RebirthTitleConfig.DescribeStats(info.Stats);
                    p.Entries.Add(new S.ExtraLookEntry
                    {
                        Kind = kind,
                        Index = index,
                        Name = info.Name,
                        Colour = info.Colour,
                        Description = string.IsNullOrEmpty(info.Description) ? stats : (stats.Length > 0 ? stats + "  " + info.Description : info.Description),
                        Active = x.GetActive(kind) == index,
                    });
                }
            }

            Enqueue(p);
        }

        /// <summary>转生、称号、时装、翅膀有变化后调用：重算属性、外观、光环并通知自己和周围玩家。</summary>
        public void RefreshExtra()
        {
            RefreshStats();      //会顺带刷新外观（ApplyLookOverrides）并广播给周围玩家

            LevelEffects old = LevelEffects;
            SetLevelEffects();
            if (old != LevelEffects)
            {
                var le = new S.ObjectLevelEffects { ObjectID = ObjectID, LevelEffects = LevelEffects };
                Enqueue(le);
                Broadcast(le);
            }

            S.ObjectExtraUpdate update = GetExtraUpdate();
            Enqueue(update);
            Broadcast(update);

            SendUserExtraInfo(false);
            GetPlayerStats();
        }

        private void GetPlayerStats()
        {
            //客户端会根据 UserExtraInfo 自己重算属性；这里只把血蓝上限同步一下
            Enqueue(new S.HealthChanged { HP = HP, MP = MP });
        }

        #endregion

        #region 转生

        public string GetRebirthTag(int level)
        {
            try { return string.Format(RebirthTitleConfig.RebirthTagFormat, level); }
            catch { return level + "转"; }
        }

        /// <summary>说明下一转要什么。</summary>
        public void ShowRebirthInfo()
        {
            if (!RebirthTitleConfig.RebirthEnabled)
            {
                ReceiveChat(GameFeatures.ClosedNotice, ChatType.System);
                return;
            }

            int cur = RebirthLevel;
            ReceiveChat(string.Format("当前转生：{0}（最高 {1} 转）", cur == 0 ? "未转生" : GetRebirthTag(cur), RebirthTitleConfig.MaxRebirth), ChatType.Hint);

            string stats = RebirthTitleConfig.DescribeStats(ComputeRebirthStatsOnly(cur));
            if (stats.Length > 0) ReceiveChat("转生加成：" + stats, ChatType.Hint);

            if (cur >= RebirthTitleConfig.MaxRebirth)
            {
                ReceiveChat("已经是最高转生了。", ChatType.Hint);
                return;
            }

            RebirthRule rule = RebirthTitleConfig.GetRule(cur + 1);
            if (rule == null) return;

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("下一转（{0}）：需要等级 {1}", GetRebirthTag(cur + 1), rule.ReqLevel);
            if (rule.Gold > 0) sb.AppendFormat("，金币 {0}", rule.Gold);
            if (rule.ItemName.Length > 0 && rule.ItemCount > 0)
            {
                ItemInfo item = Envir.GetItemInfo(rule.ItemName, out _);
                sb.AppendFormat("，物品 {0} x{1}", item?.FriendlyName ?? rule.ItemName, rule.ItemCount);
            }
            sb.AppendFormat("；转后等级 {0}", rule.LevelAfter);
            ReceiveChat(sb.ToString(), ChatType.Hint);

            string next = RebirthTitleConfig.DescribeStats(rule.Stats);
            if (next.Length > 0) ReceiveChat("下一转加：" + next, ChatType.Hint);
        }

        private Stats ComputeRebirthStatsOnly(int level)
        {
            Stats total = new Stats();
            if (level <= 0) return total;
            if (RebirthTitleConfig.RebirthCumulativeStats)
            {
                for (int i = 1; i <= level; i++)
                {
                    RebirthRule r = RebirthTitleConfig.GetRule(i);
                    if (r != null) total.Add(r.Stats);
                }
            }
            else
            {
                RebirthRule r = RebirthTitleConfig.GetRule(level);
                if (r != null) total.Add(r.Stats);
            }
            return total;
        }

        /// <summary>按配置的规则转生一次。成功返回 true（NPC 脚本 #ACT REBIRTH 和 @转生 都走这里）。</summary>
        public bool TryRebirth(bool quiet = false, bool dryRun = false)
        {
            if (!RebirthTitleConfig.RebirthEnabled)
            {
                if (!quiet) ReceiveChat(GameFeatures.ClosedNotice, ChatType.System);
                return false;
            }

            if (Dead)
            {
                if (!quiet) ReceiveChat("死亡状态不能转生。", ChatType.System);
                return false;
            }

            CharacterExtra x = Extra;
            int next = x.Rebirth + 1;

            if (x.Rebirth >= RebirthTitleConfig.MaxRebirth)
            {
                if (!quiet) ReceiveChat("已经是最高转生了。", ChatType.System);
                return false;
            }

            RebirthRule rule = RebirthTitleConfig.GetRule(next);
            if (rule == null) return false;

            if (Level < rule.ReqLevel)
            {
                if (!quiet) ReceiveChat(string.Format("{0}需要等级 {1}，你现在 {2} 级。", GetRebirthTag(next), rule.ReqLevel, Level), ChatType.System);
                return false;
            }

            if (rule.Gold > 0 && Account.Gold < rule.Gold)
            {
                if (!quiet) ReceiveChat(string.Format("{0}需要金币 {1}。", GetRebirthTag(next), rule.Gold), ChatType.System);
                return false;
            }

            ItemInfo needItem = null;
            if (rule.ItemName.Length > 0 && rule.ItemCount > 0)
            {
                needItem = StrengthenSystem.ConfiguredMaterial(rule.ItemName, RebirthTitleConfig.IniPath, "Rebirth", "Item", next);
                if (needItem == null)
                {
                    if (!quiet) ReceiveChat("转生物品配置有误，请联系管理员。", ChatType.System);
                    return false;
                }

                if (MaterialCount(needItem) < rule.ItemCount)
                {
                    if (!quiet) ReceiveChat(string.Format("{0}需要物品 {1} x{2}。", GetRebirthTag(next), needItem.FriendlyName, rule.ItemCount), ChatType.System);
                    return false;
                }
            }

            if (dryRun) return true;

            // 先完成材料收取，失败不影响金币和转生记录。
            if (needItem != null && !StrengthenSystem.TryConsumeMaterials(this, needItem, rule.ItemCount, null))
            {
                if (!quiet) ReceiveChat("可用的转生材料不足。", ChatType.System);
                return false;
            }
            if (rule.Gold > 0)
            {
                Account.Gold -= rule.Gold;
                Enqueue(new S.LoseGold { Gold = rule.Gold });
            }

            //转生
            x.Rebirth = next;
            ushort oldLevel = Level;
            Level = rule.LevelAfter;
            Experience = 0;
            LevelUp(); //重算属性并通知客户端等级/经验（等级降低也走这里，和 GM @LEVEL 一样）

            RefreshExtra();

            ReceiveChat(string.Format("转生成功！现在是{0}，等级 {1} → {2}。", GetRebirthTag(next), oldLevel, Level), ChatType.Hint);
            MessageQueue.Enqueue(string.Format("{0} 转生到 {1} 转（等级 {2} → {3}）", Name, next, oldLevel, Level));

            if (RebirthTitleConfig.RebirthAnnounce && !quiet)
            {
                string text;
                try { text = string.Format(RebirthTitleConfig.RebirthAnnounceFormat, Name, next); }
                catch { text = string.Format("恭喜【{0}】完成第 {1} 次转生！", Name, next); }
                Envir.Broadcast(new S.Chat { Message = text, Type = ChatType.Announcement });
            }

            return true;
        }

        /// <summary>只检查条件够不够（NPC 脚本 #IF CANREBIRTH）。</summary>
        public bool CanRebirth()
        {
            return TryRebirth(true, true);
        }

        /// <summary>GM / 脚本直接设置转生次数（不扣东西、不改等级）。</summary>
        public void SetRebirth(int level)
        {
            Extra.Rebirth = Math.Max(0, Math.Min(RebirthTitleConfig.MaxRebirth, level));
            RefreshExtra();
        }

        #endregion

        /// <summary>996/GOM 的 RENEWLEVEL：直接设转生次数和等级（不扣东西）。</summary>
        public void RenewLevel(int rebirth, ushort level)
        {
            Extra.Rebirth = Math.Max(0, Math.Min(RebirthTitleConfig.MaxRebirth, rebirth));
            if (level > 0 && level != Level)
            {
                Level = level;
                Experience = 0;
                LevelUp();
            }
            RefreshExtra();
        }

        #region 称号 / 时装 / 翅膀

        /// <summary>脚本参数可以写编号，也可以写名称（996 习惯写称号名）。找不到返回 0。</summary>
        public static short ResolveLook(byte kind, string text)
        {
            text = (text ?? string.Empty).Trim();
            if (short.TryParse(text, out short index)) return index;
            foreach (ExtraLookInfo info in RebirthTitleConfig.GetList(kind).Values)
                if (string.Equals(info.Name, text, StringComparison.OrdinalIgnoreCase)) return info.Index;
            return 0;
        }

        public bool HasLook(byte kind, short index)
        {
            return Extra?.Owned(kind).Contains(index) ?? false;
        }

        private void ChangeActiveLook(CharacterExtra x, byte kind, short index)
        {
            short previous = x.GetActive(kind);
            x.SetActive(kind, index);
            if (kind == 0 && previous != index) ScriptTriggers.OnTitleChanged(this, previous, index);
        }

        /// <summary>给一个称号/时装/翅膀。autoWear = 没有佩戴中的就自动戴上。</summary>
        public bool GiveLook(byte kind, short index, bool autoWear = true)
        {
            if (!RebirthTitleConfig.GetList(kind).TryGetValue(index, out ExtraLookInfo info)) return false;

            CharacterExtra x = Extra;
            List<short> owned = x.Owned(kind);
            if (!owned.Contains(index)) owned.Add(index);

            if (autoWear && x.GetActive(kind) <= 0) ChangeActiveLook(x, kind, index);

            ReceiveChat(string.Format("获得{0}：{1}", RebirthTitleConfig.KindName(kind), info.Name), ChatType.Hint);
            RefreshExtra();
            return true;
        }

        public bool TakeLook(byte kind, short index)
        {
            CharacterExtra x = Extra;
            List<short> owned = x.Owned(kind);
            if (!owned.Remove(index)) return false;

            if (x.GetActive(kind) == index) ChangeActiveLook(x, kind, 0);

            string name = RebirthTitleConfig.GetList(kind).TryGetValue(index, out ExtraLookInfo info) ? info.Name : index.ToString();
            ReceiveChat(string.Format("失去{0}：{1}", RebirthTitleConfig.KindName(kind), name), ChatType.Hint);
            RefreshExtra();
            return true;
        }

        public void WearLook(byte kind, short index)
        {
            string kindName = RebirthTitleConfig.KindName(kind);

            if (!RebirthTitleConfig.KindEnabled(kind))
            {
                ReceiveChat(kind == 2 ? $"本服没有开启{kindName}。" : GameFeatures.ClosedNotice, ChatType.System);
                return;
            }

            CharacterExtra x = Extra;

            if (index <= 0)
            {
                ChangeActiveLook(x, kind, 0);
                ReceiveChat(string.Format("已卸下{0}。", kindName), ChatType.Hint);
                RefreshExtra();
                return;
            }

            if (!x.Owned(kind).Contains(index) || !RebirthTitleConfig.GetList(kind).TryGetValue(index, out ExtraLookInfo info))
            {
                ReceiveChat(string.Format("你没有这个{0}（编号 {1}）。", kindName, index), ChatType.System);
                return;
            }

            ChangeActiveLook(x, kind, index);
            ReceiveChat(string.Format("已佩戴{0}：{1}", kindName, info.Name), ChatType.Hint);
            RefreshExtra();
        }

        private void ListLooks(byte kind)
        {
            string kindName = RebirthTitleConfig.KindName(kind);
            CharacterExtra x = Extra;
            Dictionary<short, ExtraLookInfo> list = RebirthTitleConfig.GetList(kind);

            List<short> owned = x.Owned(kind).Where(list.ContainsKey).OrderBy(i => i).ToList();
            if (owned.Count == 0)
            {
                ReceiveChat(string.Format("你还没有{0}。", kindName), ChatType.Hint);
                return;
            }

            ReceiveChat(string.Format("你的{0}（输入 @{0} 编号 佩戴，@{0} 0 卸下）：", kindName), ChatType.Hint);
            foreach (short index in owned)
            {
                ExtraLookInfo info = list[index];
                string stats = RebirthTitleConfig.DescribeStats(info.Stats);
                ReceiveChat(string.Format("  {0}. {1}{2}{3}", index, info.Name, x.GetActive(kind) == index ? "（佩戴中）" : "", stats.Length > 0 ? "  " + stats : ""), ChatType.Hint);
            }
        }

        #endregion

        #region 命令

        private static bool TryKind(string word, out byte kind)
        {
            switch (word)
            {
                case "称号": case "TITLE": kind = 0; return true;
                case "时装": case "FASHION": kind = 1; return true;
                case "翅膀": case "WING": kind = 2; return true;
                default: kind = 0; return false;
            }
        }

        /// <summary>
        /// 处理转生/称号相关的 @命令。是这类命令就返回 true。
        ///  玩家：@转生  @转生信息  @称号 [编号|0]  @时装 [编号|0]  @翅膀 [编号|0]
        ///  GM：  @设转生 角色名 次数   @给称号/@给时装/@给翅膀 角色名 编号   @收称号/@收时装/@收翅膀 角色名 编号   @重载转生称号
        /// </summary>
        public bool ProcessExtraCommand(string[] parts)
        {
            string cmd = parts[0].ToUpper();
            byte kind;

            switch (cmd)
            {
                case "转生":
                case "REBIRTH":
                    if (RefuseClosed(GameFeature.Rebirth)) return true;
                    if (!RebirthTitleConfig.RebirthPlayerCommand && !IsGM)
                    {
                        ReceiveChat("请找转生 NPC 转生。", ChatType.System);
                        ShowRebirthInfo();
                        return true;
                    }
                    TryRebirth();
                    return true;

                case "转生信息":
                case "REBIRTHINFO":
                    ShowRebirthInfo();
                    return true;

                case "称号":
                case "时装":
                case "翅膀":
                case "TITLE":
                case "FASHION":
                case "WING":
                    TryKind(cmd, out kind);
                    if (!RebirthTitleConfig.KindEnabled(kind))
                    {
                        ReceiveChat(kind == 2 ? "本服没有开启翅膀。" : GameFeatures.ClosedNotice, ChatType.System);
                        return true;
                    }
                    if (parts.Length < 2)
                    {
                        if (RefuseClosed(GameFeature.Appearance)) return true;
                        ListLooks(kind);
                        SendUserExtraInfo(true); //打开称号窗口
                        return true;
                    }
                    if (parts[1] == "0") WearLook(kind, 0);
                    else
                    {
                        short wear = ResolveLook(kind, parts[1]);
                        if (wear > 0) WearLook(kind, wear);
                        else ReceiveChat(string.Format("用法：@{0} 编号或名称（0 = 卸下）", RebirthTitleConfig.KindName(kind)), ChatType.System);
                    }
                    return true;

                case "设转生":
                case "SETREBIRTH":
                    {
                        if (!IsGM) return true;
                        if (parts.Length < 3 || !int.TryParse(parts[2], out int level))
                        {
                            ReceiveChat("用法：@设转生 角色名 次数", ChatType.System);
                            return true;
                        }
                        PlayerObject target = Envir.GetPlayer(parts[1]);
                        if (target == null)
                        {
                            ReceiveChat("找不到在线玩家：" + parts[1], ChatType.System);
                            return true;
                        }
                        target.SetRebirth(level);
                        ReceiveChat(string.Format("{0} 的转生次数设为 {1}。", target.Name, target.RebirthLevel), ChatType.System);
                        MessageQueue.Enqueue(string.Format("GM {0} 把 {1} 的转生设为 {2}", Name, target.Name, target.RebirthLevel));
                        return true;
                    }

                case "给称号": case "给时装": case "给翅膀":
                case "GIVETITLE": case "GIVEFASHION": case "GIVEWING":
                case "收称号": case "收时装": case "收翅膀":
                case "TAKETITLE": case "TAKEFASHION": case "TAKEWING":
                    {
                        if (!IsGM) return true;
                        bool give = cmd.StartsWith("给") || cmd.StartsWith("GIVE");
                        string word = cmd.StartsWith("给") || cmd.StartsWith("收") ? cmd.Substring(1) : cmd.Substring(4);
                        TryKind(word, out kind);
                        string kindName = RebirthTitleConfig.KindName(kind);

                        short index = parts.Length < 3 ? (short)0 : ResolveLook(kind, parts[2]);
                        if (index <= 0)
                        {
                            ReceiveChat(string.Format("用法：@{0}{1} 角色名 编号", give ? "给" : "收", kindName), ChatType.System);
                            return true;
                        }
                        PlayerObject target = Envir.GetPlayer(parts[1]);
                        if (target == null)
                        {
                            ReceiveChat("找不到在线玩家：" + parts[1], ChatType.System);
                            return true;
                        }
                        bool ok = give ? target.GiveLook(kind, index) : target.TakeLook(kind, index);
                        ReceiveChat(ok ? string.Format("已{0} {1} {2} {3}。", give ? "给" : "收回", target.Name, kindName, index)
                                       : string.Format("失败：{0} 编号 {1} 不存在，或对方{2}。", kindName, index, give ? "配置里没有" : "没有这个"), ChatType.System);
                        if (ok) MessageQueue.Enqueue(string.Format("GM {0} {1} {2} {3} {4}", Name, give ? "给" : "收", target.Name, kindName, index));
                        return true;
                    }

                case "重载转生称号":
                case "RELOADREBIRTH":
                    if (!IsGM) return true;
                    RebirthTitleConfig.Load();
                    foreach (PlayerObject p in Envir.Players) p.RefreshExtra();
                    ReceiveChat(string.Format("已重新读取转生/称号配置：最高 {0} 转，称号 {1}，时装 {2}，翅膀 {3}。",
                        RebirthTitleConfig.MaxRebirth, RebirthTitleConfig.Titles.Count, RebirthTitleConfig.Fashions.Count, RebirthTitleConfig.Wings.Count), ChatType.System);
                    return true;
            }

            return false;
        }

        #endregion
    }
}
