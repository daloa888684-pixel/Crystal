using System.Text;

namespace Server.MirEnvir
{
    /// <summary>脚本出师的规矩：Configs\OldGomMaster.ini。第一次用时生成，改完存盘，下一次出师就按新的算。</summary>
    internal static class OldGomMasterRules
    {
        private static DateTime _time = DateTime.MinValue;
        private static int _minLevel = 35, _coolDays = -1;

        private static string ConfigFile => Path.Combine(Settings.ConfigPath, "OldGomMaster.ini");

        /// <summary>徒弟到了几级才能出师。</summary>
        public static int MinLevel { get { Ensure(); return _minLevel; } }

        /// <summary>出师以后，师徒两个人几天内不能再拜师收徒。</summary>
        public static int CoolDays { get { Ensure(); return _coolDays < 0 ? Settings.MentorLength : _coolDays; } }

        private static void Ensure()
        {
            try
            {
                if (!File.Exists(ConfigFile))
                {
                    Directory.CreateDirectory(Settings.ConfigPath);
                    File.WriteAllLines(ConfigFile, new[]
                    {
                        "; 老 GOM 脚本出师（UNMASTER）的规矩，改完存盘就生效。",
                        "; MinLevel=徒弟最低几级才能出师，0 是不限",
                        "; CoolDays=出师以后师徒两人几天内不能再拜师收徒，-1 是照 MentorSystem.ini 的 MentorshipLength，0 是不限（不限的话出师奖励要自己用变量限次数）",
                        "[Master]",
                        "MinLevel=35",
                        "CoolDays=-1",
                    }, new UTF8Encoding(false));
                }
                DateTime time = File.GetLastWriteTimeUtc(ConfigFile);
                if (time == _time) return;
                var reader = new InIReader(ConfigFile);
                _minLevel = Math.Clamp(reader.ReadInt32("Master", "MinLevel", 35, false), 0, ushort.MaxValue);
                _coolDays = Math.Clamp(reader.ReadInt32("Master", "CoolDays", -1, false), -1, 36500);
                _time = time;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageQueue.Instance.Enqueue("老 GOM 出师：OldGomMaster.ini 没读成，沿用原来的设置。" + ex.Message);
            }
        }
    }
}
