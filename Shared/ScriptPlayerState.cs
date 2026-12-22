[Flags]
public enum ScriptWalkThroughFlags : byte
{
    None = 0,
    Humans = 1,
    Monsters = 2,
    All = Humans | Monsters,
}

public static class ScriptWalkThroughRules
{
    public static bool Allows(this ScriptWalkThroughFlags flags, ObjectType type) => type switch
    {
        ObjectType.Player or ObjectType.Hero => (flags & ScriptWalkThroughFlags.Humans) != 0,
        ObjectType.Monster => (flags & ScriptWalkThroughFlags.Monsters) != 0,
        _ => false,
    };
}
