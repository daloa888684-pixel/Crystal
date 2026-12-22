using System.Drawing;
using Client.MirGraphics;
using Client.MirScenes;

namespace Client.MirObjects
{
    public partial class PlayerObject
    {
        private const int TrailFrameLifetime = 420;
        private const int TrailInterval = 72;
        private Queue<TrailFrame> _trailFrames;
        private long _runTrailExpiry, _nextTrailSample;
        private string _trailMap;
        private Point _lastTrailPosition;

        private readonly record struct TrailFrame(
            long Time, Point WorldLocation, MLibrary Body, int BodyFrame, MLibrary Hair, int HairFrame);

        internal void ApplyRunTrail(bool enabled, int remaining)
        {
            _trailFrames?.Clear();
            if (enabled) _trailFrames ??= new Queue<TrailFrame>(6);
            _nextTrailSample = 0;
            _runTrailExpiry = enabled ? remaining <= 0 ? long.MaxValue : CMain.Time + remaining : 0;
        }

        private void DrawRunTrail()
        {
            if (_trailFrames == null || DXManager.Blending) return;
            string map = GameScene.Scene?.MapControl?.FileName;
            if (_runTrailExpiry <= CMain.Time || Hidden || Dead || map != _trailMap)
            {
                _trailFrames.Clear();
                _nextTrailSample = 0;
                _trailMap = map;
                return;
            }

            long now = CMain.Time;
            while (_trailFrames.TryPeek(out TrailFrame first) && now - first.Time >= TrailFrameLifetime)
                _trailFrames.Dequeue();

            var camera = new Point(
                (MapControl.OffSetX - User.Movement.X) * MapControl.CellWidth + User.OffSetMove.X,
                (MapControl.OffSetY - User.Movement.Y) * MapControl.CellHeight + User.OffSetMove.Y);
            var world = new Point(DrawLocation.X - camera.X, DrawLocation.Y - camera.Y);
            if (_trailFrames.Count != 0 && (Math.Abs(world.X - _lastTrailPosition.X) > MapControl.CellWidth * 4 ||
                Math.Abs(world.Y - _lastTrailPosition.Y) > MapControl.CellHeight * 4))
                _trailFrames.Clear();

            foreach (TrailFrame frame in _trailFrames)
            {
                var point = new Point(frame.WorldLocation.X + camera.X, frame.WorldLocation.Y + camera.Y);
                float alpha = (1f - (now - frame.Time) / (float)TrailFrameLifetime) * 0.38f;
                frame.Body.Draw(frame.BodyFrame, point, Color.LightSkyBlue, true, alpha);
                frame.Hair?.Draw(frame.HairFrame, point, Color.LightSkyBlue, true, alpha);
            }

            if (now >= _nextTrailSample && BodyLibrary != null &&
                CurrentAction is MirAction.Running or MirAction.RunningBow or MirAction.MountRunning)
            {
                _nextTrailSample = now + TrailInterval;
                _lastTrailPosition = world;
                _trailFrames.Enqueue(new TrailFrame(now, world, BodyLibrary, DrawFrame + ArmourOffSet, HairLibrary, DrawFrame + HairOffSet));
            }
        }
    }
}
