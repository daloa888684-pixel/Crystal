using System.Text;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.WorldMerge;

/// <summary>脚本改名（claude/gom-cmd5-life）。和合区免费改名用同一套换名字的代码，另外把 Envir\NameLists 里的名单也换掉。</summary>
internal static partial class MergeNames
{
    internal static void RenameByScript(Envir world, CharacterInfo role, string name)
    {
        lock (Envir.AccountLock)
        {
            string original = role.Name;
            if (state.Roles.TryGetValue(role.Index, out var claim)) Reserve(claim, name); // 合过区的，开服时会按这份记录改回去
            UpdateRole(world, role, name);
            foreach (string path in Directory.EnumerateFiles(Settings.NameListPath, "*.txt", SearchOption.AllDirectories)) ReplaceName(path, original, name);
            world.SaveAccounts();
        }
    }

    /// <summary>租出去的东西上记着主人的名字，到期按名字还；排行榜也按名字找人。</summary>
    private static void RenameElsewhere(Envir world, CharacterInfo role, string original, string name)
    {
        foreach (UserItem item in world.AccountList.SelectMany(account => account.Storage)
                     .Concat(world.CharacterList.Concat(world.HeroList).SelectMany(owner => owner.Inventory.Concat(owner.Equipment).Append(owner.CurrentRefine)))
                     .Concat(world.CharacterList.SelectMany(owner => owner.Mail).SelectMany(mail => mail.Items))
                     .Concat(world.Auctions.Select(auction => auction.Item))
                     .Concat(world.GuildList.SelectMany(guild => guild.StoredItems).Select(slot => slot?.Item)))
            if (item?.RentalInformation is { } rental && Names.Equals(rental.OwnerName, original)) rental.OwnerName = name;

        foreach (RankCharacterInfo row in world.RankClass.Append(world.RankTop).Where(list => list != null).SelectMany(list => list))
            if (row.PlayerId == role.Index) (row.Name, row.LastUpdated) = (name, world.Now);
    }

    /// <summary>行会文件比账号晚存。改名以后马上断电，行会里还是旧名字，所以按人物编号找，顺手把名字改对。</summary>
    internal static GuildRank FindGuildRank(GuildObject guild, CharacterInfo role)
    {
        foreach (GuildRank rank in guild.Ranks)
            foreach (GuildMember member in rank.Members)
            {
                if (member.Id != role.Index) continue;
                if (member.Name != role.Name) (member.Name, guild.NeedSave) = (role.Name, true);
                return rank;
            }
        return guild.FindRank(role.Name);
    }

    /// <summary>名单里整行是这个名字、[名字]、或者“名字 别的内容”的，换成新名字。返回换了几行，读写不了返回 -1。</summary>
    internal static int ReplaceName(string path, string original, string name)
    {
        try
        {
            var lines = GomTextFiles.ReadLines(path, out string error);
            if (lines == null) { MessageQueue.Instance.Enqueue($"改名时读不了 {path}：{error}"); return -1; }
            int changed = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i], start = line.TrimStart();
                int indent = line.Length - start.Length;
                if (start.StartsWith('[') && start.TrimEnd().EndsWith(']') && Names.Equals(start.Trim()[1..^1].Trim(), original)) lines[i] = $"[{name}]";
                else if (start.StartsWith(original, StringComparison.OrdinalIgnoreCase) && (start.Length == original.Length || start[original.Length] is ' ' or '\t' or '=' or ',' or '|' or ':')) lines[i] = line[..indent] + name + start[original.Length..];
                else continue;
                changed++;
            }
            if (changed > 0 && !GomTextFiles.WriteLines(path, lines, out error, atomic: true)) { MessageQueue.Instance.Enqueue($"改名时写不了 {path}：{error}"); return -1; }
            return changed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"改名时改不了 {path}：{ex.Message}");
            return -1;
        }
    }
}
