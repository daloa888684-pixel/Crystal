using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NAudio.Wave;

namespace Client.MirSounds.Libraries
{
    internal class LoopProvider : ISoundLibrary, IDisposable
    {
        public int Index { get; set; }
        public long ExpireTime { get; set; }

        private WaveOutEvent outputDevice;
        private AudioFileReader audioFile;

        private int _unscaledVolume;
        private string _fileName;
        private bool _loop;
        private bool _isDisposing;
        private bool _customMusic;
        private volatile string _failedMusic;
        internal string FailedMusic => _failedMusic;

        public static LoopProvider TryCreate(int index, string fileName, int volume, bool loop, bool customMusic = false)
        {
            fileName = Path.Combine(Settings.SoundPath, fileName);
            string fileType = Path.GetExtension(fileName);

            // attempt to find file
            if (String.IsNullOrEmpty(fileType))
            {
                foreach (String ext in SoundManager.SupportedFileTypes)
                {
                    if (File.Exists($"{fileName}{ext}"))
                    {
                        fileName = $"{fileName}{ext}";
                        fileType = ext;

                        break;
                    }
                }
            }

            if (SoundManager.SupportedFileTypes.Contains(fileType) &&
                File.Exists(fileName))
            {
                LoopProvider sound = null;
                try
                {
                    sound = new LoopProvider(index, fileName, loop) { _customMusic = customMusic };
                    sound.Play(volume);
                    return sound;
                }
                catch (Exception error)
                {
                    sound?.Dispose();
                    if (!customMusic) SoundManager.ReportSound(fileName, error);
                    return null;
                }
            }
            else
            {
                return null;
            }
        }

        private LoopProvider(int index, string fileName, bool loop)
        {
            Index = index;
            _loop = loop;
            _fileName = fileName;
        }

        public bool IsPlaying()
        {
            return !_isDisposing && outputDevice?.PlaybackState == PlaybackState.Playing;
        }

        public void Play(int volume)
        {
            // Apply volume changes even when an existing loop is already playing.
            SetVolume(volume);
            if (outputDevice?.PlaybackState == PlaybackState.Playing)
            {
                return;
            }

            ExpireTime = CMain.Time + Settings.SoundCleanMinutes * 60 * 1000;

            if (outputDevice == null)
            {
                outputDevice = new WaveOutEvent
                {
                    DesiredLatency = SoundManager.OutputLatency,
                    NumberOfBuffers = SoundManager.OutputBufferCount
                };
                outputDevice.PlaybackStopped += (_, e) => OutputDevice_PlaybackStopped(e.Exception);
            }

            if (audioFile == null)
            {
                audioFile = new AudioFileReader(_fileName);
                outputDevice.Init(audioFile);
            }

            // loop or sound already cached
            if (outputDevice?.PlaybackState == PlaybackState.Stopped)
            {
                try
                {
                    audioFile.Seek(0, SeekOrigin.Begin);
                }
                catch
                {
                    audioFile.Dispose();
                    audioFile = null;
                    audioFile = new AudioFileReader(_fileName);
                    outputDevice.Init(audioFile);
                }
            }

            // Reader volume changes only this stream, leaving other outputs untouched.
            audioFile.Volume = ScaleVolume(volume);
            outputDevice.Play();
        }

        public void SetVolume(int vol)
        {
            float scaled = ScaleVolume(vol);
            if (audioFile != null && !_isDisposing)
                audioFile.Volume = scaled;
        }

        public void Stop()
        {
            Dispose();
        }

        private bool FailedToDecode(Exception error)
        {
            if (!_customMusic || error is NAudio.MmException) return false;
            // 只在播放线程留下标记。主线程确认仍是这首登录音乐后再切回声音表。
            _failedMusic = Path.GetFileName(_fileName);
            Dispose();
            return true;
        }

        private void OutputDevice_PlaybackStopped(Exception error)
        {
            if (_isDisposing) return;
            if (error != null)
            {
                if (FailedToDecode(error)) return;
                // 声卡没了，不能马上接着放，不然会一直失败下去。
                SoundManager.DeviceLost();
                Dispose();
                return;
            }
            if (!_loop) return;

            try { Play(_unscaledVolume); }
            catch (Exception failed)
            {
                if (FailedToDecode(failed)) return;
                SoundManager.ReportSound(_fileName, failed);
                Dispose();
            }
        }

        public void Dispose()
        {
            if (_isDisposing) return;
            _isDisposing = true;

            try { outputDevice?.Dispose(); }
            catch (Exception) { }
            audioFile?.Dispose();
        }

        private float ScaleVolume(int volume)
        {
            _unscaledVolume = volume;

            float scaled = 0.0f + (float)(volume - 0) / (100 - 0) * (1.0f - 0.0f);
            return scaled;
        }
    }
}
