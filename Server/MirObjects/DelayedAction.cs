using Server.MirEnvir;

namespace Server.MirObjects
{
    public enum DelayedType
    {
        Magic,
        /// <summary>
        /// Param0 MapObject (Target) | Param1 Damage | Param2 Defence | Param3 damageWeapon | Param4 UserMagic | Param5 FinalHit
        /// </summary>
        Damage,
        RangeDamage,        
        Spawn,
        Die,
        Recall,
        MapMovement,
        Mine,
        NPC,
        Poison,
        DamageIndicator,
        Quest,

        // Sanjian
        SpellEffect,
        ScriptNotice,
        PersonalNpcTimer,
    }

    public class DelayedAction
    {
        protected static Envir Envir
        {
            get { return Envir.Main; }
        }

        public DelayedType Type;
        public long Time;
        public long StartTime;
        public object[] Params;

        public bool FlaggedToRemove;

        // 脚本当场跳转时带着走：算在哪一次执行里、已经跳了几次。延时到点的不带。
        internal ScriptRun ScriptRun;
        internal int ScriptJumps;
        // 从哪一页定下来的延时。到点时玩家已经开着别的页，没有文字的延时页就不换掉它。
        internal NPCPage ScriptOrigin;
        internal bool ScriptBackground;
        internal bool AllowDeadNpc;
        // 脚本面板里的页跳转时带着走：接着在那个面板里跑（claude/script-panels）
        internal ScriptPanels.Target ScriptPanel;

        public DelayedAction(DelayedType type, long time, params object[] p)
        {
            StartTime = Envir.Time;
            Type = type;
            Time = time;
            Params = p;
        }
    }
}
