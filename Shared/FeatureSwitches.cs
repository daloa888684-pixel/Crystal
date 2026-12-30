/// <summary>服务端关闭的功能。未下发时按全部开放处理。</summary>
[Flags]
public enum GameFeature : byte
{
    None = 0,
    Ranking = 1,
    AutoPlay = 2,
    Appearance = 4,
    EquipmentSets = 8,
    Market = 16,
    Titles = 32,
    Fashion = 64,
    Rebirth = 128,
}

public static class GameFeatures
{
    public const string ClosedNotice = "本区没开";

    public static bool Blocks(this GameFeature disabled, GameFeature feature) =>
        (disabled & feature) != GameFeature.None;
}
