using NAudio.Wave;
using SoundTouch;

namespace ReOSUnance.Audio
{
    public sealed class SoundTouchSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly SoundTouchProcessor _processor;
        private readonly float[] _sourceBuffer;
        private readonly float[] _processBuffer;
        private readonly int _channelCount;
        private readonly int _sampleRate;
        private bool _endOfSource;

        public SoundTouchSampleProvider(ISampleProvider source, int readBufferSize = 4096)
        {
            if (source.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
            {
                throw new ArgumentException("Source must be IEEE float.", nameof(source));
            }

            _source = source;
            _channelCount = source.WaveFormat.Channels;
            _sampleRate = source.WaveFormat.SampleRate;
            _processor = new SoundTouchProcessor();
            _processor.SampleRate = _sampleRate;
            _processor.Channels = _channelCount;
            _processor.Tempo = 1.0f;
            _processor.PitchSemiTones = 0.0f;

            _sourceBuffer = new float[readBufferSize * _channelCount];
            _processBuffer = new float[readBufferSize * _channelCount];
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public float Tempo
        {
            get => (float)_processor.Tempo;
            set => _processor.Tempo = value;
        }

        public float PitchSemiTones
        {
            get => (float)_processor.PitchSemiTones;
            set => _processor.PitchSemiTones = value;
        }

        public void ResetState()
        {
            _processor.Clear();
            _endOfSource = false;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int samplesReadTotal = 0;

            while (samplesReadTotal < count)
            {
                int available = _processor.AvailableSamples;
                if (available > 0)
                {
                    int samplesNeeded = (count - samplesReadTotal) / _channelCount;
                    int toRead = Math.Min(available, samplesNeeded);
                    if (toRead > 0)
                    {
                        int received = _processor.ReceiveSamples(_processBuffer, toRead);
                        int floatsToCopy = received * _channelCount;
                        Buffer.BlockCopy(_processBuffer, 0, buffer, (offset + samplesReadTotal) * sizeof(float), floatsToCopy * sizeof(float));
                        samplesReadTotal += floatsToCopy;
                        continue;
                    }
                }

                if (_endOfSource)
                {
                    // Flush any remaining samples.
                    int flushed = _processor.ReceiveSamples(_processBuffer, (count - samplesReadTotal) / _channelCount);
                    if (flushed > 0)
                    {
                        int floatsToCopy = flushed * _channelCount;
                        Buffer.BlockCopy(_processBuffer, 0, buffer, (offset + samplesReadTotal) * sizeof(float), floatsToCopy * sizeof(float));
                        samplesReadTotal += floatsToCopy;
                        continue;
                    }

                    break;
                }

                int sourceSamplesWanted = _sourceBuffer.Length / _channelCount;
                int read = ReadSource(_sourceBuffer, sourceSamplesWanted * _channelCount);
                if (read > 0)
                {
                    int frames = read / _channelCount;
                    _processor.PutSamples(_sourceBuffer, frames);
                }
                else
                {
                    _endOfSource = true;
                    _processor.Flush();
                }
            }

            // Fill remainder with silence.
            for (int i = offset + samplesReadTotal; i < offset + count; i++)
            {
                buffer[i] = 0f;
            }

            return samplesReadTotal;
        }

        private int ReadSource(float[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int read = _source.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }
    }
}


