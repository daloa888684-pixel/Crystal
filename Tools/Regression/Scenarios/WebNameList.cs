using System.Reflection;
using System.Text;
using Server;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1027, "网页和脚本共用名单的编码与姓名比对")]
    public static Task<string> WebNameList(string root, string evidence, CancellationToken token)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // 直接调用接口的文件处理，不开启监听。
        var type = typeof(Envir).Assembly.GetType("Server.Library.Utils.HttpServer", throwOnError: true)!;
        var server = Activator.CreateInstance(type);
        var add = type.GetMethod("AddNameList", BindingFlags.NonPublic | BindingFlags.Instance)!;
        void Add(string file, string name) => add.Invoke(server, [name, file]);
        string home = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(evidence);
            Directory.CreateDirectory(Settings.NameListPath);
            foreach (Encoding encoding in new[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.GetEncoding("GB18030") })
            {
                token.ThrowIfCancellationRequested();
                string file = $"Qa{encoding.CodePage}-{encoding.GetPreamble().Length}.txt";
                string path = Path.Combine(Settings.NameListPath, file);
                const string original = "  QaRole  \r\n张三";
                File.WriteAllText(path, original, encoding);
                byte[] before = File.ReadAllBytes(path);
                Add(file, "qarole");
                Check.That(File.ReadAllBytes(path).SequenceEqual(before), "已有名字不应重复写入或改动原文");
                Add(file, "李四");
                Add(file, " 李四 ");
                byte[] expected = [.. encoding.GetPreamble(), .. encoding.GetBytes(original + "\r\n李四\r\n")];
                Check.That(File.ReadAllBytes(path).SequenceEqual(expected), "写回后编码、换行或名单内容不一致");
                Check.That(GomTextFiles.AddLine(path, "小明", out string error, atomic: true), error);
                Add(file, "小明");
                var names = GomTextFiles.PeekLines(path, out error);
                Check.That(names != null && names.SequenceEqual(new[] { "  QaRole  ", "张三", "李四", "小明" }), "脚本与网页读取的名单不同");
            }

            string fresh = Path.Combine("QaGroup", "QaNew.txt");
            Add(fresh, "新名字");
            Check.That(File.ReadAllBytes(Path.Combine(Settings.NameListPath, fresh)).SequenceEqual(Encoding.UTF8.GetBytes("新名字\r\n")),
                "新名单的路径或编码不符");
            Check.That(!Directory.EnumerateFiles(Settings.NameListPath, "*.tmp", SearchOption.AllDirectories).Any(), "留下临时文件");
        }
        finally
        {
            Directory.SetCurrentDirectory(home);
        }
        return Task.FromResult("新旧名单按整行认人，保留原来的编码，网页和脚本交替登记也只保留一份");
    }
}
