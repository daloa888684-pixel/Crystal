namespace Client.MirScenes;

internal static class SkillDescriptions
{
    private static readonly Lazy<Dictionary<Spell, string>> descriptions = new(Load);

    internal static string Get(Spell spell) => descriptions.Value.GetValueOrDefault(spell, "");

    private static Dictionary<Spell, string> Load()
    {
        var result = new Dictionary<Spell, string>();
        string path = File.Exists("SkillDesc.dat") ? "SkillDesc.dat" : Path.Combine(Settings.DataPath, "SkillDesc.dat");
        if (!File.Exists(path)) return result;
        try
        {
            if (new FileInfo(path).Length > 256 * 1024) return result;
            foreach (string entry in File.ReadLines(path))
            {
                int separator = entry.IndexOf('=');
                if (separator < 1 || !Enum.TryParse(entry[..separator].Trim(), true, out Spell spell) ||
                    !Enum.IsDefined(spell)) continue;
                string description = entry[(separator + 1)..].Trim();
                if (description.Length <= 160) result[spell] = description.Replace("\\n", "\n");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return result;
    }
}
