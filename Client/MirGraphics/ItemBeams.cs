using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SlimDX;
using SlimDX.Direct3D9;

namespace Client.MirGraphics
{
    /// <summary>
    /// 地面物品光柱。颜色编号由服务端决定（见服务端 Configs/PickupSystem.ini 的 [Beam] 和 Configs/ItemBeam.txt）。
    /// 自定义光柱图：放在客户端 Data\ItemBeam\ 下，PNG（带透明通道），光柱底部对准物品中心。
    ///   单张：  {编号}.png            例如 7.png
    ///   动画：  {编号}_0.png, {编号}_1.png, ...  （每帧 100 毫秒，连续编号）
    /// 没有图片时用程序画的渐变光柱。
    /// </summary>
    public static class ItemBeams
    {
        // 0=不显示 1=白 2=绿 3=蓝 4=紫 5=橙 6=红 7=金
        public static readonly Color[] Colours =
        {
            Color.Transparent,
            Color.FromArgb(235, 235, 235),
            Color.FromArgb(60, 230, 90),
            Color.FromArgb(40, 150, 255),
            Color.FromArgb(190, 80, 255),
            Color.FromArgb(255, 140, 20),
            Color.FromArgb(255, 40, 40),
            Color.FromArgb(255, 210, 40),
        };

        private const int BeamWidth = 40, BeamHeight = 200, FrameTime = 100;

        private sealed class BeamTexture
        {
            public Texture[] Frames;
            public Size Size;
            public bool Custom;
        }

        private static readonly Dictionary<byte, BeamTexture> Cache = new Dictionary<byte, BeamTexture>();

        public static Color GetColour(byte beam)
        {
            return beam < Colours.Length ? Colours[beam] : Colours[Colours.Length - 1];
        }

        /// <param name="bottom">光柱底部（物品中心）的屏幕坐标</param>
        /// <param name="seed">让每根光柱的闪烁错开</param>
        public static void Draw(byte beam, Point bottom, uint seed, float opacity = 1F)
        {
            if (beam == 0 || DXManager.Device == null) return;

            BeamTexture tex = Get(beam);
            if (tex == null || tex.Frames.Length == 0) return;

            Texture frame = tex.Frames.Length == 1 ? tex.Frames[0] : tex.Frames[(int)((CMain.Time / FrameTime) % tex.Frames.Length)];
            if (frame == null || frame.Disposed) return;

            int x = bottom.X - tex.Size.Width / 2;
            int y = bottom.Y - tex.Size.Height + (tex.Custom ? 0 : 12);

            if (x >= Settings.ScreenWidth || y >= Settings.ScreenHeight || x + tex.Size.Width < 0 || y + tex.Size.Height < 0)
                return;

            //程序光柱轻微呼吸闪烁，自定义图按原样显示
            float pulse = tex.Custom ? 1F : 0.70F + 0.30F * (float)Math.Sin((CMain.Time + seed * 137L) / 320.0);
            int alpha = Math.Max(0, Math.Min(255, (int)(255 * pulse * opacity)));

            bool oldBlend = DXManager.Blending;
            DXManager.SetBlend(true);
            DXManager.Draw(frame, new Rectangle(0, 0, tex.Size.Width, tex.Size.Height), new Vector3(x, y, 0F), Color.FromArgb(alpha, 255, 255, 255));
            DXManager.SetBlend(oldBlend);
        }

        private static BeamTexture Get(byte beam)
        {
            if (Cache.TryGetValue(beam, out BeamTexture tex))
            {
                if (tex == null) return null;
                bool lost = false;
                for (int i = 0; i < tex.Frames.Length; i++)
                    if (tex.Frames[i] == null || tex.Frames[i].Disposed) lost = true;
                if (!lost) return tex;
            }

            try
            {
                tex = LoadCustom(beam) ?? CreateDefault(beam);
            }
            catch
            {
                tex = null;
            }

            Cache[beam] = tex;
            return tex;
        }

