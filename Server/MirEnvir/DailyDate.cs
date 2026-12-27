using System.Globalization;
using System.Text;

namespace Server.MirEnvir;

// 上次换天的日期单独记一个小文件，不动存档格式。停服跨过零点，下次开服照样补一次换天。
public partial class Envir
{
    internal const string DailyDatePath = "Server.MirDailyDate.txt";
    private const string DailyDateFormat = "yyyy-MM-dd";

    private DateTime dailyDate;
    // 换天清掉的内容先进账号存档，存好以后才写日期。中途断电最多重做一次，不会少一次。
    private long dailyDateBatch = -1;

    private void LoadDailyDate()
    {
        DateTime today = Now.Date;
        dailyDate = today;
        dailyDateBatch = nextAccountBatch;
        try
        {
            if (!File.Exists(DailyDatePath)) return;
            string text = File.ReadAllText(DailyDatePath).Trim();
            if (!DateTime.TryParseExact(text, DailyDateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var saved))
            {
                MessageQueue.Enqueue($"换天日期 {DailyDatePath} 读不懂，按今天算");
                return;
            }
            if (saved > today)
            {
                MessageQueue.Enqueue($"换天日期 {saved:yyyy-MM-dd} 比今天还晚，请核对电脑时间，按今天算");
                return;
            }
            dailyDate = saved;
            if (saved == today) dailyDateBatch = -1;
        }
        catch (Exception error) { RuntimeGuard.Report("读取换天日期", error); }
    }

    private void ProcessDailyDate()
    {
        DateTime today = Now.Date;
        if (today > dailyDate)
        {
            dailyDate = today;
            RuntimeGuard.Run("每日刷新", this, static world => world.ProcessNewDay());
            dailyDateBatch = nextAccountBatch;
        }
        SaveDailyDate();
    }

    private void SaveDailyDate()
    {
        if (dailyDateBatch < 0 || Interlocked.Read(ref publishedAccountBatch) <= dailyDateBatch) return;
        try
        {
            string text = dailyDate.ToString(DailyDateFormat, CultureInfo.InvariantCulture);
            DurableStore.Write(DailyDatePath, writer => writer.Write(Encoding.ASCII.GetBytes(text)));
            dailyDateBatch = -1;
        }
        catch (Exception error)
        {
            dailyDateBatch = Interlocked.Read(ref publishedAccountBatch); // 下一次账号存盘后再写
            RuntimeGuard.Report("保存换天日期", error);
        }
    }
}
