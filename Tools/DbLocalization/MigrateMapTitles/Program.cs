using System.Text.Json;
using Server.MirEnvir;

if (args.Length != 2)
    throw new ArgumentException("Usage: MigrateMapTitles <board-directory> <map-plan.json>");

string planPath = Path.GetFullPath(args[1]);
var plan = JsonSerializer.Deserialize<MapRename[]>(File.ReadAllText(planPath))
    ?? throw new InvalidDataException("Missing map title plan.");
var byIndex = plan.ToDictionary(row => row.Index);

Environment.CurrentDirectory = Path.GetFullPath(args[0]);
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB");
if (plan.Length != database.MapInfoList.Count)
    throw new InvalidDataException("The plan must cover the complete map table.");

foreach (var map in database.MapInfoList)
{
    if (!byIndex.TryGetValue(map.Index, out MapRename row) ||
        row.FileName != map.FileName || row.OriginalTitle != map.Title ||
        string.IsNullOrWhiteSpace(row.CurrentTitle))
        throw new InvalidDataException($"Map record not matched: {map.Index}, {map.FileName}, {map.Title}.");
}

int changed = 0;
foreach (var map in database.MapInfoList)
{
    string title = byIndex[map.Index].CurrentTitle;
    if (map.Title == title) continue;
    map.Title = title;
    changed++;
}

database.SaveDB();
Console.WriteLine($"Updated {changed} map titles and kept {plan.Length} resource names and indices.");

internal sealed record MapRename(int Index, string FileName, string OriginalTitle, string CurrentTitle);
