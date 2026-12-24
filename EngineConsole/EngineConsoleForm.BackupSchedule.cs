using System.Globalization;

namespace EngineConsole;

internal sealed partial class EngineConsoleForm
{
    private const string BackupScheduleSection = "BackupSchedule";

    private sealed record BackupSelection(bool Basic, bool Features, bool Accounts, bool World, bool Runtime)
    {
        public bool Any => Basic || Features || Accounts || World || Runtime;
    }

    private sealed record BackupPlan(bool DailyEnabled, TimeOnly DailyTime, bool IntervalEnabled, int IntervalMinutes,
        BackupSelection Scope, DateTime? NextDaily, DateTime? NextInterval);

    private readonly CheckBox dailyBackup = new() { Name = "DailyBackup", Text = "每日备份", AutoSize = true };
    private readonly CheckBox intervalBackup = new() { Name = "IntervalBackup", Text = "间隔备份", AutoSize = true };
    private readonly NumericUpDown backupHour = new() { Name = "BackupHour", Width = 55, Maximum = 23 };
    private readonly NumericUpDown backupMinute = new() { Name = "BackupMinute", Width = 55, Maximum = 59 };
    private readonly NumericUpDown intervalHours = new() { Name = "BackupIntervalHours", Width = 65, Maximum = 168 };
    private readonly NumericUpDown intervalMinutes = new() { Name = "BackupIntervalMinutes", Width = 55, Maximum = 59 };
    private readonly Button saveBackupSchedule = new() { Name = "SaveBackupSchedule", Text = "保存备份计划", AutoSize = true };
    private readonly Label backupScheduleStatus = new() { Name = "BackupScheduleStatus", AutoSize = true };
    private BackupPlan backupPlan = null!;
    private DateTime retryBackupAfter;

