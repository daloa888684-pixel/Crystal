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
            try
            {
                foreach (var segment in job.Page.SegmentList)
                {
                    segment.Check();
                    if (job.Page.BreakFromSegments) break;
                }
            }
            catch (Exception error)
            {
                MessageQueue.Instance.Enqueue($"Robot 定时脚本 {rule.Page} 执行失败：{error.Message}");
            }
            finally
            {
                job.Page.BreakFromSegments = false;
            }
        }
    }
}
