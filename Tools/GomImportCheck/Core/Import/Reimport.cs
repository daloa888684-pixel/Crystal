using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Server.MirEnvir;

namespace GomImportCheck.Import;

/// <summary>按文件对照首次搬入清单。再搬只写原试搬任务，并可恢复一次中断或撤回。</summary>
internal static class Reimport
{
    private const string Manifest = "搬入清单.json", Status = "再搬状态.json", World = "Server.MirDB";
    private const string Report = "再搬结果.html";
    private const long FileLimit = 100L << 20;
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private static readonly HashSet<string> Configs = new(Paths)
    {
        "Setup.ini", "Titles.txt", "ItemNameColors.txt", "ExtraEquip.ini", "MapRestrictions.txt",
        "GameShopDescriptions.json", "ExpList.ini", "MonDropLimitList.txt", "PKRules.ini",
        "GuildSettings.ini", "CustomSets.txt", "GomIds.txt", "Mines.ini", "MainButtons.ini"
    };

    private sealed record Mark(string Hash, long Size);
    private sealed record Control(string? Latest = null, string? Pending = null, bool Undo = false);
    private sealed record Change(string Path, Mark? Before, Mark? After);
    private sealed record Batch(Change[] Changes, string[] NewFolders);
    private sealed record Finding(string Path, string Decision, bool HasCandidate = false);

    internal static void RecordFirst(QuickFolders job)
    {
        var manifest = Inventory(job.Server);
        if (!manifest.ContainsKey(World)) throw new UserException("首次搬入缺少世界库。");
        File.WriteAllText(Path.Combine(job.Server, ReimportOfflineLease.Marker), job.State.Id);
        job.Put(Manifest, JsonSerializer.Serialize(manifest));
    }

    internal static string Run(QuickFolders job, bool undo, Action<string> progress)
    {
        RejectLink(Path.Combine(job.Server, ReimportOfflineLease.Marker));
        if (!File.Exists(Path.Combine(job.Server, ReimportOfflineLease.Marker)))
            throw new UserException("这个任务没有首次搬入清单。请用此版工具另选新目录一键转，旧目录可继续保留。");
        using var offline = ReimportOfflineLease.Open(job.Server);
        using (var reader = new StreamReader(offline, leaveOpen: true))
            if (reader.ReadToEnd() != job.State.Id) throw new UserException("停服锁与原任务不匹配。");

        string marker = Path.Combine(job.Server, ReimportOfflineLease.Pending);
        RejectLink(marker);
        string status = Path.Combine(job.Root, Status);
        RejectLink(status);
        var control = File.Exists(status) ? Read<Control>(status) : new Control();
        if (control.Pending is { } interrupted)
        {
            string pending = BatchPath(job, interrupted);
            Restore(job, pending, forward: control.Undo, recovering: true);
            job.Put(Status, JsonSerializer.Serialize(new Control(control.Latest)));
            File.Delete(marker);
            progress(control.Undo ? "已恢复中断前的再搬结果。" : "已恢复中断前的试搬目录。");
            if (undo && !control.Undo) return Path.Combine(pending, Report);
        }
        else if (File.Exists(marker)) File.Delete(marker);

        if (undo)
        {
            if (control.Latest is not { } latest) throw new UserException("没有可以撤回的再搬记录。");
            string batch = BatchPath(job, latest);
            CheckCurrent(job, ReadBatch(batch), forward: false, recovering: false);
            Commit(job, batch, control, undo: true);
            progress("本次自动替换已撤回，保留的手改和候选仍在。");
            return Path.Combine(batch, Report);
        }

        QuickFolders.CheckParents(job.State.Source);
        if (!Directory.Exists(job.State.Source)) throw new UserException("找不到第一次搬入的原版本。");
        var original = LoadManifest(Path.Combine(job.Root, Manifest));
        string stage = Path.Combine(job.Root, ".再搬准备-" + Guid.NewGuid().ToString("N"));
        string directory = BatchPath(job, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        string[] tempKeys = ["TEMP", "TMP", "TMPDIR"];
        var previous = tempKeys.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (string key in tempKeys) Environment.SetEnvironmentVariable(key, job.Root);
            string before = QuickFolders.Stamp(job.State.Source, false);
            var scan = Scanner.Scan(job.State.Source, progress);
            if (!scan.Checks.CanStart) throw new UserException(scan.Checks.Title + "。" + scan.Checks.Advice);
            var moved = Importer.RunFresh(scan, stage, progress);
            if (!ImportReport.Conclusion(moved).Good || moved.TestServer != Path.Combine(stage, "测试服"))
                throw new UserException("这次生成的版本未通过搬入检查。请先核对原版和出生点。");
            if (before != QuickFolders.Stamp(job.State.Source, false))
                throw new UserException("老版本在再搬时变了，请重新检查。");
            QuickTrial.Isolate(moved.TestServer);
            Plan(job, stage, moved.TestServer, directory, original);
            Commit(job, directory, control, undo: false);
            progress("再搬完成。对照报告里可以打开保留的新版候选。");
            return Path.Combine(directory, Report);
        }
        finally
        {
            for (int i = 0; i < tempKeys.Length; i++) Environment.SetEnvironmentVariable(tempKeys[i], previous[i]);
            Directory.Delete(stage, recursive: true);
        }
    }

