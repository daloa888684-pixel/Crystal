using System.Drawing;

public enum ConvenienceAction : byte
{
    Ready,
    Route,
    Fashion,
    ProgressStart,
    ProgressStop,
    ParalysisControls,
}

[Flags]
public enum ParalysisActions : byte
{
    None = 0,
    Walk = 1,
    Run = 2,
    Attack = 4,
    Cast = 8,
    All = Walk | Run | Attack | Cast,
}

namespace ServerPackets
{
    public sealed class ClientConvenience : Packet
    {
        public override short Index => (short)ServerPacketIds.ClientConvenience;
        public override bool Observable => false;

        public ConvenienceAction Action;
        public Point Destination;
        public int Value;
        public string Text = string.Empty;

        protected override void ReadPacket(BinaryReader reader)
        {
            Action = (ConvenienceAction)reader.ReadByte();
            Destination = new Point(reader.ReadInt32(), reader.ReadInt32());
            Value = reader.ReadInt32();
            Text = reader.ReadString();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Action);
            writer.Write(Destination.X);
            writer.Write(Destination.Y);
            writer.Write(Value);
            writer.Write(Text);
        }
    }
}

namespace ClientPackets
{
    public sealed class SetFashionVisibility : Packet
    {
        public override short Index => (short)ClientPacketIds.SetFashionVisibility;
        public bool Show;
        protected override void WritePacket(BinaryWriter writer) => writer.Write(Show);
        protected override void ReadPacket(BinaryReader reader) => Show = reader.ReadBoolean();
    }
}
