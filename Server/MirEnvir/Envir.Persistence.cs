using System.Collections.Concurrent;
using System.Security.Cryptography;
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
    // 上次和账号一起提交成功的行会、城堡内容。按内容比较，哪里改了行会都不会漏存。
    private readonly Dictionary<string, byte[]> publishedCompanions = new();
    private bool guildSkipped;
    // 取出来还没提交成的小文件和二手货。改动标记取的时候就清了，没提交成要跟着下一批再写。只在持有 AccountPublication 时改，超时另存时也要能取快照。
    private readonly ConcurrentDictionary<string, DurableStore.Extra> waitingExtras = new();
    private volatile bool saveAccountsSoon;

    /// <summary>主循环下一秒就存一次账号，不等定时。</summary>
    internal void SaveAccountsSoon() => saveAccountsSoon = Running;

    /// <summary>重新读档前调用：上次运行留下的城堡和比较记录不能写到刚换回来的存档上。</summary>
    private void ForgetCompanions()
    {
        publishedCompanions.Clear();
        waitingExtras.Clear();
        ConquestList.Clear();
    }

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
        if (saveAccountsSoon && !Saving)
        {
            saveAccountsSoon = false;
            BeginSaveAccounts();
        }
        if (saveFailures.IsEmpty) return;
        foreach (var pair in saveFailures)
        {
            if (pair.Value.Due > Time) continue;
            switch (pair.Key)
            {
                case Area.账号:
                case Area.商品:
                case Area.脚本变量:
                case Area.角色扩展:
                case Area.角色属性:
                case Area.倍率: BeginSaveAccounts(); break;
                case Area.账号补存: TrySaveAccounts(); break;
                case Area.世界: SaveWorldOnTick(); break;
                case Area.行会: SaveGuilds(); break;
                case Area.城堡: SaveConquests(); break;
            }
        }
    }

    private void SaveWorldOnTick()
    {
        try { SaveWorldTick(); }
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

    private const string WaitForAccounts = "账号还没存进，先处理红字再改";

    // 账号快照会遍历在线角色，先交给主循环，再依次拿写盘、提交和变量锁。
    internal static void EditSidecar(Action edit)
    {
        if (Thread.CurrentThread == Main._thread) EditOnMainLoop(edit);
        else Main.RunOnMainLoop(() => EditOnMainLoop(edit)).GetAwaiter().GetResult();
    }

    private static void EditOnMainLoop(Action edit)
    {
        const int timeout = 3000;
        long deadline = Environment.TickCount64 + timeout;
        if (!AccountWriter.Wait(timeout)) throw new InvalidOperationException(WaitForAccounts);
        bool entered = false;
        try
        {
            Monitor.TryEnter(AccountPublication, (int)Math.Max(0, deadline - Environment.TickCount64), ref entered);
            if (!entered) throw new InvalidOperationException(WaitForAccounts);
            edit();
        }
        finally
        {
            if (entered) Monitor.Exit(AccountPublication);
            AccountWriter.Release();
        }
    }

    internal void CheckSidecarEdit()
    {
        if (!AllowSidecarEdit)
            throw new InvalidOperationException("账号存档尚未完整读入，已拒绝修改，请先正常开服。");
        if (!Monitor.IsEntered(AccountPublication) || accountBatchIncomplete ||
            saveFailures.Keys.Any(area => area is Area.账号 or Area.账号补存 or Area.脚本变量 or Area.角色扩展 or Area.角色属性 or Area.倍率))
            throw new InvalidOperationException(WaitForAccounts);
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

    internal void SaveVariableBatch()
    {
        // EditOnMainLoop 已独占写盘名额。不能再等一次，也不能把结果交给后台。
        CheckSidecarEdit();
        if (SaveAccountBatch(false, writerHeld: true)) return;

        // 仅撤回这次被拒的变量，其他配套数据仍须跟着账号补存。
        waitingExtras.TryRemove(Path.GetFileName(ScriptVars.FilePath), out _);
        throw new IOException("账号和变量未保存，已保留原值，请处理红字后重试。");
    }

    private bool SaveAccountBatch(bool background, bool stopping = false, bool editor = false, bool writerHeld = false)
    {
        if (!CanSaveAccounts()) return false;
        if (!guildsLoaded && GuildCount > 0)
        {
            Alarm(Area.账号, "行会未完整读入，保留原文件");
            return false;
        }
        bool ownsWriter = writerHeld || AccountWriter.Wait(background ? TimeSpan.Zero : TimeSpan.FromSeconds(stopping ? 8 : 3));
        if (!ownsWriter && background) return false;
        byte[] details = null;
        ArchiveSet archive = null;
        var captured = new List<Action>();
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
            bool refresh = RosterChanged;
            int guildCount = GuildList.Count;
            var companions = CaptureCompanions(refresh, captured);
            bool prepareBackup = (background || editor) && !accountBatchIncomplete && !CompanionPending;
            accountBatchIncomplete = true;
            CaptureExtras(waitingExtras);
            // 确定这一批能继续，才在写盘前备份旧档。停存时不能同时提示“继续保存主档”。
            if (prepareBackup)
            {
                try { archive = ArchiveSet.Capture(DateTime.UtcNow); }
                catch (Exception error) { Alarm(Area.账号备份, "配套备份准备失败，继续保存主档", error); }
            }
            var extras = waitingExtras.Values.ToArray();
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
                    DurableStore.Commit(account, details, companions, creating, extras);
                    foreach (var file in extras)
                    {
                        if (waitingExtras.TryGetValue(file.Key, out var latest) && ReferenceEquals(latest, file)) waitingExtras.TryRemove(file.Key, out _);
                        file.Published?.Invoke();
                    }
                    foreach (var file in companions)
                        publishedCompanions[CompanionPath(file)] = SHA256.HashData(file.Data);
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
                                captured.ForEach(restore => restore());
                                Alarm(Area.账号, (error as DurableStore.BlockedFileException)?.File ?? AccountPath, error, true);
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
                GuildCount = guildCount;
                GuildRefreshNeeded = false;
                FinishGuildRotation();
            }
            return true;
        }
        catch (Exception error)
        {
            ItemInstanceStore.Retry(details);
            captured.ForEach(restore => restore());
            Alarm(Area.账号, (error as DurableStore.BlockedFileException)?.File ?? AccountPath, error, true);
            // 停服没有下一轮重试，主档写不进时另留一整份。
            if (stopping)
            {
                try { SaveRecoverySnapshot(); }
                catch (Exception snapshotError) { RuntimeGuard.Report("停服应急存档", snapshotError); }
            }
            return false;
        }
        finally
        {
            if (publishing) Monitor.Exit(AccountPublication);
            if (!queued)
            {
                try { archive?.Dispose(); }
                finally { if (ownsWriter && !writerHeld) AccountWriter.Release(); }
            }
        }
    }

    private static string CompanionPath(DurableStore.Companion file) =>
        file.Castle ? DurableStore.CastleFile(file.Index) : DurableStore.GuildFile(file.Index);

    /// <summary>
    /// 取本轮改过的行会和城堡，跟账号同一批提交。取到就清 NeedSave，存盘期间又改的留到下一轮；没提交成由 restore 标回去。
    /// </summary>
    private List<DurableStore.Companion> CaptureCompanions(bool allGuilds, List<Action> restore)
    {
        var files = new List<DurableStore.Companion>();
        bool castlesRead = true;
        guildSkipped = false;
        if (guildsLoaded || allGuilds)
        {
            for (int i = 0; i < GuildList.Count; ++i)
            {
                var guild = CurrentGuild(i);
                // 重排时编号会变，缺一个都不能提交。平时单个写不出来只留下它的旧文件，不挡账号。
                try { Add(false, i, guild.Save, allGuilds, guild.NeedSave, dirty => guild.NeedSave = dirty); }
                catch (Exception error) when (!allGuilds)
                {
                    guildSkipped = true;
                    Alarm(Area.行会, $"{guild?.Name}｜第 {i} 个行会没有存进这一批", error, true);
                }
            }
        }
        foreach (var castle in ConquestList)
        {
            try { Add(true, castle.Info.Index, castle.Save, false, castle.NeedSave, dirty => castle.NeedSave = dirty); }
            catch (Exception error)
            {
                castlesRead = false;
                Alarm(Area.城堡, $"城堡 {castle?.Info?.Index} 没有存进这一批", error, true);
            }
        }
        if (castlesRead) Recovered(Area.城堡);
        return files;

        void Add(bool castle, int index, Action<BinaryWriter> save, bool always, bool dirty, Action<bool> mark)
        {
            using var data = new MemoryStream();
            using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, true)) save(writer);
            var file = new DurableStore.Companion(castle, index, data.ToArray());
            string path = CompanionPath(file);
            if (!publishedCompanions.TryGetValue(path, out byte[] known) && File.Exists(path))
                publishedCompanions[path] = known = SHA256.HashData(File.ReadAllBytes(path));
            if (always || known == null || !File.Exists(path) || !known.AsSpan().SequenceEqual(SHA256.HashData(file.Data)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                files.Add(file);
            }
            if (dirty) restore.Add(() => mark(true));
            mark(false);
        }
    }

    // 正常提交受阻时，另写一份可人工核对的同步存档。不能向跨服结算返回已提交。
    private void SaveRecoverySnapshot()
    {
        string directory = Path.Combine(BackUpPath, "应急存档", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        string guildPath = Path.Combine(directory, "Guilds");
        Directory.CreateDirectory(guildPath);
        byte[] snapshot = ItemInstanceStore.Snapshot();
        DurableStore.Write(Path.Combine(directory, ItemInstanceStore.PathName), writer => writer.Write(snapshot));
        for (int i = 0; i < GuildList.Count; ++i)
            DurableStore.Write(Path.Combine(guildPath, i + ".mgd"), GuildList[i].Save);
        string castlePath = Path.Combine(directory, "Conquests");
        Directory.CreateDirectory(castlePath);
        foreach (var castle in ConquestList.Where(castle => castle.Info != null))
            DurableStore.Write(Path.Combine(castlePath, castle.Info.Index + ".mcd"), castle.Save);
        // 上一批取走的改动仍在队列里。另存只在副本上补入更新的内容，不清标记也不确认提交。
        var extras = new ConcurrentDictionary<string, DurableStore.Extra>(waitingExtras.ToArray());
        CaptureExtras(extras, recovery: true);
        Directory.CreateDirectory(Path.Combine(directory, "Goods"));
        foreach (var file in extras.Values)
        {
            string path = DurableStore.ExtraFile(file.Key, directory) ?? throw new InvalidDataException($"未知配套文件 {file.Key}");
            DurableStore.Write(path, writer => writer.Write(file.Data));
        }
        // 不能再次进入尚未完成的侧文件写入过程。主档最后生成，目录永不自动覆盖运行数据。
        DurableStore.Write(Path.Combine(directory, Path.GetFileName(AccountPath)), WriteAccountContents);
        Alarm(Area.账号补存, $"本批账号未能提交，已另存 {directory}。主档未确认，请勿直接覆盖", retry: true);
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

    internal bool TrySaveCrossSiegeGuild(GuildInfo guild) => GuildList.Contains(guild) && TrySaveAccounts();

    // 行会、城堡和账号里的钱、东西是连着的，不单独写。forced 只为和其他存盘入口一致，改没改由内容决定。
    private void SaveGuilds(bool forced = false)
    {
        if (!guildsLoaded && GuildCount > 0)
        {
            Alarm(Area.行会, "行会未完整读入，禁止重排");
            return;
        }
        if (TrySaveAccounts() && !guildSkipped) FinishGuildRotation();
    }

    private void SaveConquests(bool forced = false) => TrySaveAccounts();

    /// <summary>
    /// 取这一刻的脚本变量、角色扩展这些小文件，还有二手货、行会战和攻城登记。里面记的“领过没有”和账号里的东西是连着的，
    /// 二手货更是从背包里来的，所以都跟账号同一批提交，断在中间两边一起退回上一次。
    /// </summary>
    private void CaptureExtras(ConcurrentDictionary<string, DurableStore.Extra> files, bool recovery = false)
    {
        // 停服清场前先接住二手货等改动，即使下面读不到旧档，仍能跟账号一起另存。
        if (!recovery)
        {
            Changed(ItemTooltipStore.Capture());
            Changed(MapParameters.CaptureVisits());
        }
        Changed(DungeonSystem.CaptureCounts(recovery));
        if (this == Main) CaptureWorld();

        // 四份全部取到以后再更新队列。任何一份出错，上轮没交成的四份都原样保留。
        var extra = CharacterExtraStore.Capture(recovery);
        var variables = ScriptVars.Capture(recovery);
        var attributes = PlayerAttrSystem.Capture(recovery);
        var rates = GomAdminRates.Capture(recovery);
        Latest("Server.MirExtra.json", extra);
        Latest("Server.MirScriptVars.json", variables);
        Latest("Server.MirPlayerAttr.json", attributes);
        Latest("Server.MirGomRates.json", rates);

        void CaptureWorld()
        {
            Latest(GuildWarStore.FileName, GuildWarStore.Capture(this));
            foreach (var castle in Conquests) Changed(recovery ? castle.PendingScriptWar() : castle.CaptureScriptWar());
            bool goodsRead = true;
            foreach (var map in MapList)
            foreach (var npc in map.NPCs)
            {
                if (npc.Info.Index < 0 || !npc.NeedSave) continue;
                try
                {
                    Changed(new DurableStore.Extra($"goods/{npc.Info.Index}", GoodsRecord(npc)));
                    if (!recovery) npc.NeedSave = false;
                }
                catch (Exception error) when (!recovery)
                {
                    goodsRead = false;
                    Alarm(Area.商品, $"NPC {npc.Info.Index} 二手货没有存进这一批", error, true);
                }
            }
            if (!recovery && goodsRead) Recovered(Area.商品);
        }

        void Latest(string key, DurableStore.Extra file)
        {
            if (file == null) files.TryRemove(key, out _);
            else files[key] = file;
        }

        void Changed(DurableStore.Extra file)
        {
            if (file != null) files[file.Key] = file;
        }
    }

    private static byte[] GoodsRecord(NPCObject npc)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write(9999);
        writer.Write(Version);
        writer.Write(CustomVersion);
        writer.Write(npc.UsedGoods.Count);
        foreach (var item in npc.UsedGoods) item.Save(writer);
        writer.Flush();
        return data.ToArray();
    }

    // 停服或重载 NPC 之前，把回购里的东西收进二手货，再马上和账号一起存。
    private bool SaveGoods()
    {
        bool collected = true;
        foreach (var npc in MapList.SelectMany(map => map.NPCs))
        {
            if (npc.Info.Index < 0) continue;
            try { npc.ProcessGoods(true); }
            catch (Exception error)
            {
                collected = false;
                Alarm(Area.商品, $"NPC {npc.Info.Index} 二手货没有收好", error, true);
            }
        }
        return TrySaveAccounts() && collected && !saveFailures.ContainsKey(Area.商品);
    }
}
