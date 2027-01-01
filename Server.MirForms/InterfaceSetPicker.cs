namespace Server;

/// <summary>两处客户端设置共用。M2 只需要知道名称，不用部署客户端的图和布局。</summary>
internal sealed class InterfaceSetPicker : ComboBox
{
    internal const string Error = "整套界面请选「自带」或填写单个文件夹名，不能带路径。";
    private bool _edited;

    internal InterfaceSetPicker()
    {
        Name = "InterfaceSkin";
        AccessibleName = "整套界面";
        DropDownStyle = ComboBoxStyle.DropDown;
        Items.Add(InterfaceSetName.BuiltIn);
        string current = Settings.InterfaceSkin ?? InterfaceSetName.BuiltIn;
        try
        {
            var sets = new DirectoryInfo("界面");
            if (sets.Exists && !sets.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                foreach (var folder in sets.EnumerateDirectories().OrderBy(d => d.Name))
                    if (!folder.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                        InterfaceSetName.Valid(folder.Name) && folder.Name != InterfaceSetName.BuiltIn)
                        Items.Add(folder.Name);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"界面目录读取失败，可手动填写套名。{error.Message}");
        }

        if (!Items.Contains(current)) Items.Add(current);
        SelectedItem = current;
        TextChanged += (_, _) => _edited = true;
        SelectionChangeCommitted += (_, _) => _edited = true;
    }

    internal bool TrySelection(out string name)
    {
        name = Text.Length == 0 ? InterfaceSetName.BuiltIn : Text;
        if (!InterfaceSetName.Valid(name)) return false;
        // 打开旧服设置后只改别的项目，不覆盖客户端原先的本地预览。
        if (!_edited && Settings.InterfaceSkin == null && name == InterfaceSetName.BuiltIn) name = null;
        return true;
    }

    internal GroupBox Group() => M2OptionLayout.Group("整套界面（下次登录生效）",
        ("套名", this), (null, new Label { AutoSize = true, Text = "可直接填客户端的界面文件夹名。" }));
}