        private static BeamTexture LoadCustom(byte beam)
        {
            if (!Directory.Exists(Settings.ItemBeamPath)) return null;

            List<string> files = new List<string>();
            string single = Path.Combine(Settings.ItemBeamPath, beam + ".png");

            if (File.Exists(single))
                files.Add(single);
            else
            {
                for (int i = 0; i < 64; i++)
                {
                    string file = Path.Combine(Settings.ItemBeamPath, beam + "_" + i + ".png");
                    if (!File.Exists(file)) break;
                    files.Add(file);
                }
            }

            if (files.Count == 0) return null;

            BeamTexture result = new BeamTexture { Custom = true, Frames = new Texture[files.Count] };

            for (int i = 0; i < files.Count; i++)
            {
                using (Bitmap source = new Bitmap(files[i]))
                using (Bitmap image = source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb))
                {
                    if (i == 0) result.Size = image.Size;
                    result.Frames[i] = CreateTexture(image);
                }
            }

            return result;
        }

        private static BeamTexture CreateDefault(byte beam)
        {
            Color colour = GetColour(beam);

            using (Bitmap image = new Bitmap(BeamWidth, BeamHeight, PixelFormat.Format32bppArgb))
            {
                float cx = (BeamWidth - 1) / 2F;
                float baseY = BeamHeight - 12;

                for (int y = 0; y < BeamHeight; y++)
                {
                    //越往上越淡
                    float v = y / (float)(BeamHeight - 1);
                    float fade = (float)Math.Pow(v, 1.6);

                    for (int x = 0; x < BeamWidth; x++)
                    {
                        float dx = Math.Abs(x - cx);
                        float core = (float)Math.Exp(-Math.Pow(dx / 2.2, 2));       //中间亮线
                        float glow = (float)Math.Exp(-Math.Pow(dx / 7.5, 2)) * 0.55F; //外层光晕

                        float column = (core + glow) * fade;

                        //底部椭圆光圈
                        float ex = (x - cx) / (BeamWidth / 2F);
                        float ey = (y - baseY) / 7F;
                        float ring = (float)Math.Max(0, 1 - Math.Sqrt(ex * ex + ey * ey)) * 0.9F;

                        float intensity = Math.Min(1F, column + ring);
                        if (y > baseY + 7) intensity *= Math.Max(0, 1 - (y - baseY - 7) / 5F);

                        float white = Math.Min(1F, core * 0.65F + ring * 0.3F);
                        int r = (int)(colour.R + (255 - colour.R) * white);
                        int g = (int)(colour.G + (255 - colour.G) * white);
                        int b = (int)(colour.B + (255 - colour.B) * white);
                        int a = (int)(255 * intensity);

                        image.SetPixel(x, y, Color.FromArgb(Math.Max(0, Math.Min(255, a)), r, g, b));
                    }
                }

                return new BeamTexture { Custom = false, Size = image.Size, Frames = new[] { CreateTexture(image) } };
            }
        }

        private static Texture CreateTexture(Bitmap image)
        {
            Texture texture = new Texture(DXManager.Device, image.Width, image.Height, 1, Usage.None, Format.A8R8G8B8, Pool.Managed);
            DataRectangle stream = texture.LockRectangle(0, LockFlags.Discard);

            BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[image.Width * 4];
                for (int y = 0; y < image.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    Marshal.Copy(row, 0, stream.Data.DataPointer + y * stream.Pitch, row.Length);
                }
            }
            finally
            {
                image.UnlockBits(data);
                texture.UnlockRectangle(0);
            }

            return texture;
        }

        public static void Dispose()
        {
            foreach (BeamTexture tex in Cache.Values)
            {
                if (tex?.Frames == null) continue;
                foreach (Texture t in tex.Frames)
                    if (t != null && !t.Disposed) t.Dispose();
            }
            Cache.Clear();
        }
    }
}
