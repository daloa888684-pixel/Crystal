namespace Server.MirObjects
{
    public class NPCChecks
    {
        public CheckType Type;
        internal readonly ScriptPoint Source = ScriptPoint.Current;
        public List<string> Params = new List<string>();
        internal readonly bool Malformed = ScriptPoint.Rejected;
        public bool Not; //NOT 取反（claude/gom-check-flow）

        public NPCChecks(CheckType check, params string[] p)
        {
            Type = check;

            for (int i = 0; i < p.Length; i++)
                Params.Add(p[i]);
        }
    }

    public enum CheckType
    {
        IsAdmin,
        Level,
        CheckItem,
        CheckGold,
        CheckGuildGold,
        CheckCredit,
        CheckGender,
        CheckClass,
        CheckDay,
        CheckHour,
        CheckMinute,
        CheckNameList,
        CheckPkPoint,
        CheckRange,
        Check,
        CheckHum,
        CheckMon,
        CheckExactMon,
        Random,
        Groupleader,
        GroupCount,
        GroupCheckNearby,
        PetLevel,
        PetCount,
        CheckCalc,
        InGuild,
        CheckMap,
        CheckQuest,
        CheckRelationship,
        CheckWeddingRing,
        CheckPet,
        HasBagSpace,
        IsNewHuman,
        CheckConquest,
        AffordGuard,
        AffordGate,
        AffordWall,
        AffordSiege,
        CheckPermission,
        ConquestAvailable,
        ConquestOwner,
        CheckGuildNameList,
        CheckTimer,
        HeroLevel,
        CheckHeroClass,
        CheckHeroGender,
        CheckHeroItem,
        HasGT,
        CheckBuff,
        CheckMapLight,
        CheckRebirth,
        CanRebirth,
        CheckExtraLook,
        ScriptVar, //持久变量（feature-script-vars）
        CheckStrengthen,
        CheckPkState, //红名PK规则（feature-pk-rules）
        BossTimer, //BOSS 刷新倒计时（claude/boss-timer）
        CombatPower, //战斗力（claude/combat-power）
        NewStat, //新属性（claude/new-stats）
        CheckExtraEquip,      //装备栏扩展（claude/extra-equip）：CHECKEXTRAEQUIP 位置 [物品名]
        CheckExtraEquipCount, //装备栏扩展（claude/extra-equip）：CHECKEXTRAEQUIPCOUNT 比较符 数量
        Dungeon, //副本计时结算（feature-dungeon）
        ItemBox, //物品附加属性 + 物品框（claude/item-attr）
        PlayerAttr, //人物属性和自定义BUFF（claude/player-attr-buff）
        Intercept, //拦截触发点（claude/script-triggers）
        ScriptLang, //脚本语言补强（claude/script-lang）
        MainButton, //主界面常驻按钮（claude/main-buttons）
        BagSlot, //背包侧边专属格（claude/bag-side-slots）
        GomCheck, //新 GOM 写法的人物判断（claude/gom-check-flow）
        VarsFetch, //取数到变量、读写别人变量（claude/gom-vars-fetch）
        GomFile, //文本读写和名单（claude/gom-file-triggers）
        CustomCurrency,
        ItemInstanceDetails,
        GomMapMonster,
        GomGuildCastle,
        GomSlaveRest,
        GomFlowFiles,
        GomHero,
        ScriptMail,
        GomPlayer,
        Nation,
        Invalid,
        OldGom, //老 GOM 命令（claude/gom-old-commands）
        ClassicGom, //老 GOM 常用命令第二批，要有玩家（claude/gom-cmd2-basic）
        ClassicGomWorld, //老 GOM 常用命令第二批，没有玩家也能用（claude/gom-cmd2-basic）
        CustomTooltipValue,
    }
}
