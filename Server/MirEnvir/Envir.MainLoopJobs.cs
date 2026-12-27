namespace Server.MirEnvir;

public partial class Envir
{
    private sealed record MainLoopJob(Action Work, TaskCompletionSource Result);
    private readonly Queue<MainLoopJob> mainLoopJobs = new();

    /// <summary>
    /// M2 界面要改游戏里的人、账号、行会和脚本时走这里，排到主循环里做，不和正在跑的游戏抢。
    /// 服务端没有启动时当场就做。
    /// </summary>
    public Task RunOnMainLoop(Action work)
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (mainLoopJobs)
        {
            if (_thread != null)
            {
                if (!Running) throw new InvalidOperationException("服务端正在启动或停止，请稍后再试。");
                if (mainLoopJobs.Count >= 64) throw new InvalidOperationException("请求繁忙，请稍后再试。");
                mainLoopJobs.Enqueue(new(work, result));
                return result.Task;
            }
        }
        work();
        return Task.CompletedTask;
    }

    private void ProcessMainLoopJobs()
    {
        while (true)
        {
            MainLoopJob job;
            lock (mainLoopJobs)
                if (!mainLoopJobs.TryDequeue(out job)) return;
            try
            {
                job.Work();
                job.Result.SetResult();
            }
            catch (Exception error)
            {
                MessageQueue.Enqueue($"M2 操作没有完成：{error.Message}");
                job.Result.SetException(error);
            }
        }
    }

    private void CancelMainLoopJobs()
    {
        lock (mainLoopJobs)
            while (mainLoopJobs.TryDequeue(out var job))
                job.Result.SetException(new InvalidOperationException("服务端已停止。"));
    }
}
