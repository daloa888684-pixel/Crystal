using System.Diagnostics;
using System.IO;
using System.Text;

namespace UiSkinCheck;

internal static class Program
{
    private const string Marker = "<!doctype html><!-- 界面体检生成页 -->";

    [STAThread]
    private static int Main(string[] args)
    {
        bool interactive = args.Length == 0;
        if (!interactive && args is not ["--只生成", _]) return 2;
        try
        {
            string root = interactive ? AppContext.BaseDirectory : Path.GetFullPath(args[1]);
            string report = Path.Combine(root, "界面体检.html");
            var scan = SkinFolder.Read(root);
            // 只替换工具自己生成的页面，网页和临时文件都放在素材文件夹外。
            bool replace = File.Exists(report);
            if (replace)
            {
                if ((File.GetAttributes(report) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("同名网页是链接，请先移开。");
                using var reader = File.OpenText(report);
                if (reader.ReadLine() != Marker)
                    throw new IOException("同名网页不是本工具生成的，请先改名保留。");
            }

            string temp = Path.Combine(root, $"界面体检-{Guid.NewGuid():N}.tmp");
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                    writer.WriteLine(Marker);
                    Report.Write(writer, scan);
                }
                File.Move(temp, report, overwrite: replace);
                created = false;
            }
            finally { if (created) File.Delete(temp); }

            if (interactive)
                Process.Start(new ProcessStartInfo(report) { UseShellExecute = true });
            return 0;
        }
        catch (Exception ex)
        {
            if (interactive)
                MessageBox.Show($"请查看界面体检.html。{ex.Message}", "界面体检", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
