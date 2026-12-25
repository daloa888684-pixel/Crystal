using System.Drawing;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(167, "状态控制整页保存、普通麻痹与全服攻击模式")]
    public static async Task<string> StatusControls(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "状态控制"));
        const int port = Lab.FirstPort;
        var centre = new Point(15, 15);
        await lab.Start(port, token, "status-controls");
        using (var actor = await Join(1, port, true, token, roleClass: MirClass.Wizard))
        using (var observer = await Join(2, port, true, token))
        {
            await actor.Expect<S.ChangeAMode>(token);
            await Mode(actor, AttackMode.Guild, AttackMode.Guild);
            await Place(observer, 18, 14, token);
            await actor.Until(() => actor.Bag.Values.Any(item => item.ItemIndex == 33), token);
            var book = actor.Bag.Values.Single(item => item.ItemIndex == 33);
            await actor.Use(book.UniqueID, token);
            await actor.Expect<S.NewMagic>(token, message => message.Magic.Spell == Spell.FireBall);
            await Status(actor, "@Paralyse", PoisonType.Paralysis);
            await Reject<S.ObjectWalk>(actor, observer, new C.Walk { Direction = MirDirection.Up }, p => p.ObjectID == actor.ObjectId);
            await Reject<S.ObjectRun>(actor, observer, new C.Run { Direction = MirDirection.Up }, p => p.ObjectID == actor.ObjectId);
            await Reject<S.ObjectAttack>(actor, observer, new C.Attack { Direction = MirDirection.Left }, p => p.ObjectID == actor.ObjectId);
            await Reject<S.ObjectMagic>(actor, observer, await FireBall(actor), p => p.ObjectID == actor.ObjectId);
            await lab.RequestConfiguration(port, "status-controls-enable", "QA-STATUS-CONTROLS-SAVED", token);
            await Mode(actor, AttackMode.Guild, AttackMode.Guild);
            await Reject<S.ObjectWalk>(actor, observer, new C.Walk { Direction = MirDirection.Up }, p => p.ObjectID == actor.ObjectId);
            Check.That(actor.Location == centre, "保存时改变了当前服的麻痹规则");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var actor = await Join(1, port, false, token))
        using (var observer = await Join(2, port, false, token))
        {
            foreach (Bot player in new [] { actor, observer })
            {
                await player.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.Peace);
                await Mode(player, AttackMode.All, AttackMode.Peace);
                await player.Expect<S.ClientConvenience>(token, p => p.Action == ConvenienceAction.ParalysisControls &&
                    p.Value == (int)ParalysisActions.All);
            }

            await Status(actor, "@Paralyse", PoisonType.Paralysis);
            await actor.Walk(MirDirection.Up, token);
            await actor.Until(() => actor.Location == new Point(15, 14), token);
            await observer.Expect<S.ObjectWalk>(token, p => p.ObjectID == actor.ObjectId);
            await actor.Send(new C.Run { Direction = MirDirection.Right }, token);
            await actor.Until(() => actor.Location == new Point(17, 14), token);
            await observer.Expect<S.ObjectRun>(token, p => p.ObjectID == actor.ObjectId);
            await actor.Attack(MirDirection.Left, token);
            await observer.Expect<S.ObjectAttack>(token, p => p.ObjectID == actor.ObjectId);
            var fire = await FireBall(actor);
            await actor.Send(fire, token);
            await observer.Expect<S.ObjectMagic>(token, p => p.ObjectID == actor.ObjectId && p.Spell == Spell.FireBall &&
                p.Cast && p.TargetID == fire.TargetID);
            await observer.Expect<S.ObjectDied>(token, p => p.ObjectID == fire.TargetID);

            await Status(actor, "@Freeze", PoisonType.Frozen);
            await Reject<S.ObjectWalk>(actor, observer, new C.Walk { Direction = MirDirection.Left }, p => p.ObjectID == actor.ObjectId);
            await Reject<S.ObjectAttack>(actor, observer, new C.Attack { Direction = MirDirection.Left }, p => p.ObjectID == actor.ObjectId);
            await lab.RequestConfiguration(port, "status-controls-run-only", "QA-STATUS-CONTROLS-SAVED", token);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var actor = await Join(1, port, false, token))
        using (var observer = await Join(2, port, false, token))
        {
            await actor.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.Guild);
            await actor.Expect<S.ClientConvenience>(token, p => p.Action == ConvenienceAction.ParalysisControls &&
                p.Value == (int)ParalysisActions.Run);
            await Status(actor, "@Paralyse", PoisonType.Paralysis);
            await Reject<S.ObjectWalk>(actor, observer, new C.Walk { Direction = MirDirection.Left }, p => p.ObjectID == actor.ObjectId);
            await actor.Send(new C.Run { Direction = MirDirection.Left }, token);
            await actor.Until(() => actor.Location == new Point(15, 14), token);
        }

        return "双开验证旧配置、新值重启、普通麻痹四种操作、单独跑动、冰冻仍限制、强制和平和角色原模式恢复";

        async Task Mode(Bot player, AttackMode desired, AttackMode actual)
        {
            await player.Send(new C.ChangeAMode { Mode = desired }, token);
            var reply = await player.Expect<S.ChangeAMode>(token);
            Check.That(reply.Mode == actual, $"请求 {desired} 应读到 {actual}，实际 {reply.Mode}");
        }

        async Task Status(Bot player, string branch, PoisonType expected)
        {
            uint guide = await OpenGuide(player, token);
            await player.Select(guide, branch, token);
            await player.Expect<S.Poisoned>(token, p => p.Poison.HasFlag(expected));
        }

        async Task<C.Magic> FireBall(Bot player)
        {
            await player.Until(() => player.Monsters.Values.Any(monster => monster.Name == "验收鸡" && !monster.Dead), token);
            var hen = player.Monsters.Values.Single(monster => monster.Name == "验收鸡" && !monster.Dead);
            return new C.Magic { ObjectID = player.ObjectId, Spell = Spell.FireBall, TargetID = hen.ObjectID,
                Location = hen.Location, Direction = Functions.DirectionFromPoint(player.Location, hen.Location) };
        }

        async Task Reject<T>(Bot player, Bot watcher, Packet input, Func<T, bool> changed) where T : Packet
        {
            Point location = player.Location;
            await player.Send(input, token);
            await player.Expect<S.UserLocation>(token, p => p.Location == location);
            await player.Ping(token);
            await watcher.Ping(token);
            Check.That(player.Location == location && !watcher.HasBuffered(changed), $"{input.GetType().Name} 在受限状态仍然执行");
        }
    }
}
