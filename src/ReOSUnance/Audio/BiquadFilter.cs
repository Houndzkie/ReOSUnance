namespace ReOSUnance.Audio
{
    public sealed class BiquadFilter
    {
        private double _a0;
        private double _a1;
        private double _a2;
        private double _b0;
        private double _b1;
        private double _b2;
        private double _z1;
        private double _z2;

        public float Transform(float input)
        {
            double x = input;
            double y = (_b0 / _a0) * x + _z1;
            _z1 = (_b1 / _a0) * x - (_a1 / _a0) * y + _z2;
            _z2 = (_b2 / _a0) * x - (_a2 / _a0) * y;
            return (float)y;
        }

        public void Reset()
        {
            _z1 = 0;
            _z2 = 0;
        }

        public void SetLowShelf(int sampleRate, double frequency, double gainDb, double slope = 1.0)
        {
            double a = Math.Pow(10, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * frequency / sampleRate;
            double cosW0 = Math.Cos(w0);
            double sinW0 = Math.Sin(w0);
            double alpha = sinW0 / 2.0 * Math.Sqrt((a + 1.0 / a) * (1.0 / slope - 1.0) + 2.0);
            double sqrtA = Math.Sqrt(a);
            double twoSqrtAAlpha = 2.0 * sqrtA * alpha;

            _b0 = a * ((a + 1) - (a - 1) * cosW0 + twoSqrtAAlpha);
            _b1 = 2 * a * ((a - 1) - (a + 1) * cosW0);
            _b2 = a * ((a + 1) - (a - 1) * cosW0 - twoSqrtAAlpha);
            _a0 = (a + 1) + (a - 1) * cosW0 + twoSqrtAAlpha;
            _a1 = -2 * ((a - 1) + (a + 1) * cosW0);
            _a2 = (a + 1) + (a - 1) * cosW0 - twoSqrtAAlpha;
        }

        public void SetPeakingEq(int sampleRate, double frequency, double gainDb, double q = 1.0)
        {
            double a = Math.Pow(10, gainDb / 40.0);
            double w0 = 2.0 * Math.PI * frequency / sampleRate;
            double cosW0 = Math.Cos(w0);
            double sinW0 = Math.Sin(w0);
            double alpha = sinW0 / (2.0 * q);

            _b0 = 1 + alpha * a;
            _b1 = -2 * cosW0;
            _b2 = 1 - alpha * a;
            _a0 = 1 + alpha / a;
            _a1 = -2 * cosW0;
            _a2 = 1 - alpha / a;
        }
    }
}

