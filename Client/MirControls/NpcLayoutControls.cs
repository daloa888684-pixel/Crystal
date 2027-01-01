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

        /// <param name="skinFirst">脚本面板：界面套自带的图库先找，脚本里写版本原来的图库名就能用（claude/script-panels）。别的地方还是先找客户端自己的，同名的不换。</param>
        public static MLibrary GetLibrary(string name, bool skinFirst = false)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            if (skinFirst && InterfaceImages.Current?.Pictures?.Find(name.Trim()) is { } skin) return skin;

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

            if (_libraries.TryGetValue(name.Trim(), out MLibrary result)) return result;
            return InterfaceImages.Current?.Pictures?.Find(name.Trim());
        }

        public static Size GetSize(NpcImageRef image)
        {
            if (image == null) return Size.Empty;

            if (image.IsFile)
            {
                FileTexture tex = GetFile(image.File);
                return tex == null ? Size.Empty : tex.Size;
            }

            MLibrary lib = GetLibrary(image.Library, image.SkinFirst);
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

            MLibrary lib = GetLibrary(image.Library, image.SkinFirst);
            if (lib == null) return;
            lib.Draw(image.Index, location, Color.White, false, opacity);
        }

        /// <summary>把图里的一块画到指定的地方，大小不一样就拉伸。</summary>
        public static void Draw(NpcImageRef image, Rectangle from, Rectangle to, float opacity)
        {
            if (image == null) return;
            if (image.IsFile)
            {
                FileTexture tex = GetFile(image.File);
                if (tex?.Texture == null || tex.Texture.Disposed) return;
                DXManager.DrawStretched(tex.Texture, Rectangle.Intersect(from, new Rectangle(Point.Empty, tex.Size)), to, opacity);
                return;
            }

            GetLibrary(image.Library, image.SkinFirst)?.Draw(image.Index, from, to, opacity);
        }

        public static Point GetOffSet(NpcImageRef image) =>
            image == null || image.IsFile ? Point.Empty : GetLibrary(image.Library, image.SkinFirst)?.GetOffSet(image.Index) ?? Point.Empty;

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

        /// <summary>离开游戏时放掉，下次用到再读。</summary>
        public static void ClearFiles()
        {
            foreach (FileTexture tex in FileCache.Values)
                if (tex?.Texture != null && !tex.Texture.Disposed) tex.Texture.Dispose();
            FileCache.Clear();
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

        private NpcLayoutTag _extra;
        private NpcImageRef[] _frames;
        private NpcGrid? _grid;
        private bool _bar, _blend, _offset;
        private long _start;

        /// <summary>动画、九宫格、进度条这些补充属性（claude/npc-layout-more）。一样都没写就不留，照原来的画。</summary>
        public NpcLayoutTag Extra
        {
            set
            {
                int count = value.Frames();
                _grid = NpcGrid.Parse(value.Get("grid"));
                _bar = value.IsBar();
                _blend = value.GetBool("blend");
                _offset = value.GetBool("offset");
                _frames = count > 1 ? new NpcImageRef[count] : null;
                _extra = _frames != null || _grid != null || _bar || _blend || _offset ? value : null;
                // 一直放的动画跟着总时钟走，页面自己刷新时不会每次从头来
                _start = value.GetInt("loop") > 0 ? CMain.Time : 0;
            }
        }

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
            if (_extra == null)
            {
                NpcLayoutAssets.Draw(Current, DisplayLocation, Opacity);
                return;
            }

            NpcImageRef image = Current;
            if (_frames != null && image == Normal)
            {
                int step = _extra.FrameAt(CMain.Time - _start);
                image = _frames[step] ??= Normal.Next(step);
            }

            Size size = NpcLayoutAssets.GetSize(image);
            if (size.IsEmpty) return;
            Point at = DisplayLocation;
            if (_offset) at.Offset(NpcLayoutAssets.GetOffSet(image));

            bool old = DXManager.Blending;
            if (_blend) NpcScrollList.SetBlend(true);
            if (_grid is { } grid)
            {
                Rectangle part = _bar ? _extra.BarPart(Size) : new Rectangle(Point.Empty, Size);
                part.Offset(at);
                foreach (var (from, to) in grid.Pieces(size, part.Size))
                    NpcLayoutAssets.Draw(image, from, new Rectangle(part.X + to.X, part.Y + to.Y, to.Width, to.Height), Opacity);
            }
            else
            {
                Rectangle part = _bar ? _extra.BarPart(size) : new Rectangle(Point.Empty, size);
                NpcLayoutAssets.Draw(image, part, new Rectangle(at.X + part.X, at.Y + part.Y, part.Width, part.Height), Opacity);
            }
            if (_blend) NpcScrollList.SetBlend(old);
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
