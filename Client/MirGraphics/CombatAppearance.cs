using System.Globalization;
using SlimDX;

namespace Client.MirGraphics;

/// <summary>按套名保留已检查的数字组。任一张缺失或读不出时，整组沿用游戏文字。</summary>
internal sealed class CombatAppearance
{
    private readonly InterfaceImages _images;
    private readonly byte[][][] _digits = new byte[5][][];
    private readonly bool[] _checked = new bool[5];
    internal CombatNames Names { get; } = new();

    internal CombatAppearance(InterfaceImages images, string folder, Action<string> log)
    {
        _images = images;
        string file = ResourcePaths.Resolve(folder, Path.Combine("布局", CombatNames.Window + ".txt"));
        if (file == null)
        {
            log($"战斗显示｜{folder}｜不能读取链接目录或链接文件，沿用原外观");
            return;
        }
        if (!File.Exists(file)) return;
        void Report(int line, string reason) => log($"配置报错｜{file}｜第 {line} 行｜{reason}");
        var layout = LayoutFile.Load(file, Report);
        if (layout == null) return;
        foreach (var (name, section) in layout.Sections)
        {
            if (name == CombatNames.Section) Names = section.Combat;
            else Report(section.Line, "战斗显示只认 [战斗] 段，跳过这一段");
        }
    }

    internal static Color NameColour(Color original, bool player)
    {
        if (original.ToArgb() != Color.White.ToArgb()) return original;
        var names = InterfaceImages.Current?.Combat.Names;
        return (player ? names?.Player : names?.Monster) ?? original;
    }

    internal static int TitleHeight => InterfaceImages.Current?.Combat.Names.TitleHeight ?? CombatNames.DefaultHeight;

    private byte[][] Digits(CombatNumber kind)
    {
        int group = (int)kind;
        if ((uint)group >= _checked.Length) return null;
        if (_checked[group]) return _digits[group];
        _checked[group] = true;
        var digits = new byte[10][];
        for (int i = 0; i < digits.Length; i++)
        {
            var pixels = _images.Get(CombatImages.Digit(kind, i))?.Pixels;
            if (pixels == null) return null;
            digits[i] = pixels;
        }
        return _digits[group] = digits;
    }

    internal Number CreateNumber(CombatNumber kind, int value)
    {
        byte[][] digits = Digits(kind);
        if (digits == null) return null;
        string text = Math.Abs((long)value).ToString(CultureInfo.InvariantCulture);
        return new Number(_images, digits, text);
    }

    // 数字跟着同一个飘字一起移动。首次绘制拼好一张小纹理，后续每帧只提交一次。
    internal sealed class Number(InterfaceImages owner, byte[][] digits, string text) : IDisposable
    {
        private readonly MImage _image = new()
        {
            Width = (short)(CombatImages.DigitWidth * text.Length), Height = CombatImages.DigitHeight
        };
        private bool _failed;

        internal byte[] Compose()
        {
            const int row = CombatImages.DigitWidth * 4;
            var combined = new byte[_image.Width * _image.Height * 4];
            for (int index = 0; index < text.Length; index++)
            {
                var digit = digits[text[index] - '0'];
                for (int y = 0; y < _image.Height; y++)
                    Buffer.BlockCopy(digit, y * row, combined, (y * text.Length + index) * row, row);
            }
            return combined;
        }

        internal bool Draw(Point location, int labelLength)
        {
            if (owner != InterfaceImages.Current || _failed) return false;
            if (!_image.TextureValid)
            {
                try { _image.CreateTexture(new ImageData(Compose(), null)); }
                catch
                {
                    _failed = true;
                    return false;
                }
            }
            _image.CleanTime = CMain.Time + Settings.CleanDelay;
            int x = location.X + labelLength * 3 - _image.Width / 2;
            DXManager.Draw(_image.Image, new Rectangle(0, 0, _image.Width, _image.Height),
                new Vector3(x, location.Y, 0), Color.White);
            return true;
        }

        public void Dispose()
        {
            if (_image.TextureValid) _image.DisposeTexture();
        }
    }
}
