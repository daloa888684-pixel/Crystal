namespace Server.MirEnvir;

public partial class Envir
{
    // 存档里的物品在数据库里找不到模板时，读档会把它丢掉。先数清楚，没有写进允许名单的就不开服，免得一开一存就真没了。
    private readonly SortedDictionary<int, int> missingTemplates = new();
    private bool holdingUnbound;

    private static string MissingItemsPath => Path.Combine(Settings.ConfigPath, "MissingItems.ini");
    private static string MissingItemsReport => Path.Combine(Settings.ConfigPath, "MissingItems-名单.txt");

    private sealed class MissingItemsException(string message) : IOException(message);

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
        if (missingTemplates.Count == 0)
        {
            RemoveMissingReport();
            return;
        }
        var allowed = AllowedMissingTemplates();
        static string List(IEnumerable<KeyValuePair<int, int>> rows) => string.Join("、", rows.Select(row => $"编号 {row.Key} 有 {row.Value} 件"));
        var refused = missingTemplates.Where(row => !allowed.Contains(row.Key)).ToArray();
        if (refused.Length > 0)
            throw new MissingItemsException($"存档里有 {refused.Sum(row => row.Value)} 件物品在数据库里找不到：{List(refused.Take(20))}" +
                (refused.Length > 20 ? $"，等 {refused.Length} 种" : "") +
                "。存档没有动，不用恢复。请把删物品以前的 Server.MirDB 备份换回来再开服，在 M2 里重新加一个同名的没有用，编号对不上。" +
                "确实不要的，把编号写进 Configs/MissingItems.ini，开服时会清掉。" + WriteMissingReport(allowed));
        RemoveMissingReport();
        MessageQueue.Enqueue($"【缺少物品】按 MissingItems.ini 清掉数据库里已经没有的物品：{List(missingTemplates)}。");
    }

    // 编号可能有上百种，日志列不下，全部写成能直接拷走的样子。以前允许过的也带上，整份替换就行。
    private string WriteMissingReport(HashSet<int> allowed)
    {
        try
        {
            var ids = missingTemplates.Keys.Where(id => id > 0).Union(allowed).Order();
            File.WriteAllLines(MissingItemsReport, new[]
            {
                "下面这些物品存档里有，数据库里没有。",
                "要留着：把删物品以前的 Server.MirDB 备份换回来，再开服。",
                "确实不要：把下面两行拷进同一个文件夹的 MissingItems.ini（没有就新建，有就整份换掉），再开服，这些物品会被清掉，找不回来。",
                "", "[Allow]", "Ids=" + string.Join(",", ids), "", "各有多少件：",
            }.Concat(missingTemplates.Select(row => $"编号 {row.Key}：{row.Value} 件{(allowed.Contains(row.Key) ? "（已经允许）" : "")}")), System.Text.Encoding.UTF8);
            return $"全部编号写在 {MissingItemsReport}，可以直接拷。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return ""; }
    }

    private static void RemoveMissingReport()
    {
        try { File.Delete(MissingItemsReport); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
