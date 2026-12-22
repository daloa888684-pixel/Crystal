using Client.MirGraphics;
using Client.MirObjects;
using S = ServerPackets;

namespace Client.MirScenes
{
    public sealed partial class GameScene
    {
        private const int MaxScriptEffects = 64;
        private static MLibrary _scriptDamageLibrary;
        private List<ScreenScriptEffect> _scriptScreenEffects;
        private long _scriptShakeUntil;
        private int _scriptShakeIntensity;

        internal Point ScriptShakeOffset
        {
            get
            {
                if (_scriptShakeUntil <= CMain.Time) return Point.Empty;
                int size = _scriptShakeIntensity * 4;
                return ((int)((_scriptShakeUntil - CMain.Time) / 30) % 4) switch
                {
                    0 => new Point(size, -size / 2),
                    1 => new Point(-size, size),
                    2 => new Point(size / 2, size),
                    _ => new Point(-size / 2, -size)
                };
            }
        }

        private void ReceiveScriptVisual(S.ScriptVisual packet)
        {
            if (MapControl == null) return;
            MapObject actor = User?.ObjectID == packet.ObjectId ? User : MapControl.Objects.GetValueOrDefault(packet.ObjectId);
            switch (packet.Kind)
            {
                case S.ScriptVisualKind.ActorEffect:
                case S.ScriptVisualKind.MapEffect:
                case S.ScriptVisualKind.ScreenEffect:
                    AddScriptEffect(packet, actor);
                    break;
                case S.ScriptVisualKind.Shake:
                    if (!Settings.Effect) return;
                    _scriptShakeUntil = CMain.Time + Math.Clamp(packet.Repeat, 1, 20) * 300L;
                    _scriptShakeIntensity = Math.Clamp(packet.Value, 1, 3);
                    break;
                case S.ScriptVisualKind.BodyColour:
                    if (actor == null) return;
                    actor.ScriptBodyColour = packet.Colour != 0 ? Color.FromArgb(packet.Colour) : Color.Empty;
                    MapControl.TextureValid = false;
                    break;
                case S.ScriptVisualKind.MonsterDisplay:
                    if (actor?.Race != ObjectType.Monster) return;
                    if (packet.Colour != 0) actor.NameColour = Color.FromArgb(packet.Colour);
                    actor.ScriptLargeHealthBar = packet.Style == 1;
                    actor.PercentHealth = (byte)Math.Clamp(packet.Value, 0, 100);
                    MapControl.TextureValid = false;
                    break;
                case S.ScriptVisualKind.Damage:
                    if (actor == null || packet.Value <= 0 || !Settings.DisplayDamage) return;
                    actor.Damages.Add(new Damage(packet.Value.ToString(), 1100, Color.Red)
                    {
                        SpriteLibrary = ScriptEffectLibrary(packet.Library),
                        SpriteStart = packet.FirstFrame
                    });
                    break;
                case S.ScriptVisualKind.ClearActorEffects:
                    actor?.Effects.RemoveAll(effect => effect is WorldScriptEffect);
                    MapControl.TextureValid = false;
                    break;
                case S.ScriptVisualKind.ClearScreenEffects:
                    _scriptScreenEffects?.Clear();
                    break;
                case S.ScriptVisualKind.ClearMapEffects:
                    for (int i = MapControl.Effects.Count - 1; i >= 0; i--)
                    {
                        if (MapControl.Effects[i] is not WorldScriptEffect effect || effect.EffectId != packet.EffectId) continue;
                        effect.Remove();
                        if (packet.Value == 0) break;
                    }
                    MapControl.TextureValid = false;
                    break;
            }
        }

        private static MLibrary ScriptEffectLibrary(int id) => id switch
        {
            0 => Libraries.Magic,
            1 => Libraries.Magic2,
            2 => Libraries.Magic3,
            3 => Libraries.Effect,
            4 => _scriptDamageLibrary ??= new MLibrary(Path.Combine(Settings.DataPath, "HumanHP")),
            _ => null
        };

