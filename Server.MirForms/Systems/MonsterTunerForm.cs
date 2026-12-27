using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Server.MirForms.Systems
{
    public partial class MonsterTunerForm : Form
    {
        public Envir Envir => SMain.Envir;

        private static readonly Stat[] TunedStats =
        {
            Stat.HP, Stat.MinAC, Stat.MaxAC, Stat.MinMAC, Stat.MaxMAC, Stat.MinDC,
            Stat.MaxDC, Stat.MinMC, Stat.MaxMC, Stat.MinSC, Stat.MaxSC, Stat.Accuracy, Stat.Agility
        };

        private readonly HashSet<MonsterInfo> modifiedMonsters = new();

        public MonsterTunerForm()
        {
            InitializeComponent();
            UiLocalizer.Apply(this);
            ArrangeM2MonsterSettings();
            
            for (int i = 0; i < Envir.MonsterInfoList.Count; i++)
            {
                SelectMonsterComboBox.Items.Add(Envir.MonsterInfoList[i]);
            }
        }

        private void SelectMonsterComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            ComboBox comboBox = (ComboBox)sender;

            MonsterInfo monster = (MonsterInfo)comboBox.SelectedItem;

            if (monster == null) return;

            MonsterNameTextBox.Text = monster.Name;
            HPTextBox.Text = monster.Stats[Stat.HP].ToString();
            EffectTextBox.Text = monster.Effect.ToString();
            LevelTextBox.Text = monster.Level.ToString();
            ViewRangeTextBox.Text = monster.ViewRange.ToString();
            CoolEyeTextBox.Text = monster.CoolEye.ToString();
            MinACTextBox.Text = monster.Stats[Stat.MinAC].ToString();
            MaxACTextBox.Text = monster.Stats[Stat.MaxAC].ToString();
            MinMACTextBox.Text = monster.Stats[Stat.MinMAC].ToString();
            MaxMACTextBox.Text = monster.Stats[Stat.MaxMAC].ToString();
            MinDCTextBox.Text = monster.Stats[Stat.MinDC].ToString();
            MaxDCTextBox.Text = monster.Stats[Stat.MaxDC].ToString();
            MinMCTextBox.Text = monster.Stats[Stat.MinMC].ToString();
            MaxMCTextBox.Text = monster.Stats[Stat.MaxMC].ToString();
            MinSCTextBox.Text = monster.Stats[Stat.MinSC].ToString();
            MaxSCTextBox.Text = monster.Stats[Stat.MaxSC].ToString();
            AccuracyTextBox.Text = monster.Stats[Stat.Accuracy].ToString();
            AgilityTextBox.Text = monster.Stats[Stat.Agility].ToString();
            ASpeedTextBox.Text = monster.AttackSpeed.ToString();
            MSpeedTextBox.Text = monster.MoveSpeed.ToString();
        }

        private void updateButton_Click(object sender, EventArgs e)
        {
            MonsterInfo monster = (MonsterInfo)SelectMonsterComboBox.SelectedItem;

            if (monster == null) return;

            var changes = new MonsterInfo();
            try
            {
                changes.Stats[Stat.HP] = checked((int)uint.Parse(HPTextBox.Text));
                changes.Effect = byte.Parse(EffectTextBox.Text);
                changes.Level = ushort.Parse(LevelTextBox.Text);
                changes.ViewRange = byte.Parse(ViewRangeTextBox.Text);
                changes.CoolEye = byte.Parse(CoolEyeTextBox.Text);
                changes.Stats[Stat.MinAC] = ushort.Parse(MinACTextBox.Text);
                changes.Stats[Stat.MaxAC] = ushort.Parse(MaxACTextBox.Text);
                changes.Stats[Stat.MinMAC] = ushort.Parse(MinMACTextBox.Text);
                changes.Stats[Stat.MaxMAC] = ushort.Parse(MaxMACTextBox.Text);
                changes.Stats[Stat.MinDC] = ushort.Parse(MinDCTextBox.Text);
                changes.Stats[Stat.MaxDC] = ushort.Parse(MaxDCTextBox.Text);
                changes.Stats[Stat.MinMC] = ushort.Parse(MinMCTextBox.Text);
                changes.Stats[Stat.MaxMC] = ushort.Parse(MaxMCTextBox.Text);
                changes.Stats[Stat.MinSC] = ushort.Parse(MinSCTextBox.Text);
                changes.Stats[Stat.MaxSC] = ushort.Parse(MaxSCTextBox.Text);
                changes.Stats[Stat.Accuracy] = byte.Parse(AccuracyTextBox.Text);
                changes.Stats[Stat.Agility] = byte.Parse(AgilityTextBox.Text);
                changes.AttackSpeed = ushort.Parse(ASpeedTextBox.Text);
                changes.MoveSpeed = ushort.Parse(MSpeedTextBox.Text);
            }
            catch
            {
                MessageBox.Show(this, "数值无效，请修正后重新应用。", "怪物调整",
                MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
                return;
            }

            modifiedMonsters.Add(monster);
            // 怪物名单主循环一直在加减，在窗口这边挨个翻会半路报错。
            Server.MainLoop.Run(this, Text, () =>
            {
                CopyTunedFields(changes, monster);
                foreach (var item in Envir.Objects)
                    if (item.Race == ObjectType.Monster) ((MonsterObject)item).RefreshAll();
            });
        }

        private void SaveButton_Click(object sender, EventArgs e)
        {
            // Database editors can save the same file from EditEnvir after this window closes.
            // Keep their copies of the tuned fields current without replacing unrelated monster data.
            foreach (MonsterInfo monster in modifiedMonsters)
            {
                MonsterInfo editable = SMain.EditEnvir.MonsterInfoList.Find(info => info.Index == monster.Index);
                if (editable != null)
                    CopyTunedFields(monster, editable);
            }

            Envir.SaveDB();
            modifiedMonsters.Clear();
        }

        private static void CopyTunedFields(MonsterInfo source, MonsterInfo target)
        {
            target.Effect = source.Effect;
            target.Level = source.Level;
            target.ViewRange = source.ViewRange;
            target.CoolEye = source.CoolEye;
            target.AttackSpeed = source.AttackSpeed;
            target.MoveSpeed = source.MoveSpeed;

            foreach (Stat stat in TunedStats)
                target.Stats[stat] = source.Stats[stat];
        }
    }
}
