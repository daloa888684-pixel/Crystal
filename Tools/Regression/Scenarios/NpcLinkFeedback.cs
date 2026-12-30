using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private static void CheckFeedback(Envir world, string report, Action<PlayerObject, IEnumerable<Packet>, List<string>> run)
    {
        WithRuntimeConnection(connection =>
        {
            const int size = 24;
            typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, 100000L);
            var map = new Map(new MapInfo { Index = 97, FileName = "qa-feedback" })
                { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
            for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
                map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
            var nodes = new LinkedList<MapObject>();
            var player = new PlayerObject
            {
                Info = new CharacterInfo { Index = 33, Name = "QaFeedback", Level = 19, Class = MirClass.Taoist, Heroes = [], AccountInfo = new AccountInfo() },
                Stats = new Stats { [Stat.HP] = 2000, [Stat.MP] = 1536, [Stat.MinSC] = 24, [Stat.MaxSC] = 24 },
                CurrentMap = map, CurrentLocation = new Point(10, 12), Connection = connection
            };
            player.Info.Player = player;
            player.Info.Mount = new MountInfo(player);
            player.Account = player.Info.AccountInfo;
            player.Report = new Reporting(player);
            player.HP = 2000;
            player.Node = nodes.AddLast(player);
            map.AddObject(player);
            var sent = (IEnumerable<Packet>)connection.GetType().GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(connection)!;
            var rows = new List<string>();
            run(player, sent, rows);
            File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
        });
    }

    private static async Task<string> FeedbackReport(string root, string evidence, CancellationToken token, string name, int count)
    {
        var path = Path.Combine(evidence, name);
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-" + name);
        var lines = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        var failed = lines.Where(line => !line.StartsWith("通过 ")).ToArray();
        Check.That(lines.Length == count && failed.Length == 0, $"{lines.Length}/{count}，{string.Join("；", failed)}");
        return $"{lines.Length} 项通过";
    }

    [Scenario(1495, "NPC 链接缺页提示和精炼取回时间")]
    public static Task<string> NpcLinkFeedback(string root, string evidence, CancellationToken token) =>
        FeedbackReport(root, evidence, token, nameof(NpcLinkFeedback), 24);

    internal static void RulesNpcLinkFeedback(Envir world, string report) => CheckFeedback(world, report, (p, sent, rows) =>
    {
        const uint id = 808;
        Directory.CreateDirectory(Settings.NPCPath);
        File.WriteAllLines(Path.Combine(Settings.EnvirPath, "QaLinks.txt"),
        [
            "[@Main]", "#SAY", "验收", "<没写/@QaAbsent>", "<下一页/@QaValid>", "<修理/@Repair>",
            "<带参/@QaArgs,7>", "<空白/@QaBlank>", "<Text|x=2|y=4|text=查看|link=@QaLayout>", "<执行/@QaAct>",
            "#IF", "CHECK [180] 1", "#SAY", "<未显示/@QaChoice>", "#ELSESAY", "<已显示/@QaChoice>", "<退出/@exit>", "<关闭/@close>",
            "[@QaAct]", "#ACT", "SET [181] 1", "[@QaValid]", "#SAY", "已经打开",
            "[@QaArgs]", "#SAY", "收到参数", "[@QaBlank]"
        ]);
        File.WriteAllText(Path.Combine(Settings.NPCPath, "QaDialog.txt"), "#INSERT [QaLinks.txt]");
        var script = NPCScript.GetOrAdd(id, "QaDialog", NPCScriptType.Normal);
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        void Click(string key)
        {
            script.Call(p, id, NPCScript.MainKey);
            Check.That(p.NPCPage?.Key == NPCScript.MainKey, "主页没有打开");
            script.Call(p, id, key);
        }
        var log = MessageQueue.Instance.MessageLog;
        int Hints() => sent.OfType<S.Chat>().Count(m => m.Message == "这个功能还没开");
        int Errors() => log.Count(m => m.Contains("脚本报错") && m.Contains("QaLinks.txt"));
        void Missing(string key, int line, int newErrors = 1)
        {
            int hints = Hints(), errors = Errors(), responses = sent.OfType<S.NPCResponse>().Count();
            Click(key);
            Check.That(sent.OfType<S.NPCResponse>().Count() == responses + 2 &&
                sent.OfType<S.NPCResponse>().Last().Page.Contains("验收") && p.NPCPage.Key == NPCScript.MainKey, "旧页未保留");
            Check.That(Hints() == hints + 1 && Errors() == errors + newErrors && log.Any(m =>
                m.Contains("QaLinks.txt") && m.Contains($"第 {line} 行") && m.Contains(key, StringComparison.OrdinalIgnoreCase)),
                $"提示 {Hints() - hints}，报错 {Errors() - errors}，{log.LastOrDefault()}");
        }
        Run("缺页追到引用原行", () => Missing("[@qaabsent]", 4));
        Run("空白页", () => Missing("[@QaBlank]", 8));
        Run("再次点击照常提示，原行只报一次", () => Missing("[@QABlank]", 8, 0));
        Run("排版按钮", () => Missing("[@QaLayout]", 9));
        Run("只报已展示的分支", () => Missing("[@QaChoice]", 16));
        Run("页表中没有此项", () =>
        {
            script.NPCPages.RemoveAll(page => page.Key.Equals("[@QaAbsent]", StringComparison.OrdinalIgnoreCase));
            Missing("[@QAABSENT]", 4, 0);
        });
        int hints = Hints(), errors = Errors();
        void Quiet() => Check.That(Hints() == hints && Errors() == errors, "普通缺页误报");
        void CheckClosed(string key)
        {
            int replies = sent.OfType<S.NPCResponse>().Count();
            Click(key);
            Check.That(sent.OfType<S.NPCResponse>().Count() == replies + 2 &&
                sent.OfType<S.NPCResponse>().Last().Page.Count == 0 && p.NPCSpeech.Count == 0, "窗口没有收起");
            Quiet();
        }
        Run("退出收起窗口", () => CheckClosed("[@exit]"));
        Run("默认关闭收起窗口", () => CheckClosed("[@cLoSe]"));
        Run("脚本指定关闭页", () =>
        {
            File.WriteAllLines(Path.Combine(Settings.NPCPath, "QaCustomClose.txt"),
                ["[@Main]", "#SAY", "<结束/@Close>", "[@CLOSE]", "#SAY", "自定结束语", "#ACT", "SET [182] 1"]);
            var custom = NPCScript.GetOrAdd(id + 1, "QaCustomClose", NPCScriptType.Normal);
            custom.Call(p, id + 1, NPCScript.MainKey);
            custom.Call(p, id + 1, "[@close]");
            Check.That(p.Info.Flags[182] && sent.OfType<S.NPCResponse>().Last().Page.Contains("自定结束语"),
                "自定页的动作或对白未保留");
            Quiet();
        });
        Run("空页内置修理", () =>
        {
            Click(NPCScript.RepairKey);
            Check.That(sent.OfType<S.NPCRepair>().Any(), "没有打开修理");
            Quiet();
        });
        Run("正常页", () => { Click("[@QaValid]"); Check.That(p.NPCSpeech.Contains("已经打开"), "页未显示"); Quiet(); });
        Run("带参数页", () => { Click("[@QaArgs,7]"); Check.That(p.NPCSpeech.Contains("收到参数"), "参数页未显示"); Quiet(); });
        Run("只执行动作", () => { Click("[@QaAct]"); Check.That(p.Info.Flags[181], "动作未执行"); Quiet(); });
        Run("内部延时页", () =>
        {
            script.Call(p, id, NPCScript.MainKey);
            p.NPCDelayed = true;
            script.Call(p, id, "[@QaBlank]");
            Quiet();
        });
        // 聊天命令先经过任务入口。独立检查沿用本场景没有任务页的脚本。
        typeof(Envir).GetField("QuestMissionNPC", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(world, script);
        void Countdown(string command, ServerTextKeys message, int ms, int seconds)
        {
            int before = sent.Count();
            p.GroupMembers = [p];
            p.SpecialMode |= SpecialItemMode.Teleport | SpecialItemMode.Probe;
            p.LastRecallTime = p.LastProbeTime = p.LastTeleportTime = world.Time + ms;
            p.Chat(command);
            string text = sent.Skip(before).OfType<S.Chat>().Single().Message;
            Check.That(text == GameLanguage.ServerTextMap.GetLocalization(message, seconds), text);
        }
        Run("队伍召回最后一毫秒", () => Countdown("@GROUPRECALL", ServerTextKeys.CannotRecallForSeconds, 1, 1));
        Run("队员召回一秒多", () => Countdown("@RECALLMEMBER", ServerTextKeys.CannotRecallSeconds, 1001, 2));
        Run("传送剩整秒", () => Countdown("@MOVE", ServerTextKeys.CannotTeleportSecondsLeft, 1000, 1));
        Run("探测最后一毫秒", () => Countdown("@FIND", ServerTextKeys.CannotSearchSeconds, 1, 1));

        var weapon = new UserItem(new ItemInfo { Type = ItemType.Weapon, Name = "验收武器", Index = 871, StackSize = 1 })
            { UniqueID = 719, Count = 1 };
        p.Info.CurrentRefine = weapon;
        void Wait(int ms, string expected)
        {
            p.Info.CollectTime = world.Time + ms;
            int before = sent.Count();
            p.CollectRefine();
            var text = sent.Skip(before).OfType<S.Chat>().Single().Message;
            Check.That(text.Contains(expected) && !sent.OfType<S.NPCCollectRefine>().Last().Success &&
                p.Info.CurrentRefine == weapon && !p.Info.Inventory.Contains(weapon), $"剩余 {ms}，{text}");
        }
        Run("四秒向上取整", () => Wait(3001, "4 秒"));
        Run("最后一毫秒", () => Wait(1, "1 秒"));
        Run("接近一分钟", () => Wait(59999, "60 秒"));
        Run("满一分钟", () => Wait(60000, GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.ItemReadyInMinutes, weapon.FriendlyName, 1)));
        Run("到点原物取回", () =>
        {
            p.Info.CollectTime = world.Time;
            p.CollectRefine();
            Check.That(sent.OfType<S.NPCCollectRefine>().Last().Success && p.Info.CurrentRefine == null &&
                p.Info.CollectTime == 0 && p.Info.Inventory.Single(x => x?.UniqueID == 719) == weapon, "原武器未归还");
        });
        Run("只取回一次", () =>
        {
            p.CollectRefine();
            Check.That(sent.OfType<S.NPCCollectRefine>().Count(m => m.Success) == 1 &&
                p.Info.Inventory.Count(x => x?.UniqueID == 719) == 1, "武器数量不对");
        });
    });
}
