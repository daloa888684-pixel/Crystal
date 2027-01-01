namespace Server.MirEnvir;

public static class CharacterCreationConfig
{
    private const string Section = "Permission", Key = "CreationClasses";
    private static readonly (CreationClasses Bit, string Name)[] Names =
    [
        (CreationClasses.Warrior, "战士"), (CreationClasses.Wizard, "法师"), (CreationClasses.Taoist, "道士"),
        (CreationClasses.Assassin, "刺客"), (CreationClasses.Archer, "弓箭手")
    ];

    public static CreationClasses Read(InIReader ini)
    {
        string text = ini.ReadExisting(Section, Key);
        if (text == null)
        {
            // 老配置只有刺客和弓手两个开关。保留原值，手写名单后以名单为准。
            var legacy = CreationClasses.All;
            if (!ini.ReadBoolean(Section, "AllowCreateAssassin", true)) legacy &= ~CreationClasses.Assassin;
            if (!ini.ReadBoolean(Section, "AllowCreateArcher", true)) legacy &= ~CreationClasses.Archer;
            return legacy;
        }

        text = text.Trim();
        if (text == "全部") return CreationClasses.All;
        if (text == "无") return CreationClasses.None;
        var result = CreationClasses.None;
        foreach (string part in text.Split([',', '，', '、', '|'], StringSplitOptions.TrimEntries))
        {
            string name = part == "弓手" ? "弓箭手" : part;
            var bit = Names.FirstOrDefault(item => item.Name == name ||
                item.Bit.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)).Bit;
            if (bit == CreationClasses.None || (result & bit) != 0)
            {
                string reason = name.Length == 0 ? "职业名为空" : bit == CreationClasses.None ? "职业名无效" : "职业名重复";
                ini.ReportInvalid(Section, Key, $"{reason}，请填全部、无或用逗号分开的职业名，修正前暂停建角");
                return CreationClasses.None;
            }
            result |= bit;
        }
        return result;
    }

    public static void Write(InIReader ini, CreationClasses classes)
    {
        string names = classes switch
        {
            CreationClasses.All => "全部",
            CreationClasses.None => "无",
            _ => string.Join(",", Names.Where(item => (classes & item.Bit) != 0).Select(item => item.Name))
        };
        ini.Write(Section, "AllowCreateAssassin", classes.Allows(MirClass.Assassin));
        ini.Write(Section, "AllowCreateArcher", classes.Allows(MirClass.Archer));
        ini.Write(Section, Key, names);
    }
}
