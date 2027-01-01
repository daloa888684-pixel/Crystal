using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Server.MirObjects;

public partial class NPCScript
{
    [ThreadStatic] private static List<NPCScript> loading;
    private List<Action> registrations;
    private bool invalidLines, validate;
    private List<NPCScript> newReferences;

    private NPCScript(NPCScript current)
    {
        ScriptID = current.ScriptID;
        LoadedObjectID = current.LoadedObjectID;
        FileName = current.FileName;
        Type = current.Type;
        registrations = [];
    }

    private static string SourcePath(string name) =>
        Path.GetFullPath(Path.Combine(Settings.NPCPath, name + ".txt"));

    private void Compile(bool reload, bool readGoods)
    {
        if (Type == NPCScriptType.QuestMission) return;
        string path = SourcePath(FileName);
        if (!File.Exists(path))
        {
            if (reload || Type == NPCScriptType.Called) throw new FileNotFoundException("找不到当前脚本。", path);
            MessageQueue.Enqueue($"脚本报错｜{path}｜找不到脚本文件");
            if (readGoods) LoadGoods();
            return;
        }

        Stage(reload, next =>
        {
            var lines = next.ReadScriptLines(path, requireReferences: next.validate);
            if (Type is NPCScriptType.AutoPlayer or NPCScriptType.AutoMonster or NPCScriptType.Robot)
                next.ParseDefault(lines);
            else
                next.ParseScript(lines);
            next.ParseGomTriggerPages(lines);
            next.UpdateEtFlowPages(lines);
        }, next =>
        {
            if (readGoods) LoadGoods();

            next.CommitRegistrations();
            Types = next.Types;
            UsedTypes = next.UsedTypes;
            Goods = next.Goods;
            CraftGoods = next.CraftGoods;
            NPCPages = next.NPCPages;
            NPCSections = next.NPCSections;
            etFlowLines = next.etFlowLines;
            etFlowPages.Clear();
        });
    }

    // 暂存页、商店和触发点。嵌套调用继承严格校验，失败只撤销这次新登记的引用。
    private void Stage(bool reload, Action<NPCScript> parse, Action<NPCScript> commit)
    {
        loading ??= [];
        var parent = loading.LastOrDefault();
        var next = new NPCScript(this)
        {
            validate = reload || parent?.validate == true,
            newReferences = [],
        };
        loading.Add(next);
        try
        {
            parse(next);
            if (next.validate && next.invalidLines)
                throw new InvalidDataException("脚本中有错误，请查看原文件及行号。");
            commit(next);
            if (parent != null)
            {
                parent.newReferences.AddRange(next.newReferences);
                if (!reload && Type == NPCScriptType.Called) parent.newReferences.Add(this);
            }
        }
        catch
        {
            foreach (var reference in next.newReferences)
                if (Envir.Scripts.GetValueOrDefault(reference.ScriptID) == reference)
                    Envir.Scripts.Remove(reference.ScriptID);
            throw;
        }
        finally
        {
            loading.RemoveAt(loading.Count - 1);
        }
    }

    private void CommitRegistrations()
    {
        switch (Type)
        {
            case NPCScriptType.AutoPlayer:
                Envir.CustomCommands.Clear();
                foreach (var info in Envir.MapInfoList) info.ActiveCoords.Clear();
                break;
            case NPCScriptType.AutoMonster:
                foreach (var info in Envir.MonsterInfoList)
                    info.HasSpawnScript = info.HasDieScript = false;
                break;
            case NPCScriptType.Robot:
                Robot.Clear();
                break;
            case NPCScriptType.Normal when NPCObject.Get(LoadedObjectID) is { } npc:
                foreach (var quest in npc.Quests)
                {
                    if (quest.FinishNpcIndex == LoadedObjectID) quest.FinishNpcIndex = 0;
                    if (quest.NpcIndex == LoadedObjectID) quest.NpcIndex = 0;
                }
                npc.Quests.Clear();
                npc.Speech.Clear();
                break;
        }
        foreach (var register in registrations) register();
    }

