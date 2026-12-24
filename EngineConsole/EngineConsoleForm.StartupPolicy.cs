namespace EngineConsole;

internal sealed partial class EngineConsoleForm
{
    private const string StartupSection = "Startup";
    private readonly CheckBox automaticStart = new() { Name = "AutomaticStart", Text = "打开控制台后自动开服", AutoSize = true };
    private readonly NumericUpDown automaticStartDelay = new() { Name = "AutomaticStartDelay", Minimum = 0, Maximum = 600, Width = 86 };

    private GroupBox BuildAutomaticStartSection()
    {
        automaticStart.Checked = consoleSettings.ReadBoolean(StartupSection, "AutomaticStart", false, false);
        automaticStartDelay.Value = Math.Clamp(consoleSettings.ReadInt32(StartupSection, "DelaySeconds", 0, false), 0, 600);
        var save = Button("保存启动设置", () => Run(() =>
        {
            consoleSettings.WriteBatch(() =>
            {
                consoleSettings.Write(StartupSection, "AutomaticStart", automaticStart.Checked);
                consoleSettings.Write(StartupSection, "DelaySeconds", (int)automaticStartDelay.Value);
            });
            Write("已保存启动设置，下次打开控制台时应用。", Color.LightGreen);
        }));
        save.Name = "SaveAutomaticStart";
        return SetupSection("控制台启动选项", 1, automaticStart,
            Row(new Label { Text = "启动延时（秒）", AutoSize = true }, automaticStartDelay), save);
    }

    private void ScheduleAutomaticStart()
    {
        if (!automaticStart.Checked) return;
        scheduled = DateTime.Now.AddSeconds((int)automaticStartDelay.Value);
        pendingStartupCleanup = [];
        Write($"启动计划  {scheduled:yyyy-MM-dd HH:mm:ss}", Color.LightSkyBlue);
        SyncControls();
    }
}
