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

    private bool CanSaveAccounts()
    {
        if (accountState == ReadState.Complete) return true;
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
        Alarm(Area.账号, $"{AccountPath} 未完整读入，已拒绝保存。请检查日志，恢复同批备份后重新开服。");
        return false;
    }

    public void LoadAccounts() => ReadAccounts(false);

    private void ReadAccounts(bool opening)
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
            if (HasEntry(AccountPath)) observedAccounts = true;
            else if (observedAccounts || MissingPriorAccounts())
                throw new InvalidDataException("账号库缺失，仍有行会或历史备份，禁止新建空库。");
            ReadAccountContents();
            observedAccounts = true;
            if (opening)
            {
                ItemInstanceStore.Load(NextUserItemID);
                LoadGuilds();
                MergeNames.Load(this);
                LoadConquests();
                LoadGTInfo();
                ArchiveInactiveRoles();
            }
            RepairRoleLinks();
            accountState = ReadState.Complete;
            Recovered(Area.账号);
        }
        catch (Exception error)
        {
            accountState = ReadState.Failed;
            LoadVersion = version;
            LoadCustomVersion = custom;
            Alarm(Area.账号, $"无法完整读取 {AccountPath}，已拒绝保存，请恢复同批备份。{error.Message}");
            throw;
        }
        finally
        {
            if (entered) Monitor.Exit(AccountPublication);
            if (writer) AccountWriter.Release();
        }
    }

    private void CheckRegionalData()
    {
        CheckArea(Settings.GoodsPath, ".msd", Area.商品, path => NPCScript.ReadGoods(path));
        CheckArea(Settings.ConquestsPath, ".mcd", Area.城堡,
            path => DurableStore.ReadFile(path, reader => new ConquestGuildInfo(reader)));

        void CheckArea(string folder, string extension, Area area, Action<string> read)
        {
            if (!HasEntry(folder)) return;
            foreach (string path in Directory.EnumerateFiles(folder, "*" + extension))
            {
                if (!DurableStore.Numbered(path, extension)) continue;
                try { read(path); }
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
