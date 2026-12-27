using System.Collections.Concurrent;
using Server.MirDatabase;
using Server.MirObjects;

namespace Server.MirEnvir;

public partial class Envir
{
    internal enum Area { 账号, 世界, 行会, 城堡, 商品, 账号备份, 世界备份, 磁盘空间, 停服, 账号补存, 脚本变量, 角色扩展, 角色属性, 倍率 }
    private readonly ConcurrentDictionary<Area, (string Message, long Due)> saveFailures = new();
    private static readonly SemaphoreSlim AccountWriter = new(1, 1);
    // 队列与最终替换分开。等待旧任务超时后允许同步接管，但只能有一批正在替换主档。
    private static readonly object AccountPublication = new();
    private static long nextAccountBatch, publishedAccountBatch;
    private long nextSpaceCheck;
    private bool guildsLoaded;
    // 在账号主档与侧档都提交之前，不发布来自重试中间状态的第二份备份。
    private bool accountBatchIncomplete;
    private bool CompanionPending => saveFailures.Keys.Any(area => area is Area.行会 or Area.城堡 or Area.商品
        or Area.脚本变量 or Area.角色扩展 or Area.角色属性 or Area.倍率);
    private int lastGuildFileCount;
    public bool Saving => AccountWriter.CurrentCount == 0;
    public static string ConsoleSaveAlert => string.Join("　",
        new[] { Main.SaveAlert, Edit.SaveAlert }.Where(text => text.Length > 0).Distinct());
    public string SaveAlert => string.Join("　", saveFailures.OrderBy(f => f.Key).Select(f => f.Value.Message));

    internal void Alarm(Area area, string reason, Exception error = null, bool retry = false)
    {
        string detail = error?.GetBaseException() switch
        {
            UnauthorizedAccessException => "文件被占用或无写入权限，请检查存档目录",
            DirectoryNotFoundException => "存档目录不存在",
            IOException io when (io.HResult & 0xffff) is 32 or 33 => "文件正在被其他程序使用",
            IOException io when (io.HResult & 0xffff) is 39 or 112 => "磁盘空间不足",
            _ => error?.GetBaseException().Message
        };
        string text = $"{area}｜{reason}" + (detail == null ? "" : "｜" + detail);
        long due = retry ? Time + Settings.Minute : long.MaxValue;
        bool changed = !saveFailures.TryGetValue(area, out var old) || old.Message != text || Time >= old.Due;
        if (retry && old.Due > Time) due = Math.Min(old.Due, due);
        saveFailures[area] = (text, due);
        if (!changed) return;
        try
        {
            MessageQueue.Enqueue("【存档报警】" + text + (retry ? "｜运行期间一分钟后重试" : ""));
            if (error != null) RuntimeGuard.Report("保存" + area, error);
        }
        catch (Exception logError)
        {
            System.Diagnostics.Trace.TraceError($"存档报警写日志失败 {text} {logError}");
        }
    }

    internal void Recovered(Area area) => saveFailures.TryRemove(area, out _);

    private void ReportVolumeSpace(long bytes)
    {
        if (bytes < 5L * 1024 * 1024 * 1024)
            Alarm(Area.磁盘空间, "存档所在磁盘可用空间低于 5 GiB，请尽快清理。");
        else Recovered(Area.磁盘空间);
    }

