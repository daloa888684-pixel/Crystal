using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    // 停服、重启一类不在这里。每条都走真实聊天入口，写错只能得到提示，不能掉线。
    private const string AdminWords = "TESTSTATUS KILL CHANGEGENDER LEVEL MAKE CLEARBUFFS SUPERMAN ALLOWGUILD RECALL ENABLEGROUPRECALL " +
        "GROUPRECALL RECALLMEMBER RECALLLOVER TIME MENTORRECALL ROLL MAP BACKUPPLAYER ARCHIVEPLAYER LOADPLAYER RESTOREPLAYER MOVE MAPMOVE GOTO " +
        "MOB RECALLMOB BINDUSEITEM SHOWUSEITEMINFO RELOADDROPS CLEARIPBLOCKS GIVEGOLD GIVEPEARLS GIVECREDIT GIVESKILL FIND LEAVEGUILD " +
        "CREATEGUILD AUTOPICKUP ALLOWTRADE TRIGGER RIDE SETFLAG LISTFLAGS CLEARFLAGS CLEARMOB CHANGECLASS HAIR DECO ADJUSTPKPOINT AWAKENING " +
        "REMOVEAWAKENING STARTWAR SORTBAG ADDINVENTORY ADDSTORAGE INFO CLEARQUESTS SETQUEST TOGGLETRANSFORM STARTCONQUEST RESETCONQUEST GATES " +
        "CHANGEFLAG CHANGEFLAGCOLOUR REVIVE DELETESKILL SETTIMER SETLIGHT";

    [Scenario(1405, "管理命令的参数检查")]
    public static async Task<string> AdminCommandInputs(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "管理命令"));
        await lab.Start(port, token, "equipment-names");
        using (await Join(3, port, true, token)) { }
        var admin = await Join(2, port, false, token);
        using var other = await Join(1, port, true, token);
        await admin.Chat("@BACKUPPLAYER QaRole003", token);
        await admin.Chat("@RESTOREPLAYER QaRole003_ QaAccount003", token);
        await admin.Ping(token);
        using (var desk = new Bot())
        {
            await desk.Open(port, token);
            await desk.Send(new C.Login { AccountID = "QaAccount003", Password = Lab.Password }, token);
            var roles = (await desk.Expect<S.LoginSuccess>(token)).Characters;
            Check.That(roles.Count(role => role.Name == "QaRole003") == 1, "同一个角色出现了两份");
        }
        var broken = new List<string>();
        int sent = 0;
        try
        {
            foreach (string word in AdminWords.Split(' '))
            foreach (string values in new[] { "", " -1", " 99999999999", " 没有这个", " QaRole003", " 0 0 0 0", " -1 -1 -1 -1",
                " 没有这个 -1 -1 -1", " QaRole003 -1 99", " 2147483647 2147483647 2147483647" })
            {
                sent++;
                try
                {
                    await admin.Chat("@" + word + values, token);
                    await admin.Ping(token);
                    if (!admin.HasBuffered<S.LogOutSuccess>(_ => true)) continue;
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    broken.Add(word + values);
                }
                // 掉线，或者改了性别、职业后按规矩回到选人界面，都重新进来接着试
                admin.Dispose();
                admin = await Join(2, port, false, token);
            }
            Check.That(broken.Count == 0, "有命令让管理员掉线：" + string.Join("、", broken));
            await other.Ping(token);
        }
        finally { admin.Dispose(); }
        return $"{sent} 次参数写错或对象不在线的管理命令，管理员和另一位玩家都没有掉线";
    }
}