    private static void Plan(QuickFolders job, string stage, string next, string batch, Dictionary<string, Mark> original)
    {
        var newer = Inventory(next);
        var merged = new Dictionary<string, Mark>(original, Paths);
        var changes = new List<Change>();
        var findings = new List<Finding>();
        var newFolders = new HashSet<string>(Paths);
        foreach (string path in original.Keys.Union(newer.Keys, Paths).OrderBy(p => p, Paths))
        {
            string target = Below(job.Server, path), generated = Below(next, path);
            var prior = original.GetValueOrDefault(path);
            var revised = newer.GetValueOrDefault(path);
            var live = File.Exists(target) ? Entry(target, path) : null;
            if (Same(live, revised))
            {
                Remember(path, revised);
                continue;
            }
            if (!Same(live, prior))
            {
                bool both = !Same(prior, revised);
                Keep(path, generated, revised, both ? "两边都变了，请选择或手工合并" : "保留手改");
                continue;
            }

            // A static world update must not assign a saved game's item, character map or shop to a different ID.
            if (path.Equals(World, StringComparison.OrdinalIgnoreCase) && live != null && revised != null)
            {
                string safe = Path.Combine(stage, "世界库新旧合成");
                if (!Envir.PrepareReimportTemplate(target, generated, safe))
                {
                    Keep(path, generated, revised, "旧编号或沙城定义有变，请在试搬副本中核对");
                    continue;
                }
                generated = safe;
                revised = Entry(generated, path);
                Remember(path, revised);
            }
            else Remember(path, revised);

            Mark? before = Raw(target);
            Mark? after = revised == null ? null : Raw(generated);
            if (before != null) Copy(target, Below(Path.Combine(batch, "撤回用"), path), before);
            if (after != null) Copy(generated, Below(Path.Combine(batch, "待替换"), path), after);
            changes.Add(new(path, before, after));
            findings.Add(new(path, revised == null ? "随新版移除" : live == null ? "补入" : "替换"));
            for (string? parent = Path.GetDirectoryName(path); parent != null && parent.Length > 0 && !Directory.Exists(Below(job.Server, parent));
                parent = Path.GetDirectoryName(parent))
                newFolders.Add(parent.Replace(Path.DirectorySeparatorChar, '/'));
        }

        Directory.CreateDirectory(batch);
        Write(Path.Combine(batch, "当时的搬入清单.json"), original);
        Write(Path.Combine(batch, Manifest), merged);
        Write(Path.Combine(batch, "修改清单.json"), new Batch(changes.ToArray(), newFolders.OrderByDescending(p => p.Length).ToArray()));
        string Html(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder("<!doctype html><meta charset=utf-8><title>再搬结果</title><h1>再搬结果</h1><p>两边有改动时，请对照原文件与新版候选，选择保留或手工合并。撤回前请关服。</p><table><tr><th>文件</th><th>处理</th><th>候选</th></tr>");
        foreach (var f in findings)
        {
            html.Append("<tr><td>").Append(Html(f.Path)).Append("</td><td>").Append(Html(f.Decision)).Append("</td><td>");
            if (f.HasCandidate)
                html.Append("<a href=\"新版候选/").Append(string.Join('/', f.Path.Split('/').Select(Uri.EscapeDataString))).Append("\">新版候选</a>");
            html.Append("</td></tr>");
        }
        File.WriteAllText(Path.Combine(batch, Report), html.Append("</table>").ToString());
        return;

        void Remember(string path, Mark? mark)
        {
            if (mark == null) merged.Remove(path);
            else merged[path] = mark;
        }

        void Keep(string path, string generated, Mark? mark, string decision)
        {
            if (mark != null) Copy(generated, Below(Path.Combine(batch, "新版候选"), path), Raw(generated)!);
            findings.Add(new(path, decision + (mark == null ? "，新版没有这份文件" : ""), mark != null));
        }
    }

    private static void Commit(QuickFolders job, string directory, Control control, bool undo)
    {
        string id = Path.GetFileName(directory)["再搬-".Length..];
        string marker = Path.Combine(job.Server, ReimportOfflineLease.Pending);
        CheckCurrent(job, ReadBatch(directory), forward: !undo, recovering: false);
        File.WriteAllText(marker, id);
        job.Put(Status, JsonSerializer.Serialize(new Control(control.Latest, id, undo)));
        try
        {
            Restore(job, directory, forward: !undo, recovering: false);
            job.Put(Status, JsonSerializer.Serialize(new Control(undo ? null : id)));
        }
        catch
        {
            Restore(job, directory, forward: undo, recovering: true);
            job.Put(Status, JsonSerializer.Serialize(new Control(control.Latest)));
            File.Delete(marker);
            throw;
        }
        File.Delete(marker);
    }

    private static void Restore(QuickFolders job, string directory, bool forward, bool recovering)
    {
        Batch batch = ReadBatch(directory);
        CheckCurrent(job, batch, forward, recovering);
        foreach (var change in batch.Changes)
        {
            string target = Below(job.Server, change.Path);
            Mark? desired = forward ? change.After : change.Before;
            var current = Raw(target);
            if (current == desired) continue;
            if (current != (forward ? change.Before : change.After))
                throw new UserException($"{change.Path} 在写入期间变了，请核对后再试。");
            if (desired == null) File.Delete(target);
            else
            {
                string copy = Below(Path.Combine(directory, forward ? "待替换" : "撤回用"), change.Path);
                string temp = Below(directory, ".gom-reimport-write");
                RejectLink(temp);
                if (File.Exists(temp)) File.Delete(temp); // interrupted atomic write in this batch
                try
                {
                    Copy(copy, temp, desired);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Move(temp, target, true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
        if (!forward)
            foreach (string relative in batch.NewFolders)
            {
                string folder = Below(job.Server, relative);
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
        var manifest = LoadManifest(Path.Combine(directory, forward ? Manifest : "当时的搬入清单.json"));
        job.Put(Manifest, JsonSerializer.Serialize(manifest));
    }

    private static void CheckCurrent(QuickFolders job, Batch batch, bool forward, bool recovering)
    {
        foreach (var change in batch.Changes)
        {
            var current = Raw(Below(job.Server, change.Path));
            if (current != (forward ? change.Before : change.After) &&
                (!recovering || current != (forward ? change.After : change.Before)))
                throw new UserException($"{change.Path} 已变化。已暂停写入，请先核对这份文件。");
        }
    }

    private static Batch ReadBatch(string directory)
    {
        var batch = Read<Batch>(Path.Combine(directory, "修改清单.json"));
        if (batch.Changes == null || batch.NewFolders == null || batch.Changes.Any(c => !Wanted(c.Path)) ||
            batch.NewFolders.Any(p => !batch.Changes.Any(c => c.Path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase))))
            throw new UserException("修改清单包含再搬范围以外的路径。");
        return batch;
    }

    private static Dictionary<string, Mark> LoadManifest(string file)
    {
        var entries = new Dictionary<string, Mark>(Read<Dictionary<string, Mark>>(file), Paths);
        if (entries.Keys.Any(p => !Wanted(p))) throw new UserException("搬入清单包含再搬范围以外的路径。");
        return entries;
    }

    private static Dictionary<string, Mark> Inventory(string root)
    {
        var all = new Dictionary<string, Mark>(Paths);
        Add(Path.Combine(root, World));
        foreach (string section in new[] { "Maps", "Configs", "Envir" })
        {
            string path = Path.Combine(root, section);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*", new EnumerationOptions
            {
                RecurseSubdirectories = section != "Configs", IgnoreInaccessible = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            })) Add(file);
        }
        return all;

        void Add(string file)
        {
            string relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
            if (File.Exists(file) && Wanted(relative)) all.Add(relative, Entry(file, relative));
        }
    }

    private static bool Wanted(string path)
    {
        if (path.Equals(World, StringComparison.OrdinalIgnoreCase)) return true;
        var parts = path.Split('/');
        if (parts.Length < 2) return false;
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return parts[0].ToLowerInvariant() switch
        {
            "maps" => ext == ".map",
            "configs" => parts.Length == 2 && Configs.Contains(parts[1]),
            "envir" => ext == ".txt" && (parts.Length == 2 && parts[1].Equals("MonsterSay.txt", StringComparison.OrdinalIgnoreCase) ||
                parts.Length > 2 && parts[1].ToLowerInvariant() is "npcs" or "drops" or "recipe" or "robot_def" or "namelists"),
            _ => false
        };
    }

    private static string Below(string root, string relative)
    {
        string path = root;
        RejectLink(path);
        foreach (string part in relative.Replace(Path.DirectorySeparatorChar, '/').Split('/'))
        {
            if (part.Length == 0 || part.EndsWith(' ') || part.EndsWith('.') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Contains(':') || part.Contains('\\'))
                throw new UserException("搬入清单里有无效路径。");
            path = Path.Combine(path, part);
            RejectLink(path);
        }
        return path;
    }

    internal static void RejectLink(string path)
    {
        var entry = new FileInfo(path);
        if (entry.LinkTarget != null || (File.Exists(path) || Directory.Exists(path)) &&
            File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new UserException("再搬目录有链接或挂接点，请检查路径。");
    }

    private static string BatchPath(QuickFolders job, string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new UserException("再搬批次名称无效。");
        return Below(job.Root, "再搬-" + id);
    }

    private static bool Same(Mark? a, Mark? b) => a?.Hash == b?.Hash;
    private static Mark Entry(string file, string relative) => relative.Equals(World, StringComparison.OrdinalIgnoreCase)
        ? new(Envir.ReimportTemplateHash(file), new FileInfo(file).Length) : Raw(file)!;
    private static Mark? Raw(string file)
    {
        if (!File.Exists(file)) return null;
        using var stream = File.OpenRead(file);
        return new(Convert.ToHexString(SHA256.HashData(stream)), stream.Length);
    }

    private static void Copy(string source, string target, Mark expected)
    {
        if (expected.Size > FileLimit) throw new UserException("有超过 100 MB 的文件，请先核对报告和存储预算。");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
        if (Raw(target) != expected) throw new UserException("读取时文件变更了，请重试。");
    }

    private static T Read<T>(string path)
    {
        RejectLink(path);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new UserException("再搬记录读不出来。");
    }

    private static void Write<T>(string path, T content) => File.WriteAllText(path, JsonSerializer.Serialize(content));
}