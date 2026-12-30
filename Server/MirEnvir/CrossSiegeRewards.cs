using System.Globalization;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

namespace Server.MirEnvir;

internal static class CrossSiegeRewards
{
    private sealed record Rules(DateTimeOffset FromUtc, uint MemberGold, uint MemberCredit, short Title, uint GuildTax);

    private static readonly HashSet<string> Settled = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
    private static string directory;
    private static string zone;
    private static Rules rules;

    internal static void Unload()
    {
        rules = null;
        Settled.Clear();
        Warned.Clear();
    }

    internal static void Load(InIReader ini, string shared, string origin)
    {
        const string section = "CrossSiegeRewards";
        if (!ini.ReadBoolean(section, "Enabled", false)) return;

        string start = ini.ReadString(section, "FromUtc", "", false);
        DateTimeOffset cutoff = DateTimeOffset.MinValue;
        if (!string.IsNullOrWhiteSpace(start) &&
            !DateTimeOffset.TryParseExact(start, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out cutoff))
        {
            MessageQueue.Instance.Enqueue("跨服奖励未启用：FromUtc 请填写 UTC 时间，例如 2026-12-24T20:00:00Z。");
            return;
        }

        int title = ini.ReadInt32(section, "WinnerTitleIndex", 0);
        if (title is < 0 or > short.MaxValue)
        {
            MessageQueue.Instance.Enqueue("跨服奖励未启用：WinnerTitleIndex 超出称号编号范围。");
            return;
        }

        zone = origin;
        directory = shared;
        rules = new Rules(cutoff, ini.ReadUInt32(section, "MemberGold", 0),
            ini.ReadUInt32(section, "MemberCredit", 0), (short)title, ini.ReadUInt32(section, "GuildTaxGold", 0));
    }

