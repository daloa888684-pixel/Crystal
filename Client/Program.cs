using System.Diagnostics;
using Launcher;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using Client.Resolution;

namespace Client
{
    internal static class Program
    {
        public static CMain Form;
        public static AMain PForm;

        public static bool Restart;
        public static bool Launch;

        [STAThread]
        private static void Main(string[] args)
        {
            // 快捷方式的起始位置不能决定客户端读写哪个目录。
            Directory.SetCurrentDirectory(Application.StartupPath);
            LoadAppLocalGraphicsRuntime();
            RunClient(args);
        }

        private static void LoadAppLocalGraphicsRuntime()
        {
            string applicationDirectory = Path.GetDirectoryName(Environment.ProcessPath);
            if (string.IsNullOrEmpty(applicationDirectory)) return;

            // SlimDX is loaded from the bundle extraction directory. Preload its optional
            // side-by-side native dependencies from beside the executable before the JIT loads SlimDX.
            foreach (string library in new[] { "msvcr100.dll", "msvcp100.dll", "d3dx9_43.dll" })
            {
                string path = Path.Combine(applicationDirectory, library);
                if (File.Exists(path)) NativeLibrary.TryLoad(path, out _);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunClient(string[] args)
        {
            if (args.Length > 0)
            {
                foreach (var arg in args)
                {
                    if (arg.ToLower() == "-tc") Settings.UseTestConfig = true;
                }
            }

            #if DEBUG
                Settings.UseTestConfig = true;
            #endif

            try
            {
                if (args.Contains("-resources", StringComparer.OrdinalIgnoreCase))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using var dialog = new ResourceSettings(Settings.P_Client, CMain.SaveError);
                    dialog.ShowDialog();
                    return;
                }

                if (UpdatePatcher()) return;

                if (RuntimePolicyHelper.LegacyV2RuntimeEnabledSuccessfully == true) { }

                Packet.IsServer = false;
                Settings.Load();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                CheckResolutionSetting();

                Launch = false;
                var realms = RealmSelection.Read(Settings.P_Client, CMain.SaveError);
                if (Settings.P_Patcher)
                    Application.Run(PForm = new AMain(realms));
                else if (realms.Length == 0)
                    Launch = true;
                else
                {
                    Settings.Realm = RealmSelection.Choose(realms);
                    Launch = Settings.Realm != null;
                }

                if (Launch)
                {
                    Settings.LoadResources();
                    try { Application.Run(Form = new CMain()); }
                    finally { Settings.Originals?.Dispose(); }
                }

                Settings.Save();

                if (Restart)
                {
                    Application.Restart();
                }
            }
            catch (Exception ex)
            {
                CMain.SaveError(ex.ToString());
            }
        }

        // 刚退出的程序问不到路径，会报错，当成已经关了
        private static bool RunsFrom(Process process, string path)
        {
            try { return !process.HasExited && process.MainModule?.FileName == path; }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        }

        private static bool UpdatePatcher()
        {
            try
            {
                if (!File.Exists("AutoPatcher.gz")) return false;
                string fromName = ResourcePaths.UpdateTarget(Settings.P_Client, "AutoPatcher.gz");
                string toName = ResourcePaths.UpdateTarget(Settings.P_Client, "AutoPatcher.exe");
                if (fromName == null || toName == null) return false;

                Process[] processes = Process.GetProcessesByName("AutoPatcher");

                if (processes.Length > 0)
                {
                    string patcherPath = Application.StartupPath + @"\AutoPatcher.exe";

                    for (int i = 0; i < processes.Length; i++)
                        if (RunsFrom(processes[i], patcherPath))
                            processes[i].Kill();

                    Stopwatch stopwatch = Stopwatch.StartNew();
                    bool wait = true;
                    processes = Process.GetProcessesByName("AutoPatcher");

                    while (wait)
                    {
                        wait = false;
                        for (int i = 0; i < processes.Length; i++)
                            if (RunsFrom(processes[i], patcherPath))
                            {
                                wait = true;
                            }

                        if (stopwatch.ElapsedMilliseconds <= 3000) continue;
                        MessageBox.Show(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.FailedCloseAutoPatcherUpdate));
                        return true;
                    }
                }

                if (File.Exists(toName)) File.Delete(toName);
                File.Move(fromName, toName);
                Process.Start(toName, "Auto");

                return true;
            }
            catch (Exception ex)
            {
                CMain.SaveError(ex.ToString());
                
                throw;
            }
        }

        public static class RuntimePolicyHelper
        {
            public static bool LegacyV2RuntimeEnabledSuccessfully { get; private set; }

            static RuntimePolicyHelper()
            {
                //ICLRRuntimeInfo clrRuntimeInfo =
                //    (ICLRRuntimeInfo)RuntimeEnvironment.GetRuntimeInterfaceAsObject(
                //        Guid.Empty,
                //        typeof(ICLRRuntimeInfo).GUID);

                //try
                //{
                //    clrRuntimeInfo.BindAsLegacyV2Runtime();
                //    LegacyV2RuntimeEnabledSuccessfully = true;
                //}
                //catch (COMException)
                //{
                //    // This occurs with an HRESULT meaning 
                //    // "A different runtime was already bound to the legacy CLR version 2 activation policy."
                //    LegacyV2RuntimeEnabledSuccessfully = false;
                //}
            }

            [ComImport]
            [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            [Guid("BD39D1D2-BA2F-486A-89B0-B4B0CB466891")]
            private interface ICLRRuntimeInfo
            {
                void xGetVersionString();
                void xGetRuntimeDirectory();
                void xIsLoaded();
                void xIsLoadable();
                void xLoadErrorString();
                void xLoadLibrary();
                void xGetProcAddress();
                void xGetInterface();
                void xSetDefaultStartupFlags();
                void xGetDefaultStartupFlags();

                [MethodImpl(MethodImplOptions.InternalCall, MethodCodeType = MethodCodeType.Runtime)]
                void BindAsLegacyV2Runtime();
            }
        }

        public static void CheckResolutionSetting()
        {
            if (!DisplayResolutions.GetDisplayResolutions())
            {
                // A remote or virtual display can report no matching full-screen modes.
                // The windowed back buffer does not require a matching monitor mode.
                Settings.FullScreen = false;
                DisplayResolutions.DisplaySupportedResolutions.Add(eSupportedResolution.w1024h768);
            }

            if (!DisplayResolutions.IsSupported(Settings.Resolution))
            {
                MessageBox.Show(GameLanguage.ClientTextMap.GetLocalization((ClientTextKeys.ClientNotSupportSettingResolution), Settings.Resolution),
                    GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.InvalidClientResolution),
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Error);

                Settings.Resolution = (int)eSupportedResolution.w1024h768;
                Settings.Save();
            }
        }

    }
}
