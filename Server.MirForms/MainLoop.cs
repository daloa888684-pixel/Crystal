namespace Server
{
    /// <summary>界面按钮要动游戏里的东西时，排到主循环去做，做完回到界面刷新，没做成弹出原因。</summary>
    internal static class MainLoop
    {
        internal static async void Run(Control owner, string title, Action work, Action done = null)
        {
            try
            {
                await SMain.Envir.RunOnMainLoop(work);
                if (!owner.IsDisposed) done?.Invoke();
            }
            catch (Exception error)
            {
                if (owner.IsDisposed) return;
                MessageBox.Show(owner, error.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
