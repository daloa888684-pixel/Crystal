using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

public enum DatabaseCatalog
{
    Items,
    Monsters,
    Skills
}

public partial class Envir
{
    private sealed record PendingReload(Func<int> Apply, string Title, TaskCompletionSource<string> Result);
    private readonly Queue<PendingReload> databaseReloads = new();

    public Task<string> ReloadDatabaseCatalog(DatabaseCatalog catalog, Envir editor)
    {
        if (!NetworkListening) throw new InvalidOperationException("请先启动服务端。");
        if (editor == null || ReferenceEquals(editor, this))
            throw new ArgumentException("必须从独立的数据库编辑器读取修改。", nameof(editor));

        (Func<int> apply, string title) = catalog switch
        {
            DatabaseCatalog.Items => CaptureItems(editor),
            DatabaseCatalog.Monsters => CaptureMonsters(editor),
            DatabaseCatalog.Skills => CaptureSkills(editor),
            _ => throw new ArgumentOutOfRangeException(nameof(catalog))
        };
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (databaseReloads)
        {
            if (!Running) throw new InvalidOperationException("服务端已停止。");
            databaseReloads.Enqueue(new PendingReload(apply, title, result));
        }
        return result.Task;
    }

    private (Func<int>, string) CaptureItems(Envir editor)
    {
        ItemInfo[] snapshot = editor.ItemInfoList.Select(source =>
        {
            var copy = new ItemInfo { Index = source.Index, Name = source.Name, Type = source.Type, Slots = source.Slots, StackSize = source.StackSize };
            ApplyItem(copy, source, cloneStats: true);
            return copy;
        }).ToArray();
        return (() => ReloadItems(snapshot), "物品");
    }

    private (Func<int>, string) CaptureMonsters(Envir editor)
    {
        MonsterInfo[] snapshot = editor.MonsterInfoList.Select(source =>
        {
            var copy = new MonsterInfo { Index = source.Index, Name = source.Name, AI = source.AI, DropPath = source.DropPath };
            ApplyMonster(copy, source, cloneStats: true);
            return copy;
        }).ToArray();
        return (() => ReloadMonsters(snapshot), "怪物");
    }

    private (Func<int>, string) CaptureSkills(Envir editor)
    {
        MagicInfo[] snapshot = editor.MagicInfoList.Select(source =>
        {
            var copy = new MagicInfo { Spell = source.Spell, Name = source.Name };
            ApplySkill(copy, source);
            return copy;
        }).ToArray();
        return (() => ReloadSkills(snapshot), "技能");
    }

    private void ProcessDatabaseReload()
    {
        PendingReload pending;
        lock (databaseReloads)
        {
            if (!databaseReloads.TryDequeue(out pending)) return;
        }
        try
        {
            string result = $"{pending.Title}热重载完成，更新 {pending.Apply()} 条资料。";
            MessageQueue.Enqueue(result);
            pending.Result.SetResult(result);
        }
        catch (Exception ex)
        {
            MessageQueue.Enqueue($"{pending.Title}热重载失败：{ex.Message}");
            pending.Result.SetException(ex);
        }
    }

    private void CancelDatabaseReload()
    {
        lock (databaseReloads)
        {
            while (databaseReloads.TryDequeue(out PendingReload pending))
                pending.Result.SetException(new InvalidOperationException("服务端已停止。"));
        }
    }

    private int ReloadItems(ItemInfo[] snapshot)
    {
        var incoming = snapshot.ToDictionary(item => item.Index);
        foreach (ItemInfo current in ItemInfoList)
        {
            if (!incoming.TryGetValue(current.Index, out ItemInfo next) || current.Name != next.Name ||
                current.Type != next.Type || current.Slots != next.Slots || current.StackSize != next.StackSize)
                throw new InvalidOperationException($"物品 {current.Name} 改动了编号、内部名、类型、镶嵌格或叠加上限。请在维护重启时应用。");
        }

        RepairScrollChecks.Check(snapshot);
        var changed = new Dictionary<int, ItemInfo>();
        var live = ItemInfoList.ToDictionary(item => item.Index);
        foreach (ItemInfo next in snapshot)
        {
            if (live.TryGetValue(next.Index, out ItemInfo current))
            {
                if (SerializedEqual(current.Save, next.Save)) continue;
                ApplyItem(current, next);
                changed.Add(current.Index, current);
            }
            else
            {
                ItemInfoList.Add(next);
                ItemIndex = Math.Max(ItemIndex, next.Index);
                changed.Add(next.Index, next);
            }
        }
        if (changed.Count == 0) return 0;

        foreach (ItemInfo item in NewStatSystem.ApplyDatabaseStats(monsters: false)) changed.TryAdd(item.Index, item);
        StartItems.Clear();
        StartItems.AddRange(ItemInfoList.Where(item => item.StartItem));
        Settings.LinkGuildCreationItems(this);
        foreach (var mine in Settings.MineSetList) mine.ReloadDrops(this);
        foreach (PlayerObject player in Players)
        {
            foreach (ItemInfo item in changed.Values)
                if (player.Connection.SentItemInfo.Contains(item)) player.Enqueue(new S.NewItemInfo { Info = item });
            RefreshItems(player, changed);
            if (player.HeroSpawned) RefreshItems(player.Hero, changed);
        }
        return changed.Count;
    }

