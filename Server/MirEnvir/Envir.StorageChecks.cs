using Server.MirDatabase;
using Server.MirObjects;
using Server.WorldMerge;

namespace Server.MirEnvir;

public partial class Envir
{
    private enum ReadState { Unopened, Reading, Complete, Failed }
    private volatile ReadState accountState;
    private bool observedAccounts;
    internal bool AllowSidecarEdit => accountState is not (ReadState.Failed or ReadState.Reading);

    private static bool HasEntry(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static bool MissingPriorAccounts()
    {
        if (HasEntry(AccountPath + ".pending") || HasEntry(Settings.GuildPath) &&
            Directory.EnumerateFiles(Settings.GuildPath, "*.mgd").Any()) return true;
        if (!HasEntry(AccountsBackUpPath)) return false;
        foreach (var path in Directory.EnumerateFileSystemEntries(AccountsBackUpPath))
        {
            var flags = File.GetAttributes(path);
            if ((flags & FileAttributes.ReparsePoint) != 0) return true;
            if ((flags & FileAttributes.Directory) != 0)
            {
                if (HasEntry(Path.Combine(path, Path.GetFileName(AccountPath))) ||
                    Directory.EnumerateFiles(path, "*.bak").Any()) return true;
            }
            else if (path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(path).Equals(Path.GetFileName(AccountPath), StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private volatile ReadState databaseState;

    private static bool HasWorldHistory()
    {
        if (HasEntry(AccountPath) || MissingPriorAccounts()) return true;
        // 独立世界备份、成套备份中的世界库都能证明这是已用过的区。
        foreach (string directory in new[] { DatabaseBackUpPath, AccountsBackUpPath })
        {
            if (!HasEntry(directory)) continue;
            BackupRotation.CheckLocation(directory);
            foreach (string path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0) return true;
                if ((attrs & FileAttributes.Directory) != 0)
                {
                    if (HasEntry(Path.Combine(path, Path.GetFileName(DatabasePath)))) return true;
                }
                else if (path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ||
                         Path.GetFileName(path).Equals(Path.GetFileName(DatabasePath), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    // M2 编辑副本和运行实例各自完成读取，不能用没读到的列表覆盖刚放回的文件。
    private bool CanWriteDatabase(bool creating)
    {
        if (!creating)
        {
            if (databaseState is not (ReadState.Reading or ReadState.Failed)) return true;
            Alarm(Area.世界, $"{DatabasePath} 未完整读入，已拒绝写入。请恢复同批备份后重新打开服务端。");
            return false;
        }
        try
        {
            if (databaseState == ReadState.Unopened && !HasEntry(DatabasePath) && !HasWorldHistory()) return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            databaseState = ReadState.Failed;
            Alarm(Area.世界, $"无法核对 {DatabasePath} 和历史存档，已拒绝建库。请检查权限并恢复同批备份。", error);
            return false;
        }
        databaseState = ReadState.Failed;
        Alarm(Area.世界, $"缺少世界库 {DatabasePath}，已停止开服并拒绝创建空库。请先恢复同批备份。");
        return false;
    }

    public bool TryFinishAccountEdit()
    {
        if (Running) return true;
        // 仅打开空白列表不等于请求保存。失败过或已编辑的窗口仍走原来的存档检查。
        if (accountState == ReadState.Unopened && AccountList.Count == 0 && CharacterList.Count == 0 &&
            NextAccountID == 0 && NextCharacterID == 0) return true;
        return TrySaveEditedAccounts();
    }

    private bool CanSaveAccounts()
    {
        if (accountState == ReadState.Complete) return true;
        // 保留开服时已查明的文件和处理办法，不用通用的恢复提示盖掉它。
        if (accountState == ReadState.Failed && saveFailures.ContainsKey(Area.账号)) return false;
        try
        {
            // 仅在全新目录允许未启动的建区工具首次初始化，不能把读取失败当成新服。
            if (accountState == ReadState.Unopened && !HasEntry(AccountPath) && !MissingPriorAccounts()) return true;
        }
        catch (Exception error)
        {
            Alarm(Area.账号, $"无法核对 {AccountPath}，请检查并恢复备份", error);
            return false;
        }
        Alarm(Area.账号, missingTemplates.Count > 0
            ? "数据库里缺少存档用到的物品，已拒绝保存，存档没有动。请按前面的提示处理后重新开服。"
            : $"{AccountPath} 未完整读入，已拒绝保存。请检查日志，恢复同批备份后重新开服。");
        return false;
    }

    public void LoadAccounts() => ReadAccounts(false);

    private void ReadAccounts(bool opening)
    {
        RecoverAccountBatch(() =>
        {
            if (DurableStore.ReadOnStartup(AccountPath, () => HasEntry(AccountPath))) observedAccounts = true;
            else if (observedAccounts || MissingPriorAccounts())
                throw new InvalidDataException("账号库缺失，仍有行会或历史备份，禁止新建空库。");
            missingTemplates.Clear();
            ReadAccountContents();
            // 开服时等行会仓库也读完再一起报，免得补一次又停一次。
            if (!opening) RefuseMissingTemplates();
            observedAccounts = true;
            if (opening)
            {
                DungeonSystem.LoadCounts();
                MapParameters.LoadVisits();
                ReportLegacyNames();
                ItemInstanceStore.Load(NextUserItemID);
                LoadGuilds();
                RefuseMissingTemplates();
                MergeNames.Load(this);
                LoadConquests();
                LoadGTInfo();
                LoadDailyDate();
                ArchiveInactiveRoles();
            }
            RepairRoleLinks();
            missingTemplates.Clear();
            accountState = ReadState.Complete;
            Recovered(Area.账号);
        });
    }

    private void RecoverAccountBatch(Action read = null)
    {
        accountState = ReadState.Reading;
        bool entered = false, writer = false;
        int version = LoadVersion, custom = LoadCustomVersion;
        try
        {
            writer = AccountWriter.Wait(TimeSpan.FromSeconds(10));
            if (!writer) throw new IOException("账号库仍在写入，请稍后重试。");
            Monitor.TryEnter(AccountPublication, TimeSpan.FromSeconds(2), ref entered);
            if (!entered) throw new IOException("账号库仍在提交，请稍后重试。");
            DurableStore.Recover();
            read?.Invoke();
        }
        catch (Exception error)
        {
            accountState = ReadState.Failed;
            LoadVersion = version;
            LoadCustomVersion = custom;
            if (error is not MissingItemsException) missingTemplates.Clear();
            Alarm(Area.账号, error switch
            {
                MissingItemsException => error.Message,
                DurableStore.BlockedFileException blocked => MarkerAlert(blocked),
                _ => $"无法完整读取 {AccountPath}，已拒绝保存，请恢复同批备份。{error.Message}"
            });
            throw;
        }
        finally
        {
            if (entered) Monitor.Exit(AccountPublication);
            if (writer) AccountWriter.Release();
        }
    }

    private static string MarkerAlert(DurableStore.BlockedFileException error)
    {
        string reason = error.InnerException switch
        {
            UnauthorizedAccessException => "没有权限或被占用，已拒绝保存。请检查文件权限和占用情况后再开服。",
            IOException io when (OperatingSystem.IsWindows() ? (io.HResult & 0xffff) is 32 or 33 : io.HResult == 11) =>
                "被占用，已拒绝保存。请先关掉占用它的程序，再开服，不用恢复备份。",
            _ => "读写出错，已拒绝保存。请检查磁盘和存档目录后再开服。"
        };
        return $"{error.File} {reason}{error.InnerException?.Message}";
    }

    private void ReportLegacyNames()
    {
        // 只检查名称，不改原档。合并为一组，避免一批旧记录挤掉开服日志。
        var entries = new List<string>();
        foreach (var account in AccountList)
        {
            Inspect("账号", account.Index, account.AccountID);
            foreach (var role in account.Characters) Inspect("角色", role.Index, role.Name);
        }
        if (entries.Count > 0)
            MessageQueue.NameWarning("旧资料含控制字符，原名保留，请管理员核对。" +
                Environment.NewLine + string.Join(Environment.NewLine, entries));

        void Inspect(string kind, int id, string value)
        {
            static bool Hidden(char c) => char.IsControl(c) || c is '\u2028' or '\u2029';
            if (string.IsNullOrEmpty(value) || !value.Any(Hidden)) return;
            string visible = string.Concat(value.Select(c => c switch
            {
                '\r' => @"\r", '\n' => @"\n", '\t' => @"\t", '\\' => @"\\",
                _ when Hidden(c) => $"\\u{(int)c:X4}", _ => c.ToString()
            }));
            entries.Add($"【名称报警】{kind}编号 {id}，原名「{visible}」");
        }
    }

    private void CheckRegionalData()
    {
        // 建地图时商店就会读货单。先在存盘锁内恢复整批，账号和行会仍等地图就绪后再读。
        RecoverAccountBatch(() =>
        {
            CheckArea(Settings.GoodsPath, ".msd", Area.商品, path => NPCScript.ReadGoods(path));
            CheckArea(Settings.ConquestsPath, ".mcd", Area.城堡,
                path => DurableStore.ReadFile(path, reader => new ConquestGuildInfo(reader)));
        });

        void CheckArea(string folder, string extension, Area area, Action<string> read)
        {
            if (!DurableStore.ReadOnStartup(folder, () => HasEntry(folder))) return;
            foreach (string path in DurableStore.ReadOnStartup(folder, () => Directory.GetFiles(folder, "*" + extension)))
            {
                if (!DurableStore.Numbered(path, extension)) continue;
                try { read(path); }
                catch (DurableStore.BlockedFileException) { throw; }
                catch (Exception error)
                {
                    Alarm(area, $"无法读取 {path}，请恢复同批备份。{error.Message}");
                    throw;
                }
            }
            Recovered(area);
        }
    }
}
