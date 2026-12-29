using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;

namespace Client.MirObjects
{
    /// <summary>
    /// 转生 / 称号 / 时装 / 翅膀（客户端显示部分）。
    /// 数值、规则都在服务端 Configs\RebirthTitle.ini 和 Configs\RebirthTitle\*.txt。
    /// </summary>
    public partial class PlayerObject
    {
        /// <summary>头顶显示用的转生次数（服务端 ShowOverHead=false 时为 0）</summary>
        public byte RebirthLevel;
        /// <summary>真实转生次数（只有自己知道，来自 UserExtraInfo，用于人物面板）</summary>
        public byte RealRebirth;

        public short TitleIndex;
        public string TitleName = string.Empty;
        public Color TitleColour = Color.Gold;

        /// <summary>转生 + 称号 + 时装 + 翅膀 带来的属性（只对自己有效）</summary>
        public Stats ExtraStats = new Stats();
        /// <summary>时装外观覆盖，-1 = 不覆盖</summary>
        public short FashionArmour = -1, FashionWeapon = -1;
        /// <summary>翅膀特效覆盖，0 = 不覆盖</summary>
        public byte FashionWing;

        private static readonly Color RebirthTagColour = Color.FromArgb(255, 200, 60);
        private static readonly Color[] RebirthNameColours =
            { Color.LightSkyBlue, Color.Plum, Color.PaleGreen, Color.LightPink };

        private Color GetRebirthNameColour()
        {
            var display = GameScene.Scene?.DisplayOptions;
            if (display?.CycleRebirthNameColour != true || RebirthLevel == 0 ||
                Race != ObjectType.Player || this is UserHeroObject || NameColour.ToArgb() != Color.White.ToArgb())
                return NameColour;

            return RebirthNameColours[(int)(CMain.Time / display.RebirthNameColourInterval % RebirthNameColours.Length)];
        }

        public void ApplyExtraUpdate(byte rebirth, short titleIndex, string titleName, Color titleColour)
        {
            RebirthLevel = rebirth;
            TitleIndex = titleIndex;
            TitleName = titleName ?? string.Empty;
            TitleColour = titleColour;
        }

        /// <summary>在名字上方画：几转（金色） + 称号（文字或图片）</summary>
        protected void DrawRebirthTitle(int nameY)
        {
            string rebirthText = RebirthLevel > 0 ? RebirthLevel + "转" : null;
            bool hasTitle = TitleIndex > 0 && !string.IsNullOrEmpty(TitleName);
            if (rebirthText == null && !hasTitle) return;

            int centreX = DisplayRectangle.X + MapCellSize.HalfWidth + 1;
            int lineY = nameY - 14;

            //有称号图片（Data\Title\{编号}.png）就画图片，图片放在文字行上方
            if (hasTitle && TitleImages.Draw(TitleIndex, new Point(centreX, lineY - 2)))
                hasTitle = false;

            MirLabel rebirthLabel = rebirthText != null ? GetOrCreateLabel(rebirthText, RebirthTagColour, Color.Transparent, false, true) : null;
            MirLabel titleLabel = hasTitle ? GetOrCreateLabel("【" + TitleName + "】", TitleColour, Color.Transparent, false, true) : null;

            int width = (rebirthLabel?.Size.Width ?? 0) + (titleLabel?.Size.Width ?? 0);
            int x = centreX - width / 2;

            if (rebirthLabel != null)
            {
                rebirthLabel.Location = new Point(x, lineY);
                rebirthLabel.Draw();
                x += rebirthLabel.Size.Width;
            }

            if (titleLabel != null)
            {
                titleLabel.Location = new Point(x, lineY);
                titleLabel.Draw();
            }
        }
    }
}
