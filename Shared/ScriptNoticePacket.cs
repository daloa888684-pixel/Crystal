namespace ServerPackets
{
    public enum ScriptNoticeKind : byte
    {
        Center, Horizontal, Vertical, TopChat, Floating, MultiLine, Delay, Clear
    }

    public sealed class ScriptNotice : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptNotice;
        public ScriptNoticeKind Kind;
        public string Text = string.Empty;
        public int ForeArgb, BackArgb, ScreenX, ScreenY, Id;
        public byte Placement, Repetitions;
        public bool Countdown, AtCursor;
        public bool LeftToRight;
        public int Seconds;

        protected override void ReadPacket(BinaryReader reader)
        {
            Kind = (ScriptNoticeKind)reader.ReadByte();
            Text = reader.ReadString();
            ForeArgb = reader.ReadInt32();
            BackArgb = reader.ReadInt32();
            ScreenX = reader.ReadInt32();
            ScreenY = reader.ReadInt32();
            Id = reader.ReadInt32();
            Placement = reader.ReadByte();
            Repetitions = reader.ReadByte();
            Countdown = reader.ReadBoolean();
            AtCursor = reader.ReadBoolean();
            Seconds = reader.ReadInt32();
            LeftToRight = reader.BaseStream.Position < reader.BaseStream.Length && reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write((byte)Kind);
            writer.Write(Text);
            writer.Write(ForeArgb);
            writer.Write(BackArgb);
            writer.Write(ScreenX);
            writer.Write(ScreenY);
            writer.Write(Id);
            writer.Write(Placement);
            writer.Write(Repetitions);
            writer.Write(Countdown);
            writer.Write(AtCursor);
            writer.Write(Seconds);
            if (LeftToRight) writer.Write(LeftToRight);
        }
    }
}
