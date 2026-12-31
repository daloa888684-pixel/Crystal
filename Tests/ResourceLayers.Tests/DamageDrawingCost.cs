using System.Diagnostics;
using Client;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using SlimDX.Direct3D9;

internal static class DamageDrawingCost
{
    public static void Run(string root)
    {
        string previous = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(root);
            Settings.P_Client = root + Path.DirectorySeparatorChar;
            Settings.ScreenWidth = 1024;
            Settings.ScreenHeight = 768;
            using var window = new Form { ClientSize = new Size(1024, 768), ShowInTaskbar = false };
            using var graphics = CMain.Graphics = window.CreateGraphics();
            using var d3d = new Direct3D();
            var options = new PresentParameters
            {
                BackBufferWidth = 1024, BackBufferHeight = 768, BackBufferFormat = Format.X8R8G8B8,
                SwapEffect = SwapEffect.Discard, PresentationInterval = PresentInterval.Immediate,
                PresentFlags = PresentFlags.LockableBackBuffer, Windowed = true
            };
            using var device = DXManager.Device = new Device(d3d, 0, DeviceType.Hardware, window.Handle,
                CreateFlags.HardwareVertexProcessing, options);
            using var sprite = DXManager.Sprite = new Sprite(device);
            double stock = Measure("自带");
            CombatAppearanceChecks.WriteSample(root);
            CombatAppearanceChecks.Select(root);
            try
            {
                double custom = Measure("自制数字");
                Console.WriteLine($"200 条同屏飘字变化 {custom / stock - 1:P1}");
                if (custom > stock * 1.1) throw new InvalidOperationException("飘字绘制增加超过一成");
                CombatAppearanceChecks.DrawBars(device, sprite);
            }
            finally { CombatAppearanceChecks.Select(root, ""); }
        }
        finally { Directory.SetCurrentDirectory(previous); }
    }

    private static double Measure(string group)
    {
        CMain.Time = 0;
        var actors = Enumerable.Range(0, 20).Select(i => new DecoObject((uint)i + 1)
        {
            DisplayRectangle = new Rectangle(70 + i % 5 * 190, 190 + i / 5 * 170, 48, 32)
        }).ToArray();
        for (int i = 0; i < 200; i++)
        {
            var damage = new Damage((-(1000 + i * 127)).ToString("#,##0"), 1000, Color.Red) { Offset = i % 10 * 12 };
            if (InterfaceImages.Current != null)
                damage.Number = InterfaceImages.Current.Combat.CreateNumber((CombatNumber)(i % 5), -(1000 + i * 127))
                    ?? throw new InvalidOperationException("没有取到自制数字");
            actors[i / 10].Damages.Add(damage);
        }

        void Draw()
        {
            CMain.DPSCounter = 0;
            CMain.Time++;
            DXManager.Device.BeginScene();
            DXManager.Sprite.Begin(SpriteFlags.AlphaBlend);
            foreach (var actor in actors) actor.DrawDamages();
            DXManager.Sprite.End();
            DXManager.Device.EndScene();
            if (CMain.DPSCounter != 200) throw new InvalidOperationException($"实际绘制 {CMain.DPSCounter}，应为 200");
        }

        try
        {
            var clock = Stopwatch.StartNew();
            Draw();
            double first = clock.Elapsed.TotalMilliseconds;
            if (InterfaceImages.Current != null && actors.SelectMany(actor => actor.Damages).Any(d => d.DamageLabel != null))
                throw new InvalidOperationException("发生文字回退，数字计时无效");
            for (int i = 0; i < 8; i++) Draw();
            // 同一设备、同一场景。计入全部飘字和批次提交，排除窗口合成及显示器刷新等待。
            var samples = new double[9];
            for (int n = 0; n < samples.Length; n++)
            {
                clock.Restart();
                for (int i = 0; i < 24; i++) Draw();
                clock.Stop();
                samples[n] = clock.Elapsed.TotalMicroseconds / 24;
                DXManager.Device.Present();
            }
            Array.Sort(samples);
            double median = samples[samples.Length / 2];
            Console.WriteLine($"{group} 200 条，首帧 {first:F2} ms，每帧中位 {median:F2} μs，提交 {CMain.DPSCounter} 次");
            return median;
        }
        finally
        {
            CMain.Time = 2000;
            foreach (var actor in actors)
            {
                actor.DrawDamages();
                MapControl.Objects.Remove(actor.ObjectID);
                MapControl.ObjectsList.Remove(actor);
            }
            if (actors.Any(actor => actor.Damages.Count != 0) || DXManager.TextureList.Count != 0)
                throw new InvalidOperationException("飘字或纹理未到期清理");
        }
    }
}
