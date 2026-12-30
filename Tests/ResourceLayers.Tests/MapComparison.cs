using Client;
using System.Security.Cryptography;

// 版本准备时离线检查，只读指定目录里已有的文件，不启动游戏或更新器。
static class MapComparison
{
    public static int Run(string[] args, Action<string> report)
    {
        try
        {
            if (args is not ["--compare-maps", var client, var maps])
            {
                report("用法：--compare-maps 客户端根目录 服务端地图目录");
                return 2;
            }
            string game = ResourcePaths.LocalDirectory(Path.GetFullPath(client));
            string server = ResourcePaths.LocalDirectory(Path.GetFullPath(maps));
            if (game == null || server == null)
            {
                report("请选择本机目录，不能使用目录链接。");
                return 2;
            }
            bool invalid = false;
            var profile = VersionProfile.Load(game, message => { invalid = true; report(message); });
            if (invalid) return 2;

            int count = 0, failed = 0;
            foreach (string file in ResourcePaths.Files(server))
            {
                if (!file.EndsWith(".map", StringComparison.OrdinalIgnoreCase)) continue;
                count++;
                string name = Path.GetRelativePath(server, file);
                string selected = profile?.ExternalMap(Path.Combine(Settings.MapPath, name)) ??
                    ResourcePaths.Resolve(game, Path.Combine("Map", name));
                if (!File.Exists(selected))
                {
                    report($"客户端找不到地图｜{name}");
                    failed++;
                    continue;
                }

                using var left = File.OpenRead(file);
                using var right = File.OpenRead(selected);
                if (left.Length == right.Length && SHA256.HashData(left).SequenceEqual(SHA256.HashData(right))) continue;
                report($"地图不同｜服务端 {file}｜客户端 {selected}");
                failed++;
            }

            if (count == 0) { report("服务端目录中没有找到地图。"); return 2; }
            report($"比对 {count} 张，相同 {count - failed} 张，缺少或不同 {failed} 张。");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            report($"地图比对失败｜{error.Message}");
            return 2;
        }
    }
}