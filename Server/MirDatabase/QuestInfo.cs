using Server.MirObjects;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirDatabase
{
    public class QuestInfo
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

        public uint NpcIndex;
        public NPCInfo NpcInfo;

        private uint _finishNpcIndex;

        public uint FinishNpcIndex
        {
            get { return _finishNpcIndex == 0 ? NpcIndex : _finishNpcIndex; }
            set { _finishNpcIndex = value; }
        }

        public NPCObject FinishNPC
        {
            get
            {
                return Envir.NPCs.Single(x => x.ObjectID == FinishNpcIndex);
            }
        }

        public string
            Name = string.Empty,
            Group = string.Empty,
            FileName = string.Empty,
            GotoMessage = string.Empty,
            KillMessage = string.Empty,
            ItemMessage = string.Empty,
            FlagMessage = string.Empty;

        public List<string> Description = new List<string>();
        public List<string> TaskDescription = new List<string>();
        public List<string> ReturnDescription = new List<string>();
        public List<string> CompletionDescription = new List<string>();

        public int RequiredMinLevel, RequiredMaxLevel, RequiredQuest;
        public RequiredClass RequiredClass = RequiredClass.None;

        public QuestType Type;

        public int TimeLimitInSeconds = 0;

        public List<QuestItemTask> CarryItems = new List<QuestItemTask>();

        public List<QuestKillTask> KillTasks = new List<QuestKillTask>();
        public List<QuestItemTask> ItemTasks = new List<QuestItemTask>();
        public List<QuestFlagTask> FlagTasks = new List<QuestFlagTask>();
        //TODO: ZoneTasks
        //TODO: EscortTasks

        public uint GoldReward;
        public uint ExpReward;
        public uint CreditReward;
        public List<QuestItemReward> FixedRewards = new List<QuestItemReward>();
        public List<QuestItemReward> SelectRewards = new List<QuestItemReward>();

        private Regex _regexMessage = new Regex("\"([^\"]*)\"");


        public QuestInfo() { }

        public QuestInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();
            Name = reader.ReadString();
            Group = reader.ReadString();
            FileName = reader.ReadString();
            RequiredMinLevel = reader.ReadInt32();

            RequiredMaxLevel = reader.ReadInt32();
            if (RequiredMaxLevel == 0) RequiredMaxLevel = ushort.MaxValue;

            RequiredQuest = reader.ReadInt32();
            RequiredClass = (RequiredClass)reader.ReadByte();
            Type = (QuestType)reader.ReadByte();
            GotoMessage = reader.ReadString();
            KillMessage = reader.ReadString();
            ItemMessage = reader.ReadString();
            FlagMessage = reader.ReadString();

            if (Envir.LoadVersion > 90)
            {
                TimeLimitInSeconds = reader.ReadInt32();
            }

            LoadInfo();
        }

        public void Save(BinaryWriter writer)
        {
            writer.Write(Index);
            writer.Write(Name);
            writer.Write(Group);
            writer.Write(FileName);
            writer.Write(RequiredMinLevel);
            writer.Write(RequiredMaxLevel);
            writer.Write(RequiredQuest);
            writer.Write((byte)RequiredClass);
            writer.Write((byte)Type);
            writer.Write(GotoMessage);
            writer.Write(KillMessage);
            writer.Write(ItemMessage);
            writer.Write(FlagMessage);
            writer.Write(TimeLimitInSeconds);
        }

        public void LoadInfo(bool clear = false)
        {
            if (clear) ClearInfo();

            if (!Directory.Exists(Settings.QuestPath)) return;

            string fileName = Path.Combine(Settings.QuestPath, FileName + ".txt");

            if (File.Exists(fileName))
            {
                var kept = File.ReadLines(fileName).Select((text, index) => (text, number: index + 1))
                    .Where(line => !line.text.StartsWith("; 失效引用｜", StringComparison.Ordinal)).ToList();

                _lineNumbers = kept.Select(line => line.number).ToArray();
                try { ParseFile(kept.Select(line => line.text).ToList()); }
                finally { _lineNumbers = null; }
            }
            else
                MessageQueue.Enqueue(GameLanguage.ServerTextMap.GetLocalization((ServerTextKeys.FileNotFoundQuest), fileName, Name));
        }

        public void ClearInfo()
        {
            Description.Clear();
            CarryItems.Clear();
            _itemLines.Clear();
            _stackWarnings.Clear();
            _variants.Clear();
            KillTasks = new List<QuestKillTask>();
            ItemTasks = new List<QuestItemTask>();
            FlagTasks = new List<QuestFlagTask>();
            FixedRewards = new List<QuestItemReward>();
            SelectRewards = new List<QuestItemReward>();
            ExpReward = 0;
            GoldReward = 0;
            CreditReward = 0;
        }

        public void ParseFile(List<string> lines)
        {
            const string
                descriptionCollectKey = "[@DESCRIPTION]",
                descriptionTaskKey = "[@TASKDESCRIPTION]",
                descriptionReturnKey = "[@RETURNDESCRIPTION]",
                descriptionCompletionKey = "[@COMPLETION]",
                carryItemsKey = "[@CARRYITEMS]",
                killTasksKey = "[@KILLTASKS]",
                itemTasksKey = "[@ITEMTASKS]",
                flagTasksKey = "[@FLAGTASKS]",
                fixedRewardsKey = "[@FIXEDREWARDS]",
                selectRewardsKey = "[@SELECTREWARDS]",
                expRewardKey = "[@EXPREWARD]",
                goldRewardKey = "[@GOLDREWARD]",
                creditRewardKey = "[@CREDITREWARD]";

            List<string> headers = new List<string>
            {
                descriptionCollectKey, descriptionTaskKey, descriptionCompletionKey,
                carryItemsKey, killTasksKey, itemTasksKey, flagTasksKey,
                fixedRewardsKey, selectRewardsKey, expRewardKey, goldRewardKey, creditRewardKey, descriptionReturnKey
            };

            int currentHeader = 0;

            while (currentHeader < headers.Count)
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i].ToUpper();

                    if (line != headers[currentHeader].ToUpper()) continue;

                    for (int j = i + 1; j < lines.Count; j++)
                    {
                        string innerLine = lines[j];

                        if (innerLine.StartsWith("[") || innerLine.StartsWith("//")) break;
                        if (string.IsNullOrEmpty(lines[j])) continue;
                        _line = _lineNumbers != null && j < _lineNumbers.Length ? _lineNumbers[j] : j + 1;

                        switch (line)
                        {
                            case descriptionCollectKey:
                                Description.Add(Server.MirEnvir.DisplayNames.Text(innerLine));
                                break;
                            case descriptionTaskKey:
                                TaskDescription.Add(Server.MirEnvir.DisplayNames.Text(innerLine));
                                break;
                            case descriptionReturnKey:
                                ReturnDescription.Add(Server.MirEnvir.DisplayNames.Text(innerLine));
                                break;
                            case descriptionCompletionKey:
                                CompletionDescription.Add(Server.MirEnvir.DisplayNames.Text(innerLine));
                                break;
                            case carryItemsKey:
                                QuestItemTask t = ParseItem(innerLine);
                                if (t != null)
                                {
                                    CarryItems.Add(t);
                                    StackLimit(t, t.Item, _line);
                                }
                                break;
                            case killTasksKey:
                                QuestKillTask t1 = ParseKill(innerLine);
                                if (t1 != null) KillTasks.Add(t1);
                                break;
                            case itemTasksKey:
                                QuestItemTask t2 = ParseItem(innerLine);
                                if (t2 != null) ItemTasks.Add(t2);
                                break;
                            case flagTasksKey:
                                QuestFlagTask t3 = ParseFlag(innerLine);
                                if (t3 != null) FlagTasks.Add(t3);
                                break;
                            case fixedRewardsKey:
                                {
                                    ParseReward(FixedRewards, innerLine);
                                    break;
                                }
                            case selectRewardsKey:
                                {
                                    ParseReward(SelectRewards, innerLine);
                                    break;
                                }
                            case expRewardKey:
                                uint.TryParse(innerLine, out ExpReward);
                                break;
                            case goldRewardKey:
                                uint.TryParse(innerLine, out GoldReward);
                                break;
                            case creditRewardKey:
                                uint.TryParse(innerLine, out CreditReward);
                                break;
                        }
                    }
                }

                currentHeader++;
            }
        }

        private int[] _lineNumbers;
        private int _line;

        private void Report(string reason)
        {
            // 数据库还没载入时核对不了名称
            if (Envir.ItemInfoList.Count == 0 || Envir.MonsterInfoList.Count == 0) return;
            MessageQueue.Enqueue($"任务报错｜{FileName}.txt｜第 {_line} 行｜{reason}".ReplaceLineEndings(" "));
        }

        // 一行分成名称和数量，多余的空格和制表符不算一段。分号开头的是说明。
        private static string[] Fields(string line) => line.TrimStart().StartsWith(';') ? [] :
            line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);

        private int ReadCount(string[] split, int max)
        {
            if (split.Length < 2 || split[1].StartsWith('"')) return 1;
            if (int.TryParse(split[1], out int count) && count >= 0 && count <= max) return count;
            Report($"数量要填 0 到 {max} 的整数，现在是 {split[1]}，按 1 算");
            return 1;
        }

        private readonly Dictionary<object, int> _itemLines = new();
        private readonly HashSet<object> _stackWarnings = new();
        private readonly Dictionary<QuestItemReward, MirGender> _variants = new();

        // 加载时记录原行号，领物时还要按当前物品库复核。保留错误行，不能跳过它发出半份奖励。
        internal ushort StackLimit(object entry, ItemInfo item, int line = 0)
        {
            if (line > 0) _itemLines[entry] = line;
            ushort limit = item.StackSize;
            if (limit > 0) return limit;

            if (_stackWarnings.Add(entry))
            {
                string source = _itemLines.TryGetValue(entry, out int number) ? $"第 {number} 行" : $"任务编号 {Index}";
                MessageQueue.Enqueue($"任务报错｜{FileName}.txt｜{source}｜物品 {item.Name} 的堆叠上限为 0，不能发放。".ReplaceLineEndings(" "));
            }
            return 0;
        }

        public void ParseReward(List<QuestItemReward> list, string line)
        {
            string[] split = Fields(line);
            if (split.Length < 1) return;
            ushort count = (ushort)ReadCount(split, ushort.MaxValue);

            void Add(ItemInfo item, MirGender? variant = null)
            {
                var reward = new QuestItemReward { Item = item, Count = count };
                list.Add(reward);
                StackLimit(reward, item, _line);
                if (variant.HasValue && list == FixedRewards) _variants[reward] = variant.Value;
            }

            ItemInfo exact = Envir.GetItemInfo(split[0]);
            if (exact != null)
            {
                Add(exact);
                return;
            }

            ItemInfo male = Envir.GetItemInfo(split[0] + "(M)");
            ItemInfo female = Envir.GetItemInfo(split[0] + "(F)");
            if (male != null) Add(male, female != null ? MirGender.Male : null);
            if (female != null) Add(female, male != null ? MirGender.Female : null);
            if (male == null && female == null) Report($"数据库里没有物品 {split[0]}");
        }

        // 预览和实际发放用同一份清单。自选奖励由客户端按原序号选择。
        internal List<QuestItemReward> FixedRewardsFor(PlayerObject player)
        {
            if (player == null) return FixedRewards;
            // 同一行展开的男女两件由 _variants 单独挑选，不能影响另外写的单件。
            // 明写的奖励只有同时列出男用和女用两种时，才按装备性别筛选。
            bool Has(RequiredGender gender) => FixedRewards.Any(r => !_variants.ContainsKey(r) && r.Item.RequiredGender == gender);
            bool hasBoth = Has(RequiredGender.Male) && Has(RequiredGender.Female);
            var gender = player.Gender == MirGender.Male ? RequiredGender.Male : RequiredGender.Female;
            return FixedRewards.Where(reward => _variants.TryGetValue(reward, out var variant)
                ? variant == player.Gender
                : !hasBoth || reward.Item.RequiredGender.HasFlag(gender)).ToList();
        }

        public QuestKillTask ParseKill(string line)
        {
            string[] split = Fields(line);
            if (split.Length < 1) return null;
            string message = "";

            MonsterInfo mInfo = Envir.GetMonsterInfo(split[0]);
            int count = ReadCount(split, int.MaxValue);
            if (mInfo == null) Report($"数据库里没有怪物 {split[0]}");

            var match = _regexMessage.Match(line);
            if (match.Success)
            {
                message = match.Groups[1].Captures[0].Value;
            }

            return mInfo == null ? null : new QuestKillTask() { Monster = mInfo, Count = count, Message = message };
        }

        public QuestItemTask ParseItem(string line)
        {
            string[] split = Fields(line);
            if (split.Length < 1) return null;
            string message = "";

            ItemInfo mInfo = Envir.GetItemInfo(split[0]);
            ushort count = (ushort)ReadCount(split, ushort.MaxValue);
            if (mInfo == null) Report($"数据库里没有物品 {split[0]}");

            var match = _regexMessage.Match(line);
            if (match.Success)
            {
                message = match.Groups[1].Captures[0].Value;
            }
            //if (mInfo.StackSize <= 1)
            //{
            //    //recursively add item if cant stack???
            //}

            return mInfo == null ? null : new QuestItemTask { Item = mInfo, Count = count, Message = message };
        }

        public QuestFlagTask ParseFlag(string line)
        {
            if (line.Length < 1) return null;

            string[] split = line.Split(' ');

            int number = -1;
            string message = "";

            int.TryParse(split[0], out number);

            if (number < 0 || number > Globals.FlagIndexCount - 1000) return null;

            var match = _regexMessage.Match(line);
            if (match.Success)
            {
                message = match.Groups[1].Captures[0].Value;
            }

            return new QuestFlagTask { Number = number, Message = message };
        }

        public bool CanAccept(PlayerObject player)
        {
            if (RequiredMinLevel > player.Level || RequiredMaxLevel < player.Level)
                return false;

            if (RequiredQuest > 0 && !player.CompletedQuests.Contains(RequiredQuest))
                return false;

            switch (player.Class)
            {
                case MirClass.Warrior:
                    if (!RequiredClass.HasFlag(RequiredClass.Warrior))
                        return false;
                    break;
                case MirClass.Wizard:
                    if (!RequiredClass.HasFlag(RequiredClass.Wizard))
                        return false;
                    break;
                case MirClass.Taoist:
                    if (!RequiredClass.HasFlag(RequiredClass.Taoist))
                        return false;
                    break;
                case MirClass.Assassin:
                    if (!RequiredClass.HasFlag(RequiredClass.Assassin))
                        return false;
                    break;
                case MirClass.Archer:
                    if (!RequiredClass.HasFlag(RequiredClass.Archer))
                        return false;
                    break;
            }

            return true;
        }

        public ClientQuestInfo CreateClientQuestInfo(PlayerObject viewer = null)
        {
            var description = LinkFormatter.ReplacePlaceholders(Description, (type, index) => EnsureLinkInfo(viewer, type, index)) ?? new List<string>();
            var taskDescription = LinkFormatter.ReplacePlaceholders(TaskDescription, (type, index) => EnsureLinkInfo(viewer, type, index)) ?? new List<string>();
            var returnDescription = LinkFormatter.ReplacePlaceholders(ReturnDescription, (type, index) => EnsureLinkInfo(viewer, type, index)) ?? new List<string>();
            var completionDescription = LinkFormatter.ReplacePlaceholders(CompletionDescription, (type, index) => EnsureLinkInfo(viewer, type, index)) ?? new List<string>();

            return new ClientQuestInfo
            {
                Index = Index,
                NPCIndex = NpcIndex,
                FinishNPCIndex = FinishNpcIndex,
                Name = Server.MirEnvir.DisplayNames.Quest(Name),
                Group = Group,
                Description = description,
                TaskDescription = taskDescription,
                ReturnDescription = returnDescription,
                CompletionDescription = completionDescription,
                MinLevelNeeded = RequiredMinLevel,
                MaxLevelNeeded = RequiredMaxLevel,
                ClassNeeded = RequiredClass,
                QuestNeeded = RequiredQuest,
                Type = Type,
                TimeLimitInSeconds = TimeLimitInSeconds,
                RewardGold = GoldReward,
                RewardExp = ExpReward,
                RewardCredit = CreditReward,
                RewardsFixedItem = FixedRewardsFor(viewer),
                RewardsSelectItem = SelectRewards
            };
        }

        private void EnsureLinkInfo(PlayerObject viewer, string linkType, int index)
        {
            if (viewer?.Connection == null) return;

            switch (linkType)
            {
                case "ITEM":
                    var itemInfo = Envir.GetItemInfo(index);
                    if (itemInfo != null)
                        viewer.Connection.CheckItemInfo(itemInfo);
                    break;
                case "MONSTER":
                    viewer.Connection.CheckMonsterInfo(index);
                    break;
                case "NPC":
                    viewer.Connection.CheckNPCInfo(index);
                    break;
            }
        }

        public const string CsvHeader = "Index,Name,Group,Type,FileName,GotoMessage,KillMessage,ItemMessage,FlagMessage,RequiredMinLevel,RequiredMaxLevel,RequiredQuest,RequiredClass";

        public static string FromText(string text) => EditorCsv.Parse(text, ImportRow);

        public static string ImportRow(string[] data)
        {
            if (data.Length != 13) return $"应有 13 列，实际 {data.Length} 列";
            if (!int.TryParse(data[0], out var index) || index < -1) return "编号不是有效数字";
            if (!byte.TryParse(data[3], out var type)) return "类型不是有效数字";
            if (!int.TryParse(data[9], out var min)) return "最低等级不是有效数字";
            if (!int.TryParse(data[10], out var max)) return "最高等级不是有效数字";
            if (!int.TryParse(data[11], out var required)) return "前置任务不是有效数字";
            if (!byte.TryParse(data[12], out var classes)) return "职业不是有效数字";

            var info = index == -1 ? null : EditEnvir.QuestInfoList.FirstOrDefault(it => it.Index == index);
            bool isNew = info == null;
            if (isNew) info = new QuestInfo { Index = ++EditEnvir.QuestIndex };
            info.Name = data[1];
            info.Group = data[2];
            info.Type = (QuestType)type;
            info.FileName = data[4];
            info.GotoMessage = data[5];
            info.KillMessage = data[6];
            info.ItemMessage = data[7];
            info.FlagMessage = data[8];
            info.RequiredMinLevel = min;
            info.RequiredMaxLevel = max;
            info.RequiredQuest = required;
            info.RequiredClass = (RequiredClass)classes;
            if (isNew) EditEnvir.QuestInfoList.Add(info);
            return null;
        }

        public string ToText() => EditorCsv.Format(
            Index, Name, Group, (byte)Type, FileName,
            GotoMessage, KillMessage, ItemMessage, FlagMessage,
            RequiredMinLevel, RequiredMaxLevel, RequiredQuest, (byte)RequiredClass);

        public override string ToString()
        {
            return string.Format("{0}:   {1}", Index, Name);
        }
    }

    public class QuestKillTask
    {
        public MonsterInfo Monster;
        public int Count;
        public string Message;
    }

    public class QuestItemTask
    {
        public ItemInfo Item;
        public ushort Count;
        public string Message;
    }

    public class QuestFlagTask
    {
        public int Number;
        public string Message;
    }
}