    private static void RefreshItems(HumanObject actor, Dictionary<int, ItemInfo> changed)
    {
        var wornOrCarried = actor.Info.Inventory.Concat(actor.Info.Equipment)
            .Where(item => item != null && ContainsDefinition(item, changed)).ToArray();
        if (wornOrCarried.Length == 0) return;

        foreach (UserItem item in wornOrCarried)
        {
            actor.Connection.CheckItem(item);
            actor.Enqueue(new S.RefreshItem { Item = item });
        }
        actor.RefreshStats();
        actor.BroadcastInfo();
    }

    private static bool ContainsDefinition(UserItem item, Dictionary<int, ItemInfo> changed)
    {
        return changed.ContainsKey(item.ItemIndex) ||
            item.Slots.Any(slot => slot != null && ContainsDefinition(slot, changed));
    }

    private int ReloadMonsters(MonsterInfo[] snapshot)
    {
        var incoming = snapshot.ToDictionary(monster => monster.Index);
        foreach (MonsterInfo current in MonsterInfoList)
        {
            if (!incoming.TryGetValue(current.Index, out MonsterInfo next) || current.Name != next.Name ||
                current.AI != next.AI || current.DropPath != next.DropPath)
                throw new InvalidOperationException($"怪物 {current.Name} 改动了编号、内部名、AI 或爆率文件。请在维护重启时应用。");
        }

        var changed = new Dictionary<int, MonsterInfo>();
        var live = MonsterInfoList.ToDictionary(monster => monster.Index);
        foreach (MonsterInfo next in snapshot)
        {
            if (next.Stats[Stat.HP] < 1 && (!live.TryGetValue(next.Index, out MonsterInfo prior) || prior.Stats[Stat.HP] != next.Stats[Stat.HP]))
                throw new InvalidOperationException($"怪物 {next.Name} 的生命值必须大于 0。");
        }

        foreach (MonsterInfo next in snapshot)
        {
            if (live.TryGetValue(next.Index, out MonsterInfo current))
            {
                if (SerializedEqual(current.Save, next.Save)) continue;
                ApplyMonster(current, next);
                changed.Add(current.Index, current);
            }
            else
            {
                ReloadMonsterDrops(next);
                MonsterInfoList.Add(next);
                MonsterIndex = Math.Max(MonsterIndex, next.Index);
                changed.Add(next.Index, next);
            }
        }
        if (changed.Count == 0) return 0;

        NewStatSystem.ApplyDatabaseStats(items: false);
        foreach (PlayerObject player in Players)
        {
            foreach (MonsterInfo monster in changed.Values)
                if (player.Connection.SentMonsterInfo.Contains(monster))
                    player.Enqueue(new S.NewMonsterInfo { Info = monster.ClientInformation });
        }
        foreach (MonsterObject monster in Objects.OfType<MonsterObject>())
        {
            if (monster.Dead || !changed.ContainsKey(monster.Info.Index)) continue;
            int hp = monster.HP;
            monster.RefreshAll();
            if (hp > monster.MaxHealth) monster.SetHP(monster.MaxHealth);
            else monster.BroadcastHealthChange();
            monster.BroadcastInfo();
        }
        return changed.Count;
    }

    private int ReloadSkills(MagicInfo[] snapshot)
    {
        var incoming = snapshot.ToDictionary(skill => skill.Spell);
        foreach (MagicInfo current in MagicInfoList)
        {
            if (!incoming.TryGetValue(current.Spell, out MagicInfo next) || current.Name != next.Name)
                throw new InvalidOperationException($"技能 {current.Name} 改动了技能编号或内部名。请在维护重启时应用。");
        }
        if (snapshot.Any(skill => !float.IsFinite(skill.MultiplierBase) || !float.IsFinite(skill.MultiplierBonus)))
            throw new InvalidOperationException("技能倍数必须是有限数值。");

        var changed = new HashSet<Spell>();
        var live = MagicInfoList.ToDictionary(skill => skill.Spell);
        foreach (MagicInfo next in snapshot)
        {
            if (live.TryGetValue(next.Spell, out MagicInfo current))
            {
                if (SerializedEqual(current.Save, next.Save)) continue;
                ApplySkill(current, next);
            }
            else MagicInfoList.Add(next);
            changed.Add(next.Spell);
        }

        if (changed.Count != 0)
        {
            foreach (PlayerObject player in Players)
            {
                RefreshSkills(player, changed);
                if (player.HeroSpawned) RefreshSkills(player.Hero, changed);
            }
        }
        return changed.Count;
    }

