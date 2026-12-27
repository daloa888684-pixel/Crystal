using Server.MirEnvir;

namespace Server.MirObjects
{
    /// <summary>
    /// 人物属性脚本读写 + 自定义 BUFF（claude/player-attr-buff）。逻辑在 Server\MirEnvir\PlayerAttrSystem.cs。
    /// </summary>
    public partial class PlayerObject
    {
        /// <summary>下次检查自定义 BUFF 到期的时间（Envir.Time）。</summary>
        public long PlayerAttrNextCheck;

        public override void RefreshPlayerAttrStats()
        {
            Stats.AddCapped(PlayerAttrSystem.GetTotalStats(this));
            Stats.AddCapped(GomAbilityTotal()); //CHANGEHUMABILITY（claude/gom-old-commands）
            RefreshEtTimedElements();
            ApplyScriptStates(); //CHANGEMODEEX、CHANGESP（claude/gom-old-states）
        }
    }
}
