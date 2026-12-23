using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private void StyleScriptUi(S.ScriptUiStyle style)
    {
        if (_scriptUiAwaitingStyle?.Window == style.Window && _scriptUiAwaitingStyle.Instance == style.Instance)
        {
            var frame = _scriptUiAwaitingStyle;
            _scriptUiAwaitingStyle = null;
            if (HasScriptUiSpace(style.Window, style.Hud)) OpenScriptUi(frame, style);
            return;
        }
        if (!_scriptUiWindows.TryGetValue(style.Window,out var target) ||
            target.Frame.Instance != style.Instance) return;
        if (!HasScriptUiSpace(style.Window, style.Hud))
        {
            RemoveScriptUi(target);
            return;
        }
        target.ApplyStyle(style);
        ArrangeScriptUiLayers();
    }

    private void ArrangeScriptUiLayers()
    {
        foreach (var window in _scriptUiWindows.Values.OrderBy(window => window.Layer)
                     .ThenBy(window => window.Frame.Window))
            window.BringToFront();
    }

    private bool CloseScriptUiOnEscape()
    {
        var target = _scriptUiWindows.Values.Where(window => window.CanCloseOnEscape)
            .OrderByDescending(window => Controls.IndexOf(window)).FirstOrDefault();
        if (target == null) return false;
        target.RequestClose();
        return true;
    }

    private sealed partial class ScriptUiWindow
    {
        internal int Layer { get; private set; }
        internal bool EscapeClose { get; private set; }
        internal bool CanCloseOnEscape => EscapeClose && !closeRequested;
        internal bool Hud { get; private set; }
        private bool dragEnabled, manualPosition, closeRequested;

        internal void ApplyStyle(S.ScriptUiStyle style)
        {
            Hud=style.Hud;
            Layer=style.Layer;
            EscapeClose=style.Escape && !style.Hud;
            dragEnabled=style.Drag && !style.Hud;
            title.Visible=!style.Hud;
            close.Visible=!style.Hud;
            Border=!style.Hud;
            DrawControlTexture=!style.Hud;
        }

        internal void RequestClose()
        {
            if (closeRequested) return;
            closeRequested=true;
            SendClick(0);
        }

        public override void OnMouseDown(MouseEventArgs e)
        {
            int offsetY=CMain.MPoint.Y-DisplayLocation.Y;
            Movable=dragEnabled && e.Button == MouseButtons.Left && offsetY >=0 &&
                offsetY < title.Location.Y+title.Size.Height;
            base.OnMouseDown(e);
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Moving) manualPosition=true;
        }
    }
}
