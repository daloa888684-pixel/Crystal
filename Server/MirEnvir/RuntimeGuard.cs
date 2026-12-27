using Server.MirNetwork;
using S = ServerPackets;
using Server.MirObjects;
using System.Diagnostics;

namespace Server.MirEnvir;

/// <summary>按运行阶段、异常类型和出错函数限频。日志保留首次出错的上下文和原始堆栈。</summary>
internal static class RuntimeGuard
{
    private static readonly object Gate = new();
    private static readonly Dictionary<(string, Type, System.Reflection.MethodBase), long> Recent = new();
    private const int MaxEntries = 1024;
    private const long ReportPeriod = 60_000;

    internal static void Run(string phase, Action execute)
    {
        try { execute(); }
        catch (Exception error) { Report(phase, error); }
    }

    internal static void Run<T>(string phase, T state, Action<T> execute)
    {
        try { execute(state); }
        catch (Exception error) { Report(phase, error, state); }
    }

    // 未到撤下次数时只延后下一次处理。两种调度都在本次完整成功时清零。
    internal static bool RetryExceeded(MapObject actor, long time)
    {
        if (++actor.ConsecutiveErrors >= 3)
        {
            actor.OperateTime = long.MaxValue;
            return true;
        }
        actor.OperateTime = time + 1000;
        return false;
    }

    // 撤场是一次独立的状态变更。先取出坐标，再解除地图和从属关系，不能与常规异常合并。
    internal static void LogRemoval(MapObject actor, Exception error)
    {
        try
        {
            var map = actor.CurrentMap?.Info;
            string identity = actor switch
            {
                NPCObject npc => $"NPC {npc.Info?.Name}（编号 {npc.Info?.Index}）",
                MonsterObject mob => $"怪物 {mob.Info?.Name}（编号 {mob.Info?.Index}）",
                HumanObject person => $"角色 {person.Info?.Name}",
                _ => actor.GetType().Name
            };
            string position;
            try
            {
                var point = actor.CurrentLocation;
                position = $"{point.X},{point.Y}";
            }
            catch (Exception unavailable) { position = $"无法读取（{unavailable.Message}）"; }
            string cause = error == null ? "所属对象退出，解除从属关系" :
                $"连续三次处理异常，最后一次为 {error.GetBaseException().GetType().Name} {error.GetBaseException().Message}";
            string tip = actor is NPCObject ? "｜该 NPC 需重启服务端后恢复" : "";
            string line = $"对象撤下｜{identity}｜对象 {actor.ObjectID}｜地图 {map?.Title}（{map?.FileName}，编号 {map?.Index}）" +
                $"｜坐标 {position}｜原因 {cause}{tip}";
            MessageQueue.Instance.Enqueue(line.ReplaceLineEndings(" "));
        }
        catch (Exception writeError)
        {
            Trace.TraceError($"记录对象 {actor.ObjectID} 撤下失败｜{writeError}｜原始原因 {error}");
        }
    }

    internal static void Report(string phase, Exception error, object source = null, Packet packet = null)
    {
        try
        {
            Exception cause = error.GetBaseException();
            var key = (phase, cause.GetType(), cause.TargetSite);
            lock (Gate)
            {
                long now = Environment.TickCount64;
                if (Recent.TryGetValue(key, out var until) && until > now) return;
                if (Recent.Count >= MaxEntries)
                {
                    foreach (var expired in Recent.Where(x => x.Value <= now).Select(x => x.Key).ToArray())
                        Recent.Remove(expired);
                    if (Recent.Count >= MaxEntries) Recent.Remove(Recent.MinBy(x => x.Value).Key);
                }
                Recent[key] = now + ReportPeriod;
            }
            string context = source switch
            {
                MirConnection c => $"会话 {c.SessionID}｜角色 {c.Player?.Info?.Name ?? "未进图"}",
                MirStatusConnection => "状态连接",
                Map m => $"地图 {m.Info?.FileName}（{m.Info?.Index}）",
                MapObject obj => $"对象 {obj.ObjectID}（{obj.GetType().Name}）｜地图 {obj.CurrentMap?.Info?.FileName}｜" +
                    (obj is HumanObject h ? $"角色 {h.Info?.Name}" : obj is MonsterObject mob ? $"怪物 {mob.Info?.Name}" : "场景对象"),
                GuildObject guild => $"行会 {guild.Info?.Name}",
                _ => source?.GetType().Name ?? "服务端"
            };
            string name = packet == null ? "" : $"｜封包 {packet.GetType().Name}";
            MessageQueue.Instance.Enqueue(new InvalidOperationException(
                $"运行异常｜{phase}｜{context}{name}｜原因 {cause.Message}", error));
        }
        catch (Exception writeError)
        {
            Trace.TraceError($"运行异常记录失败｜{phase}｜{writeError}｜原始错误 {error}");
        }
    }
}

public partial class Envir
{
    private static void ProcessConnection(MirConnection connection)
    {
        try { connection.Process(); }
        catch (Exception error)
        {
            RuntimeGuard.Report("连接处理", error, connection);
            RuntimeGuard.Run("关闭异常连接", connection, static c => c.Disconnect(22));
        }
    }

    private static void ProcessStatus(MirStatusConnection connection)
    {
        try { connection.Process(); }
        catch (Exception error)
        {
            RuntimeGuard.Report("状态连接处理", error, connection);
            RuntimeGuard.Run("关闭状态连接", connection, static c => c.Disconnect());
        }
    }

    internal static void ProcessMap(Map map) => RuntimeGuard.Run("地图处理", map, static m => m.Process());

