using System.Reflection;
using Server;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1209, "基本配置缺项时一次补齐")]
    public static Task<string> SetupFirstWrite(string root, string evidence, CancellationToken token) =>
        SettingsProbe.Check(root, evidence, "FirstWrite", 4, token);

    private static void Settings_FirstWrite(Envir world, int port, Action<string, Func<bool>> track)
    {
        const string setup = "Configs/Setup.ini";
        string[] missing = ["MaxUser=", "SaveDelay=", "ItemTimeOut=", "LineMessageTimer=", "DropRate="];
        var reader = (InIReader)typeof(Settings).GetField("Reader", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var load = typeof(Settings).GetMethod("LoadSetup", BindingFlags.Static | BindingFlags.NonPublic)!;
        void Strip() => File.WriteAllLines(setup, File.ReadAllLines(setup).Where(row => !missing.Any(row.StartsWith)));

        Strip();
        reader.Reload();
        load.Invoke(null, null);
        track("缺的项都补上，别的不动", () => missing.All(key => File.ReadAllLines(setup).Count(row => row.StartsWith(key)) == 1) &&
            File.ReadAllLines(setup).Contains($"Port={port}"));
        track("没有留下临时文件", () => Directory.GetFiles("Configs", "*.tmp").Length == 0);

        // 读进来以后文件又被别处改过：补缺项也不能盖掉它。
        Strip();
        reader.Reload();
        File.AppendAllText(setup, "; 手写的备注\n");
        MessageQueue.Instance.MessageLog.Clear();
        load.Invoke(null, null);
        track("补缺项不盖掉手改的内容", () => File.ReadAllText(setup).Contains("手写的备注"));
        track("没补写成要写日志，设置照常可用", () => Settings.MaxUser > 0 &&
            MessageQueue.Instance.MessageLog.Any(row => row.Contains("Setup.ini 缺的项没有补写")));
    }
}
