using Client.MirGraphics;
using SlimDX;
using S = ServerPackets;
using WorldMap = Client.MirScenes.MapControl;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private readonly SpellRangeFrame[] _scriptSpellRangeFrames = new SpellRangeFrame[2];

        private void ReceiveScriptSpellRangeFrame(S.ScriptSpellRangeFrame packet)
        {
            if (packet.Slot >= _scriptSpellRangeFrames.Length || (packet.Range != 0 && packet.Width == 0)) return;
            _scriptSpellRangeFrames[packet.Slot] = packet.Range == 0 ? null : new SpellRangeFrame(packet);
        }

        internal void DrawScriptSpellRangeFrames(Point shake)
        {
            if (_scriptSpellRangeFrames[0] == null && _scriptSpellRangeFrames[1] == null) return;

            DXManager.Sprite.Flush();
            var line = DXManager.Line;
            float previousWidth = line.Width;
            try
            {
                Point origin = User.DrawLocation + (Size)shake;
                foreach (var frame in _scriptSpellRangeFrames)
                {
                    if (frame == null) continue;
                    line.Width = Math.Min(frame.Width, Math.Min(Settings.ScreenWidth, Settings.ScreenHeight));
                    frame.Draw(origin);
                }
            }
            finally
            {
                line.Width = previousWidth;
            }
        }

        private sealed class SpellRangeFrame
        {
            internal readonly ushort Range;
            internal readonly byte ColorIndex;
            internal readonly ushort Width;
            private readonly Vector2[] _corners = new Vector2[5];

            internal SpellRangeFrame(S.ScriptSpellRangeFrame packet)
            {
                Range = packet.Range;
                ColorIndex = packet.ColorIndex;
                Width = packet.Width;
            }

            internal void Draw(Point origin)
            {
                int halfWidth = Range * WorldMap.CellWidth;
                int halfHeight = Range * WorldMap.CellHeight;
                int left = origin.X - halfWidth;
                int right = origin.X + halfWidth + WorldMap.CellWidth;
                int top = origin.Y - halfHeight;
                int bottom = origin.Y + halfHeight + WorldMap.CellHeight;
                _corners[0] = new Vector2(left, top);
                _corners[1] = new Vector2(right, top);
                _corners[2] = new Vector2(right, bottom);
                _corners[3] = new Vector2(left, bottom);
                _corners[4] = _corners[0];
                DXManager.Line.Draw(_corners, Color.FromArgb(NpcLayout.Palette[ColorIndex]));
            }
        }
    }
}
