using System.Buffers.Binary;
using System.Text;

namespace GomImportCheck.Tests;

/// <summary>自己写的样例版本，不含任何别人版本里的内容。</summary>
internal static class Samples
{
    public static readonly Encoding Gbk;
    public static readonly Encoding Utf8 = new UTF8Encoding(false);

    static Samples()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Gbk = Encoding.GetEncoding("GB18030");
    }

    public static string Create(string root)
    {
        string envir = Path.Combine(root, "Mir200", "Envir");
        void Put(string name, string text, Encoding? encoding = null)
        {
            string path = Path.Combine(envir, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), encoding ?? Gbk);
        }

        Put("MapInfo.txt", """
            ;样例地图
            [0 样例大陆 0] DAY NORECONNECT(0)
            [3 样例土城 0]	MUSIC(Wav\a.mp3) FIGHT3
            [D001 样例矿洞 0] DARK MINE NORANDOMMOVE THUNDER(20)
            [N0 样例小屋 0]
            [K01|D001 样例二层 0] DARK
            0 10,10 -> 3 20,20
            3	21,21	->	D001 5,5
            3 30,30 -> X99 1,1
            """);
        Put("MiniMap.txt", "0 101\n3 103\n");
        Put("StartPoint.txt", "3 330 330 0 15 0 0 0\n0 100 100 0 -1 0 0 0\n");
        Put("MonGen.txt", """
            ;地图 X Y 怪物 范围 数量 间隔
            D001	50	50	样例鹿	30	20	5
            D001 60 60 样例王 5 1 60 0 251
            X99 60 60 样例鹿 5 1 60
            D001 60 60 没有的怪 5 1 60
            D001 60 六十 样例鹿 5 1 60
            loadgen 矿洞.txt
            """);
        Put("MonGen/矿洞.txt", "D001 70 70 样例鹿 10 5 3\n");
        Put("GuardList.txt", "样例卫士 3 330,330:4\n");
        Put("Merchant.txt", """
            样例店 3 330 335 样例掌柜 0 12 0
            没脚本 3 331 335 样例路人 0 13 0
            样例店 X99 1 1 走丢的 0 12 0
            """);
        Put("MonItems/样例鹿.txt", "1/10 样例剑\n1/5\t金币\t500\n2/50 样例药\n1/3 没有的物品\n1/3 样例药|@爆出触发\n");
        Put("MonItems/样例王.txt", """
            1/1 金币 1000
            #CHILD 1/3 RANDOM
            (
            1/5 样例剑
            1/5 样例药
            )
            #CALL [\公共爆率.txt] @小爆
            """);
        Put("QuestDiary/公共爆率.txt", "[@小爆]\n{\n1/20 样例剑\n}\n");

        // 能直接跑、能自动改、不支持，三种都有
        Put("Market_Def/样例店-3.txt", """
            (@buy @sell @repair @s_repair @getback)
            %120
            +5
            +0
            [@main]
            欢迎光临，<$USERNAME>，你有<$GAMEGOLD>元宝\ \
            <买东西/@buy>　<特殊修理/@s_repair>　<仓库/@getback>\
            <领新人礼包/@礼包> <兑换/@兑换> {今日特价/FCOLOR=249}\
            <去矿洞/@去矿洞> <没有这一页/@丢了> <关闭/@exit>

            [@buy]
            看看要什么。
            [goods]
            样例剑 100 1
            样例药 100 1
            没有的物品 100 1

            [@礼包]
            #if
            checklevelex > 6
            checkjob Warr
            NOT CHECKITEM 样例剑 1
            CHECK [101] 0
            #act
            SET [101] 1
            GIVE 样例剑 1
            GIVE 金币 5000
            GAMEGOLD + 10
            SENDMSG 6 恭喜 %s 领到"新人礼包"
            SENDMSG 0 250 0 {%s|251}在样例店领了礼包
            BREAK
            #elseact
            SENDMSG 7 条件不够，你掷出了<$STR(N1)>点
            close

            [@兑换]
            #IF
            CHECKGOLD 1000
            CHECKSOMETHINGNEW 3
            #ACT
            TAKE 金币 1000
            TAKESOMETHINGNEW 金矿 10 5
            GIVE 样例药 5

            [@去矿洞]
            #IF
            GENDER MAN
            HOUR 8 20
            #OR
            CHECKGAMEGOLD > 100
            CHECKPKPOINT 1
            #ACT
            MOVR N1 10
            INC N1 1
            MOV S1 你好
            MAPMOVE N0 50 50
            GIVE 样例药 N1
            DELAYGOTO 3000 @礼包
            #CALL [\公共.txt] @公告
            #ELSEACT
            MESSAGEBOX 条件不够
            """);
        Put("QuestDiary/公共.txt", """
            [@公告]
            {
            #IF
            CHECKNAMELIST ..\QuestDiary\会员.txt
            #ACT
            SENDMSG 5 会员你好
            #CALL [\更深.txt] @公告
            }
            """, Utf8);
        Put("QuestDiary/更深.txt", "[@公告]\n{\n#IF\n#ACT\nCHANGELEVEL + 1\n}\n");
        Put("QuestDiary/会员.txt", "样例玩家\n");
        Put("UserCmd.txt", "回城 1\n");
        Put("Market_Def/QFunction-0.txt", """
            [@StdModeFunc3]
            #IF
            #ACT
            MAP 3
            [@UserCmd1]
            #IF
            #ACT
            MAPMOVE 3 330 330
            [@KillPlay]
            #IF
            #ACT
            SENDMSG 0 <$USERNAME>死了
            [@OnKillMob]
            #IF
            #ACT
            INC D1 1
            [@MagicAttackSomething]
            #IF
            #ACT
            SET [5] 1
            [@Login]
            欢迎回来。
            """);
        Put("MapQuest_def/QManage.txt", """
            [@Login]
            #IF
            EQUAL P5 0
            #ACT
            SENDMSG 6 欢迎来到样例服
            INC I3 1
            INC J2 1
            SETONTIMER 1 60
            [@OnTimer1]
            #IF
            #ACT
            GAMEGOLD + 1
            """, new UTF8Encoding(true));
        Put("MapQuest.txt", "D001 [0] 0 样例王 * Q001\n");
        Put("Robot.txt", "系统 AutoRunRobot\n");
        Put("Robot_def/AutoRunRobot.txt", "#AutoRun NPC MIN 30 @整点\n#AutoRun NPC RUNONDAY 20:00 @攻城\n#AutoRun NPC RUNONWEEK 5:15:55 @整点\n#AutoRun NPC SEC 5 @没这页\n");
        Put("Robot_def/RobotManage.txt", "[@整点]\n#IF\n#ACT\nSENDMSG 0 整点报时\nGIVE 样例药 1\n[@攻城]\n#IF\n#ACT\nMONGENEX D001 50 50 样例王 3 1\n#CALL [\\机器人公用.txt] @收尾\n");
        Put("QuestDiary/机器人公用.txt", "[@收尾]\n{\n#IF\n#ACT\nSENDMSG 0 收工\n}\n");

        // 加密的两种：二进制、一串串字符
        var random = new Random(7);
        var noise = new byte[3000];
        random.NextBytes(noise);
        File.WriteAllBytes(Path.Combine(envir, "Market_Def", "加密店-3.txt"), noise);
        Put("Npc_def/加密人-3.txt", string.Join("\n", Enumerable.Range(0, 20).Select(_ => Convert.ToBase64String(Bytes(random, 45)))));

        Directory.CreateDirectory(Path.Combine(root, "Mud2", "DB"));
        File.WriteAllBytes(Path.Combine(root, "Mud2", "DB", "StdItems.DB"), Paradox(
            [("Idx", 4, 4), ("Name", 1, 20), ("StdMode", 4, 4), ("Shape", 3, 2), ("Rate", 6, 8)],
            [[0, "样例剑", 5, 1, 1.5], [1, "样例药", 0, 0, 0.0], [2, "样例卷", 31, 3, -2.0], [3, "金矿", 43, 0, 0.0]]));
        File.WriteAllBytes(Path.Combine(root, "Mud2", "DB", "Monster.DB"), Paradox([("Name", 1, 20), ("Lvl", 4, 4)], [["样例鹿", 5], ["样例王", 50], ["样例卫士", 99]]));
        File.WriteAllText(Path.Combine(root, "Mud2", "DB", "Magic.csv"), "MagID,MagName\r\n1,火球术\r\n", Gbk);
        return root;
    }

    private static byte[] Bytes(Random random, int count) { var data = new byte[count]; random.NextBytes(data); return data; }

    /// <summary>照公开格式写一个最小的 Paradox 表，用来测试读取。</summary>
    public static byte[] Paradox((string Name, int Type, int Size)[] fields, object[][] rows)
    {
        const int header = 2048, block = 2048;
        int size = fields.Sum(f => f.Size), perBlock = (block - 6) / size, blocks = Math.Max(1, (rows.Length + perBlock - 1) / perBlock);
        var data = new byte[header + blocks * block];
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)size);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), header);
        (data[4], data[5]) = (2, block / 1024);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(6), rows.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x0C), (ushort)blocks);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x0E), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(0x21), (ushort)fields.Length);
        data[0x39] = 0x0C;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0x25), 0xFF00FF00);
        int at = 0x78;
        foreach (var f in fields) { data[at++] = (byte)f.Type; data[at++] = (byte)f.Size; }
        at += 4 + fields.Length * 4 + 261;
        foreach (var f in fields) { byte[] name = Encoding.ASCII.GetBytes(f.Name); name.CopyTo(data, at); at += name.Length + 1; }
        for (int b = 0; b < blocks; b++)
        {
            int start = header + b * block, count = Math.Min(perBlock, rows.Length - b * perBlock);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(start), (ushort)(b + 1 < blocks ? b + 2 : 0));
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(start + 4), (short)((count - 1) * size));
            int cell = start + 6;
            for (int r = 0; r < count; r++)
                for (int i = 0; i < fields.Length; cell += fields[i].Size, i++)
                {
                    object value = rows[b * perBlock + r][i];
                    var span = data.AsSpan(cell, fields[i].Size);
                    switch (fields[i].Type)
                    {
                        case 1: Gbk.GetBytes((string)value).CopyTo(span); break;
                        case 3: BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)((short)(int)value ^ 0x8000)); break;
                        case 4: BinaryPrimitives.WriteUInt32BigEndian(span, (uint)(int)value ^ 0x80000000); break;
                        case 6:
                            ulong bits = BitConverter.DoubleToUInt64Bits((double)value);
                            BinaryPrimitives.WriteUInt64BigEndian(span, (double)value < 0 ? ~bits : bits | 0x8000000000000000);
                            break;
                    }
                }
        }
        return data;
    }
}
