using System.Drawing;
using Client.MirGraphics;
using Client.MirScenes;
using SlimDX;
using SlimDX.Direct3D9;
using S = ServerPackets;

namespace Client.MirObjects
{
    /// <summary>
    /// 飞剑的客户端表现。环绕绕着身体转；出击按服务端给的种子走一条弯曲轨迹，剑尖跟着方向，带很短的拖尾。
    /// 素材优先读 Data\FlyingSword.Lib（32 个顺时针方向，0 朝上），没有图库时用 Data\FlyingSword\0.png–4.png。
    /// </summary>
    public static class FlySwordVisual
    {
        public const int Directions = 32;
        public const int Colours = 5;
        const float OrbitRadiusX = 30f;
        const float OrbitRadiusY = 12f;
        const float OrbitSpeed = 2.35f;
        const int TrailMs = 28;

        sealed class Pending
        {
            public long Until;
            public S.FlySwordState State;
            public S.FlySwordSortie Sortie;
        }

        static readonly List<Pending> Waiting = new List<Pending>();

        sealed class Sword
        {
            public byte Colour;
            public bool Flying;
            public long Start;
            public int FlightMs;
            public int ReturnMs;
            public int Seed;
            public uint TargetId;
            public Point TargetCell;
            public PointF LaunchWorld;
            public PointF EndWorld;
            public float Amp1, Amp2, Wobble, Waves;
            public bool SCurve;
            public float PerpX, PerpY;
            public bool ReturnLocked;
            public PointF ReturnStart;
            public float ReturnPerpX, ReturnPerpY, ReturnAmp1, ReturnAmp2;
        }

        sealed class Rig
        {
            public MapObject Owner;
            public Sword[] Swords = Array.Empty<Sword>();
            public FlySwordPass Back, Front;
            public bool Dead;

            public void Kill()
            {
                Dead = true;
            }
        }

        sealed class FlySwordPass : Effect
        {
            readonly Rig _rig;
            readonly bool _behind;

            public Rig Rig => _rig;

            public FlySwordPass(Rig rig, bool behind)
                : base(Libraries.Magic, 0, 1, 600000, rig.Owner)
            {
                _rig = rig;
                _behind = behind;
                DrawBehind = behind;
                Repeat = true;
            }

            public override void Process()
            {
                if (_rig.Owner == null || _rig.Dead)
                {
                    Remove();
                    return;
                }

                if (_behind)
                {
                    StepRig(_rig);
                    if (GameScene.Scene?.MapControl != null)
                        GameScene.Scene.MapControl.TextureValid = false;
                }

                if (_rig.Dead)
                    Remove();
            }

            public override void Draw()
            {
                if (_rig.Dead || CMain.Time < Start) return;
                DrawRig(_rig, _behind);
            }
        }

        public static void ApplyState(S.FlySwordState packet)
        {
            if (packet == null) return;
            MapObject ob = FindObject(packet.ObjectID);
            if (ob == null)
            {
                Waiting.Add(new Pending { Until = CMain.Time + 4000, State = packet });
                return;
            }

            ApplyState(ob, packet);
        }

        public static void ApplySortie(S.FlySwordSortie packet)
        {
            if (packet == null) return;
            MapObject ob = FindObject(packet.ObjectID);
            if (ob == null)
            {
                Waiting.Add(new Pending { Until = CMain.Time + 4000, Sortie = packet });
                return;
            }

            Rig rig = FindRig(ob) ?? Attach(ob, Math.Max(5, packet.SwordIndex + 1));
            if (packet.SwordIndex < rig.Swords.Length)
                BeginFlight(rig, rig.Swords[packet.SwordIndex], packet.Colour, packet.TargetID, packet.TargetX, packet.TargetY,
                    packet.FlightMs, packet.ReturnMs, packet.Seed, packet.ElapsedMs);
        }

