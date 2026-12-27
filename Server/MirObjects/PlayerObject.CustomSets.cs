using Server.MirEnvir;

namespace Server.MirObjects
{
    public partial class PlayerObject
    {
        private List<CustomEquipmentSets.Worn> _customSets;
        private bool _customSetTipsStale;

        /// <summary>自定义套装：加属性，凑齐或拆散时排队触发脚本。登录过程中的第一次只记下现状，不触发。</summary>
        protected override void RefreshCustomSets(Stats setStats)
        {
            var before = _customSets;
            var now = CustomEquipmentSets.Count(this);
            _customSets = now;
            var bonus = new Stats();
            foreach (var worn in now)
                if (worn.Active != null) bonus.AddCapped(worn.Active.Bonus);
            Stats.AddCapped(bonus);
            setStats.AddCapped(bonus);

            //件数变了，客户端手里的提示框就过期了
            if (before == null || !before.SequenceEqual(now)) _customSetTipsStale = true;
            if (!safeZoneTriggersReady || before == null) return;

            foreach (var old in before)
                if (old.Active != null && now.Find(w => w.Suit.Id == old.Suit.Id)?.Active == null)
                    ScriptTriggers.OnCustomSetChanged(this, old.Suit, 0, false);
            foreach (var worn in now)
                if (worn.Active != null && before.Find(w => w.Suit.Id == worn.Suit.Id)?.Active == null)
                    ScriptTriggers.OnCustomSetChanged(this, worn.Suit, worn.Active.Required, true);
        }

        protected override bool TakeCustomSetTipsStale()
        {
            bool stale = _customSetTipsStale;
            _customSetTipsStale = false;
            return stale;
        }
    }

    public partial class HumanObject
    {
        /// <summary>自定义套装（PlayerObject 重写，见 CustomEquipmentSets）。</summary>
        protected virtual void RefreshCustomSets(Stats setStats) { }
        protected virtual bool TakeCustomSetTipsStale() => false;
    }
}
