using Client;
using Client.MirControls;
using Client.MirScenes.Dialogs;
using System.Reflection;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using System.Runtime.CompilerServices;
using static SampleLibrary;
using S = ServerPackets;

static class ActorChecks
{
    public static void Run(string root)
    {
        int count = 0;
        void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
            count++;
        }

        string saved = Settings.P_Client, working = Directory.GetCurrentDirectory();
        string game = Directory.CreateDirectory(Path.Combine(root, "外观")).FullName;
        string original = Path.Combine(root, "角色底图");
        string data = Path.Combine(original, "Data");
        string patch = Path.Combine(game, "补丁", "demo");
        try
        {
            Settings.P_Client = game + Path.DirectorySeparatorChar;
            Directory.SetCurrentDirectory(game);
            // 同一份原版库中包含两种分卷、一个稀疏槽位和紧挨着的下一只。
            Wzl(data, "Mon1", Enumerable.Range(280, 280).ToArray());
            Wzl(data, "Mon2", [.. Enumerable.Range(360, 360), 720, 730, 1080]);
            Wzl(data, "Npc", [.. Enumerable.Range(120, 32), 180, 240, 301, 309, 410]);
            Lib(patch, @"Data\Mon2", 361, new() { [360] = Record(7, 3, 42) });
            var choice = new ResourceChoice(true, original, "demo");
            VersionProfile.Save(game, choice);
            Settings.LoadResources();

            // 不创建渲染设备，借用空场景承接客户端设置动作时的刷新标记。
            GameScene.Scene = (GameScene)RuntimeHelpers.GetUninitializedObject(typeof(GameScene));
            GameScene.Scene.MapControl = (MapControl)RuntimeHelpers.GetUninitializedObject(typeof(MapControl));
            GC.SuppressFinalize(GameScene.Scene);
            GC.SuppressFinalize(GameScene.Scene.MapControl);
            MapObject.User = (UserObject)RuntimeHelpers.GetUninitializedObject(typeof(UserObject));
            GC.SuppressFinalize(MapObject.User);
            var monster = new MonsterObject(71);
            var npc = new NPCObject(72) { Image = 20002 };
            npc.LoadLibrary();
            monster.Load(new S.ObjectMonster { Image = (Monster)20011 }, true);
            Check(npc.BodyLibrary?.GetSize(120).Width == 4 && npc.BaseIndex == 120, "NPC 原版合图库槽位");
            Check(monster.BodyLibrary?.GetSize(360).Width == 7 && monster.Frame.Start == 360, "怪物从合图库按槽位取站姿");
            Settings.LoadResources(["-monlayout=Mon1:280"]);
            Check(Settings.Originals.Library("Mon1_ck") == null && Settings.Originals.Library("cboMon") == null &&
                Settings.Originals.Library("Mon.pak") == null && Settings.Originals.Library(@"..\Mon") == null, "只认合法分卷名");
            Check(Settings.Originals.Monster(19999) == null && Settings.Originals.Npc(65536) == null, "编号范围");
            var warnings = new List<string>();
            using (var custom = new ShandaResources(Settings.ResourceProfile,
                ["-monlayout=280", "-monlayout=Mon2:360", "-monlayout=Mon3:299"], warnings.Add))
            {
                Check(custom.Monster(20001).Start == 280 && custom.Monster(20011).Start == 360,
                    "全局排法和分卷排法可独立指定");
                Check(warnings.Count == 1 && warnings[0].Contains("Mon3:299"), "非法排法只报告一次");
            }

            void CheckPixel(MLibrary library, int number)
            {
                bool patchFrame = number == 360 && ReferenceEquals(library, Settings.Originals.Library("Mon2"));
                byte mark = patchFrame ? (byte)42 : (byte)number;
                int shift = patchFrame ? 42 : 40;
                Size size = patchFrame ? new(7, 3) : new(4, 2);
                Check(library.GetSize(number) == size && library.GetOffSet(number) == new Point(-shift, shift),
                    $"尺寸和偏移 {number}");
                Check(library.Resolve(number, true, out var pixels) != null && pixels.Pixels[0] == mark,
                    $"实际解码的像素 {number}");
                Check(library.VisiblePixel(number, Point.Empty, true) && !library.VisiblePixel(number, new Point(1, 1), true),
                    $"同帧点中 {number}");
            }

            foreach (int length in new[] { 280, 360 })
            {
                int image = length == 280 ? 20001 : 20011;
                monster.Load(new S.ObjectMonster { Image = (Monster)image }, true);
                var actor = Settings.Originals.Monster(image);
                Check(monster.BodyLibrary == actor.Library && monster.Frames == actor.Frames && actor.Start == length,
                    "场景和预览共用本只怪的分卷与动作");
                Check(monster.Effects.Count == 0 && actor.Frames.Count == 7, "候选排法没有专属特效");
                foreach (var (action, frame) in actor.Frames)
                for (int d = 0; d < 8; d++)
                for (int i = 0; i < frame.Count; i++)
                {
                    monster.CurrentAction = action;
                    monster.Direction = (MirDirection)d;
                    monster.Frame = frame;
                    monster.FrameIndex = frame.Reverse ? frame.Count - 1 - i : i;
                    monster.NextMotion = long.MaxValue;
                    int expected = frame.Start + d * frame.OffSet + monster.FrameIndex;
                    monster.Process();
                    Check(monster.DrawFrame == expected && monster.DrawWingFrame == 0 &&
                        expected >= length && expected < 2 * length, $"场景取帧 {length}/{action}/{d}/{i}");
                    CheckPixel(monster.BodyLibrary, expected);
                }
                int stride = length == 280 ? 8 : 10;
                Check(ShandaActor.Preview(image, false, null, out var library, out int index) &&
                    library == actor.Library && index == length + 5 * stride, "普通怪物提示框取左下站姿");
                Check(ShandaActor.Preview(image, false, 17, out library, out index) &&
                    library == actor.Library && index == length + 17, "高级窗口帧号相对本只怪");
                Check(ShandaActor.Preview(image, false, length, out library, out index) &&
                    index == length + 5 * stride, "预览指定下一只怪时回退到本只站姿");
            }
            var sparse = Settings.Originals.Monster(20012);
            Check(sparse.Picture(800, MirDirection.UpRight) == 730 &&
                sparse.Picture(1080, MirDirection.Left) == 720, "动作缺图回到同向站姿，不串到相邻怪物");
            Check(!ShandaActor.Preview(65535, false, null, out _, out _) &&
                !ShandaActor.Preview(65535, true, null, out _, out _), "缺少整份分卷时隐藏预览");
            Check(ShandaActor.Preview(20002, true, null, out var guide, out int guideFrame) &&
                guide != npc.BodyLibrary && guideFrame == 120, "切版本后使用新库");
            npc.LoadLibrary();
            Check(npc.BodyLibrary == guide && npc.Frame.Start == guideFrame && npc.Frame.Count == 4,
                "NPC 预览、任务图标和场景共用同一槽位");
            npc.NextMotion = long.MaxValue;
            for (int d = 0; d < 8; d++)
            for (int i = 0; i < 4; i++)
            {
                npc.Direction = (MirDirection)d;
                npc.FrameIndex = i;
                npc.Process();
                Check(npc.DrawFrame == 120 + 4 * d + i && npc.DrawWingFrame == 0, $"NPC 方向 {d} 帧 {i}");
                CheckPixel(npc.BodyLibrary, npc.DrawFrame);
            }
            npc.Image = 20003;
            npc.LoadLibrary();
            npc.FrameIndex = 3;
            npc.Process();
            Check(npc.DrawFrame == 180 && npc.BaseIndex == 180, "NPC 换形清旧帧，缺图时回退到本人的站姿");
            Check(Settings.Originals.Npc(20003).Picture(240, MirDirection.Right) == 180, "NPC 不取下一位的图");

            npc.Image = 20005;
            npc.Direction = MirDirection.Right;
            npc.LoadLibrary();
            Check(npc.DrawFrame == 309 && npc.BaseIndex == 309, "站姿首帧空时保留同向可用帧和任务图标");
            Check(Settings.Originals.Npc(20005).Picture(298, MirDirection.Up) == 301, "不得退到前一个槽位");
            Check(Settings.Originals.Npc(20006).Picture(360, MirDirection.Up) == 410,
                "站姿全空仍限定在当前 NPC 的 60 帧内寻找可用图");

            // 走一次高级标签解析及实际控件构造，不创建图形设备。
            var tags = new List<NpcLayoutTag>();
            NpcAdvancedLayout.ExtractWidgets("<Monster:20011:12:34:17>", tags);
            var dialog = (NPCDialog)RuntimeHelpers.GetUninitializedObject(typeof(NPCDialog));
            GC.SuppressFinalize(dialog);
            typeof(MirControl).GetProperty(nameof(MirControl.Controls))!.SetValue(dialog, new List<MirControl>());
            var create = typeof(NPCDialog).GetMethod("CreateAdvancedControl", BindingFlags.NonPublic | BindingFlags.Instance)!;
            using var preview = (MirImageControl)create.Invoke(dialog, [tags.Single()])!;
            Check(preview.Index == 377 && preview.Library == Settings.Originals.Library("Mon2"),
                "高级对话框解析外观号和相对帧号");
            CheckPixel(preview.Library, preview.Index);

            VersionProfile.Save(game, choice with { Enabled = false });
            Settings.LoadResources();
            Check(Settings.Originals == null, "关掉开关时不分配原图库");
            Check(SpinWait.SpinUntil(() => Libraries.Loaded, 10000), "引擎原有库初始化完成");
            npc.Image = ushort.MaxValue;
            npc.LoadLibrary();
            Check(npc.BodyLibrary == null && npc.BaseIndex == 0 && npc.Frames == FrameSet.DefaultNPC,
                "从原版合图库换到缺图外观，不串用上一位 NPC 的图");

            npc.Image = 0;
            npc.LoadLibrary();
            Check(npc.BaseIndex == 0 && npc.BodyLibrary == Libraries.NPCs[0] &&
                npc.Frame == npc.Frames[MirAction.Standing] && npc.DrawFrame == 0, "换回引擎 NPC 立即清除合图库偏移");
            var previous = npc.BodyLibrary;
            npc.Image = ushort.MaxValue;
            npc.LoadLibrary();
            Check(previous != null && npc.BodyLibrary == previous && npc.BaseIndex == 0,
                "关闭原图库后脚本换到缺图外观，保留引擎 NPC 原来的库");
            var missing = new NPCObject(73) { Image = ushort.MaxValue };
            missing.LoadLibrary();
            Check(missing.BodyLibrary == null && missing.Frames == FrameSet.DefaultNPC,
                "首次出现就缺图的 NPC 不借用其他人的库");
            Check(ShandaActor.Preview(0, false, null, out var engine, out int number) &&
                engine == Libraries.Monsters[0] && number == 20, "引擎怪物提示框保留第 20 张");
            Check(ShandaActor.Preview(0, true, null, out engine, out number) &&
                engine == Libraries.NPCs[0] && number == 0, "引擎 NPC 提示框保留第 0 张");
            Check(!ShandaActor.Preview(-1, false, 1, out _, out _) &&
                !ShandaActor.Preview(20011, false, null, out _, out _), "关闭后异常编号不越界");
            monster.Load(new S.ObjectMonster { Image = (Monster)20011 }, true);
            Check(monster.BodyLibrary == null && monster.Frames == FrameSet.DefaultMonster, "关闭后场景忽略不存在的高编号库");
            Console.WriteLine($"怪物和 NPC 实际取图检查通过 {count} 项");
        }
        finally
        {
            Settings.P_Client = saved;
            Directory.SetCurrentDirectory(working);
            Settings.LoadResources();
            MapObject.User = null;
            GameScene.Scene = null;
            MapControl.Objects.Clear();
            MapControl.ObjectsList.Clear();
        }
    }
}
