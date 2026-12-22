namespace ServerPackets;

public sealed class ScriptMapWeather : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptMapWeather;

    public int MapIndex;
    public WeatherSetting Weather;

    protected override void ReadPacket(BinaryReader reader)
    {
        MapIndex = reader.ReadInt32();
        Weather = (WeatherSetting)reader.ReadUInt16();
    }

    protected override void WritePacket(BinaryWriter writer)
    {
        writer.Write(MapIndex);
        writer.Write((ushort)Weather);
    }
}