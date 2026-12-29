using Server;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1434, "死亡期间的对话和复活入口")]
    public static Task<string> QuestDialogue(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestDialogue));

    internal static void RulesQuestDialogue(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var script = world.DefaultNPC;
        uint id = script.LoadedObjectID;
        Directory.CreateDirectory(Settings.ConfigPath);
        File.WriteAllLines(MainButtons.IniPath, ["[MainButtons]", "Enabled=True", "ClickCooldown=0",
            "[Button1]", "Name=普通", "Page=@_Client", "[Button2]", "Name=复活", "Page=@_Return", "AllowDead=True"]);
        MainButtons.Load();

        void ProcessNext()
        {
            var action = p.ActionList.First(a => a.Type == DelayedType.NPC && !a.FlaggedToRemove);
            p.ActionList.Remove(action);
            p.Process(action);
        }
        void Open()
        {
            p.Dead = false;
            p.Account.Gold = 0;
            MainButtons.Click(p, "普通");
            ProcessNext();
            Check.That(p.NPCPage?.Key.Equals("[@_Client]", StringComparison.OrdinalIgnoreCase) == true, "没有打开普通按钮页");
        }
        void Input() => typeof(MirConnection).GetMethod("NPCConfirmInput", QuestCase.Inner)!.Invoke(p.Connection,
            [new ClientPackets.NPCConfirmInput { NPCID = id, PageName = "[@@Reply]", Value = "验收" }]);

        t.Run("存活时普通翻页和填字", () =>
        {
            Open();
            p.CallDefaultNPC("[@Next]");
            Check.That(p.Account.Gold == 11, "没有执行普通页");
            Open();
            p.CallDefaultNPC("[@@Reply]");
            Input();
            Check.That(p.Account.Gold == 13 && !p.NPCData.ContainsKey("NPCInputStr"), "没有执行填字页");
        });
        t.Run("倒下时旧按钮页停止", () =>
        {
            Open();
            p.Dead = true;
            p.CallDefaultNPC("[@Next]");
            Check.That(p.Account.Gold == 0, "旧选项仍生效");
        });
        t.Run("倒下时填字不执行也不留下输入", () =>
        {
            Open();
            p.CallDefaultNPC("[@@Reply]");
            p.Dead = true;
            Input();
            Check.That(p.Account.Gold == 0 && !p.NPCData.ContainsKey("NPCInputStr"), "填字仍生效或残留");
        });
        t.Run("任务脚本的旧页停止", () =>
        {
            var mission = (NPCScript)typeof(Envir).GetField("QuestMissionNPC", QuestCase.Inner)!.GetValue(world)!;
            new QuestMissionSettings(true, "委托", "[@委托]\n#SAY\n<继续/@Next>\n[@Next]\n#ACT\nGIVEGOLD 25\n").Save();
            typeof(NPCScript).GetMethod("ReloadQuestMission", QuestCase.Inner)!.Invoke(mission, null);
            void Show()
            {
                p.Dead = false;
                p.Account.Gold = 0;
                typeof(NPCScript).GetMethod("TryOpenQuestMission", QuestCase.Inner)!.Invoke(mission, [p, new[] { "任务脚本", "委托" }]);
                Check.That(p.NPCScriptID == mission.ScriptID, "任务页没有打开");
            }
            Show();
            p.CallDefaultNPC("[@Next]");
            Check.That(p.Account.Gold == 25, "任务页原有选项无效");
            Show();
            p.Dead = true;
            p.CallDefaultNPC("[@Next]");
            Check.That(p.Account.Gold == 0, "任务页选项仍生效");
        });
        t.Run("无来源的待执行页停止", () =>
        {
            Open();
            p.Dead = true;
            p.Process(new DelayedAction(DelayedType.NPC, world.Time, id, script.ScriptID, "[@Next]"));
            Check.That(p.Account.Gold == 0, "无来源的待执行页仍生效");
        });
        t.Run("有来源的延时等复活后执行", () =>
        {
            Open();
            var action = new DelayedAction(DelayedType.NPC, world.Time, id, script.ScriptID, "[@Next]");
            typeof(DelayedAction).GetField("ScriptOrigin", QuestCase.Inner)!.SetValue(action, p.NPCPage);
            p.Dead = true;
            p.Process(action);
            Check.That(p.Account.Gold == 0 && p.ActionList.Contains(action) && !action.FlaggedToRemove, "延时没等复活");
            p.Dead = false;
            ProcessNext();
            Check.That(p.Account.Gold == 11, "复活后没执行");
        });
        t.Run("无文字的死亡触发保留旧窗口但不放行", () =>
        {
            Open();
            var page = p.NPCPage;
            p.Dead = true;
            p.CallDefaultNPC(DefaultNPCType.Die);
            ProcessNext();
            Check.That(p.Account.Gold == 3 && p.NPCPage == page, "死亡触发没执行或换了页");
            p.CallDefaultNPC("[@Next]");
            Check.That(p.Account.Gold == 3, "旧页跟着放行了");
        });
        t.Run("允许死亡使用的按钮和后续页", () =>
        {
            Open();
            p.Dead = true;
            MainButtons.Click(p, "普通");
            Check.That(!p.ActionList.Any(a => a.Type == DelayedType.NPC), "普通按钮重新排队");
            MainButtons.Click(p, "复活");
            ProcessNext();
            p.CallDefaultNPC("[@Confirm]");
            p.CallDefaultNPC("[@Done]");
            Check.That(p.Account.Gold == 17, "死亡按钮的后续页失效");
        });
        t.Run("存活时已排队的按钮不继承死亡许可", () =>
        {
            Open();
            MainButtons.Click(p, "复活");
            p.Dead = true;
            ProcessNext();
            Check.That(p.NPCPage?.Key.Equals("[@_Client]", StringComparison.OrdinalIgnoreCase) == true, "旧动作换掉了窗口");
        });
        t.Run("复活页的当场跳转和填字", () =>
        {
            Open();
            p.Dead = true;
            MainButtons.Click(p, "复活");
            ProcessNext();
            p.CallDefaultNPC("[@Jump]");
            p.CallDefaultNPC("[@@Reply]");
            Input();
            Check.That(p.Account.Gold == 13 && !p.NPCData.ContainsKey("NPCInputStr"), "当场跳转或填字失效");
        });
        t.Run("死亡事件的复活选项", () =>
        {
            Open();
            p.Dead = true;
            Check.That(script.CallTrigger(p, "[@PlayDie]"), "未找到死亡触发");
            p.CallDefaultNPC("[@Done]");
            Check.That(p.Account.Gold == 17, "死亡事件选项失效");
        });
    }, """
        [@_Client]
        #SAY
        <继续/@Next> <输入/@@Reply>
        [@Next]
        #ACT
        GIVEGOLD 11
        [@@Reply]
        #ACT
        GIVEGOLD 13
        [@_Die]
        #ACT
        GIVEGOLD 3
        [@_Return]
        #SAY
        <复活/@Confirm> <填写/@Jump>
        [@Jump]
        #ACT
        GOTO @Ask
        [@Ask]
        #SAY
        <输入/@@Reply>
        [@Confirm]
        #SAY
        <确定/@Done>
        [@Done]
        #ACT
        GIVEGOLD 17
        [@PlayDie]
        #SAY
        <复活/@Done>
        """);
}
