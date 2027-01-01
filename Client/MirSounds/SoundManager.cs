using Client.MirGraphics;
using Client.MirSounds.Libraries;
using NAudio;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Client.MirSounds
{
    public static class SoundManager
    {
        private static Dictionary<int, string> _indexList => SoundList.Indexes;
        private static List<KeyValuePair<long, int>> _delayList = new List<KeyValuePair<long, int>>();
        private static Dictionary<int, CachedSound> _cachedOneShots = new Dictionary<int, CachedSound>();

        private static Dictionary<int, LoopProvider> _loopingSounds = new Dictionary<int, LoopProvider>();
        private static LoopProvider _music;
        private static WaveOutEvent _OneShots;
        private static MixingSampleProvider mixer;
        private static VolumeSampleProvider _effectsVolume;
        private static readonly SoundRetry _retry = new SoundRetry();
        private static (int Index, bool Loop, EntrySkin Intro)? _wantedMusic;
        private static bool _closed;

        // Keep audio buffers short enough for responsive UI and gameplay sounds.
        internal const int OutputLatency = 60;
        internal const int OutputBufferCount = 3;
        internal const int MaxOneShots = 256;

        private static int _vol;
        private static int _musicVol;

        public static readonly List<string> SupportedFileTypes;
        private static long _checkSoundTime;
        public static ISoundLibrary Music => _music;
        
        public static int Vol
        {
            get { return _vol; }
            set
            {
                if (_vol == value) return;
                _vol = value;

                AdjustAllVolumes();
            }
        }

        public static int MusicVol
        {
            get { return _musicVol; }
            set
            {
                if (_musicVol == value) return;
                _musicVol = value;

                _music?.SetVolume(MusicVol);
            }
        }

        static SoundManager()
        {
            _checkSoundTime = CMain.Time + 30 * 1000;

            SupportedFileTypes = new List<string>
            {
                ".wav",
                ".mp3"
            };

            SoundList.LoadSoundList();
        }

        public static void Create()
        {
            int sampleRate = 44100;
            int channelCount = 2;

            var output = new WaveOutEvent
            {
                DesiredLatency = OutputLatency,
                NumberOfBuffers = OutputBufferCount
            };
            var effectsMixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channelCount));
            effectsMixer.ReadFully = true;
            // Scale samples independently; WaveOut volume is shared with music outputs.
            var effectsVolume = new VolumeSampleProvider(effectsMixer) { Volume = ScaleVolume(_vol) };
            try
            {
                output.Init(effectsVolume);
                output.Volume = 1.0f;
                output.Play();
            }
            catch (Exception ex)
            {
                try { output.Dispose(); }
                catch (Exception) { }
                _retry.Failed(CMain.Time);
                string reason = ex is MmException mm ? mm.Result.ToString() : ex.GetType().Name;
                if (_retry.ReportOnce("声卡"))
                    CMain.SaveError(ex is MmException { Result: MmResult.BadDeviceId or MmResult.NoDriver }
                        ? $"未找到可用的音频输出设备（{reason}），客户端以静音模式继续运行。"
                        : $"声卡暂时用不了（{reason}），客户端以静音模式继续运行，过一会儿会自己再试。");
                return;
            }

            output.PlaybackStopped += (o, _) =>
            {
                if (o == _OneShots) DeviceLost();
            };
            mixer = effectsMixer;
            _effectsVolume = effectsVolume;
            _OneShots = output;
            _retry.Worked();
            if (_wantedMusic is { } music) PlayMusic(music.Index, music.Loop, music.Intro);
        }

        // 耳机拔了、远程桌面断开以后，输出会自己停。先静音，过几秒重新打开。
        internal static void DeviceLost()
        {
            WaveOutEvent lost = _OneShots;
            if (_closed || lost == null) return;
            _OneShots = null;
            mixer = null;
            _effectsVolume = null;
            _retry.Failed(CMain.Time);
            foreach (LoopProvider sound in _loopingSounds.Values) sound.Stop();
            _loopingSounds.Clear();
            try { lost.Dispose(); }
            catch (Exception) { }
        }

        internal static void ReportSound(string file, Exception error)
        {
            if (_retry.ReportOnce(file))
                CMain.SaveError($"声音报错｜{Path.GetFileName(file)}｜放不出来，先当静音｜{error.GetType().Name}");
        }

        public static void PlaySound(int index, bool loop = false, int delay = 0)
        {
            if (_OneShots == null)
            {
                if (_closed || !_retry.Ready(CMain.Time)) return;
                Create();
                if (_OneShots == null) return;
            }

            CheckSoundTimeOut();

            if (delay > 0)
            {
                _delayList.Add(new KeyValuePair<long, int>(CMain.Time + delay, index));
                return;
            }

            if (!_indexList.ContainsKey(index))
            {
                string filename = index > 20000 ?
                                    string.Format("M{0:0}-{1:0}", (index - 20000) / 10, index % 10) :
                                    string.Format("{0:000}-{1:0}", index / 10, index % 10);

                _indexList.Add(index, filename);
            }

            if (!loop)
            {
                if (!_cachedOneShots.TryGetValue(index, out CachedSound cachedSound))
                {
                    cachedSound = new CachedSound(index, _indexList[index]);
                    _cachedOneShots.Add(index, cachedSound);
                }

                cachedSound.ExpireTime = CMain.Time + Settings.SoundCleanMinutes * 60 * 1000;
                if (cachedSound.AudioData?.Length > 0 && mixer.MixerInputs.Count() < MaxOneShots)
                    AddMixerInput(new OneShotProvider(cachedSound));
            }
            else
            {
                if (_loopingSounds.Remove(index, out LoopProvider playing)) playing.Stop();

                // Looping effects use the effects slider from their first sample.
                var sound = LoopProvider.TryCreate(index, _indexList[index], Vol, loop);
                if (sound != null)
                {
                    _loopingSounds.Add(index, sound);
                    _loopingSounds[index].Play(Vol);
                }
            }
            
        }

        public static void StopSound(int index)
        {
            if (_loopingSounds.Remove(index, out LoopProvider sound)) sound.Stop();
        }

        public static void PlayMusic(int index, bool loop = false) => PlayMusic(index, loop, null);

        internal static void PlayLoginMusic() => PlayMusic(SoundList.IntroMusic, true, EntrySkin.Current);

        private static void PlayMusic(int index, bool loop, EntrySkin intro)
        {
            _music?.Stop();
            _music = null;
            string custom = intro?.MusicFile();
            _wantedMusic = (index, loop, custom == null ? null : intro);
            if (_OneShots == null) return;

            if (custom != null)
            {
                _music = LoopProvider.TryCreate(index, custom, MusicVol, loop, customMusic: true);
                if (_music != null) return;
                intro.Reject(Path.GetFileName(custom), "无法播放登录音乐");
            }
            if (_indexList.TryGetValue(index, out string value))
            {
                _music = LoopProvider.TryCreate(index, value, MusicVol, loop);
            }
        }

        internal static void CheckLoginMusic()
        {
            if (_closed || _wantedMusic is not { Intro: not null } wanted) return;
            if (_music?.FailedMusic is { } file)
            {
                wanted.Intro.Reject(file, "登录音乐播放中断");
                PlayMusic(wanted.Index, wanted.Loop);
            }
            else if (_OneShots == null && _retry.Ready(CMain.Time)) Create();
        }

        internal static void StopSceneMusic(int index)
        {
            // 回到登录或切换选人时，原场景可能晚于新场景释放。
            if (_wantedMusic?.Index == index) StopMusic();
        }

        public static void StopMusic()
        {
            _wantedMusic = null;
            _music?.Stop();
            _music = null;
        }

        public static void ProcessDelayedSounds()
        {
            if (_delayList.Count == 0) return;

            var sounds = _delayList.Where(x => x.Key <= CMain.Time).ToList();

            foreach (var sound in sounds)
            {
                _delayList.Remove(sound);

                PlaySound(sound.Value);
            }
        }

        private static void AdjustAllVolumes()
        {
            if (_effectsVolume != null)
            {
                _effectsVolume.Volume = ScaleVolume(Vol);
            }

            foreach (int key in _loopingSounds.Keys)
            {
                _loopingSounds[key].SetVolume(Vol);
            }
        }

        private static float ScaleVolume(int volume)
        {
            float scaled = 0.0f + (float)(volume - 0) / (100 - 0) * (1.0f - 0.0f);
            return scaled;
        }

        private static void AddMixerInput(ISampleProvider input)
        {
            mixer.AddMixerInput(ConvertToRightChannelCount(input));
        }

        private static ISampleProvider ConvertToRightChannelCount(ISampleProvider input)
        {
            if (input.WaveFormat.Channels == mixer.WaveFormat.Channels)
            {
                return input;
            }
            if (input.WaveFormat.Channels == 1 && mixer.WaveFormat.Channels == 2)
            {
                return new MonoToStereoSampleProvider(input);
            }
            throw new NotImplementedException("Not yet implemented this channel count conversion");
        }

        private static void CheckSoundTimeOut()
        {
            if (CMain.Time >= _checkSoundTime)
            {
                _checkSoundTime = CMain.Time + 30 * 1000;

                List<int> keysToRemove = new List<int>();
                foreach (var key in _cachedOneShots.Keys)
                {
                    if (CMain.Time > _cachedOneShots[key].ExpireTime)
                    {
                        keysToRemove.Add(key);
                    }
                }

                keysToRemove.ForEach(key => { _cachedOneShots.Remove(key); });
                
                keysToRemove.Clear();
                foreach(var key in _loopingSounds.Keys)
                {
                    if (CMain.Time > _loopingSounds[key].ExpireTime && !_loopingSounds[key].IsPlaying())
                    {
                        keysToRemove.Add(key);
                    }
                }

                keysToRemove.ForEach(StopSound);
            }
        }

        public static void Dispose()
        {
            _closed = true;
            _OneShots?.Dispose();
            _OneShots = null;
            mixer = null;
            _effectsVolume = null;
            _music?.Dispose();
            _wantedMusic = null;

            foreach (var sound in _loopingSounds.Values) { sound.Stop(); }
        }
    }
}
