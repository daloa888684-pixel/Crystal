using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace Server.MirDatabase
{
    public class ConquestGuildInfo
    {
        public List<ConquestGuildArcherInfo> ArcherList = new List<ConquestGuildArcherInfo>();
        public List<ConquestGuildGateInfo> GateList = new List<ConquestGuildGateInfo>();
        public List<ConquestGuildWallInfo> WallList = new List<ConquestGuildWallInfo>();
        public List<ConquestGuildSiegeInfo> SiegeList = new List<ConquestGuildSiegeInfo>();
        public List<ConquestGuildFlagInfo> FlagList = new List<ConquestGuildFlagInfo>();

        public Dictionary<ConquestGuildFlagInfo, Dictionary<GuildObject, int>> ControlPoints = new Dictionary<ConquestGuildFlagInfo, Dictionary<GuildObject, int>>();

        public int Owner = 0;
        public uint GoldStorage;
        private int _incomeDay;
        private ulong _dailyIncome;
        private int _energyDay;
        private uint _energyUsed;
        private const uint FinanceMarker = 0x31464358;

        public ulong TodayIncome => _incomeDay == CastleFinance.Today ? _dailyIncome : 0;
        public uint TodayEnergy => CastleFinance.DailyEnergy -
            Math.Min(CastleFinance.DailyEnergy, _energyDay == CastleFinance.Today ? _energyUsed : 0);

        public int AttackerID;
        public byte NPCRate = 0;

        public ConquestInfo Info;

        public bool NeedSave = false;

        public ConquestGuildInfo() { }

        public ConquestGuildInfo(BinaryReader reader)
        {
            Owner = reader.ReadInt32();

            var archerCount = DurableStore.Count(reader);
            for (int i = 0; i < archerCount; i++)
            {
                ArcherList.Add(new ConquestGuildArcherInfo(reader));
            }

            var gateCount = DurableStore.Count(reader);
            for (int i = 0; i < gateCount; i++)
            {
                GateList.Add(new ConquestGuildGateInfo(reader));
            }

            var wallCount = DurableStore.Count(reader);
            for (int i = 0; i < wallCount; i++)
            {
                WallList.Add(new ConquestGuildWallInfo(reader));
            }

            var siegeCount = DurableStore.Count(reader);
            for (int i = 0; i < siegeCount; i++)
            {
                SiegeList.Add(new ConquestGuildSiegeInfo(reader));
            }

            GoldStorage = reader.ReadUInt32();
            NPCRate = reader.ReadByte();
            AttackerID = reader.ReadInt32();

            if (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                if (reader.BaseStream.Length - reader.BaseStream.Position != 24 || reader.ReadUInt32() != FinanceMarker)
                    throw new InvalidDataException("城堡财务记录的版本或长度错误");
                _incomeDay = reader.ReadInt32();
                _dailyIncome = reader.ReadUInt64();
                _energyDay = reader.ReadInt32();
                _energyUsed = reader.ReadUInt32();
            }
        }

        internal uint AcceptableTax(uint quotedTax)
        {
            uint maximum = CastleFinance.TreasuryLimit == 0 ? uint.MaxValue : CastleFinance.TreasuryLimit;
            uint space = maximum - Math.Min(GoldStorage, maximum);
            uint dailySpace = CastleFinance.DailyTaxLimit == 0 ? uint.MaxValue :
                CastleFinance.DailyTaxLimit - (uint)Math.Min(TodayIncome, CastleFinance.DailyTaxLimit);
            return Math.Min(quotedTax, Math.Min(space, dailySpace));
        }

        internal void CreditTax(uint tax)
        {
            if (tax == 0) return;

            _dailyIncome = Math.Min(TodayIncome, ulong.MaxValue - tax) + tax;
            _incomeDay = CastleFinance.Today;
            GoldStorage += tax;
            NeedSave = true;
        }

        internal bool CanUseRepairEnergy(int guild) => CastleFinance.DailyEnergy == 0 ||
            guild == Owner && TodayEnergy >= CastleFinance.EnergyPerRepair;

        public bool TryUseRepairEnergy(int guild)
        {
            if (CastleFinance.DailyEnergy == 0) return true;
            if (!CanUseRepairEnergy(guild)) return false;

            uint used = CastleFinance.DailyEnergy - TodayEnergy;
            _energyDay = CastleFinance.Today;
            _energyUsed = used + CastleFinance.EnergyPerRepair;
            NeedSave = true;
            return true;
        }

        public void Save(BinaryWriter writer)
        {
            writer.Write(Owner);
            writer.Write(ArcherList.Count);
            for (int i = 0; i < ArcherList.Count; i++)
            {
                ArcherList[i].Save(writer);
            }

            writer.Write(GateList.Count);
            for (int i = 0; i < GateList.Count; i++)
            {
                GateList[i].Save(writer);
            }

            writer.Write(WallList.Count);
            for (int i = 0; i < WallList.Count; i++)
            {
                WallList[i].Save(writer);
            }

            writer.Write(SiegeList.Count);
            for (int i = 0; i < SiegeList.Count; i++)
            {
                SiegeList[i].Save(writer);
            }

            writer.Write(GoldStorage);
            writer.Write(NPCRate);
            writer.Write(AttackerID);
            if (_incomeDay != 0 || _energyDay != 0)
            {
                writer.Write(FinanceMarker);
                writer.Write(_incomeDay);
                writer.Write(_dailyIncome);
                writer.Write(_energyDay);
                writer.Write(_energyUsed);
            }
        }
    }

    public class ConquestGuildSiegeInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public int Index;
        public int Health;

        public ConquestSiegeInfo Info;
        public ConquestObject Conquest;
        public Gate Gate;

        public ConquestGuildSiegeInfo() { }

        public ConquestGuildSiegeInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();

            if (Envir.LoadVersion <= 84)
            {
                Health = (int)reader.ReadUInt32();
            }
            else
            {
                Health = reader.ReadInt32();
            }
        }
        public void Save(BinaryWriter writer)
        {
            //if (Gate != null) Health = Gate.HP; - needs adding
            writer.Write(Index);
            writer.Write(Health);
        }


        public void Spawn()
        {
            if (Gate != null) Gate.Despawn();

            MonsterInfo monsterInfo = Envir.GetMonsterInfo(Info.MobIndex);

            if (monsterInfo == null) return;
            if (monsterInfo.AI != 72) return;

            if (monsterInfo.AI == 72)
            {
                Gate = (Gate)MonsterObject.GetMonster(monsterInfo);
            }
            else if (monsterInfo.AI == 73)
            {
                //Gate = (GateWest)MonsterObject.GetMonster(monsterInfo);
            }

            if (Gate == null) return;

            Gate.Conquest = Conquest;
            Gate.GateIndex = Index;

            Gate.Spawn(Conquest.ConquestMap, Info.Location);

            if (Health == 0)
            {
                Gate.Die();
            }
            else
            {
                Gate.SetHP(Health);
            }

            Gate.CheckDirection();
        }

        public int GetRepairCost()
        {
            int cost = 0;

            if (Gate == null) return 0;

            if (Gate.Stats[Stat.HP] == Gate.HP) return cost;

            if (Info.RepairCost != 0)
            {
                cost = Info.RepairCost / (Gate.Stats[Stat.HP] / (Gate.Stats[Stat.HP] - Gate.HP));
            }

            return cost;
        }

        public void Repair()
        {
            if (Gate == null)
            {
                Spawn();
                return;
            }

            if (Gate.Dead)
            {
                Spawn();
            }
            else
            {
                Gate.HP = Gate.Stats[Stat.HP];
            }

            Gate.CheckDirection();
        }
    }

    public class ConquestGuildFlagInfo
    {
        public int Index;

        public ConquestFlagInfo Info;

        public ConquestObject Conquest;
        public GuildObject Guild;

        public NPCObject Flag;

        public ConquestGuildFlagInfo() { }

        public void Spawn()
        {
            NPCInfo npcInfo = new NPCInfo
            {
                Name = Info.Name,
                FileName = Info.FileName,
                Location = Info.Location,
                Image = 1000
            };

            if (Conquest.Guild != null)
            {
                Guild = Conquest.Guild;
                npcInfo.Image = Guild.Info.FlagImage;
                npcInfo.Colour = Guild.Info.FlagColour;
            }

            Flag = new NPCObject(npcInfo)
            {
                CurrentMap = Conquest.ConquestMap
            };

            Flag.CurrentMap.AddObject(Flag);

            Flag.Spawned();
        }

        public void ChangeOwner(GuildObject guild)
        {
            Guild = guild;

            UpdateImage();
            UpdateColour();
        }

        public void UpdateImage()
        {
            if (Guild != null)
            {
                Flag.Info.Image = Guild.Info.FlagImage;

                Flag.Broadcast(Flag.GetUpdateInfo());
            }
        }

        public void UpdateColour()
        {
            if (Guild != null)
            {
                Flag.Info.Colour = Guild.Info.FlagColour;

                Flag.Broadcast(Flag.GetUpdateInfo());
            }
        }
    }

    public class ConquestGuildWallInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public int Index;
        public int Health;

        public ConquestWallInfo Info;

        public ConquestObject Conquest;

        public Wall Wall;


        public ConquestGuildWallInfo() { }
        public ConquestGuildWallInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();

            if (Envir.LoadVersion <= 84)
            {
                Health = (int)reader.ReadUInt32();
            }
            else
            {
                Health = reader.ReadInt32();
            }
        }

        public void Save(BinaryWriter writer)
        {
            if (Wall != null) Health = Wall.HP;
            writer.Write(Index);
            writer.Write(Wall.Health);
        }

        public void Spawn(bool repair)
        {
            if (Wall != null) Wall.Despawn();

            MonsterInfo monsterInfo = Envir.GetMonsterInfo(Info.MobIndex);

            if (monsterInfo == null) return;

            if (monsterInfo.AI != 82) return;

            Wall = (Wall)MonsterObject.GetMonster(monsterInfo);

            if (Wall == null) return;

            Wall.Conquest = Conquest;
            Wall.WallIndex = Index;

            Wall.Spawn(Conquest.ConquestMap, Info.Location);

            if (repair) Health = Wall.Stats[Stat.HP];

            if (Health == 0)
                Wall.Die();
            else
                Wall.SetHP(Health);

            Wall.CheckDirection();
        }

        public int GetRepairCost()
        {
            int cost = 0;

            if (Wall == null) return 0;

            if (Wall.Stats[Stat.HP] == Wall.HP) return cost;

            if (Info.RepairCost != 0)
            {
                cost = Info.RepairCost / (Wall.Stats[Stat.HP] / (Wall.Stats[Stat.HP] - Wall.HP));
            }

            return cost;
        }

        public void Repair()
        {
            if (Wall == null)
            {
                Spawn(true);
                return;
            }

            if (Wall.Dead)
                Spawn(true);
            else
                Wall.HP = Wall.Stats[Stat.HP];

            Wall.CheckDirection();
        }
    }

    public class ConquestGuildGateInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public int Index;
        public int Health;

        public ConquestGateInfo Info;
        public ConquestObject Conquest;
        public Gate Gate;


        public ConquestGuildGateInfo() { }

        public ConquestGuildGateInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();

            if (Envir.LoadVersion <= 84)
            {
                Health = (int)reader.ReadUInt32();
            }
            else
            {
                Health = reader.ReadInt32();
            }
        }

        public void Save(BinaryWriter writer)
        {
            if (Gate != null) Health = Gate.HP;
            writer.Write(Index);
            writer.Write(Health);
        }

        public void Spawn(bool repair)
        {
            if (Gate != null) Gate.Despawn();

            MonsterInfo monsterInfo = Envir.GetMonsterInfo(Info.MobIndex);

            if (monsterInfo == null) return;
            if (monsterInfo.AI != 81) return;

            Gate = (Gate)MonsterObject.GetMonster(monsterInfo);

            if (Gate == null) return;

            Gate.Conquest = Conquest;
            Gate.GateIndex = Index;

            Gate.Spawn(Conquest.ConquestMap, Info.Location);

            if (repair) Health = Gate.Stats[Stat.HP];

            if (Health == 0)
                Gate.Die();
            else
                Gate.SetHP(Health);

            Gate.CheckDirection();
        }

        public int GetRepairCost()
        {
            int cost = 0;

            if (Gate == null) return 0;

            if (Gate.Stats[Stat.HP] == Gate.HP) return cost;

            if (Info.RepairCost != 0)
            {
                cost = Info.RepairCost / (Gate.Stats[Stat.HP] / (Gate.Stats[Stat.HP] - Gate.HP));
            }

            return cost;
        }

        public void Repair()
        {
            if (Gate == null)
            {
                Spawn(true);
                return;
            }

            if (Gate.Dead)
            {
                Spawn(true);
            }
            else
            {
                Gate.HP = Gate.Stats[Stat.HP];
            }

            Gate.CheckDirection();
        }
    }

    public class ConquestGuildArcherInfo
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public int Index;
        public bool Alive;

        public ConquestArcherInfo Info;

        public ConquestObject Conquest;

        public ConquestArcher ArcherMonster;


        public ConquestGuildArcherInfo() { }

        public ConquestGuildArcherInfo(BinaryReader reader)
        {
            Index = reader.ReadInt32();
            Alive = reader.ReadBoolean();
        }

        public void Save(BinaryWriter writer)
        {
            if (ArcherMonster == null || ArcherMonster.Dead)
            {
                Alive = false;
            }
            else
            {
                Alive = true;
            }

            writer.Write(Index);
            writer.Write(Alive);
        }

        public void Spawn(bool Revive = false)
        {
            if (Revive) Alive = true;

            MonsterInfo monsterInfo = Envir.GetMonsterInfo(Info.MobIndex);

            if (monsterInfo == null) return;
            if (monsterInfo.AI != 80) return;

            ArcherMonster = (ConquestArcher)MonsterObject.GetMonster(monsterInfo);

            if (ArcherMonster == null) return;

            ArcherMonster.Conquest = Conquest;
            ArcherMonster.ArcherIndex = Index;

            if (Alive)
            {
                ArcherMonster.Spawn(Conquest.ConquestMap, Info.Location);
            }
            else
            {
                ArcherMonster.Spawn(Conquest.ConquestMap, Info.Location);
                ArcherMonster.Die();
                ArcherMonster.DeadTime = Envir.Time;
            }
        }

        public uint GetRepairCost()
        {
            uint cost = 0;

            if (ArcherMonster == null || ArcherMonster.Dead)
            {
                cost = Info.RepairCost;
            }

            return cost;
        }
    }
}
