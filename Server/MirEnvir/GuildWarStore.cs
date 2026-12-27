using System.Text.Json;
using Server.MirObjects;

namespace Server.MirEnvir;

/// <summary>行会战的剩余时间单独存一份，重开服务端后接着打。停服期间不算时间。</summary>
internal static class GuildWarStore
{
    internal const string FileName = "Server.MirGuildWars.json";

    // 名字一起记：开新区后编号会重新用，名字对不上就不接
    internal sealed record Entry(int A, string NameA, int B, string NameB, long Left);

    private static string saved = "[]";

    internal static void Load(Envir world)
    {
        foreach (var war in world.GuildsAtWar) war.Forget();
        world.GuildsAtWar.Clear();
        saved = "[]";
        try
        {
            if (!File.Exists(FileName)) return;
            string text = File.ReadAllText(FileName);
            foreach (var entry in JsonSerializer.Deserialize<List<Entry>>(text) ?? [])
            {
                GuildObject a = Find(world, entry.A, entry.NameA), b = Find(world, entry.B, entry.NameB);
                if (a == null || b == null || a == b || entry.Left <= 0 || a.WarringGuilds.Contains(b)) continue;
                world.GuildsAtWar.Add(new GuildAtWar(a, b) { TimeRemaining = entry.Left });
            }
            saved = text;
        }
        catch (Exception error) { RuntimeGuard.Report("读取行会战剩余时间", error); }
    }

    private static GuildObject Find(Envir world, int index, string name) =>
        world.Guilds.FirstOrDefault(guild => guild.Guildindex == index && string.Equals(guild.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>有变化才写。写不进去只记日志，这次的行会战照常打。</summary>
    internal static void Save(Envir world)
    {
        try
        {
            string text = JsonSerializer.Serialize(world.GuildsAtWar.Where(war => war.TimeRemaining > 0)
                .Select(war => new Entry(war.GuildA.Guildindex, war.GuildA.Name, war.GuildB.Guildindex, war.GuildB.Name, war.TimeRemaining)));
            if (text == saved) return;
            DurableStore.Write(FileName, writer => writer.Write(System.Text.Encoding.UTF8.GetBytes(text)));
            saved = text;
        }
        catch (Exception error) { RuntimeGuard.Report("保存行会战剩余时间", error); }
    }
}
