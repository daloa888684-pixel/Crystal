using System.Text.Json;
using Server.MirEnvir;

if (args.Length != 2) throw new ArgumentException("Usage: MigrateNpcNames <board> <npc-plan.json>");
var plan = JsonSerializer.Deserialize<NpcRename[]>(File.ReadAllText(args[1]))
    ?? throw new InvalidDataException("Missing NPC rename plan.");
var byIndex = plan.ToDictionary(row => row.Index);
Environment.CurrentDirectory = Path.GetFullPath(args[0]);
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB");
if (plan.Length != database.NPCInfoList.Count) throw new InvalidDataException("The plan must cover the NPC table.");

foreach (var npc in database.NPCInfoList)
{
    if (!byIndex.TryGetValue(npc.Index, out NpcRename row) || row.FileName != npc.FileName ||
        row.OriginalName != npc.Name || string.IsNullOrWhiteSpace(row.CurrentName))
        throw new InvalidDataException($"NPC record not matched: {npc.Index}, {npc.FileName}, {npc.Name}.");
}

int changed = 0;
foreach (var npc in database.NPCInfoList)
{
    string name = byIndex[npc.Index].CurrentName;
    if (npc.Name == name) continue;
    npc.Name = name;
    changed++;
}
database.SaveDB();
Console.WriteLine($"Updated {changed} NPC labels at the existing script paths and positions.");

internal sealed record NpcRename(int Index, string FileName, string OriginalName, string CurrentName);
