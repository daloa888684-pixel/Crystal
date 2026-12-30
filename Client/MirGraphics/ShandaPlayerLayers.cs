using Client.MirObjects;

namespace Client.MirGraphics;

internal sealed partial class ShandaResources
{
    // 分卷暂按每卷 25 组男女，等有实图再调整。视图复用同一分卷，不重复打开文件。
    private const int ShapesPerVolume = 25;
    private readonly Dictionary<(string Part, int Shape, MirGender Gender, MLibrary Fallback), MLibrary> players = new();

    internal MLibrary Armour(int shape, MirGender gender) =>
        shape is >= ShandaLooks.Offset and <= short.MaxValue
            ? Part("Hum", shape - ShandaLooks.Offset, gender, Libraries.CArmours[0]) : null;

    internal MLibrary Weapon(int shape, MirGender gender) =>
        shape is >= ShandaLooks.Offset and <= short.MaxValue
            ? Part("Weapon", shape - ShandaLooks.Offset, gender, null) : null;

    // 发型字段只有一个字节，穿原版衣服时沿用原发型号，缺帧退回对应的引擎发型。
    internal MLibrary Hair(byte hair, MirGender gender, MLibrary fallback) =>
        Part("Hair", hair, gender, fallback);

    private MLibrary Part(string part, int shape, MirGender gender, MLibrary fallback)
    {
        var key = (part, shape, gender, fallback);
        if (players.TryGetValue(key, out var library)) return library;

        return players[key] = CreatePart(part, shape, gender, fallback);
    }

    private MLibrary CreatePart(string part, int shape, MirGender gender, MLibrary fallback)
    {
        int volume = shape / ShapesPerVolume + 1;
        int slot = shape % ShapesPerVolume;
        string name = volume == 1 ? part : FormattableString.Invariant($"{part}{volume}");
        int offset = gender != MirGender.Female ? 0 : part == "Weapon" ? 416 : 808;

        int Map(int index) => ShandaPlayerFrames.TryMap(slot, gender, index - offset, out int frame) ? frame : -1;
        var source = Library(name);
        if (source == null) return part == "Hair" ? fallback : null;
        return new MLibrary(source, Map, fallback);
    }
}