        public static void FlushPending()
        {
            if (Waiting.Count == 0) return;
            for (int i = Waiting.Count - 1; i >= 0; i--)
            {
                Pending item = Waiting[i];
                if (CMain.Time > item.Until)
                {
                    Waiting.RemoveAt(i);
                    continue;
                }

                uint id = item.State != null ? item.State.ObjectID : item.Sortie.ObjectID;
                if (FindObject(id) == null) continue;
                Waiting.RemoveAt(i);
                if (item.State != null) ApplyState(item.State);
                else ApplySortie(item.Sortie);
            }
        }

        static void ApplyState(MapObject ob, S.FlySwordState packet)
        {
            if (!packet.Active || packet.Count == 0)
            {
                FindRig(ob)?.Kill();
                return;
            }

            Rig rig = FindRig(ob) ?? Attach(ob, packet.Count);
            if (rig.Swords.Length != packet.Count)
                rig.Swords = NewSwords(packet.Count);

            for (int i = 0; i < rig.Swords.Length; i++)
                rig.Swords[i].Flying = false;

            int n = packet.SwordIndex?.Length ?? 0;
            for (int i = 0; i < n; i++)
            {
                int index = packet.SwordIndex[i];
                if (index < 0 || index >= rig.Swords.Length) continue;
                BeginFlight(rig, rig.Swords[index], packet.Colour[i], packet.TargetID[i], packet.TargetX[i], packet.TargetY[i],
                    packet.FlightMs[i], packet.ReturnMs[i], packet.Seed[i], packet.ElapsedMs[i]);
            }
        }

        static Rig Attach(MapObject ob, int count)
        {
            Rig rig = new Rig
            {
                Owner = ob,
                Swords = NewSwords(count)
            };
            rig.Back = new FlySwordPass(rig, true);
            rig.Front = new FlySwordPass(rig, false);
            ob.Effects.Add(rig.Back);
            ob.Effects.Add(rig.Front);
            return rig;
        }

        static Sword[] NewSwords(int count)
        {
            if (count < 1) count = 1;
            if (count > 8) count = 8;
            Sword[] swords = new Sword[count];
            for (int i = 0; i < count; i++)
                swords[i] = new Sword { Colour = (byte)(i % Colours) };
            return swords;
        }

        static Rig FindRig(MapObject ob)
        {
            for (int i = 0; i < ob.Effects.Count; i++)
                if (ob.Effects[i] is FlySwordPass pass)
                    return pass.Rig;
            return null;
        }

        static MapObject FindObject(uint id)
        {
            if (MapObject.User != null && MapObject.User.ObjectID == id)
                return MapObject.User;
            if (MapControl.Objects != null && MapControl.Objects.TryGetValue(id, out MapObject ob))
                return ob;
            return null;
        }

        static void BeginFlight(Rig rig, Sword sword, byte colour, uint targetId, int cellX, int cellY, int flightMs, int returnMs, int seed, int elapsed)
        {
            sword.Colour = colour;
            sword.Flying = true;
            sword.Start = CMain.Time - Math.Max(0, elapsed);
            sword.FlightMs = Math.Max(120, flightMs);
            sword.ReturnMs = Math.Max(120, returnMs);
            sword.Seed = seed;
            sword.TargetId = targetId;
            sword.TargetCell = new Point(cellX, cellY);
            sword.ReturnLocked = false;

            PointF chest = Chest(rig.Owner);
            float ang = OrbitAngle(rig, Array.IndexOf(rig.Swords, sword));
            PointF launch = new PointF(chest.X + MathF.Cos(ang) * OrbitRadiusX, chest.Y + MathF.Sin(ang) * OrbitRadiusY);
            sword.LaunchWorld = ToWorld(launch);

            MapObject target = FindObject(targetId);
            sword.EndWorld = target != null ? ToWorld(Chest(target)) : CellToWorld(cellX, cellY);
            LockCurve(sword, seed);
        }