    internal void ProcessActor(MapObject actor)
    {
        var node = actor.Node;
        try
        {
            actor.Process();
            if (node?.List == Objects && actor.Node == node) actor.SetOperateTime();
            actor.ConsecutiveErrors = 0;
        }
        catch (Exception error)
        {
            RuntimeGuard.Report("对象处理", error, actor);
            if (node?.List != Objects || actor.Node != node) return;
            if (RuntimeGuard.RetryExceeded(actor, Time)) RetireFaultedActor(actor, error);
        }
    }

    // 在主线程撤下对象，不走击杀、奖励与掉落流程。出错时仍须解除调度，不能让失效节点拖住游标。
    internal void RetireActor(MapObject actor) => RetireFaultedActor(actor, null);

    internal void RetireFaultedActor(MapObject actor, Exception reason)
    {
        if (actor.Node?.List != Objects) return;
        RuntimeGuard.LogRemoval(actor, reason);
        actor.OperateTime = long.MaxValue;
        try
        {
            if (actor is PlayerObject player)
            {
                player.Connection?.Disconnect(22);
                if (actor.Node?.List == Objects) DetachPlayer(player);
                return;
            }
            RetireDependents(actor);
            if (actor is HeroObject hero)
            {
                if (hero.Owner?.Hero == hero) hero.Owner.DespawnHero();
                else hero.Despawn(true);
                return;
            }
            if (actor is MonsterObject mob)
            {
                if (!mob.Dead && EtSpawnControl.CanWithdraw(mob) && mob.CurrentMap != null)
                {
                    EtSpawnControl.Withdraw(mob);
                    return;
                }
                if (mob is Server.MirObjects.Monsters.CastleGate)
                    foreach (var block in Objects.OfType<Server.MirObjects.Monsters.BlockingObject>()
                                 .Where(x => x.Parent == mob).ToArray())
                        RetireActor(block);
                if (mob is IntelligentCreatureObject pet && mob.Master is PlayerObject owner &&
                    owner.SummonedCreatureType == pet.PetType)
                {
                    owner.CreatureSummoned = false;
                    owner.SummonedCreatureType = IntelligentCreatureType.None;
                }
                mob.Master?.Pets.Remove(mob);
                mob.Master = null;
                if (!mob.Dead)
                {
                    if (mob.Respawn is { Count: > 0 }) mob.Respawn.Count--;
                    if (mob.CurrentMap is { MonsterCount: > 0 } current) current.MonsterCount--;
                    if (MonsterCount > 0) MonsterCount--;
                }
            }
            if (actor is NPCObject npc) NPCs.Remove(npc);
            if (actor is SpellObject spell)
            {
                // 跳过常规消失的连锁效果。不能因撤下异常对象而引爆其他陷阱或同步执行传送门。
                Spells.Remove(spell);
                if (spell.Spell == Spell.Reincarnation && spell.Caster is HumanObject { Node: not null } caster)
                {
                    caster.ActiveReincarnation = false;
                    RuntimeGuard.Run("取消复活标记", caster, static owner => owner.Enqueue(new S.CancelReincarnation()));
                }
                if (spell.Spell == Spell.Portal && spell.Caster != null)
                    foreach (var peer in Spells)
                        if (peer.Spell == Spell.Portal && peer.Caster == spell.Caster) peer.ExpireTime = 0;
            }
            RuntimeGuard.Run("移除地图对象", actor, static o => o.CurrentMap?.RemoveObject(o));
            if (actor is SpellObject)
            {
                actor.ActionList.Clear();
                actor.Broadcast(new S.ObjectRemove { ObjectID = actor.ObjectID });
            }
            else actor.Despawn();
        }
        catch (Exception error) { RuntimeGuard.Report("撤下异常对象", error, actor); }
        finally { Unlink(actor); }
    }

    private void RetireDependents(MapObject actor)
    {
        if (actor.Pets.Count == 0) return;
        var pending = new Queue<MonsterObject>();
        void Collect(MapObject owner)
        {
            foreach (var pet in owner.Pets)
                if (pet != null && (pet.Master == owner || pet.Master == null) && pet != actor)
                    pending.Enqueue(pet);
            owner.Pets.Clear();
        }
        Collect(actor);
        while (pending.TryDequeue(out var pet))
        {
            Collect(pet);
            if (pet.Node?.List == Objects) RetireActor(pet);
            if (pet.Master != null) pet.Master = null;
        }
    }

    internal void DetachPlayer(PlayerObject player)
    {
        try
        {
            Players.Remove(player);
            player.UnregisterOnlineRank();
            if (player.Hero is { } hero && hero.Owner == player)
                RuntimeGuard.Run("解除角色从属", hero, RetireActor);
            RuntimeGuard.Run("撤下角色宠物", player, RetireDependents);
            if (player.Node?.List == Objects)
                RuntimeGuard.Run("移除角色地图引用", player, static p => p.CurrentMap?.RemoveObject(p));
        }
        finally
        {
            Unlink(player);
            if (player.Info?.Player == player)
            {
                player.Info.Player = null;
                player.Info.Mount = null;
            }
            if (player.Connection?.Player == player) player.Connection.Player = null;
        }
    }

    private void Unlink(MapObject actor)
    {
        var threaded = actor.NodeThreaded;
        threaded?.List?.Remove(threaded);
        actor.NodeThreaded = null;
        var node = actor.Node;
        if (node?.List == Objects) Objects.Remove(node);
        actor.Node = null;
    }
}