    // 不只看本次读取的文件。热重载指向已经装载的子脚本时也需要检查其引用。
    internal static NPCScript ResolveCall(string name)
    {
        string path = SourcePath(name);
        if (!File.Exists(path))
        {
            ScriptPoint.Reject($"找不到 CALL 脚本「{name}」");
            return null;
        }
        if (loading is { Count: > 0 } && loading.Any(x => SourcePath(x.FileName).Equals(path, StringComparison.OrdinalIgnoreCase)))
            return RejectCycle(loading.Select(x => x.FileName).Append(name));

        System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
        string key = Path.GetRelativePath(Settings.NPCPath, path)[..^4];
        var target = GetOrAdd(0, key, NPCScriptType.Called);
        if (loading is not { Count: > 0 }) return target;

        var parents = new Dictionary<int, NPCScript> { [target.ScriptID] = null };
        var queue = new Queue<NPCScript>();
        queue.Enqueue(target);
        while (queue.TryDequeue(out var next))
        {
            if (loading.Any(x => x.ScriptID == next.ScriptID ||
                SourcePath(x.FileName).Equals(SourcePath(next.FileName), StringComparison.OrdinalIgnoreCase)))
            {
                var chain = new Stack<string>();
                for (var item = next; item != null; item = parents[item.ScriptID]) chain.Push(item.FileName);
                return RejectCycle(loading.Select(x => x.FileName).Concat(chain));
            }
            foreach (int id in next.NPCPages.SelectMany(page => page.ScriptCalls))
                if (Envir.Scripts.TryGetValue(id, out var child) && parents.TryAdd(id, next))
                    queue.Enqueue(child);
        }
        return target;
    }

    private static NPCScript RejectCycle(IEnumerable<string> chain)
    {
        ScriptPoint.Reject("CALL 循环引用：" + string.Join(" → ", chain));
        return null;
    }

    /// <summary>认不出的行像是在收东西（TAKE 开头，或者写着减号），执行到这里要停下，不能跳过去接着给。</summary>
    private static bool LooksLikeCost(string text)
    {
        string[] words = text.Split([' ', '\t'], 4, StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && (words[0].StartsWith("TAKE", StringComparison.OrdinalIgnoreCase) || words.Skip(1).Take(2).Contains("-"));
    }

    private void InvalidEntry(ScriptPoint source, string reason)
    {
        invalidLines = true;
        source.Report(reason);
    }

    private void ParseCommand(NPCSegment segment, List<NPCActions> actions, string text, ScriptPoint source)
    {
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith("//", StringComparison.Ordinal)) return; //只有空格的行、说明
        using var location = source.Enter(text);
        int previous = actions?.Count ?? segment.CheckList.Count;
        try
        {
            if (actions != null)
            {
                segment.ParseAct(actions, text);
                if (actions.Count == previous && !ScriptPoint.Rejected) ScriptPoint.Current.Report("没有这个命令，或者后面少写了，这一行不执行");
                if (actions.Count == previous && LooksLikeCost(text)) actions.Add(new NPCActions(ActionType.InvalidCost));
            }
            else
            {
                segment.ParseCheck(text);
                if (segment.CheckList.Count == previous) //不能悄悄丢掉，丢了就等于成立
                {
                    if (!ScriptPoint.Rejected) ScriptPoint.Current.Report("没有这个判断，或者后面少写了，这一行按不成立算");
                    segment.CheckList.Add(new NPCChecks(CheckType.Invalid));
                }
            }
        }
        catch (Exception ex)
        {
            ScriptPoint.Reject($"无法解析这一行：{ex.Message}");
            if (actions == null) segment.CheckList.RemoveRange(previous, segment.CheckList.Count - previous);
            else
            {
                actions.RemoveRange(previous, actions.Count - previous);
                string command = ScriptPoint.Current.Command.ToUpperInvariant();
                // 解析参数阶段也可能失败，不能让收取步骤消失。
                if (command.StartsWith("TAKE", StringComparison.Ordinal) || command is "减货币" or
                    "CHANGEEXP" or "GAMEGOLDEX" || CurrencySystem.IsLegacyCode(command))
                    actions.Add(new NPCActions(ActionType.InvalidCost));
            }
        }
        if (!ScriptPoint.Rejected) return;
        invalidLines = true;
        if (actions == null && segment.CheckList.Count == previous)
            segment.CheckList.Add(new NPCChecks(CheckType.Invalid));
    }

