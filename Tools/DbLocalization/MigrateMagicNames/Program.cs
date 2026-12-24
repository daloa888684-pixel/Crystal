using System.Text.Json;
using Server.MirEnvir;

if (args.Length != 2) throw new ArgumentException("Usage: MigrateMagicNames <board> <magic-plan.json>");
var plan = JsonSerializer.Deserialize<MagicRename[]>(File.ReadAllText(args[1]))
    ?? throw new InvalidDataException("Missing skill rename plan.");
var bySpell = plan.ToDictionary(row => row.Spell, StringComparer.Ordinal);
Environment.CurrentDirectory = Path.GetFullPath(args[0]);
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB");
if (plan.Length != database.MagicInfoList.Count) throw new InvalidDataException("The plan must cover the skill table.");

foreach (var magic in database.MagicInfoList)
{
    if (!bySpell.TryGetValue(magic.Spell.ToString(), out MagicRename row) ||
        row.OriginalName != magic.Name || string.IsNullOrWhiteSpace(row.CurrentName))
        throw new InvalidDataException($"Skill record not matched: {magic.Spell}, {magic.Name}.");
}

int changed = 0;
foreach (var magic in database.MagicInfoList)
{
    string name = bySpell[magic.Spell.ToString()].CurrentName;
    if (magic.Name == name) continue;
    magic.Name = name;
    changed++;
}
database.SaveDB();
Console.WriteLine($"Updated {changed} skill names while preserving all {plan.Length} protocol spell keys.");

internal sealed record MagicRename(string Spell, string OriginalName, string CurrentName);
