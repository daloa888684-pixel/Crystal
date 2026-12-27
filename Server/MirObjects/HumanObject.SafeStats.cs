namespace Server.MirObjects
{
    public partial class HumanObject
    {
        //攻防超过这个数，后面再乘倍率、再加一就会超出整数范围
        private const int MaxPowerStat = 1_000_000_000;
        private const int MaxReflect = 80;
        private const int MaxAttackSpeed = 1000;

        private static readonly Stat[] PowerStats =
        {
            Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.MinDC, Stat.MaxDC, Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC
        };

        //这几项当“随机到多少”的上限用，不能是负数
        private static readonly Stat[] RollStats =
        {
            Stat.Accuracy, Stat.Agility, Stat.MagicResist, Stat.PoisonResist, Stat.PoisonAttack, Stat.Freezing
        };

        /// <summary>全部来源加完以后收一次边。脚本、BUFF、套装随便写多大多小，算出来的人物属性都在引擎能用的范围里。</summary>
        private void KeepStatsUsable()
        {
            foreach (Stat stat in PowerStats)
                if (Stats[stat] > MaxPowerStat) Stats[stat] = MaxPowerStat;
            foreach (Stat stat in RollStats)
                Stats[stat] = Math.Clamp(Stats[stat], 0, MaxPowerStat);
            //攻速要乘 60 再算出手间隔，太大会绕成负数，反而打不动
            Stats[Stat.AttackSpeed] = Math.Clamp(Stats[Stat.AttackSpeed], -MaxAttackSpeed, MaxAttackSpeed);
            if (Stats[Stat.Reflect] > MaxReflect) Stats[Stat.Reflect] = MaxReflect;
            //生命上限是 0 的人一进地图就会死在刷属性的半路上
            if (this is PlayerObject && Stats[Stat.HP] < 1) Stats[Stat.HP] = 1;
        }
    }
}
