using System.Collections.Concurrent;

namespace Server
{
    public class MessageQueue
    {
        private static readonly MessageQueue instance = new MessageQueue();

        public static MessageQueue Instance
        {
            get { return instance; }
        }

        public readonly ConcurrentQueue<string> MessageLog = new ConcurrentQueue<string>();
        public readonly ConcurrentQueue<string> DebugLog = new ConcurrentQueue<string>();
        public readonly ConcurrentQueue<string> ChatLog = new ConcurrentQueue<string>();

        public MessageQueue() { }

        public void Enqueue(string msg) => EnqueueText(msg, false);

        // 开服检查每类合并成一条，保留已排队的信息，同时保证管理员能看到异常名称。
        internal void NameWarning(string text) => EnqueueText("【名称报警】" + text, true);

        internal void StartupWarning(string text) => EnqueueText(text, true);

        private void EnqueueText(string msg, bool startupWarning)
        {
            if (startupWarning || MessageLog.Count < 100)
                MessageLog.Enqueue(String.Format("[{0}]: {1}" + Environment.NewLine, DateTime.Now, msg));

            Logger.GetLogger(LogType.Server).Info(msg);
        }

        public void Enqueue(Exception ex)
        {
            if (MessageLog.Count < 100)
                MessageLog.Enqueue(String.Format("[{0}]: {1} - {2}" + Environment.NewLine, DateTime.Now, ex.TargetSite, ex));

            M2ConsoleOptions.ServerError(ex);
            Logger.GetLogger(LogType.Server).Error(ex);
        }

        public void EnqueueDebugging(string msg)
        {
            if (DebugLog.Count < 100)
                DebugLog.Enqueue(String.Format("[{0}]: {1}" + Environment.NewLine, DateTime.Now, msg));

            Logger.GetLogger(LogType.Debug).Debug(msg);
        }

        public void EnqueueChat(string msg)
        {
            if (ChatLog.Count < 100)
                ChatLog.Enqueue(String.Format("[{0}]: {1}" + Environment.NewLine, DateTime.Now, msg));

            Logger.GetLogger(LogType.Chat).Info(msg);
        }
    }
}
