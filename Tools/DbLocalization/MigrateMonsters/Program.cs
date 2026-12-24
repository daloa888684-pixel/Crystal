using System.Text.Json;
using System.Text.Json.Nodes;
using Server.MirEnvir;

if (args.Length != 2)
    throw new ArgumentException("Usage: MigrateMonsters <board-directory> <monster-plan.json>");

string board = Path.GetFullPath(args[0]);
string planPath = Path.GetFullPath(args[1]);
MonsterRename[] changes = JsonSerializer.Deserialize<MonsterRename[]>(File.ReadAllText(planPath))
    ?? throw new InvalidDataException("The monster plan is empty.");
if (changes.Length == 0 || changes.Any(change => change == null ||
    string.IsNullOrWhiteSpace(change.OriginalName) || string.IsNullOrWhiteSpace(change.CurrentName)))
    throw new InvalidDataException("A nonempty list of named monster changes is required.");

Environment.CurrentDirectory = board;
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB could not be loaded.");

var lookup = changes.ToDictionary(change => change.Index);
foreach (MonsterRename change in changes)
{
    var monster = database.MonsterInfoList.SingleOrDefault(monster => monster.Index == change.Index);
    if (monster == null || monster.Name != change.OriginalName)
        throw new InvalidDataException($"Monster {change.Index} is not {change.OriginalName} in this board.");
}

string Key(string name) => name.Replace(" ", string.Empty);
var collisions = database.MonsterInfoList.GroupBy(monster => Key(lookup.GetValueOrDefault(monster.Index)?.CurrentName ?? monster.Name),
    StringComparer.OrdinalIgnoreCase);
if (collisions.Any(group => group.Count() > 1 && group.Any(monster => lookup.ContainsKey(monster.Index))))
    throw new InvalidDataException("The plan introduces or retains a duplicate lookup name among renamed entries.");

string aliasPath = Path.Combine(board, "Configs", "GmDatabaseNameAliases.json");
JsonObject aliases = File.Exists(aliasPath)
    ? JsonNode.Parse(File.ReadAllText(aliasPath))?.AsObject() ?? throw new InvalidDataException("Invalid alias configuration.")
    : new JsonObject();
var monsterAliases = aliases["Monsters"]?.Deserialize<MonsterRename[]>() ?? [];
var aliasKeys = monsterAliases.ToDictionary(alias => Key(alias.OriginalName), StringComparer.OrdinalIgnoreCase);

foreach (var monster in database.MonsterInfoList)
{
    if (!lookup.TryGetValue(monster.Index, out MonsterRename change)) continue;
    string name = Key(change.OriginalName);
    if (aliasKeys.TryGetValue(name, out MonsterRename existing) && existing.Index != change.Index)
        throw new InvalidDataException($"Original monster name {change.OriginalName} already points to another monster.");
    aliasKeys[name] = change;
    // Explicitly keep the original resource key so shared and nested drop paths still resolve.
    if (string.IsNullOrEmpty(monster.DropPath)) monster.DropPath = monster.Name;
    monster.Name = change.CurrentName;
}

aliases["Monsters"] = JsonSerializer.SerializeToNode(aliasKeys.Values);
database.SaveDB();
File.WriteAllText(aliasPath, aliases.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Renamed {changes.Length} monster templates and preserved their drop resource keys.");

internal sealed record MonsterRename(int Index, string OriginalName, string CurrentName);
