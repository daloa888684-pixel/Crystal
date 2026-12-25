using System.Globalization;
using Server.MirObjects;

namespace Server.MirEnvir;

public static partial class ScriptTriggers
{
    internal const string EtUpgradeCheckMark = "ETUPGRADECHECK";

    internal static bool IsEtUpgradePage(string name)
    {
        foreach (var prefix in new[] { "UpgradeOK", "UpgradeFail", "UpgradeClear" })
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                byte.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out byte position) &&
                position <= 16) return true;
        return false;
    }

    internal static bool BeforeEtUpgrade(PlayerObject player, UserItem item, int slot, string materialName)
    {
        const string page = "[@ItemUpgrade]";
        if (!HasPage(page)) return true;
        if (TryGetArg(player, EtUpgradeCheckMark, out _)) return false;

        var args = EtUpgradeArgs(player, item, slot, item.StrengthenLevel, item.StrengthenLevel);
        args[EtUpgradeCheckMark] = "1";
        var material = string.IsNullOrWhiteSpace(materialName) ? null :
            Envir.ItemInfoList.FirstOrDefault(info => StrengthenSystem.NameMatches(info, materialName));
        args["ETUPGRADEMATERIAL"] = material?.FriendlyName ?? "";
        args["ETUPGRADEMATERIALCODE"] = material?.Name ?? "";
        return RunIntercept(player, [page], args);
    }

    internal static void OnEtUpgrade(PlayerObject player, UserItem item, int slot, int previous, StrengthenResultType result)
    {
        bool success = result == StrengthenResultType.Success;
        bool broken = result == StrengthenResultType.FailBreak;
        bool cleared = result == StrengthenResultType.FailReset;
        string main = success ? "[@ET装备升级成功]" : "[@ET装备升级失败]";
        int position = EtEquipmentPosition(player, slot);
        var pages = new List<string>(4);
        Add(main);
        if (broken) Add("[@ET装备升级破碎]");
        if (position >= 0)
        {
            Add($"[@Upgrade{(success ? "OK" : "Fail")}{position}]");
            if (cleared) Add($"[@UpgradeClear{position}]");
        }
        if (pages.Count == 0) return;

        var args = EtUpgradeArgs(player, item, slot, previous, broken ? 0 : item.StrengthenLevel);
        args["ETUPGRADERESULT"] = result.ToString();
        Enqueue(player, pages.ToArray(), args);

        void Add(string key)
        {
            if (HasPage(key)) pages.Add(key);
        }
    }

    private static Dictionary<string, string> EtUpgradeArgs(PlayerObject player, UserItem item, int slot, int previous, int current)
    {
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ETUPGRADEITEM"] = item.Info.FriendlyName,
            ["ETUPGRADEITEMCODE"] = item.Info.Name,
            ["ETUPGRADEITEMID"] = item.UniqueID.ToString(CultureInfo.InvariantCulture),
            ["ETUPGRADEPOS"] = EtEquipmentPosition(player, slot).ToString(CultureInfo.InvariantCulture),
            ["ETUPGRADEBEFORE"] = previous.ToString(CultureInfo.InvariantCulture),
            ["ETUPGRADEAFTER"] = current.ToString(CultureInfo.InvariantCulture),
        };
    }
}
