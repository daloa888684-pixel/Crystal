using System.Diagnostics;
using System.Security.Cryptography;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(900, "试开检查只动副本，能分清能开和开不起来")]
    public static async Task<string> TrialStart(string root, string evidence, CancellationToken token)
    {
        string folder = Path.Combine(evidence, "试开检查");
        await using var lab = new Lab(root, folder);
        const int port = Lab.FirstPort;
        await lab.Start(port, token);
        using (await Join(1, port, true, token))
        using (await Join(2, port, true, token)) { }
        await lab.Stop();

        string node = lab.NodeDirectory(port), world = Path.Combine(node, "Server.MirDB");
        string before = Fingerprint(node);
        string healthy = await RunTrial(node, folder, "正常", expected: [0, 1], token);
        Check.That(healthy.Contains("能开起来", StringComparison.Ordinal) && healthy.Contains("账号 2，角色 2", StringComparison.Ordinal),
            $"正常目录的报告不符 {healthy}");
        Check.That(Fingerprint(node) == before, "试开改动了正式目录");

        byte[] original = await File.ReadAllBytesAsync(world, token);
        await File.WriteAllBytesAsync(world, original[..(original.Length / 2)], token);
        before = Fingerprint(node);
        string broken = await RunTrial(node, folder, "数据库截断", expected: [2], token);
        Check.That(broken.Contains("[红]", StringComparison.Ordinal), $"坏数据库没有报红 {broken}");
        Check.That(Fingerprint(node) == before, "试开坏数据库时改动了正式目录");
        await File.WriteAllBytesAsync(world, original, token);

        Check.That(!Directory.EnumerateDirectories(Path.GetDirectoryName(node)!, "试开检查-临时-*").Any(), "临时副本没有清理");
        return "正常存档报告能开，截断的数据库报红，两次都没有改动原目录，临时副本已清理";
    }

    private static async Task<string> RunTrial(string node, string folder, string name, int[] expected, CancellationToken token)
    {
        string report = Path.Combine(folder, $"试开报告_{name}.txt");
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string value in new[] { Path.Combine(AppContext.BaseDirectory, "试开检查.dll"), node, "--report", report, "--seconds", "5" })
            start.ArgumentList.Add(value);
        using var trial = Process.Start(start) ?? throw new InvalidOperationException("试开检查没有启动");
        Task<string> output = trial.StandardOutput.ReadToEndAsync(token), errors = trial.StandardError.ReadToEndAsync(token);
        await trial.WaitForExitAsync(token);
        Check.That(expected.Contains(trial.ExitCode), $"试开检查退出码 {trial.ExitCode} 不符 {await output} {await errors}");
        return await File.ReadAllTextAsync(report, token);
    }

    private static string Fingerprint(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(file));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(file)));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
