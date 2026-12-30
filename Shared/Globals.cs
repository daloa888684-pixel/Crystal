public static class Globals
{
    public const string ProductCodename = "Crystal";

    // 界面上显示的引擎名字（ProductCodename 保留原值，不参与显示）
    public const string ProductDisplayName = "雄哥引擎";
    public const string ProductBasedOn = "基于开源 Crystal（github.com/Suprcode/Crystal）";

    public const string CastleTaxNotice = "税满时会少扣";

    public const int

        MinAccountIDLength = 3,
        MaxAccountIDLength = 15,

        MinPasswordLength = 5,
        MaxPasswordLength = 15,

        MinCharacterNameLength = 3,
        MaxCharacterNameLength = 15,
        MaxCharacterCount = 4,

        MaxChatLength = 80,
        MaxGuildNoticeLines = 200,
        MaxGuildNoticeLineLength = 100,

        StorageGridSize = 80,
        StorageMaxSize = StorageGridSize * 3,

        MaxGroup = 15,

        MaxPets = 5,

        MaxAttackRange = 9,

        MaxDragonLevel = 13,

        ClassWeaponCount = 100,

        FlagIndexCount = 1999,

        MaxConcurrentQuests = 20,

        LogDelay = 10000,

        DataRange = 16;//Was 24

    // 账号原有的仓库长度标识是否开了第三页，租期只管第二页。
    public static bool StorageSlotOpen(int slot, int length, bool secondOpen)
    {
        if (slot < 0 || slot >= length) return false;
        return (slot / StorageGridSize) switch
        {
            0 => true,
            1 => secondOpen,
            2 => length == StorageMaxSize,
            _ => false,
        };
    }

    public static float Commission = 0.05F;

    public const uint SearchDelay = 500,
                      ConsignmentLength = 7,
                      ConsignmentCost = 5000,
                      MinConsignment = 5000,
                      MaxConsignment = 50000000,
                      AuctionCost = 5000,
                      MinStartingBid = 0,
                      MaxStartingBid = 50000;

    public static int[] FishingRodShapes = new int[] { 49, 50 };

    public static Spell[] RangedSpells = new Spell[]
    {
        Spell.FireBall,
        Spell.ThunderBolt,
        Spell.FireBang,
        Spell.FireWall,
        Spell.FrostCrunch,
        Spell.Vampirism,
        Spell.FlameDisruptor,
        Spell.IceStorm,
        Spell.MeteorStrike,
        Spell.Blizzard,
        Spell.SoulFireBall,
        Spell.StraightShot,
        Spell.ElementalShot,
        Spell.PoisonShot
    };
}