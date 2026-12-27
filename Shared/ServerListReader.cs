using S = ServerPackets;

namespace ServerPackets
{
    /// <summary>仅用于已协商的下行列表，内容保留原来的槽位和邮件附件索引。</summary>
    public sealed class ListPart : Packet
    {
        public override short Index => (short)ServerPacketIds.ListPart;
        public override bool Observable => false;
        public const int BlockSize = 60 * 1024;
        public const int MaximumBytes = 16 * 1024 * 1024;
        public short Kind;
        public int Total, Offset;
        public byte[] Block;

        internal static bool Allowed(short kind) => (ServerPacketIds)kind is
            ServerPacketIds.ReceiveMail or ServerPacketIds.UserStorage or ServerPacketIds.GuildStorageList;

        internal void Validate(int size)
        {
            if (!Allowed(Kind) || Total <= ushort.MaxValue - 4 || Total > MaximumBytes ||
                Offset < 0 || Offset >= Total || Offset % BlockSize != 0 || size != Math.Min(BlockSize, Total - Offset))
                throw new InvalidDataException("列表分段类型、位置或长度不符。");
        }

        protected override void ReadPacket(BinaryReader reader)
        {
            Kind = reader.ReadInt16();
            Total = reader.ReadInt32();
            Offset = reader.ReadInt32();
            int size = checked((int)(reader.BaseStream.Length - reader.BaseStream.Position));
            Validate(size);
            Block = reader.ReadBytes(size);
            if (Block.Length != size) throw new InvalidDataException("列表分段未读完。");
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            Validate(Block?.Length ?? 0);
            WritePart(writer, Kind, Total, Offset, Block);
        }

        private static void WritePart(BinaryWriter writer, short kind, int total, int offset, ReadOnlySpan<byte> bytes)
        {
            writer.Write(kind);
            writer.Write(total);
            writer.Write(offset);
            writer.Write(bytes);
        }

        internal static byte[] Pack(short kind, byte[] payload)
        {
            if (!Allowed(kind) || payload.Length > MaximumBytes)
                throw new InvalidDataException("列表超过分批传输上限。");
            const int header = 4 + sizeof(short) + 2 * sizeof(int);
            int count = (payload.Length + BlockSize - 1) / BlockSize;
            using var stream = new MemoryStream(payload.Length + header * count);
            using var writer = new BinaryWriter(stream);
            for (int offset = 0; offset < payload.Length; offset += BlockSize)
            {
                int size = Math.Min(BlockSize, payload.Length - offset);
                writer.Write(checked((ushort)(header + size)));
                writer.Write((short)ServerPacketIds.ListPart);
                WritePart(writer, kind, payload.Length, offset, payload.AsSpan(offset, size));
            }
            return stream.ToArray();
        }
    }
}

/// <summary>每个连接独立持有。只向原处理器交付完整清单，断线或中断即清空。</summary>
public sealed class ServerListReader
{
    public bool InProgress => buffer != null;
    private byte[] buffer;
    private short kind;
    private int received;

    public void Reset()
    {
        buffer = null;
        received = 0;
        kind = 0;
    }

    public Packet Accept(Packet packet)
    {
        if (packet is not S.ListPart && buffer == null) return packet;
        try
        {
            if (packet is not S.ListPart current) throw new InvalidDataException("上个列表尚未接收完成。");
            current.Validate(current.Block?.Length ?? 0);
            if (buffer == null)
            {
                if (current.Offset != 0) throw new InvalidDataException("缺少列表首段。");
                buffer = new byte[current.Total];
                kind = current.Kind;
            }
            if (kind != current.Kind || buffer.Length != current.Total || current.Offset != received)
                throw new InvalidDataException("列表分段顺序不符。");
            Buffer.BlockCopy(current.Block, 0, buffer, received, current.Block.Length);
            received += current.Block.Length;
            if (received < buffer.Length) return null;
            var complete = Packet.ReadList(kind, buffer);
            Reset();
            return complete;
        }
        catch
        {
            Reset();
            throw;
        }
    }
}