    private void CheckSaveRetries()
    {
        if (Time >= nextSpaceCheck)
        {
            nextSpaceCheck = Time + Settings.Minute;
            try { ReportVolumeSpace(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(AccountPath))).AvailableFreeSpace); }
            catch (Exception error) { Alarm(Area.磁盘空间, "无法检查存档磁盘", error); }
        }
        if (saveFailures.IsEmpty) return;
        foreach (var pair in saveFailures)
        {
            if (pair.Value.Due > Time) continue;
            switch (pair.Key)
            {
                case Area.账号: BeginSaveAccounts(); break;
                case Area.账号补存: TrySaveAccounts(); break;
                case Area.世界: SaveWorldOnTick(); break;
                case Area.行会: SaveGuilds(); break;
                case Area.城堡: SaveConquests(); break;
                case Area.商品: SaveGoods(); break;
                case Area.脚本变量: ScriptVars.Save(); break;
                case Area.角色扩展: CharacterExtraStore.Save(); break;
                case Area.角色属性: PlayerAttrSystem.SaveData(); break;
                case Area.倍率: GomAdminRates.SaveData(); break;
            }
        }
    }

    private void SaveWorldOnTick()
    {
        try { SaveDB(); }
        catch (Exception error) { Alarm(Area.世界, DatabasePath, error, true); }
    }

    private void WriteWithBackup(bool accounts, Action write, ArchiveSet archive = null)
    {
        var area = accounts ? Area.账号备份 : Area.世界备份;
        string backup = null;
        DateTime now = archive?.Stamp ?? DateTime.UtcNow;
        try
        {
            backup = accounts ? archive?.Publish() : BackupRotation.CopyDatabase(now);
            if (backup != null) Recovered(area);
        }
        catch (Exception error) { Alarm(area, "自动备份失败，继续保存主档", error); }
        write();
        try { BackupRotation.Sweep(accounts, now, backup); }
        catch (Exception error) { Alarm(area, "主档已保存，备份轮换失败", error); }
    }

    private bool RosterChanged => GuildRefreshNeeded || (guildsLoaded && GuildCount != GuildList.Count);
    private GuildInfo CurrentGuild(int index)
    {
        var guild = GuildList[index];
        var live = Guilds.Find(g => g.Guildindex == guild.GuildIndex);
        return GuildList[index] = live?.Info ?? guild;
    }

    public void SaveAccounts() => TrySaveAccounts();
    internal bool TrySaveAccounts() => SaveAccountBatch(false);
    public bool TrySaveEditedAccounts() => !Running && SaveAccountBatch(false, editor: true);
    public void BeginSaveAccounts() => SaveAccountBatch(true);

    private void SaveFinalAccounts()
    {
        // 不把旧快照的完成误判为这一轮停服已经保存。超时必须在界面留下独立红字。
        if (!SaveAccountBatch(false, stopping: true))
            Alarm(Area.停服, "下线后的账号未完成保存，请保留当前环境和日志并检查磁盘。");
    }

    private bool SaveAccountBatch(bool background, bool stopping = false, bool editor = false)
    {
        if (!CanSaveAccounts()) return false;
        if (!guildsLoaded && GuildCount > 0)
        {
            Alarm(Area.账号, "行会未完整读入，保留原文件");
            return false;
        }
        bool ownsWriter = AccountWriter.Wait(background ? TimeSpan.Zero : TimeSpan.FromSeconds(stopping ? 8 : 3));
        if (!ownsWriter && background) return false;
        byte[] details = null;
        ArchiveSet archive = null;
        bool queued = false;
        bool publishing = false;
        try
        {
            if (!ownsWriter)
                Alarm(Area.账号补存, "等待上次存盘超时，本轮改为同步保存", retry: true);
            Monitor.TryEnter(AccountPublication, TimeSpan.FromSeconds(2), ref publishing);
            if (!publishing)
            {
                if (background)
                    Alarm(Area.账号, "上一批尚在替换文件", retry: true);
                else
                    SaveRecoverySnapshot();
                return false;
            }
            if (!CanSaveAccounts()) return false;
            DurableStore.Recover();
            bool creating = accountState == ReadState.Unopened;
            long batch = ++nextAccountBatch;
            var guilds = new List<byte[]>();
            bool refresh = RosterChanged;
            if (refresh)
            {
                Directory.CreateDirectory(Settings.GuildPath);
                for (int i = 0; i < GuildList.Count; ++i)
                {
                    using var data = new MemoryStream();
                    using (var writer = new BinaryWriter(data)) CurrentGuild(i).Save(writer);
                    guilds.Add(data.ToArray());
                }
            }
            if ((background || editor) && !accountBatchIncomplete && !CompanionPending)
            {
                try { archive = ArchiveSet.Capture(DateTime.UtcNow); }
                catch (Exception error) { Alarm(Area.账号备份, "配套备份准备失败，继续保存主档", error); }
            }
            accountBatchIncomplete = true;
            using var stream = new MemoryStream();
            SaveAccounts(stream);
            byte[] account = stream.ToArray();
            // 被接管的批次可能已捕获脏数据。新快照必须包含未落盘的物品实例。
            details = ItemInstanceStore.Capture(force: !ownsWriter);
            void Commit()
            {
                lock (AccountPublication)
                {
                    if (batch <= publishedAccountBatch) return;
                    DurableStore.Commit(account, details, guilds, creating);
                    observedAccounts = true;
                    if (creating && accountState == ReadState.Unopened) accountState = ReadState.Complete;
                    publishedAccountBatch = batch;
                    accountBatchIncomplete = false;
                    Recovered(Area.账号);
                    Recovered(Area.账号补存);
                }
            }

            // 后台只写已冻结的字节，不遍历仍在游戏中变化的集合。重排和停服必须同步完成。
            if (background && !refresh)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        WriteWithBackup(true, Commit, archive);
                    }
                    catch (Exception error)
                    {
                        lock (AccountPublication)
                        {
                            if (batch > publishedAccountBatch)
                            {
                                ItemInstanceStore.Retry(details);
                                Alarm(Area.账号, AccountPath, error, true);
                            }
                        }
                    }
                    finally
                    {
                        try { archive?.Dispose(); }
                        finally { AccountWriter.Release(); }
                    }
                });
                queued = true;
                return true;
            }

            if (background || editor) WriteWithBackup(true, Commit, archive);
            else Commit();
            if (refresh)
            {
                lastGuildFileCount = Math.Max(lastGuildFileCount, GuildCount);
                GuildCount = guilds.Count;
                GuildRefreshNeeded = false;
                foreach (var guild in GuildList) guild.NeedSave = false;
                FinishGuildRotation();
            }
            return true;
        }
        catch (Exception error)
        {
            ItemInstanceStore.Retry(details);
            Alarm(Area.账号, AccountPath, error, true);
            return false;
        }
        finally
        {
            if (publishing) Monitor.Exit(AccountPublication);
            if (!queued)
            {
                try { archive?.Dispose(); }
                finally { if (ownsWriter) AccountWriter.Release(); }
            }
        }
    }

    // 系统仍在替换正式文件时，另写一份可人工核对的同步存档。不能向跨服结算返回已提交。
    private void SaveRecoverySnapshot()
    {
        string directory = Path.Combine(BackUpPath, "应急存档", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        string guildPath = Path.Combine(directory, "Guilds");
        Directory.CreateDirectory(guildPath);
        byte[] snapshot = ItemInstanceStore.Snapshot();
        DurableStore.Write(Path.Combine(directory, ItemInstanceStore.PathName), writer => writer.Write(snapshot));
        for (int i = 0; i < GuildList.Count; ++i)
            DurableStore.Write(Path.Combine(guildPath, i + ".mgd"), GuildList[i].Save);
        // 不能再次进入尚未完成的侧文件写入过程。主档最后生成，目录永不自动覆盖运行数据。
        DurableStore.Write(Path.Combine(directory, Path.GetFileName(AccountPath)), WriteAccountContents);
        Alarm(Area.账号补存, $"等待替换超时，已另存 {directory}。主档未确认，请勿直接覆盖", retry: true);
    }

    private void FinishGuildRotation()
    {
        try
        {
            // 仅处理旧账号头中登记、且不再使用的尾号，不按通配符删除。
            if (lastGuildFileCount > GuildCount)
                MessageQueue.Enqueue($"行会存盘已提交，清理旧尾号 {GuildCount} 至 {lastGuildFileCount - 1} 的 .mgd 文件");
            while (lastGuildFileCount > GuildCount)
            {
                string path = Path.Combine(Settings.GuildPath, (lastGuildFileCount - 1) + ".mgd");
                File.Delete(path);
                lastGuildFileCount--;
            }
            Recovered(Area.行会);
        }
        catch (Exception error) { Alarm(Area.行会, "清理旧尾号失败", error, true); }
    }

    private bool SaveGuildFile(GuildInfo guild, int index)
    {
        string path = Path.Combine(Settings.GuildPath, index + ".mgd");
        try
        {
            Directory.CreateDirectory(Settings.GuildPath);
            DurableStore.Write(path, guild.Save);
            guild.NeedSave = false;
            return true;
        }
        catch (Exception error)
        {
            guild.NeedSave = true;
            Alarm(Area.行会, $"{guild.Name}｜{path}", error, true);
            return false;
        }
    }

    internal bool TrySaveCrossSiegeGuild(GuildInfo guild)
    {
        if (RosterChanged) return false;
        int index = GuildList.IndexOf(guild);
        return index >= 0 && SaveGuildFile(guild, index);
    }

    private void SaveGuilds(bool forced = false)
    {
        if (!guildsLoaded && GuildCount > 0)
        {
            Alarm(Area.行会, "行会未完整读入，禁止重排");
            return;
        }
        if (RosterChanged)
        {
            if (!TrySaveAccounts()) Alarm(Area.行会, "行会重排尚未提交，保留原文件", retry: true);
            return;
        }
        bool success = true;
        for (int i = 0; i < GuildList.Count; ++i)
        {
            var guild = CurrentGuild(i);
            if (forced || guild.NeedSave) success &= SaveGuildFile(guild, i);
        }
        if (success) FinishGuildRotation();
    }

    private void SaveConquests(bool forced = false)
    {
        bool success = true;
        foreach (var castle in ConquestList)
        {
            if (!forced && !castle.NeedSave) continue;
            try
            {
                Directory.CreateDirectory(Settings.ConquestsPath);
                DurableStore.Write(Path.Combine(Settings.ConquestsPath, castle.Info.Index + ".mcd"), castle.Save);
                castle.NeedSave = false;
            }
            catch (Exception error)
            {
                success = false;
                castle.NeedSave = true;
                Alarm(Area.城堡, $"城堡 {castle.Info?.Index} 存盘失败", error, true);
            }
        }
        if (success) Recovered(Area.城堡);
    }

    private bool SaveGoods(bool forced = false)
    {
        bool success = true;
        foreach (var map in MapList)
        foreach (var npc in map.NPCs)
        {
            if (npc.Info.Index < 0) continue;
            try
            {
                if (forced) npc.ProcessGoods(true);
                if (!npc.NeedSave) continue;
                Directory.CreateDirectory(Settings.GoodsPath);
                DurableStore.Write(Path.Combine(Settings.GoodsPath, npc.Info.Index + ".msd"), writer =>
                {
                    writer.Write(9999);
                    writer.Write(Version);
                    writer.Write(CustomVersion);
                    writer.Write(npc.UsedGoods.Count);
                    foreach (var item in npc.UsedGoods) item.Save(writer);
                });
                npc.NeedSave = false;
            }
            catch (Exception error)
            {
                success = false;
                npc.NeedSave = true;
                Alarm(Area.商品, $"NPC {npc.Info.Index} 二手货存盘失败", error, true);
            }
        }
        if (success) Recovered(Area.商品);
        return success;
    }
}
