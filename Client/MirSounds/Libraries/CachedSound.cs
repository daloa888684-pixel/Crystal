using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using System;

namespace Client.MirSounds.Libraries
{
    class CachedSound
    {
        internal const int SampleRate = 44100;

        public int Index { get; private set; }
        public long ExpireTime { get; set; }
        public float[] AudioData { get; private set; }
        public WaveFormat WaveFormat { get; private set; }
        public CachedSound(int index, string fileName)
        {
            Index = index;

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
                try { Load(fileName); }
                catch (Exception error)
                {
                    AudioData = null;
                    SoundManager.ReportSound(fileName, error);
                }
            }
        }

        // 别的版本的声音常是 22050 赫兹，统一换成输出用的 44100。
        private void Load(string fileName)
        {
            {
                using (var audioFileReader = new AudioFileReader(fileName))
                {
                    if (audioFileReader.WaveFormat.Channels > 2)
                        throw new NotSupportedException("声道太多");

                    ISampleProvider source = audioFileReader;
                    if (source.WaveFormat.SampleRate != SampleRate) source = new WdlResamplingSampleProvider(source, SampleRate);
                    WaveFormat = source.WaveFormat;
                    var wholeFile = new List<float>((int)(audioFileReader.Length / 4));
                    var readBuffer = new float[source.WaveFormat.SampleRate * source.WaveFormat.Channels];
                    int samplesRead;
                    while ((samplesRead = source.Read(readBuffer, 0, readBuffer.Length)) > 0)
                    {
                        wholeFile.AddRange(readBuffer.Take(samplesRead));
                    }
                    AudioData = wholeFile.ToArray();
                }
            }
        }
    }
}
