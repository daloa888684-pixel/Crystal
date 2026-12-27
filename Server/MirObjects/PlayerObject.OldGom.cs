using Server.MirEnvir;
using S = ServerPackets;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        #region CHANGEHUMABILITY 临时属性，只在内存里，下线就没了

        /// <summary>GOM 属性编号 1 到 20 对应的引擎属性。</summary>
        internal static readonly Stat[] GomAbilityStats =
        {
            Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.MinDC, Stat.MaxDC, Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC,
            Stat.HP, Stat.MP, Stat.HealthRecovery, Stat.SpellRecovery, Stat.PoisonRecovery, Stat.PoisonResist, Stat.MagicResist,
            Stat.Accuracy, Stat.Agility, Stat.Luck,
        };

        private const int MaxTimedAbilities = 200;
        private const int MaxAbility = 1_000_000_000; //一个属性累计最多加减 10 亿
        private readonly List<(Stat Stat, long Value, long Until)> _gomAbilities = new(); //Until 为 0 就是不限时

        /// <summary>+ 和 - 在原来的基础上累加，限时的各算各的时间；= 把这条命令以前给这个属性的都去掉再设。</summary>
        internal bool ChangeGomAbility(Stat stat, string op, int value, int seconds)
        {
            if (op == "=") _gomAbilities.RemoveAll(a => a.Stat == stat);
            long amount = op == "-" ? -(long)value : value;
            if (amount != 0)
            {
                if (seconds > 0)
                {
                    if (_gomAbilities.Count(a => a.Until > 0) >= MaxTimedAbilities) return false;
                    _gomAbilities.Add((stat, amount, Envir.Time + seconds * (long)Settings.Second));
                }
                else
                {
                    int at = _gomAbilities.FindIndex(a => a.Stat == stat && a.Until == 0);
                    if (at >= 0) _gomAbilities[at] = (stat, Math.Clamp(_gomAbilities[at].Value + amount, -MaxAbility, MaxAbility), 0);
                    else _gomAbilities.Add((stat, amount, 0));
                }
            }
            RefreshStats();
            PlayerAttrSystem.SendState(this);
            return true;
        }

        internal Stats GomAbilityTotal()
        {
            var total = new Stats();
            AddScriptStates(total);
            foreach (var group in _gomAbilities.GroupBy(a => a.Stat))
                total[group.Key] = (int)Math.Clamp(total[group.Key] + group.Sum(a => a.Value), -MaxAbility, MaxAbility);
            return total;
        }

        /// <summary>每次循环看一眼有没有到期的。</summary>
        internal void ExpireGomAbilities()
        {
            ExpireScriptStates();
            if (_gomAbilities.Count == 0 || _gomAbilities.RemoveAll(a => a.Until > 0 && Envir.Time >= a.Until) == 0) return;
            RefreshStats();
            PlayerAttrSystem.SendState(this);
        }

        #endregion

        /// <summary>这个位置上的装备能不能收走。婚戒、租来的、正骑着的坐骑不收。</summary>
        internal bool CanTakeWorn(int slot)
        {
            UserItem item = Info.Equipment[slot];
            return item != null && !BagSlotTable.IsBagIndex(slot) && item.WeddingRing == -1 && item.RentalInformation == null &&
                !(RidingMount && slot == (int)EquipmentSlot.Mount);
        }

        /// <summary>收走身上穿着的装备。不够数就一件都不收。</summary>
        internal bool TakeWornItems(Predicate<UserItem> match, int count)
        {
            var worn = new List<int>();
            for (int i = 0; i < Info.Equipment.Length; i++)
            {
                if (CanTakeWorn(i) && match(Info.Equipment[i])) worn.Add(i);
            }
            if (worn.Sum(i => (long)Info.Equipment[i].Count) < count) return false;

            foreach (int slot in worn)
            {
                UserItem item = Info.Equipment[slot];
                ushort taken = (ushort)Math.Min(item.Count, count);
                if (taken == item.Count) Info.Equipment[slot] = null;
                else item.Count -= taken;
                Enqueue(new S.DeleteItem { UniqueID = item.UniqueID, Count = taken });
                Report.ItemChanged(item, taken, 1, "TakeW");
                count -= taken;
                if (count == 0) break;
            }
            RefreshStats();
            Broadcast(GetUpdateInfo());
            return true;
        }
    }
}
