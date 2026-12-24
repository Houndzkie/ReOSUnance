using NAudio.Wave;

namespace ReOSUnance.Audio
{
    public sealed class PunchEqSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly BiquadFilter[] _lowShelfFilters;
        private readonly BiquadFilter[] _presenceFilters;
        private readonly int _channels;
        private readonly int _sampleRate;
        private double _punchPercent;

        public PunchEqSampleProvider(ISampleProvider source)
        {
            _source = source;
            _channels = source.WaveFormat.Channels;
            _sampleRate = source.WaveFormat.SampleRate;
            _lowShelfFilters = new BiquadFilter[_channels];
            _presenceFilters = new BiquadFilter[_channels];
            for (int i = 0; i < _channels; i++)
            {
                _lowShelfFilters[i] = new BiquadFilter();
                _presenceFilters[i] = new BiquadFilter();
            }

            UpdateFilters();
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public double PunchPercent
        {
            get => _punchPercent;
            set
            {
                double clamped = Math.Clamp(value, 0, 100);
                if (Math.Abs(_punchPercent - clamped) > 0.01)
                {
                    _punchPercent = clamped;
                    UpdateFilters();
                }
            }
        }

        private void UpdateFilters()
        {
            // 0% => 0 dB (neutral), 100% => +8 dB low shelf and +3 dB presence.
            double lowGainDb = (_punchPercent / 100.0) * 8.0;
            double presenceGainDb = (_punchPercent / 100.0) * 3.0;
            for (int i = 0; i < _channels; i++)
            {
                _lowShelfFilters[i].SetLowShelf(_sampleRate, 110.0, lowGainDb, 0.9);
                _presenceFilters[i].SetPeakingEq(_sampleRate, 3200.0, presenceGainDb, 1.0);
            }
        }

        public int Read(float[] buffer, int offset, int count)
        {
            int read = _source.Read(buffer, offset, count);
            if (_punchPercent <= 0.01)
            {
                return read;
            }

            for (int i = 0; i < read; i++)
            {
                int channel = i % _channels;
                float sample = buffer[offset + i];
                sample = _lowShelfFilters[channel].Transform(sample);
                sample = _presenceFilters[channel].Transform(sample);
                buffer[offset + i] = sample;
            }

            return read;
        }
    }
}

