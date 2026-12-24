using NAudio.Wave;

namespace ReOSUnance.Audio
{
    public sealed class SimpleReverbSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private readonly int _sampleRate;
        private readonly float[][] _delayBuffers;
        private readonly int[] _delayPositions;
        private readonly int[] _delaySamples;
        private double _mixPercent;
        private float _feedback = 0.25f;

        public SimpleReverbSampleProvider(ISampleProvider source)
        {
            _source = source;
            _channels = source.WaveFormat.Channels;
            _sampleRate = source.WaveFormat.SampleRate;
            _delayBuffers = new float[_channels][];
            _delayPositions = new int[_channels];
            _delaySamples = new int[_channels];

            // Slightly different delay times per channel for a wider feel.
            for (int ch = 0; ch < _channels; ch++)
            {
                int delayMs = 90 + (ch * 35);
                int delaySamples = Math.Max(1, (_sampleRate * delayMs) / 1000);
                _delaySamples[ch] = delaySamples;
                _delayBuffers[ch] = new float[delaySamples];
                _delayPositions[ch] = 0;
            }
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public double MixPercent
        {
            get => _mixPercent;
            set => _mixPercent = Math.Clamp(value, 0, 100);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int read = _source.Read(buffer, offset, count);
            if (_mixPercent <= 0.01)
            {
                return read;
            }

            float wet = (float)(_mixPercent / 100.0);
            float dry = 1.0f - (wet * 0.35f);

            for (int i = 0; i < read; i++)
            {
                int channel = i % _channels;
                float input = buffer[offset + i];
                float[] delayBuffer = _delayBuffers[channel];
                int pos = _delayPositions[channel];
                float delayed = delayBuffer[pos];
                float newValue = input + (delayed * _feedback);
                delayBuffer[pos] = newValue;

                pos++;
                if (pos >= _delaySamples[channel])
                {
                    pos = 0;
                }

                _delayPositions[channel] = pos;
                buffer[offset + i] = (dry * input) + (wet * delayed);
            }

            return read;
        }
    }
}