    private static void RefreshSkills(HumanObject actor, HashSet<Spell> changed)
    {
        foreach (UserMagic magic in actor.Info.Magics)
        {
            if (!changed.Contains(magic.Spell)) continue;
            actor.Enqueue(new S.MagicDelay { ObjectID = actor.ObjectID, Spell = magic.Spell, Delay = magic.GetDelay(actor is PlayerObject) });
        }
        actor.RefreshStats();
    }

    private static void ReloadMonsterDrops(MonsterInfo monster)
    {
        string name = string.IsNullOrEmpty(monster.DropPath) ? monster.Name : monster.DropPath;
        monster.Drops.Clear();
        DropInfo.Load(monster.Drops, monster.Name, Path.Combine(Settings.DropPath, name + ".txt"), 0, true);
    }

    private static bool SerializedEqual(Action<BinaryWriter> first, Action<BinaryWriter> second)
    {
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        using var aWriter = new BinaryWriter(a);
        using var bWriter = new BinaryWriter(b);
        first(aWriter);
        second(bWriter);
        return a.GetBuffer().AsSpan(0, (int)a.Length).SequenceEqual(b.GetBuffer().AsSpan(0, (int)b.Length));
    }

    private static void ApplyItem(ItemInfo to, ItemInfo from, bool cloneStats = false)
    {
        to.Grade = from.Grade;
        to.RequiredType = from.RequiredType;
        to.RequiredClass = from.RequiredClass;
        to.RequiredGender = from.RequiredGender;
        to.Set = from.Set;
        to.Shape = from.Shape;
        to.Weight = from.Weight;
        to.Light = from.Light;
        to.RequiredAmount = from.RequiredAmount;
        to.Image = from.Image;
        to.Durability = from.Durability;
        to.Price = from.Price;
        to.StartItem = from.StartItem;
        to.Effect = from.Effect;
        to.NeedIdentify = from.NeedIdentify;
        to.ShowGroupPickup = from.ShowGroupPickup;
        to.GlobalDropNotify = from.GlobalDropNotify;
        to.ClassBased = from.ClassBased;
        to.LevelBased = from.LevelBased;
        to.CanMine = from.CanMine;
        to.CanFastRun = from.CanFastRun;
        to.CanAwakening = from.CanAwakening;
        to.Bind = from.Bind;
        to.Unique = from.Unique;
        to.RandomStatsId = from.RandomStatsId;
        to.RandomStats = from.RandomStatsId < Settings.RandomItemStatsList.Count
            ? Settings.RandomItemStatsList[from.RandomStatsId] : null;
        to.ToolTip = from.ToolTip;
        to.Stats = cloneStats ? new Stats(from.Stats) : from.Stats;
    }

    private static void ApplyMonster(MonsterInfo to, MonsterInfo from, bool cloneStats = false)
    {
        to.Image = from.Image;
        to.Effect = from.Effect;
        to.ViewRange = from.ViewRange;
        to.CoolEye = from.CoolEye;
        to.Level = from.Level;
        to.Light = from.Light;
        to.AttackSpeed = from.AttackSpeed;
        to.MoveSpeed = from.MoveSpeed;
        to.Experience = from.Experience;
        to.CanTame = from.CanTame;
        to.CanPush = from.CanPush;
        to.AutoRev = from.AutoRev;
        to.Undead = from.Undead;
        to.CanRecall = from.CanRecall;
        to.IsBoss = from.IsBoss;
        to.Stats = cloneStats ? new Stats(from.Stats) : from.Stats;
    }

    private static void ApplySkill(MagicInfo to, MagicInfo from)
    {
        to.BaseCost = from.BaseCost;
        to.LevelCost = from.LevelCost;
        to.Icon = from.Icon;
        to.Level1 = from.Level1;
        to.Level2 = from.Level2;
        to.Level3 = from.Level3;
        to.Need1 = from.Need1;
        to.Need2 = from.Need2;
        to.Need3 = from.Need3;
        to.DelayBase = from.DelayBase;
        to.DelayReduction = from.DelayReduction;
        to.PowerBase = from.PowerBase;
        to.PowerBonus = from.PowerBonus;
        to.MPowerBase = from.MPowerBase;
        to.MPowerBonus = from.MPowerBonus;
        to.MultiplierBase = from.MultiplierBase;
        to.MultiplierBonus = from.MultiplierBonus;
        to.Range = from.Range;
    }
}
