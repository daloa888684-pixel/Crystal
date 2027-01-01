using Client.MirScenes.Dialogs;
using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private Dictionary<string, NPCDialog> _scriptPanels; //没用到脚本面板时是 null

    /// <summary>脚本面板（claude/script-panels）。换地图不动它，退出游戏时跟着这个画面一起没。</summary>
    internal void ReceiveScriptPanel(S.ScriptPanel frame)
    {
        _scriptPanels ??= new(StringComparer.OrdinalIgnoreCase);
        if (!frame.Open)
        {
            if (_scriptPanels.Remove(frame.Name, out var closing)) closing.ClosePanel();
            return;
        }
        if (!_scriptPanels.TryGetValue(frame.Name, out var panel))
        {
            if (_scriptPanels.Count >= 50) return;
            _scriptPanels[frame.Name] = panel = NPCDialog.CreatePanel(this);
            // 压在底栏和聊天框上面，背包这些窗口打开时盖住它。先来的在下面
            int floor = Math.Max(Controls.IndexOf(ChatControl), Controls.IndexOf(MainButtonBar));
            foreach (var other in _scriptPanels.Values)
                if (other != panel && !other.PanelOnWindow) floor = Math.Max(floor, Controls.IndexOf(other));
            Controls.Remove(panel);
            Controls.Insert(Math.Min(floor + 1, Controls.Count), panel);
        }
        panel.ShowPanel(frame);
    }

    private void RefreshPanelCurrency()
    {
        if (_scriptPanels == null) return;
        foreach (var panel in _scriptPanels.Values) panel.RefreshCurrency();
    }

    private void FollowScriptPanels()
    {
        if (_scriptPanels == null) return;
        foreach (var panel in _scriptPanels.Values) panel.FollowPanel();
    }
}
