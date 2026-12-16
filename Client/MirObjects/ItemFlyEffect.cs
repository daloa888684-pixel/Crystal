using Client.MirGraphics;
using Client.MirScenes;
using S = ServerPackets;

namespace Client.MirObjects
{
    /// <summary>
    /// 全屏拾取的吸取动画：物品从地面沿弧线加速飞向拾取者，带拖尾，到达时闪一下。
    /// </summary>
    public class ItemFlyEffect : Effect
    {
        private const int TrailCount = 4, FlashTime = 180, ArcHeight = 60;

        private readonly uint _targetID;
        private readonly int _image;
        private readonly Size _size;
        private readonly byte _beam;
        private Point _lastTarget;
        private bool _hasTarget;

        public static void Spawn(S.ItemFly p)
        {
            if (GameScene.Scene?.MapControl == null || MapObject.User == null) return;

            int image = p.Gold > 0 ? GoldImage(p.Gold) : p.Image;
            MapControl.Effects.Add(new ItemFlyEffect(p, image));
            GameScene.Scene.MapControl.TextureValid = false;
        }

        //和地上金币一样的图
        public static int GoldImage(uint gold)
        {
            if (gold < 100) return 112;
            if (gold < 200) return 113;
            if (gold < 500) return 114;
            if (gold < 1000) return 115;
            return 116;
        }

        private ItemFlyEffect(S.ItemFly p, int image)
            : base(Libraries.FloorItems, image, 1, Math.Max(100, p.Duration), p.From)
        {
            _targetID = p.TargetID;
            _image = image;
            _beam = p.Beam;
            _size = Libraries.FloorItems.GetTrueSize(image);
            Blend = false;
        }

        public override void Process()
        {
            GameScene.Scene.MapControl.TextureValid = false;

            if (CMain.Time >= Start + Duration + FlashTime)
                Remove();
        }

        private static Point CellCentre(Point cell)
        {
            Point p = new Point(
                (cell.X - MapObject.User.Movement.X + MapControl.OffSetX) * MapControl.CellWidth + MapControl.CellWidth / 2,
                (cell.Y - MapObject.User.Movement.Y + MapControl.OffSetY) * MapControl.CellHeight + MapControl.CellHeight / 2);
            p.Offset(MapObject.User.OffSetMove);
            return p;
        }

        private Point TargetPoint()
        {
            if (MapControl.Objects.TryGetValue(_targetID, out MapObject ob) && ob != null && !ob.Dead)
            {
                //对准人物胸口
                _lastTarget = new Point(ob.DrawLocation.X + MapControl.CellWidth / 2, ob.DrawLocation.Y + MapControl.CellHeight / 2 - 28);
                _hasTarget = true;
            }
            else if (!_hasTarget)
                _lastTarget = CellCentre(Source);

            return _lastTarget;
        }

        private Point PositionAt(float t, Point from, Point to)
        {
            //先慢后快，像被吸过去；中间抬起一段弧线
            float e = t * t * (3 - 2 * t);
            e = e * e;
            float x = from.X + (to.X - from.X) * e;
            float y = from.Y + (to.Y - from.Y) * e - (float)Math.Sin(t * Math.PI) * ArcHeight;
            return new Point((int)x, (int)y);
        }

        public override void Draw()
        {
            if (CMain.Time < Start || MapObject.User == null) return;

            Point from = CellCentre(Source);
            Point to = TargetPoint();
            float t = Math.Min(1F, (CMain.Time - Start) / (float)Duration);

            if (t < 1F)
            {
                //拖尾：几张逐渐变淡的残影
                for (int i = TrailCount; i >= 1; i--)
                {
                    float tt = t - i * 0.05F;
                    if (tt <= 0) continue;
                    Point tp = PositionAt(tt, from, to);
                    float fade = 0.45F * (1F - i / (float)(TrailCount + 1));
                    Library.Draw(_image, new Point(tp.X - _size.Width / 2, tp.Y - _size.Height / 2), Color.White, false, fade);
                }

                Point p = PositionAt(t, from, to);

                if (_beam > 0 && Settings.ItemBeam)
                    ItemBeams.Draw(_beam, new Point(p.X, p.Y + _size.Height / 2), _targetID, 0.6F * (1F - t));

                Library.Draw(_image, new Point(p.X - _size.Width / 2, p.Y - _size.Height / 2), Color.White, false);
                //物品本身加一层亮光
                Library.DrawBlend(_image, new Point(p.X - _size.Width / 2, p.Y - _size.Height / 2), Color.White, false, 0.6F);
            }
            else
            {
                //到达：在人物身上闪一下
                float f = 1F - (CMain.Time - Start - Duration) / (float)FlashTime;
                if (f <= 0) return;
                byte colour = _beam > 0 ? _beam : (byte)7;
                ItemBeams.Draw(colour, new Point(to.X, to.Y + 40), _targetID, f * 0.8F);
            }
        }
    }
}
