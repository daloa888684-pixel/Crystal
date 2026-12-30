using Client.MirControls;
using Client.MirNetwork;
using Client.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Client.MirScenes;

public sealed partial class GameScene
{
    private MirControl convenienceProgress, convenienceFill;
    private MirLabel convenienceLabel;
    private long progressStarted, progressEnds;
    private string progressText;

    internal bool ConvenienceAvailable { get; private set; }
    internal bool ConvenienceFashion { get; private set; } = true;
    internal ParalysisActions AllowedParalysisActions { get; private set; }

    internal void ToggleConvenienceFashion()
    {
        if (ConvenienceAvailable && !Observing)
            Network.Enqueue(new C.SetFashionVisibility { Show = !ConvenienceFashion });
    }

    private void ReceiveConvenience(S.ClientConvenience packet)
    {
        switch (packet.Action)
        {
            case ConvenienceAction.Ready:
                ConvenienceAvailable = true;
                goto case ConvenienceAction.Fashion;
            case ConvenienceAction.Fashion:
                bool shown = packet.Value != 0;
                if (ConvenienceFashion != shown)
                {
                    ConvenienceFashion = shown;
                    User?.RefreshStats();
                }
                break;
            case ConvenienceAction.Route:
                if (MapControl != null && string.Equals(Path.GetFileNameWithoutExtension(MapControl.FileName),
                    packet.Text, StringComparison.OrdinalIgnoreCase))
                    TryConveniencePath(packet.Destination);
                break;
            case ConvenienceAction.ProgressStart:
                StartConvenienceProgress(packet.Value, packet.Text);
                break;
            case ConvenienceAction.ProgressStop:
                if (convenienceProgress != null) convenienceProgress.Visible = false;
                break;
            case ConvenienceAction.ParalysisControls:
                AllowedParalysisActions = (ParalysisActions)packet.Value & ParalysisActions.All;
                break;
        }
    }

    internal bool TryConveniencePath(Point destination)
    {
        if (User == null || User.Dead || Observing || MapControl?.PathFinder == null) return false;
        if (destination == User.CurrentLocation)
        {
            MapControl.AutoPath = false;
            return true;
        }
        if (destination.X < 0 || destination.X >= MapControl.Width || destination.Y < 0 || destination.Y >= MapControl.Height)
            return false;
        var route = MapControl.PathFinder.FindPath(User.CurrentLocation, destination, 201, 15000);
        if (route is not { Count: > 0 })
        {
            ChatDialog.ReceiveChat("这个位置无法自动到达。", ChatType.Hint);
            return false;
        }

        MapControl.AutoRun = false;
        MapObject.TargetObjectID = 0;
        MapControl.CurrentPath = route;
        MapControl.AutoPath = true;
        return true;
    }

    private void StartConvenienceProgress(int milliseconds, string text)
    {
        if (milliseconds is < 1000 or > 300000 || text.Length > 120) return;
        if (convenienceProgress == null)
        {
            convenienceProgress = new MirControl
            {
                Parent = this,
                Size = new Size(318, 52),
                Border = true,
                BorderColour = Color.FromArgb(183, 147, 82),
                BackColour = Color.FromArgb(232, 25, 24, 23),
                DrawControlTexture = true,
                NotControl = true
            };
            var track = new MirControl
            {
                Parent = convenienceProgress, Location = new Point(13, 31),
                Size = new Size(292, 10), BackColour = Color.FromArgb(76, 61, 48),
                DrawControlTexture = true, NotControl = true
            };
            convenienceFill = new MirControl
            {
                Parent = track, Size = new Size(1, 10), BackColour = Color.FromArgb(213, 170, 87),
                DrawControlTexture = true, NotControl = true, Visible = false
            };
            convenienceLabel = new MirLabel
            {
                Parent = convenienceProgress, Location = new Point(8, 5), Size = new Size(302, 18),
                ForeColour = Color.Wheat, DrawFormat = TextFormatFlags.VerticalCenter |
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis, NotControl = true
            };
        }
        progressText = text;
        progressStarted = CMain.Time;
        progressEnds = progressStarted + milliseconds;
        convenienceProgress.Visible = true;
        UpdateConvenienceProgress();
    }

    private void UpdateConvenienceProgress()
    {
        if (convenienceProgress?.Visible != true) return;
        convenienceProgress.Location = new Point((Settings.ScreenWidth - convenienceProgress.Size.Width) / 2,
            Settings.ScreenHeight * 2 / 3);
        double portion = Math.Clamp((double)(CMain.Time - progressStarted) / (progressEnds - progressStarted), 0, 1);
        int percent = (int)(portion * 100);
        string number = percent.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        convenienceLabel.Text = progressText.Contains("%d%") ? progressText.Replace("%d%", number) : progressText + "  " + number;
        int filled = (int)(292 * portion);
        convenienceFill.Visible = filled > 0;
        if (filled > 0) convenienceFill.Size = new Size(filled, 10);
    }
}
