using System.Security.Cryptography;
using System.Text;
using Client.MirControls;
using Client.MirNetwork;
using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    internal WindowPositions SavedWindows { get; private set; }

    internal void BindWindowPositions(S.UserInformation info)
    {
        SavedWindows?.Detach();
        SavedWindows = null;

        // 老客户端的两条技能栏位置仅作初始值。拖动不再写所有角色共用的配置。
        foreach (var bar in SkillBarDialogs)
        {
            int index = bar.BarIndex;
            if (index < Settings.SkillbarLocation.GetLength(0))
                bar.Location = WindowPositions.Inside(bar, new Point(Settings.SkillbarLocation[index, 0], Settings.SkillbarLocation[index, 1]));
        }
        var (address, port) = Network.Destination;
        SavedWindows = new WindowPositions(address, port, info);
        // 只处理游戏内能拖的独立窗口。底栏、腰带、聊天区和窗口里的滚动条等由各自布局负责。
        MirControl[] windows =
        [
            InventoryDialog, CharacterDialog, OptionDialog, MenuDialog, InspectDialog, HelpDialog, KeyboardLayoutDialog,
            ExtraLookDialog, GroupDialog, GuildDialog, GuildTerritoryDialog, TradeDialog, GuestTradeDialog, SocketDialog,
            ChatOptionDialog, QuestListDialog, QuestDetailDialog, QuestLogDialog, QuestTrackingDialog, RankingDialog,
            AutoPlayDialog, RecycleDialog, StrengthenDialog, BossTimerDialog, ItemBoxDialog, DungeonResultDialog,
            MailListDialog, MailComposeLetterDialog, MailComposeParcelDialog, MailReadLetterDialog, MailReadParcelDialog,
            FriendDialog, MemoDialog, RelationshipDialog, GameShopDialog, ReportDialog, CraftDialog, TrustMerchantDialog,
            NPCDialog, .. SkillBarDialogs
        ];
        foreach (var window in windows)
            if (window != null && (window.Movable || window == NPCDialog)) SavedWindows.Track(window);
    }

    internal void OpenPlayerBag()
    {
        // 玩家自己打开才回到拖过的位置。仓库、交易等主动打开时仍可临时并排摆放。
        InventoryDialog.Show();
        SavedWindows?.Restore(InventoryDialog);
    }
}

internal sealed class WindowPositions
{
    internal static readonly string FileName = Path.Combine(Settings.UserDataPath, "WindowPositions.ini");
    private readonly InIReader _file;
    private readonly string _section;
    private readonly Dictionary<MirControl, Entry> _entries = [];
    private Size _screen = Screen;
    private static Size Screen => new(Settings.ScreenWidth, Settings.ScreenHeight);

    private sealed class Entry(string key, MirControl window)
    {
        internal readonly string Key = key;
        internal Point Original = window.Location;
        internal readonly Size OriginalSize = window.Size;
        internal readonly Size OriginalScreen = Screen;
        internal Point? Saved, Start;
        internal bool Dragged;
    }

