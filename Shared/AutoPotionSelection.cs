public static class AutoPotionSelection
{
    private const int MaxCharacters = 1024;
    private const int MaxNames = 32;
    private static readonly char[] Separators = [',', '，', ';', '；'];

    public static bool IsValidList(string text)
    {
        if (text == null || text.Length > MaxCharacters || text.Any(ch => ch == '=' || char.IsControl(ch)))
            return false;

        var names = Split(text);
        return names.Length <= MaxNames && names.All(name => name.Length <= 64);
    }

    public static string[] Presets(string text) => IsValidList(text)
        ? Split(text).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
        : [];

    private static string[] Split(string text) =>
        text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static UserItem Find(IReadOnlyList<UserItem> inventory, Stat recovery, int shape, ushort level,
        string requested, IReadOnlyList<string> preferences)
    {
        bool explicitChoice = !string.IsNullOrWhiteSpace(requested);
        UserItem smallest = null;
        UserItem preferred = null;
        int priority = preferences.Count;
        foreach (UserItem item in inventory)
        {
            if (item?.Info == null || item.Info.Type != ItemType.Potion || item.Info.Shape != shape ||
                item.Info.Stats[recovery] <= 0 ||
                (item.Info.RequiredType == RequiredType.Level && level < item.Info.RequiredAmount))
                continue;

            if (explicitChoice)
            {
                if (item.Info.FriendlyName == requested || item.Info.Name == requested) return item;
                continue;
            }

            if (smallest == null || item.Info.Stats[recovery] < smallest.Info.Stats[recovery]) smallest = item;
            for (int j = 0; j < priority; j++)
            {
                string name = preferences[j];
                if (!string.Equals(item.Info.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(item.Info.FriendlyName, name, StringComparison.OrdinalIgnoreCase)) continue;

                priority = j;
                preferred = item;
                break;
            }
        }

        return preferred ?? smallest;
    }
}