        static void LockCurve(Sword sword, int seed)
        {
            Rng rng = new Rng((uint)seed);
            float dx = sword.EndWorld.X - sword.LaunchWorld.X;
            float dy = sword.EndWorld.Y - sword.LaunchWorld.Y;
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len < 1f) len = 1f;
            sword.PerpX = -dy / len;
            sword.PerpY = dx / len;
            float dist = len;
            float amp = dist * (0.16f + 0.22f * rng.Next());
            if (amp < 18f) amp = 18f;
            if (amp > 78f) amp = 78f;
            sword.SCurve = (seed & 1) == 0;
            sword.Amp1 = amp * (0.55f + 0.5f * rng.Next()) * (rng.Next() < 0.5f ? -1f : 1f);
            sword.Amp2 = amp * (0.35f + 0.45f * rng.Next()) * (sword.SCurve ? -MathF.Sign(sword.Amp1 == 0 ? 1 : sword.Amp1) : MathF.Sign(sword.Amp1 == 0 ? 1 : sword.Amp1));
            if (sword.Amp2 == 0) sword.Amp2 = sword.SCurve ? -amp * 0.4f : amp * 0.4f;
            sword.Wobble = 6f + rng.Next() * 10f;
            sword.Waves = rng.Next() < 0.5f ? 1f : 2f;
        }

        static void DrawRig(Rig rig, bool behind)
        {
            if (MapObject.User == null) return;
            int count = rig.Swords.Length;
            for (int i = 0; i < count; i++)
            {
                if (!Sample(rig, i, 0, out PointF pos, out float vx, out float vy))
                    continue;
                bool isBehind = pos.Y < Chest(rig.Owner).Y - 1f;
                if (isBehind != behind) continue;

                int dir = DirectionOf(vx, vy);
                byte colour = rig.Swords[i].Colour;
                if (colour >= Colours) colour = (byte)(colour % Colours);

                for (int t = 3; t >= 1; t--)
                {
                    if (!Sample(rig, i, TrailMs * t, out PointF tp, out float tvx, out float tvy))
                        continue;
                    float rate = 0.2f * (1f - t / 4f);
                    FlySwordSprites.Draw(colour, DirectionOf(tvx, tvy), tp, rate, true);
                }

                FlySwordSprites.Draw(colour, dir, pos, 1f, false);

                Sword sword = rig.Swords[i];
                if (sword.Flying)
                {
                    int elapsed = (int)(CMain.Time - sword.Start);
                    if (elapsed >= sword.FlightMs && elapsed < sword.FlightMs + 130)
                        FlySwordSprites.Draw(colour, dir, pos, 0.65f, true);
                }
            }
        }

        static void StepRig(Rig rig)
        {
            for (int i = 0; i < rig.Swords.Length; i++)
            {
                Sword sword = rig.Swords[i];
                if (!sword.Flying) continue;

                int elapsed = (int)(CMain.Time - sword.Start);
                if (elapsed < sword.FlightMs)
                {
                    MapObject target = FindObject(sword.TargetId);
                    if (target != null && !target.Dead)
                    {
                        PointF live = ToWorld(Chest(target));
                        sword.EndWorld = new PointF(sword.EndWorld.X * 0.8f + live.X * 0.2f, sword.EndWorld.Y * 0.8f + live.Y * 0.2f);
                    }
                }
                else if (!sword.ReturnLocked)
                    LockReturn(sword, rig, i);

                if (elapsed >= sword.FlightMs + sword.ReturnMs)
                {
                    sword.Flying = false;
                    sword.ReturnLocked = false;
                }
            }
        }

        static void LockReturn(Sword sword, Rig rig, int index)
        {
            sword.ReturnLocked = true;
            sword.ReturnStart = ToWorld(OutPoint(sword, 1f));
            PointF end = ToWorld(OrbitScreen(rig, index, CMain.Time));
            float dx = end.X - sword.ReturnStart.X;
            float dy = end.Y - sword.ReturnStart.Y;
            float len = MathF.Sqrt(dx * dx + dy * dy);
            if (len < 1f) len = 1f;
            sword.ReturnPerpX = -dy / len;
            sword.ReturnPerpY = dx / len;
            Rng rng = new Rng((uint)(sword.Seed ^ unchecked((int)0x9E3779B9)));
            float amp = MathF.Min(70f, MathF.Max(16f, len * 0.22f));
            sword.ReturnAmp1 = amp * (0.4f + rng.Next()) * (rng.Next() < 0.5f ? -1f : 1f);
            sword.ReturnAmp2 = -sword.ReturnAmp1 * (0.35f + rng.Next() * 0.4f);
        }

