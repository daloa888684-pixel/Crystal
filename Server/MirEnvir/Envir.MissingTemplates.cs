namespace Server.MirEnvir;

public partial class Envir
{
    // 存档里的物品在数据库里找不到模板时，读档会把它丢掉。先数清楚，没有写进允许名单的就不开服，免得一开一存就真没了。
    private readonly SortedDictionary<int, int> missingTemplates = new();
    private bool holdingUnbound;

    private static string MissingItemsPath => Path.Combine(Settings.ConfigPath, "MissingItems.ini");

    private void NoteMissingTemplate(int index)
    {
        if (accountState != ReadState.Reading || holdingUnbound) return;
        missingTemplates[index] = missingTemplates.GetValueOrDefault(index) + 1;
    }

    // 交易记录找不到模板时原样留着、暂停结算，不算丢失。
    private bool BindHeldItem(UserItem item)
    {
        holdingUnbound = true;
        try { return BindItem(item); }
        finally { holdingUnbound = false; }
    }

    private static HashSet<int> AllowedMissingTemplates()
    {
        if (!File.Exists(MissingItemsPath)) return [];
        string ids = new InIReader(MissingItemsPath).ReadString("Allow", "Ids", "", false);
        return ids.Split([',', '，', ' ', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(text => int.TryParse(text, out int id) ? id : 0).Where(id => id > 0).ToHashSet();
    }

    private void RefuseMissingTemplates()
    {
        if (missingTemplates.Count == 0) return;
        var allowed = AllowedMissingTemplates();
        static string List(IEnumerable<KeyValuePair<int, int>> rows) => string.Join("、", rows.Select(row => $"编号 {row.Key} 有 {row.Value} 件"));
        var refused = missingTemplates.Where(row => !allowed.Contains(row.Key)).ToArray();
        if (refused.Length > 0)
            throw new InvalidDataException($"存档里有 {refused.Sum(row => row.Value)} 件物品在数据库里找不到：{List(refused.Take(20))}" +
                (refused.Length > 20 ? $"，等 {refused.Length} 种" : "") +
                "。请把这些物品加回数据库再开服。确实不要的，把编号写进 Configs/MissingItems.ini 的 [Allow] Ids=，开服时会清掉。");
        MessageQueue.Enqueue($"【缺少物品】按 MissingItems.ini 清掉数据库里已经没有的物品：{List(missingTemplates)}。");
    }
}