    internal static void Tick()
    {
        if (rules == null) return;

        try
        {
            foreach (string path in Directory.EnumerateFiles(directory, "war-*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (name is "war-latest" or "war-notice" || Settled.Contains(name)) continue;

                try
                {
                    var result = JsonSerializer.Deserialize<CrossSiegeResult>(File.ReadAllText(path));
                    if (!ValidResult(name, result))
                    {
                        Warn(name, "结果的编号、时间或参战数据无效。");
                        continue;
                    }

                    if (result.EndsAt < rules.FromUtc || result.Winner?.Zone != zone || Settle(result))
                        Settled.Add(name);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
                {
                    Warn(name, error.Message);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Warn(directory, error.Message);
        }
    }

    private static bool ValidResult(string name, CrossSiegeResult result)
    {
        if (result?.Id == null || name != $"war-{result.Id}" || result.StartsAt > result.EndsAt ||
            result.EndsAt > DateTimeOffset.UtcNow.AddMinutes(5) || result.Participants == null) return false;
        int separator = result.Id.LastIndexOf('-');
        return separator > 0 && CrossSiegeStore.ValidZone(result.Id[..separator]) &&
            result.Id[(separator + 1)..] == result.StartsAt.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) &&
            (result.Winner == null || (CrossSiegeStore.ValidZone(result.Winner.Zone) && result.Winner.Index > 0));
    }

    private static bool Settle(CrossSiegeResult result)
    {
        var members = new List<CharacterInfo>();
        bool complete = true;
        foreach (int index in result.Participants.Where(p => p != null && p.Zone == zone &&
                     p.GuildIndex == result.Winner.Index && p.Character > 0).Select(p => p.Character).Distinct())
        {
            CharacterInfo info = Envir.Main.GetCharacterInfo(index);
            if (info == null || info.Deleted || info.AccountInfo == null)
            {
                Warn($"{result.Id}/{index}", "本区角色已删除或不存在。");
                complete = false;
                continue;
            }
            members.Add(info);
        }

        // Independent receipts allow an unavailable guild or title to catch up without issuing currency again.
        bool currency = PayMembers(result.Id, members);
        bool titles = GrantTitles(result.Id, members);
        bool tax = PayTax(result);
        return complete && currency && titles && tax;
    }

    private static bool PayMembers(string eventId, List<CharacterInfo> members)
    {
        if ((rules.MemberGold == 0 && rules.MemberCredit == 0) || members.Count == 0) return true;
        if (Envir.Main.Saving) return false;

        var payments = new List<(AccountInfo Account, string Claim)>();
        bool complete = true;
        foreach (CharacterInfo member in members)
        {
            string claim = $"cross-siege-member:v1:{eventId}:{zone}:{member.Index}";
            if (!GiftCodeRewards.ReserveExternalClaim(claim)) continue;
            AccountInfo account = member.AccountInfo;
            if (account.Gold > uint.MaxValue - rules.MemberGold || account.Credit > uint.MaxValue - rules.MemberCredit)
            {
                GiftCodeRewards.ReleaseExternalClaim(claim);
                Warn($"{eventId}/{member.Index}", "角色金币或元宝已达上限，保留未发奖励。");
                complete = false;
                continue;
            }
            account.Gold += rules.MemberGold;
            account.Credit += rules.MemberCredit;
            payments.Add((account, claim));
        }

        if (payments.Count == 0) return complete;
        if (!Envir.Main.TrySaveAccounts())
        {
            foreach (var payment in payments)
            {
                payment.Account.Gold -= rules.MemberGold;
                payment.Account.Credit -= rules.MemberCredit;
                GiftCodeRewards.ReleaseExternalClaim(payment.Claim);
            }
            return false;
        }

        foreach (var payment in payments)
        {
            PlayerObject player = payment.Account.Connection?.Player;
            if (player == null) continue;
            if (rules.MemberGold > 0) player.Enqueue(new S.GainedGold { Gold = rules.MemberGold });
            if (rules.MemberCredit > 0) player.Enqueue(new S.GainedCredit { Credit = rules.MemberCredit });
            player.ReceiveChat("跨服沙城奖励已到账。", ChatType.System);
        }
        return complete;
    }

    private static bool GrantTitles(string eventId, List<CharacterInfo> members)
    {
        if (rules.Title == 0 || members.Count == 0) return true;
        if (!RebirthTitleConfig.Titles.ContainsKey(rules.Title))
        {
            Warn(eventId, $"称号编号 {rules.Title} 未配置，保留未发称号。");
            return false;
        }

        if (Envir.Main.Saving) return false;
        var changes = new List<(CharacterInfo Member, CharacterExtra Extra, bool Added)>();
        foreach (CharacterInfo member in members)
        {
            CharacterExtra extra = CharacterExtraStore.Get(member);
            extra.CrossSiegeTitleClaims ??= new HashSet<string>(StringComparer.Ordinal);
            if (!extra.CrossSiegeTitleClaims.Add(eventId)) continue;
            List<short> owned = extra.Owned(0);
            bool added = !owned.Contains(rules.Title);
            if (added) owned.Add(rules.Title);
            changes.Add((member, extra, added));
        }

        if (changes.Count == 0) return true;
        // 角色扩展里也有离线挂机等记录，称号和领取凭据要跟账号一起落盘。
        if (!Envir.Main.TrySaveAccounts())
        {
            foreach (var change in changes)
            {
                change.Extra.CrossSiegeTitleClaims.Remove(eventId);
                if (change.Added) change.Extra.Owned(0).Remove(rules.Title);
            }
            return false;
        }

        foreach (var change in changes)
            if (change.Added) change.Member.Player?.SendUserExtraInfo(false);
        return true;
    }

    private static bool PayTax(CrossSiegeResult result)
    {
        if (rules.GuildTax == 0) return true;
        GuildInfo guild = Envir.Main.GuildList.Find(info => info.GuildIndex == result.Winner.Index);
        if (guild?.CrossSiegeTaxClaims.Contains(result.Id) == true) return true;
        if (guild == null || guild.Gold > uint.MaxValue - rules.GuildTax)
        {
            Warn(result.Id, "胜方行会不存在或金库已满，保留未发税收。");
            return false;
        }
        int previousDay = guild.CrossSiegeTaxDay;
        ulong previousDailyTax = guild.CrossSiegeDailyTax;
        guild.CrossSiegeTaxClaims.Add(result.Id);
        guild.Gold += rules.GuildTax;
        guild.CrossSiegeDailyTax = Math.Min(guild.TodayCrossSiegeTax, ulong.MaxValue - rules.GuildTax) + rules.GuildTax;
        guild.CrossSiegeTaxDay = CastleFinance.Today;
        if (Envir.Main.TrySaveCrossSiegeGuild(guild)) return true;
        guild.Gold -= rules.GuildTax;
        guild.CrossSiegeTaxDay = previousDay;
        guild.CrossSiegeDailyTax = previousDailyTax;
        guild.CrossSiegeTaxClaims.Remove(result.Id);
        return false;
    }

    private static void Warn(string key, string message)
    {
        if (Warned.Add($"{key}/{message}"))
            MessageQueue.Instance.Enqueue($"跨服沙城奖励待处理（{key}）：{message}");
    }
}