        static bool Sample(Rig rig, int index, int agoMs, out PointF pos, out float vx, out float vy)
        {
            pos = default;
            vx = 0;
            vy = 0;
            if (index < 0 || index >= rig.Swords.Length || MapObject.User == null) return false;

            Sword sword = rig.Swords[index];
            long when = CMain.Time - agoMs;

            if (!sword.Flying || when <= sword.Start)
            {
                float ang = OrbitAngle(rig, index, when);
                PointF chest = Chest(rig.Owner);
                pos = new PointF(chest.X + MathF.Cos(ang) * OrbitRadiusX, chest.Y + MathF.Sin(ang) * OrbitRadiusY);
                float ang2 = ang + 0.08f;
                PointF ahead = new PointF(chest.X + MathF.Cos(ang2) * OrbitRadiusX, chest.Y + MathF.Sin(ang2) * OrbitRadiusY);
                vx = ahead.X - pos.X;
                vy = ahead.Y - pos.Y;
                return true;
            }

            int elapsed = (int)(when - sword.Start);
            if (elapsed < sword.FlightMs)
            {
                float t = elapsed / (float)sword.FlightMs;
                pos = OutPoint(sword, t);
                PointF next = OutPoint(sword, MathF.Min(1f, t + 0.04f));
                vx = next.X - pos.X;
                vy = next.Y - pos.Y;
                return true;
            }

            int back = elapsed - sword.FlightMs;
            if (!sword.ReturnLocked)
                LockReturn(sword, rig, index);

            float u = MathF.Min(1f, back / (float)sword.ReturnMs);
            PointF retEnd = ToWorld(OrbitScreen(rig, index, when));
            pos = BackPoint(sword, u, retEnd);
            PointF retNext = BackPoint(sword, MathF.Min(1f, u + 0.04f), retEnd);
            vx = retNext.X - pos.X;
            vy = retNext.Y - pos.Y;
            return true;
        }

        static PointF OutPoint(Sword sword, float t)
        {
            float e = t * 0.72f + Smooth(t) * 0.28f;
            PointF a = sword.LaunchWorld;
            PointF d = sword.EndWorld;
            PointF b = new PointF(a.X + (d.X - a.X) * 0.33f + sword.PerpX * sword.Amp1, a.Y + (d.Y - a.Y) * 0.33f + sword.PerpY * sword.Amp1);
            PointF c = new PointF(a.X + (d.X - a.X) * 0.67f + sword.PerpX * sword.Amp2, a.Y + (d.Y - a.Y) * 0.67f + sword.PerpY * sword.Amp2);
            PointF p = Cubic(a, b, c, d, e);
            float wob = MathF.Sin(e * MathF.PI * sword.Waves) * MathF.Sin(e * MathF.PI) * sword.Wobble;
            p.X += sword.PerpX * wob;
            p.Y += sword.PerpY * wob;
            return ToScreen(p);
        }

        static PointF BackPoint(Sword sword, float t, PointF endWorld)
        {
            float e = t * 0.7f + Smooth(t) * 0.3f;
            PointF a = sword.ReturnStart;
            PointF d = endWorld;
            PointF b = new PointF(a.X + (d.X - a.X) * 0.34f + sword.ReturnPerpX * sword.ReturnAmp1, a.Y + (d.Y - a.Y) * 0.34f + sword.ReturnPerpY * sword.ReturnAmp1);
            PointF c = new PointF(a.X + (d.X - a.X) * 0.68f + sword.ReturnPerpX * sword.ReturnAmp2, a.Y + (d.Y - a.Y) * 0.68f + sword.ReturnPerpY * sword.ReturnAmp2);
            return ToScreen(Cubic(a, b, c, d, e));
        }

        static PointF Cubic(PointF a, PointF b, PointF c, PointF d, float t)
        {
            float u = 1f - t;
            float x = u * u * u * a.X + 3 * u * u * t * b.X + 3 * u * t * t * c.X + t * t * t * d.X;
            float y = u * u * u * a.Y + 3 * u * u * t * b.Y + 3 * u * t * t * c.Y + t * t * t * d.Y;
            return new PointF(x, y);
        }