    private Control BuildBackupSchedule()
    {
        int ReadNumber(string name, int fallback, int minimum, int maximum) =>
            Math.Clamp(consoleSettings.ReadInt32(BackupScheduleSection, name, fallback, false), minimum, maximum);
        bool ReadFlag(string name, bool fallback = false) => consoleSettings.ReadBoolean(BackupScheduleSection, name, fallback, false);
        DateTime? ReadTime(string name) => DateTime.TryParseExact(consoleSettings.ReadString(BackupScheduleSection, name, "", false),
            "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;

        dailyBackup.Checked = ReadFlag("DailyEnabled");
        backupHour.Value = ReadNumber("DailyHour", 3, 0, 23);
        backupMinute.Value = ReadNumber("DailyMinute", 0, 0, 59);
        intervalBackup.Checked = ReadFlag("IntervalEnabled");
        int minutes = ReadNumber("IntervalMinutes", 60, 1, 168 * 60 + 59);
        intervalHours.Value = minutes / 60;
        intervalMinutes.Value = minutes % 60;
        basic.Checked = ReadFlag("Basic", basic.Checked);
        features.Checked = ReadFlag("Features", features.Checked);
        accounts.Checked = ReadFlag("Accounts", accounts.Checked);
        world.Checked = ReadFlag("World", world.Checked);
        runtime.Checked = ReadFlag("Runtime", runtime.Checked);

        DateTime now = DateTime.Now;
        var daily = new TimeOnly((int)backupHour.Value, (int)backupMinute.Value);
        backupPlan = new(dailyBackup.Checked, daily, intervalBackup.Checked, minutes, ReadBackupSelection(),
            dailyBackup.Checked ? ReadTime("NextDaily") ?? NextDaily(now, daily) : null,
            intervalBackup.Checked ? ReadTime("NextInterval") ?? now.AddMinutes(minutes) : null);

        saveBackupSchedule.Click += (_, _) => Run(SaveBackupSchedule);
        UpdateBackupScheduleStatus(now);
        return DataGroup("定时备份", 1,
            Row(dailyBackup, new Label { Text = "时", AutoSize = true }, backupHour,
                new Label { Text = "分", AutoSize = true }, backupMinute),
            Row(intervalBackup, new Label { Text = "小时", AutoSize = true }, intervalHours,
                new Label { Text = "分钟", AutoSize = true }, intervalMinutes),
            Row(saveBackupSchedule, backupScheduleStatus));
    }

    private BackupSelection ReadBackupSelection() => new(basic.Checked, features.Checked, accounts.Checked, world.Checked, runtime.Checked);

    private void SaveBackupSchedule()
    {
        if (busy) return;
        int minutes = (int)intervalHours.Value * 60 + (int)intervalMinutes.Value;
        if (intervalBackup.Checked && minutes == 0) throw new InvalidOperationException("间隔备份至少需要 1 分钟。");
        var scope = ReadBackupSelection();
        if ((dailyBackup.Checked || intervalBackup.Checked) && !scope.Any)
            throw new InvalidOperationException("请至少选择一个备份范围。");

        minutes = Math.Max(1, minutes);
        DateTime now = DateTime.Now;
        var daily = new TimeOnly((int)backupHour.Value, (int)backupMinute.Value);
        var plan = new BackupPlan(dailyBackup.Checked, daily, intervalBackup.Checked, minutes, scope,
            !dailyBackup.Checked ? null : backupPlan.DailyTime == daily && backupPlan.NextDaily.HasValue
                ? backupPlan.NextDaily : NextDaily(now, daily),
            !intervalBackup.Checked ? null : backupPlan.IntervalMinutes == minutes && backupPlan.NextInterval.HasValue
                ? backupPlan.NextInterval : now.AddMinutes(minutes));
        WriteBackupPlan(plan);
        backupPlan = plan;
        retryBackupAfter = default;
        UpdateBackupScheduleStatus(now);
        Write("已保存定时备份计划。", Color.LightGreen);
    }

    private void WriteBackupPlan(BackupPlan plan)
    {
        void WriteFlag(string key, bool value) => consoleSettings.Write(BackupScheduleSection, key, value);
        void WriteNumber(string key, int value) => consoleSettings.Write(BackupScheduleSection, key, value);
        void WriteTime(string key, DateTime? value) => consoleSettings.Write(BackupScheduleSection, key,
            value?.ToString("O", CultureInfo.InvariantCulture) ?? "");
        consoleSettings.WriteBatch(() =>
        {
            WriteFlag("DailyEnabled", plan.DailyEnabled);
            WriteNumber("DailyHour", plan.DailyTime.Hour);
            WriteNumber("DailyMinute", plan.DailyTime.Minute);
            WriteFlag("IntervalEnabled", plan.IntervalEnabled);
            WriteNumber("IntervalMinutes", plan.IntervalMinutes);
            WriteTime("NextDaily", plan.NextDaily);
            WriteTime("NextInterval", plan.NextInterval);
            WriteFlag("Basic", plan.Scope.Basic);
            WriteFlag("Features", plan.Scope.Features);
            WriteFlag("Accounts", plan.Scope.Accounts);
            WriteFlag("World", plan.Scope.World);
            WriteFlag("Runtime", plan.Scope.Runtime);
        });
    }

    private async void RunScheduledBackup(DateTime now)
    {
        UpdateBackupScheduleStatus(now);
        if (busy || World.Running || now < retryBackupAfter || !(backupPlan.NextDaily <= now || backupPlan.NextInterval <= now))
            return;

        busy = true;
        SyncControls();
        try
        {
            EnsureOffline();
            await CreateBackup(backupPlan.Scope);
            DateTime finished = DateTime.Now;
            backupPlan = backupPlan with
            {
                NextDaily = backupPlan.NextDaily <= finished ? NextDaily(finished, backupPlan.DailyTime) : backupPlan.NextDaily,
                NextInterval = backupPlan.NextInterval <= finished ? finished.AddMinutes(backupPlan.IntervalMinutes) : backupPlan.NextInterval
            };
            WriteBackupPlan(backupPlan);
        }
        catch (Exception error)
        {
            retryBackupAfter = DateTime.Now.AddMinutes(1);
            Write("定时备份未完成  " + error.Message, Color.LightSalmon);
        }
        finally
        {
            busy = false;
            SyncControls();
            UpdateBackupScheduleStatus(DateTime.Now);
        }
    }

    private async Task CreateBackup(BackupSelection scope)
    {
        var files = data.SelectBackupFiles(scope.Basic, scope.Features, scope.Accounts, scope.World, scope.Runtime);
        string archive = await Task.Run(() => data.CreateArchive(files));
        backupResult.Text = $"已备份 {files.Count} 个文件\n{archive}";
        Write("备份已写入  " + archive, Color.LightGreen);
    }

    private void UpdateBackupScheduleStatus(DateTime now)
    {
        DateTime? next = backupPlan.NextDaily;
        if (next is null || backupPlan.NextInterval < next) next = backupPlan.NextInterval;
        backupScheduleStatus.Text = next == null ? "未启用" : next <= now && World.Running
            ? "计划已到期，停服后执行" : next <= now && now < retryBackupAfter
                ? $"{retryBackupAfter:HH:mm:ss} 后重试" : $"下次 {next:MM-dd HH:mm}";
    }

    private static DateTime NextDaily(DateTime now, TimeOnly time)
    {
        DateTime today = now.Date + time.ToTimeSpan();
        return today > now ? today : today.AddDays(1);
    }
}
