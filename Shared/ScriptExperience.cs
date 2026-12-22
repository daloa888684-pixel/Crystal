namespace ServerPackets;

public sealed class ScriptExperience : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptExperience;

    public long Experience;

    protected override void ReadPacket(BinaryReader reader) => Experience = reader.ReadInt64();

    protected override void WritePacket(BinaryWriter writer) => writer.Write(Experience);
}