namespace Regression;

/// <summary>
/// 在 Linux 上跑验收用。引擎读汉化表的路径写的是 .\Localization\，Linux 会把它当成一个名字里带反斜杠的文件夹，
/// 建区和重开时就读不到对照表，NPC、物品全变回原名。这里照着那个名字放一份，引擎代码不用改。
/// </summary>
internal static class LinuxPaths
{
    private const string Engine = @".\Localization\";

    /// <summary>读配置之前调用。Windows 上两个名字是同一个文件夹，什么都不用做。</summary>
    public static void ShareLocalization()
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists("Localization")) return;
        foreach (string path in Directory.EnumerateFiles("Localization", "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(Engine, Path.GetRelativePath("Localization", path));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(path, copy, true);
        }
    }
}