        static float Smooth(float t) => t * t * (3f - 2f * t);

        static float OrbitAngle(Rig rig, int index, long when)
        {
            int count = Math.Max(1, rig.Swords.Length);
            return (when / 1000f) * OrbitSpeed + index * (MathF.PI * 2f / count) + (rig.Owner.ObjectID % 13) * 0.17f;
        }

        static float OrbitAngle(Rig rig, int index) => OrbitAngle(rig, index, CMain.Time);

        static PointF OrbitScreen(Rig rig, int index, long when)
        {
            float ang = OrbitAngle(rig, index, when);
            PointF chest = Chest(rig.Owner);
            return new PointF(chest.X + MathF.Cos(ang) * OrbitRadiusX, chest.Y + MathF.Sin(ang) * OrbitRadiusY);
        }

        static PointF Chest(MapObject ob)
        {
            return new PointF(
                ob.DrawLocation.X + MapControl.CellWidth / 2f,
                ob.DrawLocation.Y + MapControl.CellHeight / 2f - 18f);
        }

        static PointF ToWorld(PointF screen)
        {
            MapObject user = MapObject.User;
            return new PointF(
                screen.X - user.OffSetMove.X + user.Movement.X * MapControl.CellWidth,
                screen.Y - user.OffSetMove.Y + user.Movement.Y * MapControl.CellHeight);
        }

        static PointF ToScreen(PointF world)
        {
            MapObject user = MapObject.User;
            return new PointF(
                world.X + user.OffSetMove.X - user.Movement.X * MapControl.CellWidth,
                world.Y + user.OffSetMove.Y - user.Movement.Y * MapControl.CellHeight);
        }

        static PointF CellToWorld(int cellX, int cellY)
        {
            return new PointF(
                (cellX + MapControl.OffSetX) * MapControl.CellWidth + MapControl.CellWidth / 2f,
                (cellY + MapControl.OffSetY) * MapControl.CellHeight + MapControl.CellHeight / 2f - 18f);
        }

        static int DirectionOf(float vx, float vy)
        {
            if (vx * vx + vy * vy < 0.04f) return 0;
            float rot = MathF.Atan2(vy, vx) + MathF.PI / 2f;
            if (rot < 0) rot += MathF.PI * 2f;
            int dir = (int)MathF.Round(rot / (MathF.PI * 2f) * Directions) % Directions;
            if (dir < 0) dir += Directions;
            return dir;
        }

