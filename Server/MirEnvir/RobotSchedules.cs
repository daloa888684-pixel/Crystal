using Server.MirObjects;

namespace Server.MirEnvir;

internal sealed class RobotSchedules
{
    private sealed record Job(NPCPage Page, DateTime Due);
    private Dictionary<RobotScheduleSettings.Rule, Job> jobs = new();

    internal void Reload(NPCScript script, DateTime now)
    {
        RobotScheduleSettings settings = RobotScheduleSettings.Read();
        var staged = new Dictionary<RobotScheduleSettings.Rule, Job>();
        if (settings.Enabled)
        {
            var rules = settings.ReadRules();
            var pages = script.CompileScheduledRobotPages(settings.Script, rules.Select(rule => rule.Page).Distinct());
            foreach (var rule in rules)
            {
                DateTime due = jobs.TryGetValue(rule, out var previous) && previous.Due >= now
                    ? previous.Due
                    : rule.NextAfter(now);
                staged.Add(rule, new(pages[rule.Page], due));
            }
        }
        jobs = staged;
    }

    internal void Process(DateTime now)
    {
        if (jobs.Count == 0) return;
        foreach (var (rule, job) in jobs.Where(entry => entry.Value.Due <= now).ToArray())
        {
            jobs[rule] = job with { Due = rule.NextAfter(now) };
            using var run = ScriptRun.Begin();
            try
            {
                if (!ScriptTriggers.NotificationsReady(job.Page)) continue;
                NPCScript.RunSegments(job.Page, segment => segment.Check());
            }
            catch (Exception error) when (ScriptRun.Locate())
            {
                ScriptRun.Report(error, null, rule.Page, "没有人物");
            }
        }
    }
}