    /// <summary>几个触发页跳到同一页时，那一页只登记一份，免得触发一次执行好几遍。</summary>
    private void AddLinkedPages(IEnumerable<NPCPage> pages)
    {
        foreach (NPCPage page in pages)
            if (_pageIndex?.Known.Add(page.Key) ?? !NPCPages.Any(known => string.Equals(known.Key, page.Key, StringComparison.OrdinalIgnoreCase)))
                NPCPages.Add(page);
    }

    private void ParseDefault(List<string> lines)
    {
        var headers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var events = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++)
        {
            string header = lines[i].TrimEnd();
            if (!header.StartsWith("[@_", StringComparison.Ordinal) &&
                !header.Trim().StartsWith("[@SoftClose]", StringComparison.OrdinalIgnoreCase)) continue;
            var source = EntrySource(lines, i, header);
            using var location = source.Enter();
            if (!headers.Add(header))
            {
                source.Report("这个触发页前面已经写过，只用前面那一处");
                continue;
            }
            try
            {
                if (!PrepareEvent(header, out var key, out var bind))
                {
                    invalidLines = true;
                    continue;
                }
                var pages = ParsePages(lines, header, literalKey: true);
                pages[0].Key = key;
                // 名字和编号两种写法指同一只怪时，两页都要执行。别的页先跳过来登记过的，不再登记。
                if (!events.Add(key)) NPCPages.Add(pages[0]);
                AddLinkedPages(pages);
                if (bind != null) registrations.Add(bind);
            }
            catch (Exception ex)
            {
                invalidLines = true;
                ScriptPoint.Reject($"事件页载入失败，已跳过：{ex.Message}");
            }
        }
    }

    private static string EventArgument(string header)
    {
        int start = header.IndexOf('(');
        int end = header.LastIndexOf(')');
        return start >= 0 && end > start ? header[(start + 1)..end].Trim() : "";
    }

    private bool PrepareEvent(string header, out string key, out Action bind)
    {
        key = header;
        bind = null;
        bool Starts(string eventName) => header.StartsWith("[@_" + eventName, StringComparison.OrdinalIgnoreCase);
        if (Type == NPCScriptType.AutoPlayer && Starts("MAPCOORD"))
        {
            var args = EventArgument(header).Split(',', StringSplitOptions.TrimEntries);
            if (args.Length != 3 || !int.TryParse(args[1], out int x) || !int.TryParse(args[2], out int y))
                return ScriptPoint.Reject("地图坐标格式错误，应写地图文件名、横坐标、纵坐标");
            var map = Envir.MapList.FirstOrDefault(m => string.Equals(m.Info.FileName, args[0], StringComparison.OrdinalIgnoreCase));
            if (map == null) return ScriptPoint.Reject($"找不到地图「{args[0]}」");
            if (x < 0 || y < 0 || x >= map.Width || y >= map.Height)
                return ScriptPoint.Reject($"坐标 ({x},{y}) 超出地图 {map.Info.FileName} 的范围");
            key = $"[@_MapCoord({map.Info.FileName},{x},{y})]";
            bind = () =>
            {
                var point = new Point(x, y);
                if (!map.Info.ActiveCoords.Contains(point)) map.Info.ActiveCoords.Add(point);
            };
        }
        else if (Type == NPCScriptType.AutoPlayer && Starts("CUSTOMCOMMAND"))
        {
            string command = EventArgument(header);
            if (command.Length == 0) return ScriptPoint.Reject("自定义命令名不能为空");
            bind = () => Envir.CustomCommands.Add(command);
        }
        else if (Type == NPCScriptType.AutoMonster && (Starts("SPAWN") || Starts("DIE")))
        {
            string value = EventArgument(header);
            var monster = int.TryParse(value, out int id) ? Envir.GetMonsterInfo(id) : NPCSegment.FindGomMonsterInfo(value);
            if (monster == null) return ScriptPoint.Reject($"找不到怪物「{value}」");
            bool spawn = Starts("SPAWN");
            key = $"[@_{(spawn ? "SPAWN" : "DIE")}({monster.Index})]";
            bind = () =>
            {
                if (spawn) monster.HasSpawnScript = true;
                else monster.HasDieScript = true;
            };
        }
        else if (Type == NPCScriptType.Robot && Starts("TIME("))
        {
            if (!Robot.TryRead(header, out var rule))
                return ScriptPoint.Reject("定时页格式或数值非法，请检查月、日、时、分和星期");
            bind = () => Robot.Register(rule);
        }
        return true;
    }
}
