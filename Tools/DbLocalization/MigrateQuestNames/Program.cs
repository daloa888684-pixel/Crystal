using System.Text.Json;
using Server.MirEnvir;

if (args.Length != 2) throw new ArgumentException("Usage: MigrateQuestNames <board> <quest-plan.json>");
var plan = JsonSerializer.Deserialize<QuestRename[]>(File.ReadAllText(args[1]))
    ?? throw new InvalidDataException("Missing quest rename plan.");
var byIndex = plan.ToDictionary(row => row.Index);
Environment.CurrentDirectory = Path.GetFullPath(args[0]);
var database = Envir.Edit;
if (!database.LoadDB()) throw new InvalidDataException("Server.MirDB");
if (plan.Length != database.QuestInfoList.Count) throw new InvalidDataException("The plan must cover the quest table.");

foreach (var quest in database.QuestInfoList)
{
    if (!byIndex.TryGetValue(quest.Index, out QuestRename row) || row.FileName != quest.FileName ||
        row.OriginalName != quest.Name || row.OriginalGroup != quest.Group ||
        string.IsNullOrWhiteSpace(row.CurrentName) || string.IsNullOrWhiteSpace(row.CurrentGroup))
        throw new InvalidDataException($"Quest record not matched: {quest.Index}, {quest.FileName}, {quest.Name}.");
}

foreach (var quest in database.QuestInfoList)
{
    var row = byIndex[quest.Index];
    quest.Name = row.CurrentName;
    quest.Group = row.CurrentGroup;
}
database.SaveDB();
Console.WriteLine($"Updated {plan.Length} quest names and groups at the existing indexes and script paths.");

internal sealed record QuestRename(int Index, string FileName, string OriginalName, string CurrentName,
    string OriginalGroup, string CurrentGroup);
