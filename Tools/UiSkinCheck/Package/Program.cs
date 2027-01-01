using System.Text;

namespace UiSkinPackage;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0 || args.Length == 1 && (Directory.Exists(args[0]) || args[0].EndsWith(SkinPackage.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new PackageForm(args.FirstOrDefault()));
            return 0;
        }
        // 双击工具没有控制台，命令行重定向时只设置流编码。
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        try
        {
            switch (args)
            {
                case ["--打包", _, _] or ["--打包", _, _, "--允许缺图"]:
                    var pack = SkinPackage.Inspect(args[1]);
                    Console.WriteLine(pack.Summary);
                    foreach (string line in pack.Issues) Console.WriteLine(line);
                    if (pack.Issues.Count > 0 && args.Length == 3) return 3;
                    pack.Save(args[2]);
                    break;
                case ["--安装", var path, var client]:
                    Console.WriteLine(SkinInstall.Apply(SkinPackage.Open(path), client));
                    break;
                case ["--退回", var folder, var name]:
                    Console.WriteLine(SkinInstall.Undo(folder, name));
                    break;
                default: return 2;
            }
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
