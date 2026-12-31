/// <summary>只限制新建。各职业使用固定位置，未知编号不能映射到已有职业。</summary>
[Flags]
public enum CreationClasses : byte
{
    None = 0,
    Warrior = 1 << (int)MirClass.Warrior,
    Wizard = 1 << (int)MirClass.Wizard,
    Taoist = 1 << (int)MirClass.Taoist,
    Assassin = 1 << (int)MirClass.Assassin,
    Archer = 1 << (int)MirClass.Archer,
    All = Warrior | Wizard | Taoist | Assassin | Archer
}

public static class CharacterCreation
{
    public static bool Allows(this CreationClasses classes, MirClass role) =>
        (byte)role <= (byte)MirClass.Archer && ((byte)classes & (1 << (int)role)) != 0;

    // 老版没有尾字节。仍按原来的五职业显示，由服务端作最终校验。
    public static CreationClasses ReadOptional(BinaryReader reader) =>
        reader.BaseStream.Position == reader.BaseStream.Length ? CreationClasses.All :
            (CreationClasses)reader.ReadByte() & CreationClasses.All;

    public static void WriteOptional(this CreationClasses classes, BinaryWriter writer)
    {
        if (classes != CreationClasses.All) writer.Write((byte)(classes & CreationClasses.All));
    }
}
