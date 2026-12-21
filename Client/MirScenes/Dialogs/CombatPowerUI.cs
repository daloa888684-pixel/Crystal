using Client.MirControls;
using S = ServerPackets;

namespace Client.MirScenes.Dialogs
{
    /// <summary>
    /// 战斗力显示（claude/combat-power）。数值由服务端算好发过来（S.CombatPowerInfo），客户端只负责显示：
    ///   自己的角色面板、英雄的角色面板、查看别人装备的面板，左上角显示「战斗力 12345」。
    /// 标签挂在原有界面的人物页上，不改原界面的布局代码。
    /// </summary>
    public static class CombatPowerUI
    {
        public const byte KindSelf = 0, KindHero = 1, KindInspect = 2;

        private sealed class Entry
        {
            public long Value;
            public bool Show;
            public MirLabel Label;
        }

        private static readonly Entry[] Entries = { new Entry(), new Entry(), new Entry() };

        public static long SelfPower => Entries[KindSelf].Value;
        public static long HeroPower => Entries[KindHero].Value;

        /// <summary>收到服务端的战斗力。</summary>
        public static void Receive(S.CombatPowerInfo p)
        {
            if (p.Kind >= Entries.Length) return;

            Entry e = Entries[p.Kind];
            e.Value = p.Value;
            e.Show = p.Show;

            GameScene scene = GameScene.Scene;
            if (scene == null) return;

            switch (p.Kind)
            {
                case KindSelf:
                    if (scene.CharacterDialog != null) Attach(scene.CharacterDialog.CharacterPage, KindSelf);
                    break;
                case KindHero:
                    if (scene.HeroDialog != null) Attach(scene.HeroDialog.CharacterPage, KindHero);
                    break;
                case KindInspect:
                    if (scene.InspectDialog != null) Attach(scene.InspectDialog.CharacterPage, KindInspect);
                    break;
            }

            Refresh(p.Kind);
        }

        /// <summary>界面重新创建（换角色、召唤英雄）后调用，把标签挂上去。重复调用没关系。</summary>
        public static void Attach(MirControl page, byte kind)
        {
            if (page == null || page.IsDisposed || kind >= Entries.Length) return;

            Entry e = Entries[kind];
            if (e.Label != null && !e.Label.IsDisposed && e.Label.Parent == page)
            {
                Refresh(kind);
                return;
            }

            e.Label = new MirLabel
            {
                AutoSize = true,
                Parent = page,
                Location = new Point(6, 10),
                ForeColour = Color.Gold,
                Font = new Font(Settings.FontName, 9F, FontStyle.Bold),
                NotControl = true,
            };
            Refresh(kind);
        }

        public static void RefreshAppearance()
        {
            for (byte kind = 0; kind < Entries.Length; kind++)
                Refresh(kind);
        }

        private static void Refresh(byte kind)
        {
            Entry e = Entries[kind];
            if (e.Label == null || e.Label.IsDisposed) return;

            e.Label.Text = string.Format("战斗力 {0}", e.Value);
            e.Label.Visible = e.Show && GameScene.Scene?.CharacterPanelAppearance.ShowCombatPower != false;
        }
    }
}