    internal WindowPositions(string address, int port, S.UserInformation info)
    {
        // 旁观时只保留当前场景的初始位置，切回自己时不能带走旁观时的拖动。
        if (info.Observer) return;

        // RealId 是角色编号，ObjectID 每次进游戏可能不同。旧服无编号时才用角色名。
        string role = info.RealId != 0 ? $"id:{info.RealId}" : $"name:{info.Name}";
        string id = $"{Settings.UseTestConfig}\n{address.Trim().ToLowerInvariant()}\n{port}\n{role}";
        _section = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
        try { _file = new InIReader(FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CMain.SaveError($"配置报错｜{FileName}｜无法打开窗口位置文件，本次只在游戏内记住位置｜{ex.Message}");
        }
    }

    internal static Point Inside(MirControl window, Point location)
    {
        var size = window.Size;
        var drawn = window is MirImageControl { DrawImage: false } ? size : window.TrueSize;
        return new Point(Math.Clamp(location.X, 0, Math.Max(0, Settings.ScreenWidth - Math.Max(size.Width, drawn.Width))),
            Math.Clamp(location.Y, 0, Math.Max(0, Settings.ScreenHeight - Math.Max(size.Height, drawn.Height))));
    }

    internal void Track(MirControl window)
    {
        string key = window is SkillBarDialog bar ? $"SkillBar{bar.BarIndex}" : window.GetType().Name;
        var entry = new Entry(key, window);
        _entries.Add(window, entry);
        if (!string.IsNullOrEmpty(_file?.ReadExisting(_section, key)))
        {
            var point = _file.ReadPoint(_section, key, entry.Original);
            if (point.X is < 0 or > 65535 || point.Y is < 0 or > 65535)
                _file.ReportInvalid(_section, key, "窗口坐标应在 0 到 65535 之间，本次用原位");
            else entry.Saved = point;
        }
        window.MouseDown += Begin;
        window.OnMoving += Drag;
        window.MouseUp += End;
        window.VisibleChanged += Visibility;
        window.SizeChanged += Resized;
        if (window is MirImageControl image) image.AutoSizeChanged += Resized;
        Restore(window);
    }

    private void Begin(object sender, MouseEventArgs e)
    {
        var window = (MirControl)sender;
        var entry = _entries[window];
        entry.Start = window.Moving ? window.Location : null;
        entry.Dragged = false;
    }

    private void Drag(object sender, MouseEventArgs e) => _entries[(MirControl)sender].Dragged = true;

    private void End(object sender, MouseEventArgs e)
    {
        var window = (MirControl)sender;
        var entry = _entries[window];
        var start = entry.Start;
        entry.Start = null;
        if (!entry.Dragged || start == null || start == window.Location || !window.Movable) return;
        Point at = window.Location = Inside(window, window.Location);
        if (start == at || entry.Saved == at) return;
        entry.Saved = at;
        _file?.Write(_section, entry.Key, at);
    }

    internal void Restore(MirControl window)
    {
        if (window.Movable && !window.Moving && _entries.TryGetValue(window, out var entry) && entry.Saved is { } saved)
            window.Location = Inside(window, saved);
    }

    /// <summary>布局文件把窗口停靠好了：以后「恢复默认」回到这里，玩家自己拖过的仍以拖过的为准。</summary>
    internal void Docked(MirControl window)
    {
        if (!_entries.TryGetValue(window, out var entry)) return;
        entry.Original = window.Location;
        Restore(window);
    }

    internal void PlaceNpc(NPCDialog window, Point original)
    {
        if (!window.Movable || !_entries.TryGetValue(window, out var entry)) return;
        entry.Original = original;
        Restore(window);
    }

    private void Visibility(object sender, EventArgs e)
    {
        var window = (MirControl)sender;
        _entries[window].Start = null;
        if (window.Visible && window is not InventoryDialog) Restore(window);
    }

    private void Resized(object sender, EventArgs e)
    {
        var window = (MirControl)sender;
        // 关着的背包可能正要配合仓库或交易换布局，由打开它的入口决定位置。
        if (!window.Moving && window is not NPCDialog && (window is not InventoryDialog || window.Visible))
            Restore(window);
    }

    // 只修正屏幕上的位置。回到原分辨率或较小的皮肤时仍能找回拖动的坐标。
    internal void CheckScreen()
    {
        if (_screen == Screen) return;
        _screen = Screen;
        foreach (var window in _entries.Keys)
            if (!window.IsDisposed) Restore(window);
    }

    private static Point Default(MirControl window, Entry entry)
    {
        static int Axis(int at, int oldSpace, int newSpace) =>
            at <= 0 ? 0 : at == oldSpace / 2 ? newSpace / 2 : at == oldSpace ? newSpace : at;
        if (window is NPCDialog) return Inside(window, entry.Original);
        var before = entry.OriginalScreen - entry.OriginalSize;
        var now = Screen - window.Size;
        return Inside(window, new Point(Axis(entry.Original.X, before.Width, now.Width), Axis(entry.Original.Y, before.Height, now.Height)));
    }

    internal void Reset()
    {
        foreach (var (window, entry) in _entries)
        {
            entry.Saved = entry.Start = null;
            if (!window.IsDisposed && window.Movable) window.Location = Default(window, entry);
            if (!string.IsNullOrEmpty(_file?.ReadExisting(_section, entry.Key))) _file.Write(_section, entry.Key, "");
        }
    }

    internal void Detach()
    {
        foreach (var (window, entry) in _entries)
        {
            window.MouseDown -= Begin;
            window.OnMoving -= Drag;
            window.MouseUp -= End;
            window.VisibleChanged -= Visibility;
            window.SizeChanged -= Resized;
            if (window is MirImageControl image) image.AutoSizeChanged -= Resized;
            if (!window.IsDisposed && window.Movable) window.Location = Default(window, entry);
        }
        _entries.Clear();
    }
}
