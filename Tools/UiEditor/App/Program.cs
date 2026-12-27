// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing.Imaging;
using System.Text;
using PatchConverter;

namespace UiEditor.App;

internal static class Program
{
    public const string Title = "雄哥引擎 界面编辑器";

    /// <summary>
    /// 双击打开窗口；把脚本拖到程序图标上直接打开它。
    /// 命令行（给 Codex 用）：
    ///   界面编辑器.exe --核对 脚本.txt [报告.txt]          用引擎读一遍，返回 0 没问题，1 有提醒，2 有引擎不收的
    ///   界面编辑器.exe --截图 脚本.txt 输出文件夹 [图片文件夹或Data]   每个窗口、每页带排版标签的 NPC 对话画一张图
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        // 引擎启动时会换当前文件夹，先把路径写全
        args = args.Where(a => a.Trim().Length > 0).Select(a => a.StartsWith("--") ? a : Path.GetFullPath(a)).ToArray();
        if (args is ["--核对" or "--截图", ..]) return RunCommand(args);

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            if (e.Exception is UserException) MessageBox.Show(e.Exception.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else MessageBox.Show("程序出错了，把下面的内容发给 Claude：\n\n" + e.Exception, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        Application.Run(new MainForm(args.FirstOrDefault(File.Exists)));
        return 0;
    }

    private static int RunCommand(string[] args)
    {
        string report = args[0] == "--核对" && args.Length > 2 ? args[2] : args.Length > 1 ? args[1] + ".核对结果.txt" : "核对结果.txt";
        var text = new StringBuilder();
        int code;
        bool warned = false;
        try
        {
            if (args.Length < 2 || (args[0] == "--截图" && args.Length < 3)) throw new UserException("参数不够");
            var document = ScriptDocument.Open(args[1]);
            using var images = new ImageStore();
            if (args.Length > 3 && args[0] == "--截图")
                if (Directory.EnumerateFiles(args[3], "*.Lib").Any()) images.UseData(args[3]); else images.UsePictures(args[3]);
            var analysis = Analyzer.Read(document, null, Workspace.OtherPages(args[1]));
            text.AppendLine($"{Path.GetFileName(args[1])}：{analysis.Windows.Count} 个窗口，{analysis.Windows.Sum(w => w.Controls.Count)} 个控件");
            foreach (var problem in analysis.Problems) text.AppendLine($"{(problem.Level == Level.Error ? "不行" : problem.Level == Level.Warning ? "提醒" : "说明")}　{problem}");
            using (var pictures = new Pictures(images))
            using (var pages = new NpcPageRenderer(images, pictures))
                foreach (var say in NpcPage.Says(document.Lines))
                    foreach (string problem in NpcPage.Problems(document.Lines, say, reference => !images.HasAny || pages.Exists(reference))) { warned = true; text.AppendLine($"提醒　{say}　{problem}"); }
            if (args[0] == "--截图")
            {
                Directory.CreateDirectory(args[2]);
                report = Path.Combine(args[2], "核对结果.txt");
                using var pictures = new Pictures(images);
                for (int i = 0; i < analysis.Windows.Count; i++)
                {
                    using var picture = new FrameRenderer(pictures).RenderAlone(analysis.Windows[i]);
                    picture.Save(Path.Combine(args[2], $"{i + 1:00}_窗口{analysis.Windows[i].Id}.png"), ImageFormat.Png);
                }
                using var pages = new NpcPageRenderer(images, pictures);
                int number = 0;
                foreach (var say in NpcPage.Says(document.Lines).Where(say => NpcPage.Elements(document.Lines, say).Count > 0))
                {
                    using var picture = pages.Render(document.Lines, say);
                    picture.Save(Path.Combine(args[2], $"对话{++number:00}_{string.Concat(say.Page.Where(char.IsLetterOrDigit))}.png"), ImageFormat.Png);
                }
            }
            code = analysis.HasErrors ? 2 : warned || analysis.Problems.Any(p => p.Level == Level.Warning) ? 1 : 0;
        }
        catch (Exception error)
        {
            text.AppendLine(error is UserException ? error.Message : error.ToString());
            code = 2;
        }
        File.WriteAllText(report, text.ToString(), new UTF8Encoding(true));
        return code;
    }
}
