using System.Text;

namespace PatchConverter;

/// <summary>转换完写一份中文报告，放在图片文件夹旁边的“转换记录”里。</summary>
public static class Report
{
    public static string Save(ConvertResult result)
    {
        Directory.CreateDirectory(result.RecordDir);
        string path = Path.Combine(result.RecordDir, $"转换报告_{result.Started:yyyyMMdd-HHmmss}.txt");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(result.RecordDir, $"转换报告_{result.Started:yyyyMMdd-HHmmss}-{i}.txt");
        // 带 BOM，记事本打开不乱码
        File.WriteAllText(path, Build(result).ReplaceLineEndings("\r\n"), new UTF8Encoding(true));
        return path;
    }

    public static string Summary(ConvertResult result)
    {
        var good = result.Libraries.Where(l => l.Status is LibraryStatus.Done or LibraryStatus.DoneWithWarnings).ToList();
        int failed = result.Libraries.Count(l => l.Status == LibraryStatus.Failed);
        if (result.Libraries.Count == 0) return "没有找到能转换的图片。";
        string text = good.Count == 0 ? "" : $"转好 {good.Count} 个库，共 {good.Sum(l => l.Written.Count)} 张图。";
        if (failed > 0) text += $"有 {failed} 个库没有生成。";
        int unknown = result.Scan.UnknownNames.Count, bad = result.Scan.BadImages.Count + good.Sum(l => l.Failed.Count), none = good.Sum(l => l.NoCoord.Count);
        if (unknown > 0) text += $"{unknown} 张图认不出编号。";
        if (bad > 0) text += $"{bad} 张图有问题。";
        if (none > 0) text += $"{none} 张图没有坐标。";
        return text;
    }

    public static string Build(ConvertResult result)
    {
        var scan = result.Scan;
        var text = new StringBuilder();
        void Line(string value = "") => text.AppendLine(value);
        string Show(string path) => Path.GetRelativePath(scan.Source, path);

        Line("补丁转换报告");
        Line(Summary(result));
        Line();
        Line($"时间：{result.Started:yyyy-MM-dd HH:mm:ss}");
        Line($"图片文件夹：{scan.Source}");
        Line($"输出文件夹：{result.OutputDir}");
        Line("方式：" + result.Options.Mode switch { ConvertMode.New => "新建", ConvertMode.Merge => "合并进已有的库", _ => "重做（旧库先备份）" });
        Line("纯黑：" + result.Options.Black switch { BlackMode.Auto => "自动（图片没有透明信息才把纯黑变透明）", BlackMode.Always => "全部变透明", _ => "保留" });

        foreach (var library in result.Libraries)
        {
            Line();
            Line($"==== {library.Name} ====");
            if (library.Status == LibraryStatus.NotSelected)
            {
                Line("你没有勾选，没有转换。");
                continue;
            }
            if (library.Status == LibraryStatus.Failed)
            {
                Line("没有生成：" + library.Error);
                foreach (string note in library.Notes) Line("说明：" + note);
                continue;
            }

            Line($"文件：{library.OutputPath}");
            if (library.BaseInfo.Length > 0) Line($"旧库：{library.BaseInfo}");
            if (library.BackupPath.Length > 0) Line($"旧文件备份：{library.BackupPath}");
            Line($"放进去 {library.Written.Count} 张，编号 {Ranges.Text(library.Written)}");
            if (library.Merged)
            {
                Line($"其中覆盖旧图 {library.Replaced.Count} 张：{Or(library.Replaced)}");
                Line($"其中新增 {library.Added.Count} 张：{Or(library.Added)}");
                Line($"没给的编号保持原样，共 {library.KeptOld} 张旧图");
            }
            Line($"库里一共 {library.TotalSlots} 个编号（0-{library.TotalSlots - 1}），空号 {library.Empty.Count} 个：{Or(library.Empty)}");
            if (library.NoCoord.Count > 0) Line($"没有坐标 {library.NoCoord.Count} 张，坐标先写成 0,0：{Ranges.Text(library.NoCoord)}");
            if (library.OldCoordKept.Count > 0) Line($"没有给坐标、沿用旧图坐标 {library.OldCoordKept.Count} 张：{Ranges.Text(library.OldCoordKept)}");
            if (library.BlankImages.Count > 0) Line($"整张透明的空白图 {library.BlankImages.Count} 张（算有图，不算空号）：{Ranges.Text(library.BlankImages)}");
            if (library.BlackRemoved > 0) Line($"把纯黑底变成透明的图 {library.BlackRemoved} 张");
            foreach (string note in library.Notes) Line("说明：" + note);
            if (library.Failed.Count > 0)
            {
                Line($"有问题的图 {library.Failed.Count} 张：");
                foreach (var (index, file, reason) in library.Failed) Line($"  编号 {index}（{Show(file)}）：{reason}");
            }
        }

        List("认不出编号、没有转换的图片", scan.UnknownNames.Select(n => $"{Show(n.File)}：{n.Reason}"));
        List("打不开、没有转换的图片", scan.BadImages.Select(n => $"{Show(n.File)}：{n.Reason}"));
        List("坐标文件的问题", scan.CoordProblems);
        List("多出来的坐标文件", scan.CoordWithoutImage);
        List("没用到的其他文件", scan.OtherFiles.Select(Show));

        Line();
        Line("空号在 .Lib 里宽和高都是 0，表示补丁里没有这张图，应当用底包的。整张透明的空白图宽高至少是 1，表示补丁就是要显示空白。");
        return text.ToString();

        void List(string title, IEnumerable<string> items)
        {
            var all = items.ToList();
            if (all.Count == 0) return;
            Line();
            Line($"==== {title}（{all.Count}） ====");
            foreach (string item in all) Line(item);
        }

        static string Or(List<int> numbers) => numbers.Count == 0 ? "没有" : Ranges.Text(numbers);
    }
}
