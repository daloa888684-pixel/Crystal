using System.Text.Json;
using System.Text.Json.Nodes;
using Server.MirEnvir;

if (args.Length != 2)
    throw new ArgumentException("Usage: MigrateItems <board-directory> <item-plan.json>");

string board = Path.GetFullPath(args[0]);
string planPath = Path.GetFullPath(args[1]);
ItemRename[] changes = JsonSerializer.Deserialize<ItemRename[]>(File.ReadAllText(planPath))
    ?? throw new InvalidDataException("The item plan is empty.");
if (changes.Length == 0 || changes.Any(change => change == null ||
    string.IsNullOrWhiteSpace(change.OriginalName) || string.IsNullOrWhiteSpace(change.CurrentName)))
    throw new InvalidDataException("A nonempty list of named item changes is required.");

Environment.CurrentDirectory = board;
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB could not be loaded.");

var lookup = changes.ToDictionary(change => change.Index);
foreach (ItemRename change in changes)
{
    var item = database.ItemInfoList.SingleOrDefault(item => item.Index == change.Index);
    if (item == null || item.Name != change.OriginalName)
        throw new InvalidDataException($"Item {change.Index} is not {change.OriginalName} in this board.");
}

string Key(string name) => name.Replace(" ", string.Empty);
var collisions = database.ItemInfoList.GroupBy(item => Key(lookup.GetValueOrDefault(item.Index)?.CurrentName ?? item.Name),
    StringComparer.OrdinalIgnoreCase);
if (collisions.Any(group => group.Count() > 1 && group.Any(item => lookup.ContainsKey(item.Index))))
    throw new InvalidDataException("The plan introduces or retains a duplicate lookup name among renamed entries.");

string aliasesPath = Path.Combine(board, "Configs", "GmDatabaseNameAliases.json");
JsonObject aliases = File.Exists(aliasesPath)
    ? JsonNode.Parse(File.ReadAllText(aliasesPath))?.AsObject() ?? throw new InvalidDataException("Invalid alias configuration.")
    : new JsonObject();
var itemAliases = aliases["Items"]?.Deserialize<ItemRename[]>()?.ToList() ?? [];
var aliasKeys = itemAliases.ToDictionary(alias => Key(alias.OriginalName), StringComparer.OrdinalIgnoreCase);
var firstIndexByName = database.ItemInfoList.GroupBy(item => Key(item.Name), StringComparer.OrdinalIgnoreCase)
    .ToDictionary(group => group.Key, group => group.First().Index, StringComparer.OrdinalIgnoreCase);

foreach (var item in database.ItemInfoList)
{
    if (!lookup.TryGetValue(item.Index, out ItemRename change)) continue;
    string name = Key(change.OriginalName);
    if (firstIndexByName[name] == change.Index)
    {
        if (aliasKeys.TryGetValue(name, out ItemRename existing) && existing.Index != change.Index)
            throw new InvalidDataException($"Original item name {change.OriginalName} already points to another item.");
        aliasKeys[name] = change;
    }
    item.Name = change.CurrentName;
}

aliases["Items"] = JsonSerializer.SerializeToNode(aliasKeys.Values);
database.SaveDB();
File.WriteAllText(aliasesPath, aliases.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Renamed {changes.Length} item templates by index, preserving the other database tables.");

internal sealed record ItemRename(int Index, string OriginalName, string CurrentName);
