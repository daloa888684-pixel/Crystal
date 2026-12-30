namespace ServerPackets;

/// <summary>同一角色当前全部静态图标，空表清除。只发给声明支持的连接。</summary>
public sealed class ScriptHeadIcons : Packet
{
    public override short Index => (short)ServerPacketIds.ScriptHeadIcons;
    public uint ObjectId;
    public HeadIconCommand[] Icons = [];

    protected override void ReadPacket(BinaryReader reader)
    {
        ObjectId = reader.ReadUInt32();
        byte count = reader.ReadByte();
        if (count > HeadIconCommand.SlotCount) throw new InvalidDataException("头顶图标数量超过十个。");
        Icons = new HeadIconCommand[count];
        int previous = -1;
        for (int i = 0; i < count; i++)
        {
            byte slot = reader.ReadByte();
            string library = reader.ReadString();
            if (slot <= previous || slot >= HeadIconCommand.SlotCount || !HeadIconCommand.ValidLibrary(library))
                throw new InvalidDataException("头顶图标位置或库名不正确。");
            previous = slot;
            Icons[i] = new(slot, library, reader.ReadUInt16());
        }
    }

    protected override void WritePacket(BinaryWriter writer)
    {
        writer.Write(ObjectId);
        writer.Write((byte)Icons.Length);
        foreach (var icon in Icons)
        {
            writer.Write(icon.Slot);
            writer.Write(icon.Library);
            writer.Write(icon.Image);
        }
    }
}
