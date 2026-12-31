using Client.MirControls;

using Client.MirGraphics;

namespace Client.MirObjects
{
    public class Damage
    {
        public string Text;
        public Color Colour;
        public int Distance;
        public long ExpireTime;
        public double Factor;
        public int Offset;

        internal CombatAppearance.Number Number;
        public MirLabel DamageLabel;
        public MLibrary SpriteLibrary;
        public int SpriteStart;

        public Damage(string text, int duration, Color colour, int distance = 50)
        {
            ExpireTime = (long)(CMain.Time + duration);
            Text = text;
            Distance = distance;
            Factor = duration / this.Distance;
            Colour = colour;
        }

        internal void Release()
        {
            Number?.Dispose();
            DamageLabel?.Dispose();
        }

        public void Draw(Point displayLocation)
        {
            long timeRemaining = ExpireTime - CMain.Time;

            displayLocation.Offset(MapCellSize.HalfWidth - 9 - Text.Length * 3, (int)(timeRemaining / Factor) - Distance - 75 - Offset);
            if (SpriteLibrary != null && DrawSprites(displayLocation)) return;
            if (Number?.Draw(displayLocation, Text.Length) == true) return;

            if (DamageLabel == null)
            {
                DamageLabel = new MirLabel
                {
                    AutoSize = true,
                    BackColour = Color.Transparent,
                    ForeColour = Colour,
                    OutLine = true,
                    OutLineColour = Color.Black,
                    Text = Text,
                    Font = new Font(Settings.FontName, 8F, FontStyle.Bold)
                };
            }

            DamageLabel.Location = displayLocation;
            DamageLabel.Draw();
        }

        private bool DrawSprites(Point location)
        {
            if (SpriteStart is < 0 or > 999_990) return false;
            int width = 0;
            foreach (char digit in Text)
            {
                if (digit < '0' || digit > '9') return false;
                Size size = SpriteLibrary.GetSize(SpriteStart + digit - '0');
                if (size.Width == 0 || size.Height == 0) return false;
                width += size.Width;
            }

            location.X += Text.Length * 3 - width / 2;
            foreach (char digit in Text)
            {
                int frame = SpriteStart + digit - '0';
                SpriteLibrary.Draw(frame, location, Color.White);
                location.X += SpriteLibrary.GetSize(frame).Width;
            }
            return true;
        }
    }

}
