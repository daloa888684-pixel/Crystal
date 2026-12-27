namespace Server.MirEnvir;

public partial class Envir
{
    /// <summary>这个名字新人物能不能用。能用返回 null，不能用返回老 GOM 对应的那一页（claude/gom-cmd5-life）。</summary>
    internal string RefuseCharacterName(string name)
    {
        if (name.Length is < Globals.MinCharacterNameLength or > Globals.MaxCharacterNameLength) return "NameLengthFail";
        if (!CharacterReg.IsMatch(name) || DisabledCharNames.Contains(name.ToUpper())) return "HumNameFilter";
        return CharacterExists(name) ? "HumNameExists" : null;
    }
}
