using System.Drawing;

namespace ServerPackets
{
    public enum ScriptVisualKind : byte
    {
        ActorEffect,
        ScreenEffect,
        MapEffect,
        Shake,
        BodyColour,
        MonsterDisplay,
        Damage,
        ClearActorEffects,
        ClearScreenEffects,
        ClearMapEffects
    }

    public sealed class ScriptVisual : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptVisual;

        public ScriptVisualKind Kind;
        public uint ObjectId;
        public Point Location;
        public int Library, FirstFrame, Frames, Repeat, Interval, Style, Colour, Value, EffectId;

        protected override void ReadPacket(BinaryReader reader)
        {
            Kind = (ScriptVisualKind)reader.ReadByte();
            ObjectId = reader.ReadUInt32();
            Location = new Point(reader.ReadInt32(), reader.ReadInt32());
            Library = reader.ReadInt32();
            FirstFrame = reader.ReadInt32();
            Frames = reader.ReadInt32();
            Repeat = reader.ReadInt32();
            Interval = reader.ReadInt32();
            Style = reader.ReadInt32();
            Colour = reader.ReadInt32();
            Value = reader.ReadInt32();
            EffectId = reader.ReadInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Kind);
            writer.Write(ObjectId);
            writer.Write(Location.X);
            writer.Write(Location.Y);
            writer.Write(Library);
            writer.Write(FirstFrame);
            writer.Write(Frames);
            writer.Write(Repeat);
            writer.Write(Interval);
            writer.Write(Style);
            writer.Write(Colour);
            writer.Write(Value);
            writer.Write(EffectId);
        }
    }
}
