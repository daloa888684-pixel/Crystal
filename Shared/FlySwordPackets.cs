using System.IO;

namespace ServerPackets
{
    /// <summary>
    /// 飞剑开关和整组状态。附近玩家走进视野时也会收到，用来补上已经飞在半路的剑。
    /// </summary>
    public sealed class FlySwordState : Packet
    {
        public override short Index => (short)ServerPacketIds.FlySwordState;

        public uint ObjectID;
        public bool Active;
        public byte Count;
        public byte SortieCount;
        public byte[] SwordIndex = System.Array.Empty<byte>();
        public byte[] Colour = System.Array.Empty<byte>();
        public uint[] TargetID = System.Array.Empty<uint>();
        public int[] FlightMs = System.Array.Empty<int>();
        public int[] ReturnMs = System.Array.Empty<int>();
        public int[] Seed = System.Array.Empty<int>();
        public int[] ElapsedMs = System.Array.Empty<int>();
        public int[] TargetX = System.Array.Empty<int>();
        public int[] TargetY = System.Array.Empty<int>();

        protected override void ReadPacket(BinaryReader reader)
        {
            ObjectID = reader.ReadUInt32();
            Active = reader.ReadBoolean();
            Count = reader.ReadByte();
            SortieCount = reader.ReadByte();
            int n = SortieCount;
            SwordIndex = new byte[n];
            Colour = new byte[n];
            TargetID = new uint[n];
            FlightMs = new int[n];
            ReturnMs = new int[n];
            Seed = new int[n];
            ElapsedMs = new int[n];
            TargetX = new int[n];
            TargetY = new int[n];
            for (int i = 0; i < n; i++)
            {
                SwordIndex[i] = reader.ReadByte();
                Colour[i] = reader.ReadByte();
                TargetID[i] = reader.ReadUInt32();
                FlightMs[i] = reader.ReadInt32();
                ReturnMs[i] = reader.ReadInt32();
                Seed[i] = reader.ReadInt32();
                ElapsedMs[i] = reader.ReadInt32();
                TargetX[i] = reader.ReadInt32();
                TargetY[i] = reader.ReadInt32();
            }
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ObjectID);
            writer.Write(Active);
            writer.Write(Count);
            int n = SwordIndex == null ? 0 : SwordIndex.Length;
            if (n > byte.MaxValue) n = byte.MaxValue;
            writer.Write((byte)n);
            for (int i = 0; i < n; i++)
            {
                writer.Write(SwordIndex[i]);
                writer.Write(Colour[i]);
                writer.Write(TargetID[i]);
                writer.Write(FlightMs[i]);
                writer.Write(ReturnMs[i]);
                writer.Write(Seed[i]);
                writer.Write(ElapsedMs[i]);
                writer.Write(TargetX[i]);
                writer.Write(TargetY[i]);
            }
        }
    }

    /// <summary>一把剑离身去打目标。伤害由服务端到时结算，这个包只负责让大家看到同一条出击。</summary>
    public sealed class FlySwordSortie : Packet
    {
        public override short Index => (short)ServerPacketIds.FlySwordSortie;

        public uint ObjectID;
        public byte SwordIndex;
        public byte Colour;
        public uint TargetID;
        public int FlightMs;
        public int ReturnMs;
        public int Seed;
        public int ElapsedMs;
        public int TargetX;
        public int TargetY;

        protected override void ReadPacket(BinaryReader reader)
        {
            ObjectID = reader.ReadUInt32();
            SwordIndex = reader.ReadByte();
            Colour = reader.ReadByte();
            TargetID = reader.ReadUInt32();
            FlightMs = reader.ReadInt32();
            ReturnMs = reader.ReadInt32();
            Seed = reader.ReadInt32();
            ElapsedMs = reader.ReadInt32();
            TargetX = reader.ReadInt32();
            TargetY = reader.ReadInt32();
        }

        protected override void WritePacket(BinaryWriter writer)
        {
            writer.Write(ObjectID);
            writer.Write(SwordIndex);
            writer.Write(Colour);
            writer.Write(TargetID);
            writer.Write(FlightMs);
            writer.Write(ReturnMs);
            writer.Write(Seed);
            writer.Write(ElapsedMs);
            writer.Write(TargetX);
            writer.Write(TargetY);
        }
    }
}
