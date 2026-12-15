using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using SlimDX;
using SlimDX.Direct3D9;

namespace Client.MirGraphics
{
    /// <summary>
    /// 称号图片（可选）。没有图片时头顶显示文字称号【名称】。
    /// 放在客户端 Data\Title\ 下，PNG 带透明通道，编号对应服务端 Configs\RebirthTitle\Titles.txt 的编号：
    ///   单张：  {编号}.png            例如 3.png
    ///   动画：  {编号}_0.png, {编号}_1.png, ...  （每帧 120 毫秒，连续编号）
    /// 图片底边中心对准名字上方。
    /// </summary>
    public static class TitleImages
    {
        public static string TitlePath = @".\Data\Title\";
        private const int FrameTime = 120;

        private sealed class TitleTexture
        {
            public Texture[] Frames;
            public Size Size;
        }

        private static readonly Dictionary<short, TitleTexture> Cache = new Dictionary<short, TitleTexture>();

        /// <returns>画了图片返回 true；没有图片返回 false（调用方改画文字）</returns>
        public static bool Draw(short index, Point bottomCentre)
        {
            if (index <= 0 || DXManager.Device == null) return false;

            TitleTexture tex = Get(index);
            if (tex == null || tex.Frames.Length == 0) return false;

            Texture frame = tex.Frames.Length == 1 ? tex.Frames[0] : tex.Frames[(int)((CMain.Time / FrameTime) % tex.Frames.Length)];
            if (frame == null || frame.Disposed) return false;

            int x = bottomCentre.X - tex.Size.Width / 2;
            int y = bottomCentre.Y - tex.Size.Height;

            if (x >= Settings.ScreenWidth || y >= Settings.ScreenHeight || x + tex.Size.Width < 0 || y + tex.Size.Height < 0)
                return true;

            DXManager.Draw(frame, new Rectangle(0, 0, tex.Size.Width, tex.Size.Height), new Vector3(x, y, 0F), Color.White);
            return true;
        }

        private static TitleTexture Get(short index)
        {
            if (Cache.TryGetValue(index, out TitleTexture tex))
            {
                if (tex == null) return null;
                bool lost = false;
                for (int i = 0; i < tex.Frames.Length; i++)
                    if (tex.Frames[i] == null || tex.Frames[i].Disposed) lost = true;
                if (!lost) return tex;
            }

            try
            {
                tex = Load(index);
            }
            catch
            {
                tex = null;
            }

            Cache[index] = tex;
            return tex;
        }

        private static TitleTexture Load(short index)
        {
            if (!Directory.Exists(TitlePath)) return null;

            List<string> files = new List<string>();
            string single = Path.Combine(TitlePath, index + ".png");

            if (File.Exists(single))
                files.Add(single);
            else
            {
                for (int i = 0; i < 64; i++)
                {
                    string file = Path.Combine(TitlePath, index + "_" + i + ".png");
                    if (!File.Exists(file)) break;
                    files.Add(file);
                }
            }

            if (files.Count == 0) return null;

            TitleTexture result = new TitleTexture { Frames = new Texture[files.Count] };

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
    }
}
