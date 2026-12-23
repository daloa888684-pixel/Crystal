namespace ServerPackets;

public sealed class ScriptUiPatch : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptUiPatch;
    public ushort Window, Control;
    public Guid Instance;
    public string Value = "";

    protected override void ReadPacket(BinaryReader reader)
    {
        Window = reader.ReadUInt16();
        Instance = new Guid(reader.ReadBytes(16));
        Control = reader.ReadUInt16();
        Value = ScriptUiFrame.ReadText(reader,ScriptUiFrame.MaxText);
    }

    protected override void WritePacket(BinaryWriter writer)
    {
        writer.Write(Window);
        writer.Write(Instance.ToByteArray());
        writer.Write(Control);
        writer.Write(Value);
    }
}
