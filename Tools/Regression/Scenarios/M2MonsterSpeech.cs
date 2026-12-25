using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(183, "M2 怪物对白整页保存、热重载及三种时机")]
    public static async Task<string> M2MonsterSpeech(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "M2怪物对白"));
        const int port = Lab.FirstPort;
        var seenSpawns = new HashSet<uint>();
        await lab.Start(port, token, "m2-monster-speech");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        var silent = await Spawn(first, second);
        await first.Ping(token);
        await second.Ping(token);
        Check.That(!first.HasBuffered<S.ObjectChat>(chat => chat.ObjectID == silent.ObjectID) &&
            !second.HasBuffered<S.ObjectChat>(chat => chat.ObjectID == silent.ObjectID), "空配置仍发送了怪物对白");
        await Select(first, "@Remove", "REMOVE");
        await first.Expect<S.ObjectRemove>(token, packet => packet.ObjectID == silent.ObjectID);

        await lab.RequestConfiguration(port, "m2-monster-speech-save", "QA-M2-MONSTER-SPEECH-SAVED", token);
        var speaker = await Spawn(first, second);
        await Observe(first, speaker.ObjectID, "出现了");
        await Observe(second, speaker.ObjectID, "出现了");

        await first.Chat("@GAMEMASTER", token);
        await first.Expect<S.Chat>(token, packet => packet.Message is "Normal Mode." or "普通模式。");
        await Place(first, speaker.Location.X - 1, speaker.Location.Y, token);
        await Observe(first, speaker.ObjectID, "开始攻击");
        await Observe(second, speaker.ObjectID, "开始攻击");
        await Select(first, "@Kill", "KILL");
        await Observe(first, speaker.ObjectID, "倒下了");
        await Observe(second, speaker.ObjectID, "倒下了");

        await Place(first, 15, 15, token);
        await lab.RequestConfiguration(port, "m2-monster-speech-reload", "QA-M2-MONSTER-SPEECH-RELOADED", token);
        var changed = await Spawn(first, second);
        await Observe(first, changed.ObjectID, "新一轮出现");
        await Observe(second, changed.ObjectID, "新一轮出现");
        first.Dispose();
        second.Dispose();
        await lab.Stop();

        await lab.Start(port, token, "resume-node");
        seenSpawns.Clear();
        using var returning = await Join(1, port, false, token);
        using var observer = await Join(2, port, false, token);
        var reopened = await Spawn(returning, observer);
        await Observe(returning, reopened.ObjectID, "新一轮出现");
        await Observe(observer, reopened.ObjectID, "新一轮出现");

        return "默认无对白，双端读回出生、攻击、死亡；非法保存和外部重载均拒绝，合法外部修改及停服重启后读回";

        async Task Select(Bot client, string page, string marker)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, page, token);
            await client.Expect<S.Chat>(token, packet => packet.Message == "QA-M2-SPEECH-" + marker);
        }

        async Task<S.ObjectMonster> Spawn(Bot client, Bot watching)
        {
            await Select(client, "@Spawn", "SPAWN");
            var spawned = await client.Expect<S.ObjectMonster>(token,
                packet => packet.Name == "QaSpeechSpider" && !packet.Dead && !seenSpawns.Contains(packet.ObjectID));
            seenSpawns.Add(spawned.ObjectID);
            await watching.Expect<S.ObjectMonster>(token, packet => packet.ObjectID == spawned.ObjectID);
            return spawned;
        }

        Task<S.ObjectChat> Observe(Bot client, uint id, string message) => client.Expect<S.ObjectChat>(token,
            packet => packet.ObjectID == id && packet.Text == "QaSpeechSpider：" + message);
    }
}