        private void AddScriptEffect(S.ScriptVisual packet, MapObject actor)
        {
            if (!Settings.Effect || packet.FirstFrame is < 0 or > 999_999 ||
                packet.Frames is < 1 or > 256 || packet.Interval is < 16 or > 5000) return;
            MLibrary library = ScriptEffectLibrary(packet.Library);
            if (library == null) return;

            int duration = packet.Frames * packet.Interval;
            int repeats = Math.Clamp(packet.Repeat, 1, 20);
            if (packet.Kind == S.ScriptVisualKind.ScreenEffect)
            {
                _scriptScreenEffects ??= new List<ScreenScriptEffect>();
                if (_scriptScreenEffects.Count >= MaxScriptEffects) _scriptScreenEffects.RemoveAt(0);
                _scriptScreenEffects.Add(new ScreenScriptEffect(library, packet,
                    CMain.Time, CMain.Time + duration * (long)repeats));
                return;
            }

            bool attached = packet.Kind == S.ScriptVisualKind.ActorEffect;
            if (attached && actor == null) return;
            List<Effect> effects = attached ? actor.Effects : MapControl.Effects;
            if (effects.Count(effect => effect is WorldScriptEffect) >= MaxScriptEffects)
                effects.Find(effect => effect is WorldScriptEffect)?.Remove();

            Effect animation = attached
                ? new WorldScriptEffect(library, packet, duration, actor)
                : new WorldScriptEffect(library, packet, duration);
            animation.Blend = (packet.Style & 1) != 0;
            animation.Repeat = repeats > 1 || packet.Repeat == -1;
            animation.RepeatUntil = packet.Repeat == -1 ? 0 : CMain.Time + duration * (long)repeats;
            animation.Light = attached ? 0 : Math.Clamp(packet.Colour, 0, 10);
            effects.Add(animation);
            MapControl.TextureValid = false;
        }

        private void DrawScriptScreenEffects()
        {
            if (_scriptScreenEffects == null) return;
            for (int i = _scriptScreenEffects.Count - 1; i >= 0; i--)
            {
                ScreenScriptEffect effect = _scriptScreenEffects[i];
                if (effect.End <= CMain.Time)
                    _scriptScreenEffects.RemoveAt(i);
                else if (Settings.Effect)
                    effect.Draw();
            }
            if (_scriptScreenEffects.Count == 0) _scriptScreenEffects = null;
        }

        private sealed record ScreenScriptEffect(MLibrary Library, S.ScriptVisual Packet, long Start, long End)
        {
            public void Draw()
            {
                int frame = Packet.FirstFrame + (int)(((CMain.Time - Start) / Packet.Interval) % Packet.Frames);
                if ((Packet.Style & 1) != 0)
                    Library.DrawBlend(frame, Packet.Location, Color.White);
                else
                    Library.Draw(frame, Packet.Location, Color.White);
            }
        }

        private sealed class WorldScriptEffect : Effect
        {
            public int EffectId { get; }

            public WorldScriptEffect(MLibrary library, S.ScriptVisual packet, int duration, MapObject actor)
                : base(library, packet.FirstFrame, packet.Frames, duration, actor, drawBehind: (packet.Style & 2) != 0)
            {
                DrawOffset = packet.Location;
                EffectId = packet.EffectId;
            }

            public WorldScriptEffect(MLibrary library, S.ScriptVisual packet, int duration)
                : base(library, packet.FirstFrame, packet.Frames, duration, packet.Location)
            {
                EffectId = packet.EffectId;
            }

            public override void Draw()
            {
                if (Owner == null)
                {
                    base.Draw();
                    return;
                }

                Point position = Owner.DrawLocation + new Size(DrawOffset);
                if (Blend)
                    Library.DrawBlend(BaseIndex + CurrentFrame, position, Color.White, true);
                else
                    Library.Draw(BaseIndex + CurrentFrame, position, Color.White, true);
            }
        }
    }
}
