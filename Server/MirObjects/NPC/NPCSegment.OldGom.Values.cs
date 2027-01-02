using System.Globalization;
using System.Text.RegularExpressions;
using Server.MirEnvir;

namespace Server.MirObjects
{
    //老 GOM 的对话变量：<$DRESS>、<$BW>、<$OWNERGUILD>、<$HIGHDCINFO>、<$USERID>、<$QQ> 这些
    public partial class NPCSegment
    {
        private static readonly Dictionary<string, Func<PlayerObject, string>> OldGomValueReaders = new(StringComparer.OrdinalIgnoreCase)
        {
            ["DRESS"] = player => WornName(player, EquipmentSlot.Armour),
            ["SDRESS"] = player =>
            {
                int slot = GomSlot(player, "17");
                return slot >= 0 && player.Info.Equipment[slot]?.Info is { Type: ItemType.FashionArmour } fashion
                    ? fashion.Name : string.Empty;
            },
            ["RIGHTHAND"] = player => WornName(player, EquipmentSlot.Torch),
            ["BUJUK"] = player => WornName(player, EquipmentSlot.Amulet),
            ["CHARM"] = player => WornName(player, EquipmentSlot.Stone),
            ["ARMRING_L"] = player => WornName(player, EquipmentSlot.BraceletL),
            ["ARMRING_R"] = player => WornName(player, EquipmentSlot.BraceletR),

            ["BW"] = player => Digits(player.CurrentBagWeight),
            ["ADDMAXBW"] = player => Digits(player.ScriptBagWeight),
            ["MAXBW"] = player => Digits(player.Stats[Stat.BagWeight]),
            ["HW"] = player => Digits(player.CurrentHandWeight),
            ["MAXHW"] = player => Digits(player.Stats[Stat.HandWeight]),
            ["WW"] = player => Digits(player.CurrentWearWeight),
            ["MAXWW"] = player => Digits(player.Stats[Stat.WearWeight]),

            ["OWNERGUILD"] = player => ScriptCastle(player, string.Empty)?.Guild?.Name ?? string.Empty,
            ["LORD"] = player => ScriptCastle(player, string.Empty)?.Guild?.Ranks.FirstOrDefault()?.Members.FirstOrDefault()?.Name ?? string.Empty,
            ["TODAYINCOME"] = player => (ScriptCastle(player, string.Empty)?.GuildInfo.TodayIncome ?? 0).ToString(CultureInfo.InvariantCulture),
            ["CASTLEWARDATE"] = player => ScriptCastle(player, string.Empty)?.ScriptWarDisplayStart(Envir.Now)
                ?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "未安排",
            ["LISTOFWAR"] = player => ScriptCastle(player, string.Empty)?.ScriptWarApplicantList(Envir.Now) ?? "当前没有待开战的行会",
            ["CASTLEDOORSTATE"] = player => ScriptCastle(player, string.Empty) is not { } castle ? string.Empty :
                castle.CheckScriptGate("开启", string.Empty) ? "开启" : castle.CheckScriptGate("关闭", string.Empty) ? "关闭" :
                castle.CheckScriptGate("损坏", string.Empty) ? "损坏" : string.Empty,

            ["HIGHDCINFO"] = _ => Strongest(Stat.MaxDC),
            ["HIGHMCINFO"] = _ => Strongest(Stat.MaxMC),
            ["HIGHSCINFO"] = _ => Strongest(Stat.MaxSC),

            ["USERID"] = OwnAccount,
            ["GAMEGOLDNAME"] = _ => GomServerInfo.Text("GameGoldName"),
            ["QQ"] = _ => GomServerInfo.Text("QQ"),
            ["PHONE"] = _ => GomServerInfo.Text("Phone"),
            ["WEBSITE"] = _ => GomServerInfo.Text("WebSite"),
            ["BBSSITE"] = _ => GomServerInfo.Text("BbsSite"),
            ["CLIENTDOWNLOAD"] = _ => GomServerInfo.Text("ClientDownload"),
        };

        private static readonly Regex OldGomValue = new(@"<\$([A-Z_]+)>", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static string ReplaceOldGomValues(PlayerObject player, string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains("<$", StringComparison.Ordinal)) return text;
            return OldGomValue.Replace(text, match => !OldGomValueReaders.TryGetValue(match.Groups[1].Value, out var read) ? match.Value :
                player?.Info == null ? string.Empty : read(player));
        }

        private static string Digits(long value) => value.ToString(CultureInfo.InvariantCulture);

        private static string WornName(PlayerObject player, EquipmentSlot slot) => player.Info.Equipment[(int)slot]?.FriendlyName ?? string.Empty;

        private static readonly Dictionary<Stat, (long Until, string Text)> StrongestCache = new();

        /// <summary>在线的人里最高的，写成 名字:数值。GM 不算，几秒算一次。</summary>
        private static string Strongest(Stat stat)
        {
            if (StrongestCache.TryGetValue(stat, out var cached) && Envir.Time < cached.Until) return cached.Text;
            PlayerObject best = null;
            foreach (PlayerObject player in Envir.Players)
                if (player?.Info != null && player.Account?.AdminAccount != true && (best == null || player.Stats[stat] > best.Stats[stat])) best = player;
            string text = best == null ? string.Empty : $"{best.Name}:{best.Stats[stat]}";
            StrongestCache[stat] = (Envir.Time + 5000, text);
            return text;
        }

        /// <summary>登录账号只给本人看。发给别人看的命令里只露第一个字，其余用星号。</summary>
        private static string OwnAccount(PlayerObject player)
        {
            string account = player.Account?.AccountID ?? string.Empty;
            string command = ScriptPoint.Current.Command ?? string.Empty;
            bool shown = !command.Equals("LOCALMESSAGE", StringComparison.OrdinalIgnoreCase) && PublicCommand.IsMatch(command);
            return shown && account.Length > 0 ? account[..1] + "***" : account;
        }

        private static readonly Regex PublicCommand = new("MSG|MESSAGE|NOTICE|BROADCAST|SHOUT|SAY", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
    }
}
