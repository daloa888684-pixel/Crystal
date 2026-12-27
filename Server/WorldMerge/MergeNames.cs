using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.WorldMerge;

internal sealed class MergeNameClaim
{
    public string Original { get; set; } = "";
    public string AppliedName { get; set; }
}

internal sealed class MergeNamesDocument
{
    public Dictionary<int, MergeNameClaim> Roles { get; set; } = new();
    public Dictionary<int, MergeNameClaim> Guilds { get; set; } = new();
}

internal static partial class MergeNames
{
    private static string PathName => Sidecars.NameClaims;
    internal static bool IsMergedWorld => File.Exists(PathName);
    private static MergeNamesDocument state = new();
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal static void Load(Envir world)
    {
        if (!IsMergedWorld) { state = new(); return; }
        state = JsonSerializer.Deserialize<MergeNamesDocument>(File.ReadAllText(PathName)) ??
            throw new InvalidDataException("合区改名记录损坏。");
        foreach (var (id, claim) in state.Roles)
        {
            CharacterInfo role = world.GetCharacterInfo(id);
            if (role != null && claim.AppliedName != null && role.Name != claim.AppliedName)
                UpdateRole(world, role, claim.AppliedName);
        }
        foreach (var (id, claim) in state.Guilds)
        {
            GuildObject guild = world.GetGuild(id);
            if (guild != null && claim.AppliedName != null && guild.Name != claim.AppliedName)
                UpdateGuild(world, guild, claim.AppliedName);
        }
    }

    internal static void Notice(PlayerObject player)
    {
        if (state.Roles.TryGetValue(player.Info.Index, out var role) && role.AppliedName == null)
            player.ReceiveChat($"合区重名：你原名为「{role.Original}」，当前为「{player.Name}」，可到改名 NPC 免费改名一次。", ChatType.System);
        GuildObject guild = player.MyGuild;
        if (IsLeader(player, guild) && state.Guilds.TryGetValue(guild.Guildindex, out var claim) && claim.AppliedName == null)
            player.ReceiveChat($"行会合区重名：原名为「{claim.Original}」，当前为「{guild.Name}」，会长可到改名 NPC 免费改名一次。", ChatType.System);
    }

    private static bool IsLeader(PlayerObject player, GuildObject guild) =>
        guild != null && guild.Ranks.Count > 0 && guild.Ranks[0].Members.Any(member => member.Id == player.Info.Index);

    internal static void Rename(PlayerObject actor, bool guildName, string newName, string target = null)
    {
        Envir world = Envir.Main;
        lock (Envir.AccountLock)
        {
            if (target != null && !actor.IsGM) return;
            string result = guildName
                ? RenameGuild(actor, world, target == null ? actor.MyGuild : world.GetGuild(target), newName, target != null)
                : RenameRole(world, target == null ? actor.Info : world.GetCharacterInfo(target), newName);
            actor.ReceiveChat(result, ChatType.System);
        }
    }

    private static string RenameRole(Envir world, CharacterInfo role, string name)
    {
        if (role == null || role.Deleted || !state.Roles.TryGetValue(role.Index, out var claim) || claim.AppliedName != null)
            return "该角色没有可用的合区改名资格。";
        if (!Regex.IsMatch(name ?? "", @"\A[\u4e00-\u9fa5_A-Za-z0-9]{3,15}\z") || world.CharacterExists(name))
            return "角色名无效或已被使用。";
        if (role.Player?.GroupMembers != null) return "先退出队伍才能改名。"; // 队友那边按名字记着人
        Reserve(claim, name);
        UpdateRole(world, role, name);
        world.SaveAccounts();
        NameRefresh.Send(world, role);
        if (role.Player is { } player)
            player.ReceiveChat($"合区免费改名成功，当前名称为「{name}」。", ChatType.System);
        return $"合区角色改名成功「{name}」。";
    }

    private static string RenameGuild(PlayerObject actor, Envir world, GuildObject guild, string name, bool gm)
    {
        if (guild == null || (!gm && !IsLeader(actor, guild)) ||
            !state.Guilds.TryGetValue(guild.Guildindex, out var claim) || claim.AppliedName != null)
            return "该行会没有可用的合区改名资格，或当前角色不是会长。";
        if (!Regex.IsMatch(name ?? "", @"\A[\u4e00-\u9fa5_A-Za-z0-9]{3,20}\z") || world.GetGuild(name) != null)
            return "行会名无效或已被使用。";
        Reserve(claim, name);
        UpdateGuild(world, guild, name);
        return $"合区行会改名成功「{name}」。";
    }

    private static void Reserve(MergeNameClaim claim, string name)
    {
        claim.AppliedName = name;
        try
        {
            string pending = PathName + ".tmp";
            File.WriteAllText(pending, JsonSerializer.Serialize(state, ZoneMergeTool.Json), new UTF8Encoding(false));
            File.Move(pending, PathName, true);
        }
        catch
        {
            claim.AppliedName = null;
            throw;
        }
    }

    private static void UpdateRole(Envir world, CharacterInfo role, string name)
    {
        string original = role.Name;
        role.Name = name;
        foreach (GuildInfo guild in world.GuildList)
        {
            foreach (GuildMember member in guild.Ranks.SelectMany(rank => rank.Members))
            {
                if (member.Id != role.Index) continue;
                member.Name = name;
                guild.NeedSave = true;
            }
        }
        foreach (CharacterInfo character in world.CharacterList)
        {
            foreach (MailInfo mail in character.Mail)
                if (Names.Equals(mail.Sender, original)) mail.Sender = name;
            foreach (ItemRentalInformation rented in character.RentedItems)
                if (Names.Equals(rented.RentingPlayerName, original)) rented.RentingPlayerName = name;
        }
        RenameElsewhere(world, role, original, name); //（claude/gom-cmd5-life）
        RewriteLists(original, name, "角色");
    }

    private static void UpdateGuild(Envir world, GuildObject guild, string name)
    {
        string original = guild.Name;
        guild.Name = name;
        guild.Info.NeedSave = true;
        RewriteLists(original, name, "行会");
    }

    private static void RewriteLists(string oldName, string newName, string type)
    {
        foreach (var (path, kind) in Sidecars.DeclaredLists(Environment.CurrentDirectory))
        {
            if (kind != type || !File.Exists(path)) continue;
            string[] rows = Sidecars.ReadLines(path);
            if (!rows.Any(row => Names.Equals(row.Trim(), oldName))) continue;
            string temporary = path + ".rename-tmp";
            File.WriteAllLines(temporary, rows.Select(row => Names.Equals(row.Trim(), oldName) ? newName : row),
                new UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
    }
}
