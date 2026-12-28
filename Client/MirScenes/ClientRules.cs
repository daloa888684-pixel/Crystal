using System.Text.RegularExpressions;

namespace Client.MirScenes
{
    /// <summary>几处零碎的小规则。都是纯函数，测试工程直接编进去跑。</summary>
    public static class ClientRules
    {
        /// <summary>状态栏里有没有这个状态，到时间的不算。</summary>
        public static bool HasBuff(IEnumerable<ClientBuff> buffs, BuffType type, long now) =>
            buffs.Any(buff => buff.Type == type && (buff.Infinite || buff.Paused || buff.ExpireTime > now));

        /// <summary>放这个技能要用的护身符或毒药戴没戴够。不用的技能都算够。</summary>
        public static bool HasCharm(IEnumerable<UserItem> equipment, Spell spell)
        {
            int need = spell switch
            {
                Spell.SummonShinsu => 5,
                Spell.SoulFireBall or Spell.SummonSkeleton or Spell.SoulShield or Spell.BlessedArmour or Spell.Poisoning => 1,
                _ => 0
            };
            return need == 0 || equipment.Where((_, slot) => !BagSlotTable.IsBagIndex(slot))
                .Any(item => item?.Info != null && item.Info.Type == ItemType.Amulet && item.Count >= need &&
                    (spell == Spell.Poisoning ? item.Info.Shape is 1 or 2 : item.Info.Shape == 0));
        }

        /// <summary>扣掉尚未收到回话的金币，同时保留交易栏的金额上限。</summary>
        public static uint TradeGoldAvailable(uint balance, uint offered, IEnumerable<uint> pending)
        {
            uint available = Math.Min(balance, uint.MaxValue - offered);
            foreach (uint amount in pending)
            {
                if (amount >= available) return 0;
                available -= amount;
            }
            return available;
        }

        /// <summary>名字里括号中的主人名。括号不成对时返回空。</summary>
        public static string OwnerIn(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            int open = name.IndexOf('('), close = name.LastIndexOf(')');
            return open >= 0 && close > open ? name.Substring(open + 1, close - open - 1) : string.Empty;
        }

        /// <summary>聊天里一行话是谁说的。认不出来时返回空。</summary>
        public static string Speaker(string line)
        {
            string text = (line ?? string.Empty).Trim();
            while (true)
            {
                string cut = Regex.Replace(text, @"^(\([^)]*\)|\[[^\]]*\]|【[^】]*】)\s*", string.Empty);
                if (cut == text) break;
                text = cut;
            }
            string head = Regex.Split(text, @"=>|[:：\s]")[0];
            return Regex.Replace(head, @"[^\p{L}\p{N}_]", string.Empty);
        }

        /// <summary>背包里第 index 个要看的格子：先看背包，再看快捷栏。</summary>
        public static (bool Belt, int Slot) BagThenBelt(int index, int belt, int total) =>
            index < total - belt ? (false, index) : (true, index - (total - belt));

        /// <summary>滚动条每挪一行走几个像素。行数刚好放得下时也给一个能用的数。</summary>
        public static int ScrollStep(int length, int lines, int shown) => Math.Max(1, length / Math.Max(1, lines - shown));

        /// <summary>按服务端的顺序先乘费率，再舍去不足一金币的部分。</summary>
        public static uint ServicePrice(uint basePrice, float rate) => (uint)(basePrice * rate);

        /// <summary>价格框里的数。太大时按最大的算，没有数字时返回假。</summary>
        public static bool Price(string text, out uint amount)
        {
            string digits = Regex.Replace(text ?? string.Empty, "[^0-9]", string.Empty);
            if (digits.Length == 0) { amount = 0; return false; }
            if (!uint.TryParse(digits, out amount)) amount = uint.MaxValue;
            return true;
        }

        /// <summary>离能发下一封信还有几秒，0 是现在就能发。服务器 10 秒收一封。</summary>
        public static int MailWait(long now, long last) =>
            last == 0 || now >= last + 10500 || now < last ? 0 : (int)((last + 10500 - now + 999) / 1000);

        /// <summary>选中的目标要不要重新认一遍：编号换了，或者编号和手里拿着的对象对不上。</summary>
        public static bool TargetStale(uint now, uint value, bool held) => now != value || held != (value != 0);

        /// <summary>按编号取一项，没有这一项时返回空。</summary>
        public static T Pick<T>(T[] list, int index) where T : class =>
            list != null && index >= 0 && index < list.Length ? list[index] : null;
    }
}
