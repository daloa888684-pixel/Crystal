using Client.MirControls;
using Client.MirGraphics;
using Client.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private readonly Dictionary<ushort, ScriptUiWindow> _scriptUiWindows = new();
    private S.ScriptUiFrame _scriptUiAwaitingStyle;

    private void ReceiveScriptUi(S.ScriptUiFrame frame)
    {
        if (!frame.Open)
        {
            if (_scriptUiAwaitingStyle?.Window == frame.Window && _scriptUiAwaitingStyle.Instance == frame.Instance)
                _scriptUiAwaitingStyle = null;
            if (_scriptUiWindows.TryGetValue(frame.Window, out var closing) && closing.Frame.Instance == frame.Instance)
                RemoveScriptUi(closing);
            return;
        }

        _scriptUiAwaitingStyle = null;
        if (frame.Width is < 32 or > 1280 || frame.Height is < 24 or > 960 ||
            !Enum.IsDefined(frame.Anchor)) return;

        if (_scriptUiWindows.TryGetValue(frame.Window, out var previous)) RemoveScriptUi(previous);
        if (HasScriptUiSpace(frame.Window, hud: false)) OpenScriptUi(frame, null);
        // In protocol v4 the style following this frame declares whether it is a HUD.
        else _scriptUiAwaitingStyle = frame;
    }

    private bool HasScriptUiSpace(ushort id, bool hud) =>
        _scriptUiWindows.Count(pair => pair.Key != id && pair.Value.Hud == hud) < ScriptUiHud.MaxWindowsPerKind;

    private void OpenScriptUi(S.ScriptUiFrame frame, S.ScriptUiStyle style)
    {
        var window = new ScriptUiWindow(this, frame);
        if (style != null) window.ApplyStyle(style);
        _scriptUiWindows[frame.Window] = window;
        ArrangeScriptUiLayers();
    }

    private void RemoveScriptUi(ScriptUiWindow window)
    {
        _scriptUiWindows.Remove(window.Frame.Window);
        window.Dispose();
    }

    private sealed class ScriptUiImage : MirControl
    {
        private MLibrary library;
        private int index;

        internal void SetAsset(string reference)
        {
            string[] parts = reference.Split('/');
            library = parts.Length == 2 && int.TryParse(parts[1],out index) && index >= 0
                ? NpcLayoutAssets.GetLibrary(parts[0]) : null;
        }

        protected internal override void DrawControl() =>
            library?.Draw(index,DisplayLocation,Size,Color.White);
    }

    private void PatchScriptUi(S.ScriptUiPatch patch)
    {
        if (_scriptUiWindows.TryGetValue(patch.Window,out var window) && window.Frame.Instance == patch.Instance)
            window.Patch(patch.Control,patch.Value);
    }

    private sealed partial class ScriptUiWindow : MirControl
    {
        internal readonly S.ScriptUiFrame Frame;
        private readonly Dictionary<ushort, MirControl> widgets = new();
        private readonly MirLabel title;
        private readonly MirControl close;
        private uint sequence;
        private Size viewport;

        internal ScriptUiWindow(GameScene scene, S.ScriptUiFrame frame)
        {
            Frame = frame;
            Parent = scene;
            BackColour = Color.FromArgb(245,31,28,34);
            Border = true;
            BorderColour = Color.FromArgb(195,164,109);
            DrawControlTexture = true;
            Sort = false;
            title = Text(this,frame.Title,true);
            title.ForeColour = Color.FromArgb(250,222,163);
            close = Button("×",0);
            foreach (var definition in frame.Widgets)
            {
                if (definition.Id == 0 || widgets.ContainsKey(definition.Id)) continue;
                var widget = CreateWidget(definition);
                if (widget != null) widgets.Add(definition.Id,widget);
            }
            Arrange();
        }

        private MirControl CreateWidget(ScriptUiWidget definition)
        {
            switch (definition.Kind)
            {
                case ScriptUiKind.Text: return Text(this,definition.Text,false);
                case ScriptUiKind.Button: return Button(definition.Text,definition.Id);
                case ScriptUiKind.Image:
                case ScriptUiHud.Icon:
                    bool button = definition.Kind == ScriptUiHud.Icon;
                    var image = new ScriptUiImage { Parent = this, NotControl = !button };
                    image.SetAsset(definition.Text);
                    if (button) image.Click += (_,_) => SendClick(definition.Id);
                    return image;
                default: return CreateFormWidget(definition);
            }
        }

        public override void Draw()
        {
            Arrange();
            base.Draw();
        }

        internal void Patch(ushort id, string value)
        {
            if (!widgets.TryGetValue(id,out var widget)) return;
            if (widget is ProgressWidget progress) progress.SetProgress(value);
            else if (widget is ScriptUiImage image) image.SetAsset(value);
            else if (widget is MirLabel text) text.Text = value;
            else if (widget.Controls?.OfType<MirLabel>().FirstOrDefault() is MirLabel caption) caption.Text = value;
        }

        private static MirLabel Text(MirControl parent, string content, bool centered) => new()
        {
            Parent = parent, Text = content, NotControl = true, ForeColour = Color.Gainsboro,
            DrawFormat = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak |
                (centered ? TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter : 0)
        };

        private MirControl Button(string content, ushort id)
        {
            var target = new MirControl
            {
                Parent = this, DrawControlTexture = true, Border = true,
                BorderColour = Color.FromArgb(186,150,96), BackColour = Color.FromArgb(255,65,49,37)
            };
            MirLabel caption = Text(target,content,true);
            target.SizeChanged += (_,_) => caption.Size = target.Size;
            target.MouseEnter += (_,_) => target.BackColour = Color.FromArgb(255,102,72,50);
            target.MouseLeave += (_,_) => target.BackColour = Color.FromArgb(255,65,49,37);
            target.Click += (_,_) => SendClick(id);
            return target;
        }

        private void SendClick(ushort id)
        {
            var values = id == 0 ? null : ReadFormFields();
            if (values?.Count > 0)
                Network.Enqueue(new C.ScriptUiSubmit
                {
                    Window = Frame.Window, Instance = Frame.Instance, Control = id, Sequence = ++sequence,
                    Fields = values
                });
            else
                Network.Enqueue(new C.ScriptUiClick
                {
                    Window = Frame.Window, Instance = Frame.Instance, Control = id, Sequence = ++sequence
                });
        }

        private void Arrange()
        {
            Size screen = new(Settings.ScreenWidth,Settings.ScreenHeight);
            if (screen == viewport || screen.Width <= 12 || screen.Height <= 12) return;
            viewport = screen;

            float scale = Math.Min(1F,Math.Min((screen.Width - 12F) / Frame.Width,(screen.Height - 12F) / Frame.Height));
            int Px(int units) => (int)Math.Round(units * scale);
            Size = new Size(Px(Frame.Width),Px(Frame.Height));
            int col = (int)Frame.Anchor % 3, row = (int)Frame.Anchor / 3;
            Point target = manualPosition ? Location : new Point(
                (screen.Width-Size.Width)*col/2 + Px(Frame.X),
                (screen.Height-Size.Height)*row/2 + Px(Frame.Y));
            Location = new Point(Math.Clamp(target.X,0,screen.Width-Size.Width),
                Math.Clamp(target.Y,0,screen.Height-Size.Height));

            title.Location = new Point(Px(20),Px(4));
            title.Size = new Size(Px(Frame.Width-56),Math.Max(1,Px(24)));
            close.Location = new Point(Px(Frame.Width-28),Px(4));
            close.Size = new Size(Math.Max(1,Px(22)),Math.Max(1,Px(22)));
            foreach (var definition in Frame.Widgets)
            {
                if (!widgets.TryGetValue(definition.Id,out var widget)) continue;
                widget.Location = new Point(Px(definition.X),Px(definition.Y));
                widget.Size = new Size(Math.Max(1,Px(definition.Width)),Math.Max(1,Px(definition.Height)));
            }
        }
    }
}
