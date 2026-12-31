using System.Drawing.Imaging;
using System.Reflection;
using Client;
using Launcher;

internal static class LauncherAppearanceChecks
{
    private static int _count;

    public static void Run()
    {
        Exception problem = null;
        var ui = new Thread(() =>
        {
            try { CheckWindow(); }
            catch (Exception error) { problem = error; }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.Start();
        ui.Join();
        if (problem != null) throw new InvalidOperationException("登录器外观检查未通过", problem);
        Console.WriteLine($"登录器外观通过 {_count} 项");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        _count++;
    }

    private static void CheckWindow()
    {
        string previous = Directory.GetCurrentDirectory();
        string client = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "外观-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            Directory.SetCurrentDirectory(client);
            Settings.P_Client = client + Path.DirectorySeparatorChar;
            Settings.Load();
            Exercise(client);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            Directory.Delete(client, true);
        }
    }

    // 只构造控件，既不显示窗体也不进入消息循环。加载和关闭回调负责真正的更新，测试不调用它们。
    private static void WithForm(Action<AMain> inspect)
    {
        using var form = new AMain();
        form.InterfaceTimer.Stop();
        using var settings = (Form)typeof(AMain).GetField("ConfigForm", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(form);
        inspect(form);
        Check(form._workThread == null && !form.Completed && !form.Checked && form.DownloadList.Count == 0, "没有启动更新");
    }

    private static void Exercise(string client)
    {
        string folder = Path.Combine(client, "登录器");
        string FileAt(string name) => Path.Combine(folder, name);
        string errors = Path.Combine(client, "Error.txt");
        Control Part(Form form, string name) => form.Controls.Find(name, true).Single();
        static int ColorAt(Image image) => ((Bitmap)image).GetPixel(image.Width / 2, image.Height / 2).ToArgb();
        static int IconColor(Form form)
        {
            using var image = form.Icon.ToBitmap();
            return ColorAt(image);
        }
        void Picture(string name, int width, int height, Color color)
        {
            using var image = new Bitmap(width, height);
            using (var canvas = Graphics.FromImage(image)) canvas.Clear(color);
            image.Save(FileAt(name + ".png"), ImageFormat.Png);
        }
        (string Label, string Control, int Width, int Height)[] buttons =
            [("开始游戏", "Launch_pb", 131, 56), ("设置", "Config_pb", 22, 23), ("关闭", "Close_pb", 22, 23)];
        string[] states = ["普通", "悬停", "按下"];
        Color[] colors = [Color.Goldenrod, Color.Teal, Color.Crimson];
        int[] Cycle(PictureBox button)
        {
            var values = new List<int> { ColorAt(button.Image) };
            foreach (string action in new[] { "OnMouseEnter", "OnMouseDown", "OnMouseUp", "OnMouseLeave" })
            {
                EventArgs e = action is "OnMouseDown" or "OnMouseUp"
                    ? new MouseEventArgs(MouseButtons.Left, 1, 2, 2, 0) : EventArgs.Empty;
                typeof(Control).GetMethod(action, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [e]);
                values.Add(ColorAt(button.Image));
            }
            return values.ToArray();
        }
        string originalTitle = null;
        int originalBackground = 0, originalIcon = 0;
        Rectangle notice = default;
        var standard = new Dictionary<string, int[]>();
        var bounds = new Dictionary<string, Rectangle>();
        WithForm(form =>
        {
            originalTitle = form.Text;
            originalBackground = ColorAt(form.BackgroundImage);
            originalIcon = IconColor(form);
            notice = Part(form, "Main_browser").Bounds;
            foreach (var button in buttons)
            {
                var box = (PictureBox)Part(form, button.Control);
                bounds[button.Control] = box.Bounds;
                standard[button.Control] = Cycle(box);
            }
        });
        Check(!Directory.Exists(folder), "无外观时不创建目录");
        Directory.CreateDirectory(folder);
        Picture("背景", 804, 558, Color.Indigo);
        Picture("图标", 32, 32, Color.Chartreuse);
        File.WriteAllText(FileAt("标题.txt"), "远山登录器");
        File.WriteAllText(FileAt("公告布局.txt"), "[公告]\n位置=41,72\n大小=700,356");
        foreach (var button in buttons)
            for (int i = 0; i < 3; i++)
                Picture(button.Label + "_" + states[i], button.Width, button.Height, colors[i]);

        WithForm(form =>
        {
            Check(form.Text == "远山登录器", "没有读取登录器标题");
            Check(ColorAt(form.BackgroundImage) == Color.Indigo.ToArgb(), "背景");
            Check(IconColor(form) == Color.Chartreuse.ToArgb(), "图标");
            var area = Part(form, "Main_browser");
            double sx = form.ClientSize.Width / 804d, sy = form.ClientSize.Height / 558d;
            Console.WriteLine($"登录器 {form.ClientSize}，公告 {notice} → {area.Bounds}");
            Check(Math.Abs(area.Left - 41 * sx) <= 0.51 && Math.Abs(area.Top - 72 * sy) <= 0.51 &&
                Math.Abs(area.Right - 741 * sx) <= 0.51 && Math.Abs(area.Bottom - 428 * sy) <= 0.51 &&
                area.Top >= Part(form, "Movement_panel").Bottom && area.Bottom <= Part(form, "CurrentFile_label").Top &&
                !area.Visible, "按窗口比例移动公告且不主动打开网页");
            foreach (var button in buttons)
            {
                var box = (PictureBox)Part(form, button.Control);
                Check(box.Bounds == bounds[button.Control], button.Label + " 点击范围");
                Check(Cycle(box).SequenceEqual(new[] { 0, 1, 2, 0, 0 }.Select(i => colors[i].ToArgb())), button.Label + " 三态");
            }
            File.Delete(FileAt("背景.png"));
            Check(ColorAt(form.BackgroundImage) == Color.Indigo.ToArgb(), "解码后文件可换");
        });
        Picture("背景", 80, 55, Color.Indigo);
        File.WriteAllText(FileAt("设置_悬停.png"), "不是图片");
        File.WriteAllText(FileAt("图标.png"), "不是图片");
        File.WriteAllText(FileAt("标题.txt"), "一行\n多一行");
        File.WriteAllText(FileAt("公告布局.txt"), "; 留空\n[公告]\n位置=5,8\n大小=300,200");
        WithForm(form =>
        {
            Check(form.Text == originalTitle && IconColor(form) == originalIcon, "坏标题和图标回到原设置");
            Check(ColorAt(form.BackgroundImage) == originalBackground, "背景尺寸不合回退");
            Check(Part(form, "Main_browser").Bounds == notice, "公告不能压到拖动栏和设置按钮");
            var cycle = Cycle((PictureBox)Part(form, "Config_pb"));
            Check(cycle[0] == colors[0].ToArgb() && cycle[1] == standard["Config_pb"][1] &&
                cycle[2] == colors[2].ToArgb(), "只回退损坏的一态");
        });
        string log = File.ReadAllText(errors);
        Check(log.Contains("公告布局.txt｜第 3 行") && log.Contains("标题.txt｜第 2 行") && log.Contains("设置_悬停.png"),
            "中文报错写明原文件和位置");
        File.WriteAllBytes(FileAt("标题.txt"), [0x41, 0x0A, 0xFF]);
        File.WriteAllText(FileAt("公告布局.txt"), "[公告]\n位置=11,53\n; 留空\n图=Title,1");
        string prior = File.ReadAllText(errors);
        WithForm(form => Check(form.Text == originalTitle && Part(form, "Main_browser").Bounds == notice,
            "错误编码、无关参数均保留原设置"));
        string appended = File.ReadAllText(errors)[prior.Length..];
        Check(appended.Contains("标题.txt｜第 2 行") && appended.Contains("公告布局.txt｜第 4 行"), "错误定位在原行");
        Directory.Move(folder, folder + "-保留");
        WithForm(form =>
        {
            Check(form.Text == originalTitle && IconColor(form) == originalIcon &&
                ColorAt(form.BackgroundImage) == originalBackground && Part(form, "Main_browser").Bounds == notice, "移开目录后完全恢复");
            foreach (var button in buttons)
                Check(Cycle((PictureBox)Part(form, button.Control)).SequenceEqual(standard[button.Control]), button.Label + " 原状态");
        });
    }
}
