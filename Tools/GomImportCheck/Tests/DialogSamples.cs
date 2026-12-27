using System.Text;

namespace GomImportCheck.Tests;

/// <summary>窗口排版的样例：全部自己写的，图片也是现画的。</summary>
internal static class DialogSamples
{
    public static string Create(string root)
    {
        string envir = Path.Combine(root, "Mir200", "Envir");
        void Put(string name, string text)
        {
            string path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Samples.Gbk);
        }
        Put("Mir200/Envir/MapInfo.txt", "[3 样例土城 0]\n");
        Put("Mir200/Envir/EffectImageList.txt", "Prguse.wzl\nui_yl.Pak\nNewopUI.Pak\n");
        Put("Mir200/Envir/Merchant.txt", "回收员 3 330 330 样例回收 0 12 0\n兑奖员 3 331 330 样例兑奖 0 12 0\n登记员 3 332 330 样例登记 0 12 0\n商人 3 333 330 样例商人 0 12 0\n");
        Put("Mud2/DB/StdItems.csv", "Idx,Name,StdMode,Shape,Looks\n0,样例剑,5,1,31\n1,样例药,0,1,10023\n2,样例甲,10,2,64\n");
        Put("Mir200/!Setup.txt", "[Setup]\nServerName=样例\n");

        // 大对话框：底图、三态按钮、绝对坐标的字、普通文字、颜色、空格对齐、点过去的页
        Put("Mir200/Envir/Market_Def/回收员-3.txt", """
            [@main]
            #IF
            #ACT
            MOV N$图库 1
            OPENMERCHANTBIGDLG <$STR(N$图库)> 100 1 4 0 -50 1 476 10
            #SAY
            你好，{<$USERNAME>/FCOLOR=250}\
                 攻击：{<$MAXDC>|253}\ \
            <&text:一键回收:230:18{FCOLOR=251;FSIZE=12;FBOLD=1}>
            <&Img:110:<$STR(N$图库)>:40:90>
            <&ImgEx:1:120:121:122:60:250/@回收装备>
            <&ImgEx:1:123:123:124:260:250::关闭,28,8,255#/@exit>
            <&text:只收白装和蓝装|251#不收套装^不收绑定:140:100{FCOLOR=$00D7FF}>
            <&text:回收说明:140:130/@说明>

            [@回收装备]
            #IF
            CHECKGOLD 100
            #ACT
            TAKE 金币 100
            GIVE 样例药 1
            #ELSESAY
            金币不够，要 100。\
            <返回/@main>

            [@说明]
            第一条　白装每件一百\
            第二条　蓝装每件一千\ \
            <返回/@main>　　<关闭/@exit>
            """);

        // 不开大对话框，图夹在文字里；物品图标、动画、倒计时、进度条
        Put("Mir200/Envir/Market_Def/兑奖员-3.txt", """
            [@main]
            今天的奖品：\ \
            <ItemShow:0:1:0:0:1><ItemShow:1:5:60:0:1><ItemShow:2:0:120:0:1>\ \ \ \
            还剩 <COUNTDOWN:90:1:251:0:0/@到点> \
            <&ProgressBar:30:150:1:130:131:1:0:3:3:0:100:<$LEVEL>:0:255:0:0:%p>
            <&PlayImg:1:140:8:100:300:30:1:0>
            <兑奖/@兑奖>  <离开/@exit>

            [@到点]
            时间到了。\

            [@兑奖]
            #IF
            CHECKITEM 样例剑 1
            #ACT
            TAKE 样例剑 1
            GIVE 样例甲 1
            #SAY
            <&Img:141:1:20:20>给你。\
            #ELSESAY
            你没有样例剑。\<Img:142:1:0:4|251#样子/@main>\
            """);

        // 输入框：引擎的写法和 GOM 一样，位置要换
        Put("Mir200/Envir/Market_Def/登记员-3.txt", """
            [@main]
            #SAY
            名字：<INPUTTEXT:1:0:0:80:15:0:249:255:2:10:名字要 2 到 10 个字:写名字:160>\ \
            年龄：<INPUTNUM:2:0:0:80:15:0:249:255:1:100:年龄写 1 到 100:写年龄:160>\ \
            <text:提交:120:150:1,2/@登记>
            <&UserItem:0:300:40:1> <&UserItem:1:300:90:1>

            [@登记]
            #SAY
            记下了。\
            """);

        // 容器和列表
        Put("Mir200/Envir/Market_Def/商人-3.txt", """
            [@main]
            #ACT
            OPENMERCHANTBIGDLG 1 101 1 4 0 0 1 380 8
            GOTO @货架

            [@货架]
            <&Layout:~#B1:20:20:300:26>
            <Text:#B1~:第一页:0:0/@货架(1)><Text:#B1~:  ><Text:#B1~:第二页:0:0/@货架(2)>
            <&ListView:~#L1:20:50:340:120:2>
            <Img:#L1~#L10:150:1:0:0>
            <&text:#L10~:样例剑:60:12{FCOLOR=251}/@买剑>
            <Img:#L1~#L11:150:1:0:0>
            <&text:#L11~:样例药:60:12/@买药>
            <Img:#L1~#L12:150:1:0:0>
            <&text:#L12~:样例甲:60:12/@买甲>
            <&MText:20:180:70:第一行|
            第二行|
            >
            <MONSTER:10:20:0:4:200:100>

            [@买剑]
            #ACT
            CLOSEMERCHANTBIGDLG
            #SAY
            没货了。\
            <返回/@货架>
            """);
        return root;
    }

    /// <summary>画几张样例图，按图库分文件夹放，和补丁工具导出来的样子一样。</summary>
    public static string Pictures(string root)
    {
        void Draw(string library, int index, int width, int height, byte r, byte g, byte b)
        {
            var pixels = new byte[width * height * 4];
            for (int y = 0, at = 0; y < height; y++)
                for (int x = 0; x < width; x++, at += 4)
                {
                    bool edge = x < 2 || y < 2 || x >= width - 2 || y >= height - 2;
                    (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = edge ? ((byte)60, (byte)150, (byte)190, (byte)255) : (b, g, r, (byte)255);
                }
            string path = Path.Combine(root, library, index.ToString("000000") + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, DialogPictures.Png(new() { Width = width, Height = height, Pixels = pixels, HasAlphaInfo = true }));
        }
        Draw("ui_yl", 100, 500, 300, 40, 26, 18);
        Draw("ui_yl", 101, 400, 260, 30, 30, 40);
        Draw("ui_yl", 110, 80, 80, 70, 50, 30);
        foreach (int i in new[] { 120, 121, 122, 123, 124 }) Draw("ui_yl", i, 90, 28, (byte)(90 + i % 3 * 30), 40, 20);
        Draw("ui_yl", 130, 206, 18, 30, 30, 30);
        Draw("ui_yl", 131, 200, 12, 160, 30, 30);
        Draw("ui_yl", 140, 64, 64, 120, 80, 20);
        Draw("ui_yl", 141, 40, 40, 40, 90, 40);
        Draw("ui_yl", 142, 70, 24, 90, 60, 30);
        Draw("ui_yl", 150, 330, 38, 50, 40, 30);
        Draw("NewopUI", 47, 40, 40, 20, 16, 12);
        Draw("Items", 31, 30, 30, 150, 150, 160);
        Draw("Items1", 23, 24, 28, 170, 40, 40);
        Draw("Items", 64, 34, 34, 90, 110, 130);
        return root;
    }
}