        struct Rng
        {
            uint _s;
            public Rng(uint seed) { _s = seed == 0 ? 1u : seed; }
            public float Next()
            {
                _s = _s * 1664525u + 1013904223u;
                return (_s >> 8) / 16777216f;
            }
        }
    }

    static class FlySwordSprites
    {
        const int Size = 128;
        static MLibrary _lib;
        static bool _libTried;
        static Texture[] _fallback;
        static bool _fallbackTried;

        public static void Draw(byte colour, int direction, PointF at, float opacity, bool additive)
        {
            if (opacity <= 0.02f || DXManager.Device == null) return;
            int index = colour * FlySwordVisual.Directions + direction;
            Point point = new Point((int)at.X, (int)at.Y);

            if (TryLib())
            {
                if (additive)
                    _lib.DrawBlend(index, point, Color.White, true, opacity);
                else
                    _lib.Draw(index, point, Color.White, true, opacity);
                return;
            }

            Texture tex = Fallback(index);
            if (tex == null || tex.Disposed) return;

            bool old = DXManager.Blending;
            if (additive) DXManager.SetBlend(true, opacity);
            else if (old) DXManager.SetBlend(false);

            DXManager.Sprite.Draw(tex, new Rectangle(0, 0, Size, Size), new SlimDX.Vector3(0, 0, 0),
                new SlimDX.Vector3(point.X - Size / 2f, point.Y - Size / 2f, 0),
                additive ? new SlimDX.Color4(1f, 1f, 1f, 1f) : new SlimDX.Color4(opacity, 1f, 1f, 1f));

            if (DXManager.Blending != old)
                DXManager.SetBlend(old);
        }

        static bool TryLib()
        {
            if (_libTried) return _lib != null;
            _libTried = true;
            string path = Settings.DataPath + "FlyingSword";
            if (!File.Exists(Path.ChangeExtension(path, ".Lib"))) return false;
            _lib = new MLibrary(path);
            return true;
        }

        static Texture Fallback(int index)
        {
            int total = FlySwordVisual.Colours * FlySwordVisual.Directions;
            if (index < 0 || index >= total) return null;
            if (_fallback != null && _fallback[index] != null && !_fallback[index].Disposed)
                return _fallback[index];

            if (_fallbackTried && _fallback == null) return null;
            _fallbackTried = true;
            _fallback = new Texture[total];

            for (int c = 0; c < FlySwordVisual.Colours; c++)
            {
                Bitmap upright = LoadPng(c) ?? DrawProcedural(c);
                if (upright == null) continue;
                try
                {
                    for (int d = 0; d < FlySwordVisual.Directions; d++)
                    {
                        using Bitmap rotated = Rotate(upright, d * (360f / FlySwordVisual.Directions));
                        _fallback[c * FlySwordVisual.Directions + d] = TextureFrom(rotated);
                    }
                }
                finally
                {
                    upright.Dispose();
                }
            }

            return _fallback[index];
        }

        static Bitmap LoadPng(int colour)
        {
            string file = Path.Combine(Settings.DataPath, "FlyingSword", colour + ".png");
            if (!File.Exists(file)) return null;
            using Bitmap source = new Bitmap(file);
            return source.Clone(new Rectangle(0, 0, source.Width, source.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }

        static Bitmap Rotate(Bitmap src, float clockwise)
        {
            Bitmap dst = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.TranslateTransform(src.Width / 2f, src.Height / 2f);
                g.RotateTransform(clockwise);
                g.TranslateTransform(-src.Width / 2f, -src.Height / 2f);
                g.DrawImage(src, 0, 0);
            }
            return dst;
        }

        static Texture TextureFrom(Bitmap image)
        {
            Texture texture = new Texture(DXManager.Device, image.Width, image.Height, 1, Usage.None, Format.A8R8G8B8, Pool.Managed);
            DataRectangle stream = texture.LockRectangle(0, LockFlags.Discard);
            var data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[image.Width * 4];
                for (int y = 0; y < image.Height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    System.Runtime.InteropServices.Marshal.Copy(row, 0, stream.Data.DataPointer + y * stream.Pitch, row.Length);
                }
            }
            finally
            {
                image.UnlockBits(data);
                texture.UnlockRectangle(0);
            }
            return texture;
        }

        static Bitmap DrawProcedural(int colour)
        {
            Color[] cols =
            {
                Color.FromArgb(150, 236, 255),
                Color.FromArgb(55, 220, 80),
                Color.FromArgb(255, 214, 40),
                Color.FromArgb(255, 132, 24),
                Color.FromArgb(255, 54, 32)
            };
            Color c = cols[colour % cols.Length];
            Bitmap image = new Bitmap(Size, Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(image))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(Size / 2f, Size / 2f);
                using var glow = new SolidBrush(Color.FromArgb(90, c));
                g.FillEllipse(glow, -5, -28, 10, 58);
                using var blade = new SolidBrush(c);
                g.FillPolygon(blade, new[]
                {
                    new PointF(0, -26),
                    new PointF(2.2f, 12),
                    new PointF(-2.2f, 12)
                });
                using var ridge = new Pen(Color.White, 1.2f);
                g.DrawLine(ridge, 0, -22, 0, 8);
                using var guard = new Pen(Color.FromArgb(230, 225, 210), 2.2f);
                g.DrawLine(guard, -6, 13, 6, 13);
            }
            return image;
        }

        public static void Dispose()
        {
            if (_fallback == null) return;
            for (int i = 0; i < _fallback.Length; i++)
            {
                if (_fallback[i] != null && !_fallback[i].Disposed)
                    _fallback[i].Dispose();
                _fallback[i] = null;
            }
            _fallback = null;
            _fallbackTried = false;
        }
    }
}
