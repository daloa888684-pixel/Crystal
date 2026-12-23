public static class ScriptUiHud
{
    public const ScriptUiKind Icon = (ScriptUiKind)8;
    public const int MaxWindowsPerKind = 4;
}

namespace ServerPackets
{
    public sealed class ScriptUiStyle : Packet
    {
        public override short Index => (short)ServerPacketIds.ScriptUiStyle;
        public ushort Window;
        public Guid Instance;
        public sbyte Layer;
        public bool Hud, Drag, Escape;

        protected override void ReadPacket(BinaryReader reader)
        {
            Window = reader.ReadUInt16();
            Instance = new Guid(reader.ReadBytes(16));
            Layer = reader.ReadSByte();
            Hud = reader.ReadBoolean();
            Drag = reader.ReadBoolean();
            Escape = reader.ReadBoolean();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(Window);
            writer.Write(Instance.ToByteArray());
            writer.Write(Layer);
            writer.Write(Hud);
            writer.Write(Drag);
            writer.Write(Escape);
        }
    }
}
