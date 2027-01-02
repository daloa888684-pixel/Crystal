namespace ServerPackets;

/// <summary>同一角色的当前头顶图标，空表清除。偏移和动画附在旧格式之后。</summary>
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

        long extraBytes = reader.BaseStream.Length - reader.BaseStream.Position;
        if (extraBytes == 0) return;
        if (extraBytes != 1 + 9 * count || reader.ReadByte() != 1)
            throw new InvalidDataException("头顶图标动画字段的长度或版本不正确。");
        for (int i = 0; i < count; i++)
        {
            var icon = Icons[i];
            short x = reader.ReadInt16(), y = reader.ReadInt16();
            ushort frames = reader.ReadUInt16(), interval = reader.ReadUInt16();
            bool placed = reader.ReadBoolean();
            if (!HeadIconCommand.ValidAnimation(icon.Image, frames, interval))
                throw new InvalidDataException("头顶图标帧数或帧间隔不正确。");
            Icons[i] = icon with { OffsetX = x, OffsetY = y, Frames = frames,
                FrameMilliseconds = interval, HasPlacement = placed };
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

        if (!Icons.Any(icon => icon.HasPlacement)) return;
        writer.Write((byte)1);
        foreach (var icon in Icons)
        {
            writer.Write(icon.OffsetX);
            writer.Write(icon.OffsetY);
            writer.Write(icon.Frames);
            writer.Write(icon.FrameMilliseconds);
            writer.Write(icon.HasPlacement);
        }
    }
}
