using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using Client.MirGraphics;
using SlimDX;
using SlimDX.Direct3D9;

namespace Client.MirControls
{
    /// <summary>
    /// NPC 排版标签用的图片（feature: claude/npc-text-layout）。
    /// 两种写法：库名/编号（客户端 Data 里的 .Lib，比如 Prguse2/361），或者 PNG/JPG/BMP 文件（放客户端 Data\NpcUI\ 下，写 img=商城/背景.png）。
    /// </summary>
    public static class NpcLayoutAssets
    {
        public static string ImagePath = @".\Data\NpcUI\";

        private static Dictionary<string, MLibrary> _libraries;

        private sealed class FileTexture
        {
            public Texture Texture;
            public Size Size;
        }

        private static readonly Dictionary<string, FileTexture> FileCache = new Dictionary<string, FileTexture>(StringComparer.OrdinalIgnoreCase);

        /// <summary>按名字找客户端的图片库（Libraries 里的公开字段名，不分大小写，比如 Prguse、Prguse2、Prguse3、UI_32bit、Title、Items、MagIcon）。</summary>
        private static readonly FieldInfo FileNameField = typeof(MLibrary).GetField("_fileName", BindingFlags.NonPublic | BindingFlags.Instance);

        public static MLibrary GetLibrary(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            if (_libraries == null)
            {
                Dictionary<string, MLibrary> map = new Dictionary<string, MLibrary>(StringComparer.OrdinalIgnoreCase);
                foreach (FieldInfo field in typeof(Libraries).GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (field.FieldType != typeof(MLibrary)) continue;
                    if (field.GetValue(null) is MLibrary lib)
                    {
                        map[field.Name] = lib;
                        //也认 Data 目录里的文件名，比如 MMap.Lib = MiniMap、StateItem.Lib = StateItems
                        string file = FileNameField?.GetValue(lib) as string;
                        if (!string.IsNullOrEmpty(file))
                        {
                            string shortName = Path.GetFileNameWithoutExtension(file);
                            if (!map.ContainsKey(shortName)) map[shortName] = lib;
                        }
                    }
                }
                _libraries = map;
            }

            _libraries.TryGetValue(name.Trim(), out MLibrary result);
            return result;
        }

        public static Size GetSize(NpcImageRef image)
        {
            if (image == null) return Size.Empty;

            if (image.IsFile)
            {
                FileTexture tex = GetFile(image.File);
                return tex == null ? Size.Empty : tex.Size;
            }

            MLibrary lib = GetLibrary(image.Library);
            if (lib == null) return Size.Empty;
            return lib.GetSize(image.Index);
        }

        public static bool Exists(NpcImageRef image)
        {
            return !GetSize(image).IsEmpty;
        }

        public static void Draw(NpcImageRef image, Point location, float opacity = 1F)
        {
            if (image == null) return;

            if (image.IsFile)
            {
                FileTexture tex = GetFile(image.File);
                if (tex == null || tex.Texture == null || tex.Texture.Disposed) return;
                DXManager.DrawOpaque(tex.Texture, new Rectangle(0, 0, tex.Size.Width, tex.Size.Height), new Vector3(location.X, location.Y, 0F), Color.White, opacity);
                return;
            }

            MLibrary lib = GetLibrary(image.Library);
            if (lib == null) return;
            lib.Draw(image.Index, location, Color.White, false, opacity);
        }

        private static FileTexture GetFile(string relative)
        {
            if (string.IsNullOrEmpty(relative) || DXManager.Device == null) return null;

            if (FileCache.TryGetValue(relative, out FileTexture tex))
            {
                if (tex == null) return null;
                if (tex.Texture != null && !tex.Texture.Disposed) return tex;
            }

            try
            {
                tex = LoadFile(relative);
            }
            catch
            {
                tex = null;
            }

            FileCache[relative] = tex;
            return tex;
        }

        private static FileTexture LoadFile(string relative)
        {
            string path = Path.Combine(ImagePath, relative);
            if (!File.Exists(path))
            {
                //也认从客户端根目录写起的路径，比如 Data\NpcUI\xx.png
                if (relative.StartsWith("Data\\", StringComparison.OrdinalIgnoreCase) && File.Exists(".\\" + relative))
                    path = ".\\" + relative;
                else
                    return null;
            }

            using (Bitmap source = new Bitmap(path))
            using (Bitmap image = source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb))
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

                return new FileTexture { Texture = texture, Size = image.Size };
            }
        }
    }

    /// <summary>排版用的图片 / 图片按钮。Normal 平时，Hover 鼠标放上去，Pressed 按下（没给就用 Normal）。</summary>
    public sealed class NpcLayoutImage : MirControl
    {
        public NpcImageRef Normal, Hover, Pressed;
        private bool _over, _down;

        public NpcLayoutImage()
        {
            BackColour = Color.Empty;
        }

        public NpcImageRef Current
        {
            get
            {
                if (_down && Pressed != null) return Pressed;
                if (_over && Hover != null) return Hover;
                return Normal;
            }
        }

        protected internal override void DrawControl()
        {
            base.DrawControl();
            NpcLayoutAssets.Draw(Current, DisplayLocation, Opacity);
        }

        protected override void OnMouseEnter()
        {
            _over = true;
            base.OnMouseEnter();
        }

        protected override void OnMouseLeave()
        {
            _over = false;
            _down = false;
            base.OnMouseLeave();
        }

        public override void OnMouseDown(MouseEventArgs e)
        {
            _down = true;
            base.OnMouseDown(e);
        }

        public override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            base.OnMouseUp(e);
        }
    }

    /// <summary>没给按钮图片时程序画的按钮：深色底 + 金边，鼠标放上去变亮。</summary>
    public sealed class NpcLayoutBoxButton : MirControl
    {
        public static readonly Color NormalBack = Color.FromArgb(220, 48, 32, 16);
        public static readonly Color HoverBack = Color.FromArgb(230, 96, 64, 24);
        public static readonly Color DownBack = Color.FromArgb(230, 32, 20, 8);

        public NpcLayoutBoxButton()
        {
            BackColour = NormalBack;
            DrawControlTexture = true;
            Border = true;
            BorderColour = Color.FromArgb(200, 160, 100);
        }

        protected override void OnMouseEnter()
        {
            BackColour = HoverBack;
            base.OnMouseEnter();
        }

        protected override void OnMouseLeave()
        {
            BackColour = NormalBack;
            base.OnMouseLeave();
        }

        public override void OnMouseDown(MouseEventArgs e)
        {
            BackColour = DownBack;
            base.OnMouseDown(e);
        }

        public override void OnMouseUp(MouseEventArgs e)
        {
            BackColour = HoverBack;
            base.OnMouseUp(e);
        }
    }
}
