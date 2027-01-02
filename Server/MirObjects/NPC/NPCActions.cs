namespace Server.MirObjects
{
    public class NPCActions
    {
        public ActionType Type;
        internal RankNameTemplate RankTemplate;
        internal readonly ScriptPoint Source = ScriptPoint.Current;
        public List<string> Params = new List<string>();

        public NPCActions(ActionType action, params string[] p)
        {
            Type = action;

            Params.AddRange(p);
        }
    }

    public enum ActionType
    {
        Move,
        InstanceMove,
        GiveGold,
        TakeGold,
        GiveGuildGold,
        TakeGuildGold,
        GiveCredit,
        TakeCredit,
        GiveItem,
        TakeItem,
        GiveExp,
        GivePet,
        ClearPets,
        AddNameList,
        DelNameList,
        ClearNameList,
        GiveHP,
        GiveMP,
        ChangeLevel,
        SetPkPoint,
        ReducePkPoint,
        IncreasePkPoint,
        ChangeGender,
        ChangeClass,
        LocalMessage,
        Goto,
        Call,
        GiveSkill,
        RemoveSkill,
        Set,
        Param1,
        Param2,
        Param3,
        Mongen,
        TimeRecall,
        TimeRecallGroup,
        BreakTimeRecall,
        MonClear,
        GroupRecall,
        GroupTeleport,
        DelayGoto,
        Mov,
        Calc,
        GiveBuff,
        RemoveBuff,
        AddToGuild,
        RemoveFromGuild,
        RefreshEffects,
        ChangeHair,
        CanGainExp,
        ComposeMail,
        AddMailItem,
        AddMailGold,
        SendMail,
        GroupGoto,
        EnterMap,
        GivePearls,
        TakePearls,
        MakeWeddingRing,
        ForceDivorce,
        GlobalMessage,
        LoadValue,
        SaveValue,
        RemovePet,
        ConquestGuard,
        ConquestGate,
        ConquestWall,
        ConquestSiege,
        TakeConquestGold,
        SetConquestRate,
        StartConquest,
        ScheduleConquest,
        OpenGate,
        CloseGate,
        Break,
        AddGuildNameList,
        DelGuildNameList,
        ClearGuildNameList,
        OpenBrowser,
        GetRandomText,
        PlaySound,
        SetTimer,
        ExpireTimer,
        UnequipItem,
        RollDie,
        RollYut,
        Drop,
        ReviveHero,
        SealHero,
        DeleteHero,
        ConquestRepairAll,
        BuyGT,
        TeleportGT,
        ExtendGT,
        GTAllRecall,
        GTRecall,
        DisplayGTRentalDays,
        GTSale,
        GTCancelSale,
        HeroGiveSkill,
        HeroRemoveSkill,
        Rebirth,
        SetRebirth,
        RenewLevel,
        GiveExtraLook,
        TakeExtraLook,
        WearExtraLook,
        ScriptVar, //持久变量（feature-script-vars）
        OpenStrengthen,
        SetStrengthen,
        PkToJail, //红名PK规则（feature-pk-rules）
        OpenBossTimer, //BOSS 刷新倒计时（claude/boss-timer）
        NewStat, //新属性（claude/new-stats）
        Dungeon, //副本计时结算（feature-dungeon）
        ItemBox, //物品附加属性 + 物品框（claude/item-attr）
        PlayerAttr, //人物属性和自定义BUFF（claude/player-attr-buff）
        Intercept, //拦截触发点（claude/script-triggers）
        ScriptLang, //脚本语言补强（claude/script-lang）
        MainButton, //主界面常驻按钮（claude/main-buttons）
        BagSlot, //背包侧边专属格（claude/bag-side-slots）
        GomAdmin, //管人和倍率（claude/gom-admin-rates）
        GomFlow, //新 GOM 写法的流程命令 While/Loopgoto/RandomGoto/MessageBox（claude/gom-check-flow）
        VarsFetch, //取数到变量、读写别人变量（claude/gom-vars-fetch）
        GomFile, //文本读写、名单和触发页面命令（claude/gom-file-triggers）
        GomMovePet, //传送放物、技能宝宝（claude/gom-move-magic-pet）
        CustomCurrency,
        ItemInstanceDetails,
        GomMapMonster,
        GomGuildCastle,
        GomSlaveRest,
        GomFlowFiles,
        GomHero,
        ScriptMail,
        GomMessage,
        ScriptNotice,
        ScriptVisual,
        CustomItemTooltip,
        MonsterExtension,
        DynamicNpcRoute,
        ScriptExternalData,
        ShowGameValidation,
        EtNpcInput,
        ClientConvenience,
        ScriptCombat,
        GomPlayer,
        MergeRename,
        NationOrBlessing,
        InvalidCost,
        OldGom, //老 GOM 命令（claude/gom-old-commands）
        ClassicGom, //老 GOM 常用命令第二批，要有玩家（claude/gom-cmd2-basic）
        ClassicGomWorld, //老 GOM 常用命令第二批，没有玩家也能用（claude/gom-cmd2-basic）
        CloseNpcDialog, //CLOSE（claude/script-blank-lines）
        SetRankLevelName,
        NotifyOnline,
        WorldScriptNotice,
    }
}
