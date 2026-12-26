using S = ServerPackets;
using System.Drawing;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(255, "配置原行号、非法值回退与重复项提示")]
    public static async Task<string> VerifyIniDiagnostics(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        var dir = Path.Combine(evidence, "参数定位");
        await using var lab = new Lab(root,dir);
        TestTypedAccess();
        string node = lab.NodeDirectory(port);
        string setup = Path.Combine(node,"Configs","Setup.ini");
        await lab.Start(port, token, "ini-errors");
        int line = int.Parse(File.ReadAllText(Path.Combine(node,"原始设置行.txt")));
        await Verify(true);
        CheckLogs($"server-{port}.log", line);
        int next = Array.IndexOf(File.ReadAllLines(setup), "ExtraEquipButtonX=-5") + 1;
        Check.That(next > 0, "非法坐标被默认值覆盖");
        await lab.Start(port, token, "resume-node");
        await Verify(false);
        CheckLogs($"server-{port}-reopen.log", next);
        return "17 个强类型入口和缺少等号、重复项、非有限数、上下限逐行核对，原文留存。双账号开服、重启后实收坐标和首领面板，确认日志不抄录原值";

        async Task Verify(bool create)
        {
            using (var a = await Join(1,port,create,token))
            using (var b = await Join(2,port,create,token))
                foreach (var actor in new[]{a,b})
                {
                    var options = (await actor.Expect<S.ExtraEquipInfo>(token)).Display;
                    Check.That(options.ExtraButtonX == 0 && options.ExtraButtonY == S.ClientDisplayOptions.MaximumCoordinate &&
                        options.RebirthNameColourInterval == S.ClientDisplayOptions.MaximumRebirthNameColourInterval,
                        $"客户端收到 {options.ExtraButtonX}/{options.ExtraButtonY}/{options.RebirthNameColourInterval}");
                    await actor.Chat("@BOSS窗口",token);
                    var list = await actor.Expect<S.BossTimerList>(token);
                    Check.That(list.Open && list.Title == "验收=倒计时", "含等号标题或开关回退不符");
                }
            await lab.Stop();
        }

        void CheckLogs(string file, int origin)
        {
            var log = File.ReadAllLines(Path.Combine(dir,file)).Where(l => l.Contains("配置报错｜")).ToList();
            Check.That(!log.Any(l => l.Contains("错误开关") || l.Contains("错误模式")), "配置错误回显原值");
            void One(string name,int row,string key,string reason)
            {
                var found = log.Where(l => l.Contains($"{name}｜第 {row} 行｜{key}｜")).ToList();
                Check.That(found.Count == 1 && found.Single().Contains(reason),
                    $"{file} 中 {name} 第 {row} 行 {key} 未准确报告 {reason}，命中 {found.Count}");
            }
            One("BossTimer.ini",3,"[General] Enabled","开关");
            One("BossTimer.ini",6,"[Query] AtBossMode","显示方式");
            One("BossTimer.ini",7,"[Query] MaxRows","1 至 500");
            One("BossTimer.ini",8,"[Query] RefreshCooldown","越界");
            One("Setup.ini",origin,"[Client] ExtraEquipButtonX","越界");
            One("Setup.ini",origin+1,"[Client] ExtraEquipButtonY","越界");
            One("Setup.ini",origin+2,"[Client] RebirthNameColourInterval","越界");
            Check.That(log.Count == 7, $"预期 7 条，实际 {log.Count} 条，检查空白世界地图模板或其他误报");
        }

        void TestTypedAccess()
        {
            string[] original =
            [
                "[Empty]", "[Example]", "; 占行", "",
                "B=否",
                "Byte=256",
                "SByte=-129",
                "Short=32768",
                "UShort=-1",
                "Int=2147483648",
                "UInt=-1",
                "Long=-9223372036854775809",
                "ULong=18446744073709551616",
                "Single=NaN",
                "Double=1E9999",
                "Decimal=abc",
                "Char=AB",
                "Pos=77",
                "Size=2,",
                "Time=明天下午",
                "Float=Infinity",
                "UIntNoEquals",
                "Raw=不应出现在日志中",
                "Copy=5",
                "Copy=6",
                "ValidAlias=甲=乙",
                "Min=-2147483648",
                "Max=4294967295",
                "Near=0",
                "EmptyText=",
            ];
            string path = Path.Combine(dir,"有错的读入例子.ini");
            File.WriteAllLines(path,original);
            var messages = new List<string>();
            var previous = InIReader.Diagnostic;
            try
            {
                InIReader.Diagnostic = messages.Add;
                const string group = "Example";
                var ini = new InIReader(path);
                Check.That(ini.ReadBoolean("Empty","NewSetting",true) &&
                    ini.ReadBoolean(group,"B",true) && ini.ReadByte(group,"Byte",1) == 1 &&
                    ini.ReadSByte(group,"SByte",2) == 2 && ini.ReadInt16(group,"Short",3) == 3 &&
                    ini.ReadUInt16(group,"UShort",4) == 4 && ini.ReadInt32(group,"Int",5,false) == 5 &&
                    ini.ReadUInt32(group,"UInt",6) == 6 && ini.ReadInt64(group,"Long",7) == 7 &&
                    ini.ReadUInt64(group,"ULong",8) == 8 && ini.ReadSingle(group,"Single",9) == 9 &&
                    ini.ReadDouble(group,"Double",10) == 10 && ini.ReadDecimal(group,"Decimal",11) == 11 &&
                    ini.ReadChar(group,"Char",'Z') == 'Z' && ini.ReadPoint(group,"Pos",new(3,4)) == new Point(3,4) &&
                    ini.ReadSize(group,"Size",new(5,6)) == new Size(5,6) &&
                    ini.ReadTimeSpan(group,"Time",TimeSpan.Zero) == TimeSpan.Zero &&
                    ini.ReadFloat(group,"Float",12) == 12 && ini.ReadUInt32(group,"UIntNoEquals",13) == 13 &&
                    ini.ReadInt32(group,"Raw",15) == 15 && ini.ReadInt32(group,"Raw",16) == 16 &&
                    ini.ReadInt32(group,"Copy",0) == 5 && ini.ReadString(group,"ValidAlias","") == "甲=乙" &&
                    ini.ReadInt32(group,"Min",0) == int.MinValue && ini.ReadUInt32(group,"Max",0) == uint.MaxValue &&
                    ini.ReadBoundedInt(group,"Near",7,1,8) == 1 && ini.ReadString(group,"EmptyText","") == "",
                    "强类型读回、重复项或范围回退失败");
                var changed = File.ReadAllLines(path);
                Check.That(changed[0] == "[Empty]" && changed[1] == "NewSetting=True" && changed.Skip(2).SequenceEqual(original.Skip(1)),
                    "补写缺省键覆盖了原行或进入了错误分组");
                int[] expected = [.. Enumerable.Range(5,19),25,29];
                File.WriteAllLines(Path.Combine(dir,"配置错误.log"), messages);
                Check.That(messages.Count == expected.Length && messages.All(s => !s.Contains("不应出现在日志中")), "重复、遗漏或泄露原值");
                foreach (int index in expected)
                {
                    string field = original[index-1].Split('=')[0];
                    Check.That(messages.Count(m => m.Contains($"有错的读入例子.ini｜第 {index} 行｜[Example] {field}｜")) == 1,
                        $"原行号错误 {index} {field}");
                }
            }
            finally { InIReader.Diagnostic = previous; }
        }
    }
}