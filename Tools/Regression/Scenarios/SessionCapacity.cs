using System.Collections.Concurrent;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(269, "连接与账号容量检查")]
    public static async Task<string> SessionCapacity(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "会话核对");
        var rows = new List<string>();
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-sessions");
        rows.AddRange(File.ReadAllLines(Path.Combine(path, "本机.txt")));
        await using var lab = new Lab(root, path);
        await lab.Start(port, token, "sessions");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            async Task Restore(string args, bool full)
            {
                await a.Chat("@RESTOREPLAYER " + args, token);
                await a.Ping(token);
                if (!full) return;
                static bool Notice(S.Chat packet) => packet.Message.Contains("腾") && packet.Message.Contains("位置");
                bool shown = a.HasBuffered<S.Chat>(Notice);
                if (shown) await a.Expect<S.Chat>(token, Notice);
                rows.Add(shown ? "通过 人数提示" : "失败 人数提示");
            }
            await Restore("QaVaultA QaAccount002", false);
            await Restore("QaHiddenC", false);
            await Restore("QaHiddenB", true);
            await Restore("QaVaultB QaAccount004", true);
            uint id = b.ObjectId;
            using var desk = new Bot();
            await desk.Open(port, token);
            for (int n = 1; n <= 4; n++)
            {
                await desk.Send(new C.NewAccount { AccountID = "QaDesk" + n, Password = Lab.Password,
                    BirthDate = new DateTime(2000, 1, 1) }, token);
                var answer = await desk.Expect<S.NewAccount>(token);
                Check.That(answer.Result == (n == 4 ? 9 : 8), "登记提示不符");
            }
            await desk.Enter("QaAccount003", Lab.Password, "QaRole003", false, token);
            await Task.WhenAll(a.Ping(token), b.Ping(token), desk.Ping(token));
            Check.That(desk.MapTitle == Fixture.Title && desk.ObjectId != 0, "已有账号未正常进图");
            rows.Add("通过 同出口名额和已有账号进图");
            Check.That(b.ObjectId == id && id != 0 && a.MapTitle == Fixture.Title && b.MapTitle == Fixture.Title,
                "同区另一角色状态变化");
            rows.Add("通过 同区双角色");
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "隔离服没有正常停止");
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Task.WhenAll(a.Ping(token), b.Ping(token));
            Check.That(a.MapTitle == Fixture.Title && b.MapTitle == Fixture.Title, "重登地图不符");
        }
        await lab.Stop();
        Check.That(lab.ExitCode(port) == 0, "重开隔离服没有正常停止");
        rows.AddRange(File.ReadAllLines(Path.Combine(path, "名额.txt")));
        File.WriteAllLines(Path.Combine(path, "汇总.txt"), rows);
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(bad == 0 && rows.Count == 34, $"会话核对 {rows.Count} 项中 {bad} 项失败，详见本机记录");
        return $"{rows.Count} 项通过，校验登记时段、会话计量、账号保护、角色名额和双角色重登";
    }

    internal static void PrepareSessionRoster(Envir world)
    {
        File.WriteAllText("QaSessionRoster", "yes");
        for (int n = 1; n <= 4; n++)
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = $"QaAccount{n:D3}",
                Password = Lab.Password, AdminAccount = n == 1 };
            world.AccountList.Add(account);
            CharacterInfo Role(string name, bool deleted = false) => new()
            {
                Index = ++world.NextCharacterID, AccountInfo = account, Name = name, Level = 10, Class = MirClass.Warrior,
                CreationIP = "127.0.0.1", CreationDate = world.Now, Heroes = new HeroInfo[1],
                Deleted = deleted, DeleteDate = deleted ? world.Now : DateTime.MinValue
            };
            account.Characters.Add(Role($"QaRole{n:D3}"));
            if (n == 1) continue;
            for (int i = 1; i < (n == 4 ? 4 : 3); i++) account.Characters.Add(Role($"QaSpare{n}{i}"));
            account.Characters.Add(Role($"QaHidden{(char)('A' + n - 1)}", true));
            if (n == 2 || n == 4) world.SaveArchivedCharacter(Role(n == 2 ? "QaVaultA" : "QaVaultB"));
        }
        world.SaveAccounts();
    }

    internal static void InspectSessionRoster(Envir world, string report)
    {
        if (!File.Exists("QaSessionRoster")) return;
        var rows = new List<string>();
        var a = world.GetAccount("QaAccount002");
        var b = world.GetAccount("QaAccount003");
        var c = world.GetAccount("QaAccount004");
        void Verify(string id, Action run) => RecordContinuity(rows, id, run);
        Verify("归档与空位", () => Check.That(a.GetSelectInfo().Count == 4 && a.Characters.Count(r => !r.Deleted) == 4 &&
            a.Characters.Any(r => r.Name == "QaVaultA" && !r.Deleted) && a.Characters.Single(r => r.Deleted).Name == "QaHiddenB",
            "归档恢复后的可见名额不符"));
        Verify("原角色空位", () => Check.That(!b.Characters.Single(r => r.Name == "QaHiddenC").Deleted &&
            b.GetSelectInfo().Count == 4 && b.Characters.Count(r => !r.Deleted) == 4, "原角色恢复未按名额限制"));
        Verify("归档满员", () => Check.That(c.GetSelectInfo().Count == 4 && c.Characters.Count(r => !r.Deleted) == 4 && !c.Characters.Any(r => r.Name == "QaVaultB"),
            "归档满员目标仍被写入"));
        Verify("登记读回", () => Check.That(world.AccountList.Count == 7 &&
            world.AccountList.Count(x => x.AccountID.StartsWith("QaDesk", StringComparison.Ordinal)) == 3 &&
            world.GetAccount("QaDesk4") == null, "登记数量不一致"));
        File.AppendAllLines(Path.Combine(report, "名额.txt"), rows);
    }

    internal static void CheckLocalSessions(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        static ConcurrentQueue<Packet> Queue(MirConnection c, string key) =>
            (ConcurrentQueue<Packet>)typeof(MirConnection).GetField(key, hidden)!.GetValue(c)!;
        static bool Blocked(Envir world, MirConnection c) =>
            Envir.IPBlocks.TryGetValue(c.IPAddress, out var until) && until > world.Now;
        Settings.AllowChangePassword = Settings.AllowLogin = true;
        Settings.AllowNewAccount = Settings.AllowNewCharacter = true;
        Settings.IPBlockSeconds = 5;
        Run("普通连接", () => WithRuntimeConnection(c =>
            Check.That(!Blocked(world, c), "正常接入影响同地址的后续连接")));
        Settings.IPBlockSeconds = 0;
        WithRuntimeConnection(c =>
        {
            Envir.ConnectionLogs.Clear();
            var sent = Queue(c, "_sendList");
            byte Add(string id)
            {
                world.NewAccount(new C.NewAccount { AccountID = id, Password = Lab.Password }, c);
                return sent.OfType<S.NewAccount>().Last().Result;
            }
            byte Role(string name)
            {
                world.NewCharacter(new C.NewCharacter { Name = name, Class = MirClass.Warrior }, c, false);
                return sent.Last() is S.NewCharacter failed ? failed.Result : (byte)99;
            }
            MirConnectionLog Records() => Envir.ConnectionLogs[c.IPAddress];
            Run("首次记录", () => Check.That(Add("QaFresh01") == 8 && Records().AccountsMade.Count == 1, "首笔未记"));
            Run("登记重名", () =>
            {
                int before = Records().AccountsMade.Count;
                Check.That(Add("QaFresh01") == 7 && Add("Q") == 1 && Records().AccountsMade.Count == before,
                    "未成功的登记也被计入");
            });
            Run("账号时段", () =>
            {
                Records().AccountsMade = [world.Time - 3600000, world.Time - 3600001, world.Time - 7200000, world.Time - 100];
                Check.That(Add("QaFresh02") == 8 && Records().AccountsMade.SequenceEqual(new[] { world.Time - 100, world.Time }),
                    "未完整清理过期记录");
            });
            Run("账号名额", () =>
            {
                Records().AccountsMade = [world.Time, world.Time];
                Check.That(Add("QaFresh03") == 8 && Add("QaFresh04") == 9 && Records().AccountsMade.Count == 3 &&
                    world.GetAccount("QaFresh04") == null, "账号名额或提示不符");
            });
            Run("账号连接范围", () => Check.That(!Blocked(world, c), "影响同地址的其他连接"));
            Envir.ConnectionLogs.Clear();
            Envir.IPBlocks.TryRemove(c.IPAddress, out _);
            c.Account = world.GetAccount("QaFresh01");
            Run("角色首笔", () => Check.That(Role("QaSunny") == 99 && Records().CharactersMade.Count == 1, "首笔未记"));
            Run("角色重名", () =>
            {
                int before = Records().CharactersMade.Count;
                Check.That(Role("QaSunny") == 5 && Role("Q") == 1 && Records().CharactersMade.Count == before,
                    "未成功的创建也被计入");
            });
            Run("角色时段", () =>
            {
                Records().CharactersMade = [world.Time - 3600000, world.Time - 3600001, world.Time - 3900000,
                    world.Time - 7100000, world.Time - 42];
                Check.That(Role("QaRain") == 99 && Records().CharactersMade.SequenceEqual(new[] { world.Time - 42, world.Time }),
                    "未完整清理角色记录");
            });
            Run("角色名额", () =>
            {
                Records().CharactersMade = [world.Time, world.Time, world.Time, world.Time];
                Check.That(Role("QaCloud") == 99 && Role("QaMoon") == 6 && Records().CharactersMade.Count == 5 &&
                    world.GetCharacterInfo("QaMoon") == null, "角色名额或提示不符");
            });
            Run("角色连接范围", () => Check.That(!Blocked(world, c), "影响同地址的其他连接"));
        });

        WithRuntimeConnection(c =>
        {
            var account = new AccountInfo { Index = ++world.NextAccountID, AccountID = "QaGuard", Password = Lab.Password };
            world.AccountList.Add(account);
            var sent = Queue(c, "_sendList");
            const string dummy = "SampleOnly";
            void Change(string current) => world.ChangePassword(new C.ChangePassword
                { AccountID = account.AccountID, CurrentPassword = current, NewPassword = Lab.Password }, c);
            Run("操作间计数", () =>
            {
                account.WrongPasswordCount = 2;
                Change(dummy);
                Check.That(account.WrongPasswordCount == 3 && sent.Last() is S.ChangePassword { Result: 5 },
                    "操作后错误计数不符");
            });
            Run("受限和时间", () =>
            {
                account.WrongPasswordCount = 5;
                Change(dummy);
                Check.That(account.Banned && account.ExpiryDate == world.Now.AddMinutes(2) &&
                    account.WrongPasswordCount == 0 && sent.Last() is S.ChangePasswordBanned, "保护时段未统一");
            });
            Run("生效期内不变", () =>
            {
                account.Banned = true;
                var until = account.ExpiryDate = world.Now.AddMinutes(1);
                account.WrongPasswordCount = 0;
                string before = account.Password;
                Change(Lab.Password);
                Check.That(account.Banned && account.ExpiryDate == until && account.Password == before &&
                    sent.Last() is S.ChangePasswordBanned, "受限期间有写入");
            });
            Run("到期后重新计数", () =>
            {
                account.Banned = true;
                account.ExpiryDate = world.Now;
                account.WrongPasswordCount = 6;
                world.Login(new C.Login { AccountID = account.AccountID, Password = dummy }, c);
                Check.That(!account.Banned && account.WrongPasswordCount == 1 && sent.Last() is S.Login { Result: 4 },
                    "旧记录在到期后仍生效");
            });
            Run("登录计数清零", () =>
            {
                account.Banned = false;
                account.WrongPasswordCount = 5;
                world.Login(new C.Login { AccountID = account.AccountID, Password = dummy }, c);
                Check.That(account.Banned && account.WrongPasswordCount == 0 && account.ExpiryDate == world.Now.AddMinutes(2)
                    && sent.Last() is S.LoginBanned, "登录保护未清零");
            });
            Run("既有辅助入口", () =>
            {
                account.Banned = false;
                account.WrongPasswordCount = 5;
                Check.That(world.HTTPLogin(account.AccountID, dummy) == 5 && account.Banned &&
                    account.WrongPasswordCount == 0, "辅助入口没有使用同一保护");
            });
            Run("成功后清零", () =>
            {
                account.Banned = false;
                account.WrongPasswordCount = 2;
                Change(Lab.Password);
                Check.That(account.WrongPasswordCount == 0 && sent.Last() is S.ChangePassword { Result: 6 },
                    "成功后仍有历史次数");
                Check.That(world.HTTPLogin(account.AccountID, Lab.Password) == 7 && account.WrongPasswordCount == 0,
                    "辅助入口成功校验不符");
            });
        });

        ushort original = Settings.MaxPacket;
        try
        {
            Settings.MaxPacket = 2;
            byte[] frame = new C.KeepAlive { Time = world.Time }.GetPacketBytes().ToArray();
            Run("完整计量", () => WithRuntimeConnection((c, peer) =>
            {
                var incoming = Queue(c, "_receiveList");
                var pipe = peer.GetStream();
                var partial = typeof(MirConnection).GetField("_rawData", hidden)!;
                pipe.Write(frame, 0, 2);
                Check.That(SpinWait.SpinUntil(() => ((byte[])partial.GetValue(c)!).Length == 2, 3000),
                    "未等到第一段");
                pipe.Write(frame, 2, frame.Length - 2);
                Check.That(SpinWait.SpinUntil(() => incoming.Count == 1, 3000), "第一帧未进入队列");
                pipe.Write(frame);
                Check.That(SpinWait.SpinUntil(() => incoming.Count == 2 && !c.Disconnecting, 3000) &&
                    !Blocked(world, c), "拆分收取被错计");
                pipe.Write(frame);
                Check.That(SpinWait.SpinUntil(() => c.Disconnecting, 3000) &&
                    incoming.Count == 2 && !Blocked(world, c), "额外帧已入队或影响其他连接");
            }));
            Run("会话范围", () => WithRuntimeConnection((c, peer) =>
            {
                var incoming = Queue(c, "_receiveList");
                peer.GetStream().Write(frame.Concat(frame).Concat(frame).ToArray());
                Check.That(SpinWait.SpinUntil(() => c.Disconnecting || incoming.Count == 3, 3000) &&
                    c.Disconnecting && incoming.Count == 2 && !Blocked(world, c), "会话没有按完整帧独立计数");
                c.Process();
                Check.That(!c.Connected, "主循环未收尾");
            }));
            Run("计量时段", () => WithRuntimeConnection((c, peer) =>
            {
                var incoming = Queue(c, "_receiveList");
                var pipe = peer.GetStream();
                pipe.Write(frame.Concat(frame).ToArray());
                Check.That(SpinWait.SpinUntil(() => incoming.Count == 2, 3000), "正常帧没有入队");
                Thread.Sleep(5100);
                pipe.Write(frame.Concat(frame).ToArray());
                Check.That(SpinWait.SpinUntil(() => incoming.Count == 4 || c.Disconnecting, 3000) &&
                    incoming.Count == 4 && !c.Disconnecting, "前一时段仍在累计");
            }));
            Run("正常窗口", () => WithRuntimeConnection((c, peer) =>
            {
                var incoming = Queue(c, "_receiveList");
                peer.GetStream().Write(frame);
                Check.That(SpinWait.SpinUntil(() => incoming.Count == 1, 3000) && !c.Disconnecting,
                    "同地址其他连接受影响");
            }));
        }
        finally { Settings.MaxPacket = original; }
        File.WriteAllLines(Path.Combine(report, "本机.txt"), rows);
    }
}
