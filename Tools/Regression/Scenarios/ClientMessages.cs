using System.Net;
using System.Net.Sockets;
using Client.MirControls;
using Client.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(274, "客户端消息与频道显示")]
    public static async Task<string> ClientMessages(string root, string evidence, CancellationToken token)
    {
        List<string> rows = [];
        void Note(string name, bool ok) => rows.Add((ok ? "通过 " : "失败 ") + name);
        bool direction = Packet.IsServer;
        try
        {
            Packet.IsServer = false;
            await VerifyClientQueue(Note, token);
            VerifyMessageFrames(Note);
            VerifyChatText(Note);
            Packet.IsServer = true;
            VerifyItemReferences(Note);
        }
        finally
        {
            Network.Disconnect();
            MirScene.ActiveScene = null;
            Packet.IsServer = direction;
        }

        await VerifyMessageChannels(root, evidence, Note, token);
        File.WriteAllLines(Path.Combine(evidence, "频道核对.txt"), rows);
        int bad = rows.Count(row => !row.StartsWith("通过 "));
        Check.That(bad == 0, $"消息核对 {rows.Count} 项中未通过 {bad} 项");
        return $"按序核对 {rows.Count} 项接收、显示、物品和会话状态";
    }

    private static async Task VerifyClientQueue(Action<string, bool> note, CancellationToken token)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        Client.Settings.Port = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
        Client.CMain.Errors.Clear();
        MirMessageBox.Shown = 0;
        List<long> seen = [];
        List<long> completed = [];
        MirScene.ActiveScene = new MirScene
        {
            ProcessPacket = packet =>
            {
                long id = ((S.KeepAlive)packet).Time;
                seen.Add(id);
                if (id == 2) throw new IOException("模拟显示层读取失败");
                completed.Add(id);
            }
        };
        Network.Connect();
        Network.Process();
        using var sender = await listener.AcceptTcpClientAsync(token);
        Network.Connected = true;
        NetworkStream stream = sender.GetStream();
        static byte[] Frame(int id) => new S.KeepAlive { Time = id }.GetPacketBytes().ToArray();
        async Task Pump(int goal)
        {
            long end = Environment.TickCount64 + 3000;
            while (Network.Connected && seen.Count < goal && Environment.TickCount64 < end)
            {
                Network.Process();
                await Task.Delay(5, token);
            }
        }
        await stream.WriteAsync(Frame(1).Concat(Frame(2)).Concat(Frame(3)).ToArray(), token);
        await Pump(3);
        note("同批顺序", completed.SequenceEqual([1L, 3L]) && seen.SequenceEqual([1L, 2L, 3L]));
        note("会话连续", Network.Connected && MirMessageBox.Shown == 0);
        for (int i = 4; i <= 23 && Network.Connected; i++)
        {
            await stream.WriteAsync(Frame(i), token);
            await Pump(i);
        }
        var expected = Enumerable.Range(1, 23).Select(i => (long)i).ToArray();
        note("后续二十条", completed.SequenceEqual(expected.Where(i => i != 2)) && seen.SequenceEqual(expected));
        note("消息类型及原因", Client.CMain.Errors.Count(s => s.Contains("KeepAlive") && s.Contains("模拟显示层")) == 1);
        if (Network.Connected)
        {
            MirScene.ActiveScene.ProcessPacket = packet =>
            {
                seen.Add(((S.KeepAlive)packet).Time);
                Network.Disconnect();
            };
            await stream.WriteAsync(Frame(24).Concat(Frame(25)).ToArray(), token);
            await Pump(24);
        }
        note("换连接停止旧消息", seen.Count == 24 && seen[^1] == 24 && !Network.Connected);
        Network.Disconnect();
    }

    private static void VerifyItemReferences(Action<string, bool> note)
    {
        WithRuntimeConnection(connection =>
        {
            var actor = new Server.MirObjects.PlayerObject
            {
                Info = new Server.MirDatabase.CharacterInfo { AccountInfo = new Server.MirDatabase.AccountInfo() },
                Connection = connection
            };
            actor.Account = actor.Info.AccountInfo;
            UserItem item = TestItem();
            actor.Info.Inventory[0] = item;
            var link = new ChatItem { Grid = MirGridType.Inventory, UniqueID = item.UniqueID, Title = "验收/物品" };
            var format = actor.GetType().GetMethod("ProcessChatItems",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            string Build(string text, List<ChatItem>? items) =>
                (string)format.Invoke(actor, [text, new List<Server.MirObjects.PlayerObject>(), items])!;
            string rendered = $"<{item.FriendlyName}/{item.UniqueID}>";
            note("未附物品", Build("对照 <一/二>", null) == "对照 ＜一/二＞");
            note("仅文本编号", Build(rendered, []) == $"＜{item.FriendlyName}/{item.UniqueID}＞");
            note("背包物品", Build("前<验收/物品>后", [link]) == "前" + rendered + "后");
            note("图文混排", Build("<验收/物品>中<甲/乙>后", [link]) == rendered + "中＜甲/乙＞后");
            note("保留符号", Build("1 < 2 和 <名称>", []) == "1 < 2 和 <名称>");
            actor.Connection = null!;
        });
    }

    private static async Task VerifyMessageChannels(string root, string evidence, Action<string, bool> note, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "频道"));
        await lab.Start(port, token, "client-display");
        using var first = await Join(1, port, true, token);
        using var second = await Join(2, port, true, token);
        await second.Send(new C.SwitchGroup { AllowGroup = true }, token);
        await second.Expect<S.SwitchGroup>(token, reply => reply.AllowGroup);
        await first.Send(new C.AddMember { Name = second.Name }, token);
        await second.Expect<S.GroupInvite>(token, p => p.Name == first.Name);
        await second.Send(new C.GroupInvite { AcceptInvite = true }, token);
        await first.Expect<S.AddMember>(token, p => p.Name == second.Name);

        await first.Chat("@CREATEGUILD QaChannel", token);
        await first.Expect<S.GuildStatus>(token, p => p.GuildName == "QaChannel");
        await second.Chat("@ALLOWGUILD", token);
        await second.Ping(token);
        await first.Send(new C.EditGuildMember { Name = second.Name }, token);
        await second.Expect<S.GuildInvite>(token, p => p.Name == "QaChannel");
        await second.Send(new C.GuildInvite { AcceptInvite = true }, token);
        await second.Expect<S.GuildStatus>(token, p => p.GuildName == "QaChannel");

        var sword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
        var link = new ChatItem { Grid = MirGridType.Inventory, UniqueID = sword.UniqueID, Title = "验收木剑" };
        async Task Show(string prefix, string label, ChatType type)
        {
            await first.Send(new C.Chat { Message = prefix + label + "<验收木剑>", LinkedItems = [link] }, token);
            string text = type is ChatType.Group or ChatType.Normal
                ? (await second.Expect<S.ObjectChat>(token, p => p.Type == type && p.Text.Contains(label))).Text
                : (await second.Expect<S.Chat>(token, p => p.Type == type && p.Message.Contains(label))).Message;
            var links = RegexFunctions.ItemLinks(text).ToList();
            note(label, links.Count == 1 && links[0].Id == sword.UniqueID &&
                RegexFunctions.CleanChatString(text).EndsWith(label + links[0].Name, StringComparison.Ordinal));
        }
        await Show("", "附近", ChatType.Normal);
        var data = await second.Expect<S.NewChatItem>(token, p => p.Item.UniqueID == sword.UniqueID);
        note("物品模板", data.Item.ItemIndex == sword.ItemIndex);
        await Show("/" + second.Name + " ", "私聊", ChatType.WhisperIn);
        await Show("!!", "组队", ChatType.Group);
        await Show("!~", "行会", ChatType.Guild);
        await Task.Delay(2200, token);
        await Show("!", "喊话", ChatType.Shout);
        foreach (string scope in new[] { "map", "server" })
        {
            await lab.RequestConfiguration(port, "display-" + scope, "QA-DISPLAY-" + scope, token);
            if (scope == "map") await Show("!", "地图喇叭", ChatType.Shout2);
            else await Show("!", "全服喇叭", ChatType.Shout3);
        }
        await first.Chat("频道核对结束", token);
        await second.Expect<S.ObjectChat>(token, p => p.Text.EndsWith("频道核对结束", StringComparison.Ordinal));
        await Task.WhenAll(first.Ping(token), second.Ping(token));
        note("物品不重复下发", !second.HasBuffered<S.NewChatItem>(p => p.Item.UniqueID == sword.UniqueID));
    }

    private static void VerifyMessageFrames(Action<string, bool> note)
    {
        // 这里直接调用内存中的客户端接收器，数据不写入套接字。
        static byte[] Frame(long value) => new S.KeepAlive { Time = value }.GetPacketBytes().ToArray();
        Client.CMain.Errors.Clear();
        var received = new List<long>();
        MirScene.ActiveScene = new MirScene
        {
            ProcessPacket = packet => received.Add(((S.KeepAlive)packet).Time)
        };
        byte[] first = Frame(11), next = Frame(12);
        byte[] incomplete = first[..1];
        note("保留未完成消息头", Network.ProcessMessages(ref incomplete) && incomplete.Length == 1 && received.Count == 0);
        byte[] data = [..incomplete, ..first[1..], ..next[..5]];
        note("保留未完成消息", Network.ProcessMessages(ref data) && received.SequenceEqual([11L]) && data.SequenceEqual(next[..5]));
        data = [..data, ..next[5..]];
        note("续读末尾", Network.ProcessMessages(ref data) && data.Length == 0 && received.SequenceEqual([11L, 12L]));

        byte[] unsupported = [..BitConverter.GetBytes((ushort)Packet.HeaderSize), ..BitConverter.GetBytes(short.MaxValue)];
        byte[] empty = [..BitConverter.GetBytes((ushort)Packet.HeaderSize), ..first[2..4]];
        data = [..Frame(13), ..unsupported, ..Frame(14), ..empty, ..Frame(15)];
        note("分段独立", Network.ProcessMessages(ref data) && data.Length == 0 &&
            received.SequenceEqual([11L, 12L, 13L, 14L, 15L]));
        for (int i = 0; i < 32; i++)
        {
            data = empty;
            Check.That(Network.ProcessMessages(ref data) && data.Length == 0, "解码后位置不符");
        }
        var part = new S.ListPart
        {
            Total = 65536, Kind = (short)ServerPacketIds.UserStorage, Block = new byte[S.ListPart.BlockSize]
        };
        data = [..part.GetPacketBytes(), ..Frame(16)];
        note("清单后续消息", Network.ProcessMessages(ref data) && received.SequenceEqual([11L, 12L, 13L, 14L, 15L, 16L]));
        data = BitConverter.GetBytes((ushort)(Packet.HeaderSize - 1));
        note("无明确边界时结束", !Network.ProcessMessages(ref data) && data.Length == 0);
        Network.Disconnect();
        note("错误合并", Client.CMain.Errors.Count(x => x.Contains("KeepAlive")) == 2 &&
            Client.CMain.Errors.Any(x => x.Contains("重复 32 次")));
        try
        {
            Packet.IsServer = true;
            ExpectInvalidData(() => Packet.ReceivePacket([..BitConverter.GetBytes((ushort)Packet.HeaderSize),
                ..BitConverter.GetBytes((short)ClientPacketIds.KeepAlive)], out _), "服务端读入规则不符");
            ExpectInvalidData(() => Packet.ReadServerFrame(first, 0, first.Length), "服务端不应使用下行入口");
            note("服务端方向独立", true);
        }
        finally { Packet.IsServer = false; }
    }

    private static void VerifyChatText(Action<string, bool> note)
    {
        const string name = "验收/物品";
        const string plain = "甲<甲/乙>中<试用/ >尾";
        note("普通文字", RegexFunctions.CleanChatString(plain) == plain);
        note("完整名称", RegexFunctions.CleanChatString($"<{name}/42>") == name);
        note("同句两件", RegexFunctions.CleanChatString("甲<药/1>乙<剑/2>") == "甲药乙剑");
        note("编号范围", RegexFunctions.CleanChatString("<饰品/18446744073709551616>") == "<饰品/18446744073709551616>");
        const string mixed = "甲乙丙丁戊<长剑/9>后续<甲/3>测试";
        var rows = RegexFunctions.ChatRows(mixed, s => s.Length <= 3).ToArray();
        note("换行不丢字", string.Concat(rows) == mixed && rows.All(x => x.Length > 0));
        note("链接保持完整", rows.SelectMany(RegexFunctions.ItemLinks).Select(x => x.Id).SequenceEqual([9UL, 3UL]));
        List<string> starts = [];
        var visible = RegexFunctions.CleanChatString(mixed, (link, prefix) => starts.Add(prefix));
        note("链接显示位置", starts.SequenceEqual(["甲乙丙丁戊", "甲乙丙丁戊长剑后续"]) && visible == "甲乙丙丁戊长剑后续甲测试");
        note("不可分割文字", RegexFunctions.ChatRows("物<特别长的名称/89>品", x => x.Length <= 1)
            .SequenceEqual(["物", "<特别长的名称/89>", "品"]));
        note("缺失编号", RegexFunctions.CleanChatString("<物品/>") == "<物品/>");
        note("完整正整数", RegexFunctions.CleanChatString("<物品/18446744073709551615>") == "物品");
        note("保留原文", RegexFunctions.CleanChatString("空白 < /3> 与 </4>") == "空白 < /3> 与 </4>");
    }
}
