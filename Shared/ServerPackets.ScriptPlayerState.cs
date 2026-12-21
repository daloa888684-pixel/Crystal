namespace ServerPackets;

public sealed class ScriptWalkThrough : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptWalkThrough;
    public override bool Observable => false;

    public ScriptWalkThroughFlags Flags;

    protected override void ReadPacket(BinaryReader reader) => Flags = (ScriptWalkThroughFlags)reader.ReadByte();

    protected override void WritePacket(BinaryWriter writer) => writer.Write((byte)Flags);
}

public sealed class ScriptBodyColour : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptBodyColour;

    public uint ObjectID;
    public int ColourArgb;

    protected override void ReadPacket(BinaryReader reader)
    {
        ObjectID = reader.ReadUInt32();
        ColourArgb = reader.ReadInt32();
    }

    protected override void WritePacket(BinaryWriter writer)
    {
        writer.Write(ObjectID);
        writer.Write(ColourArgb);
    }
}
