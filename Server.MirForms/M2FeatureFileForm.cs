namespace Server
{
    internal sealed class M2FeatureFileForm : Form
    {
        public M2FeatureFileForm(string filename)
        {
            string path = Path.Combine(Settings.ConfigPath, filename);
            var document = new M2FeatureIni(path, false);
            Text = $"{filename} · 功能配置";
            var editor = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                AcceptsReturn = true,
                MaxLength = 0,
                AcceptsTab = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = document.Text.ReplaceLineEndings("\r\n"),
                Name = "FeatureSettingsText",
            };
            Controls.Add(editor);
            var save = new Button { Text = "写入配置文件" };
            save.Click += (_, _) =>
            {
                try
                {
                    string lineBreak = document.Text.Contains("\r\n") ? "\r\n" : "\n";
                    document.SaveText(editor.Text.ReplaceLineEndings(lineBreak));
                    Text = $"{filename} · 已保存";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    MessageBox.Show(this, ex.Message, "保存配置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            M2OptionLayout.AddFooter(this, editor, save, "按文件内说明重载，或重启 M2 使新设置生效。");
            ClientSize = new Size(780, 500);
            MinimumSize = new Size(620, 340);
            Padding = new Padding(10);
            StartPosition = FormStartPosition.CenterParent;
        }
    }
}
