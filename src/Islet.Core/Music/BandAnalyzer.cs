namespace Islet.Core.Music;

/// <summary>Five visualizer levels, 0–1, lowest band first.</summary>
public sealed record AudioBands(float[] Levels);

/// <summary>
/// MUS-07: 1024-point FFT (Hann window) → 5 log-spaced bands from 60 Hz to 12 kHz → decibels
/// mapped to 0–1 → fast attack, slow decay. Feed mono samples; read <see cref="Levels"/>.
/// </summary>
public sealed class BandAnalyzer
{
    public const int Size = 1024;
    public const int Bands = 5;
    private const double MinHz = 60;
    private const double MaxHz = 12000;
    private const double FloorDb = -70;
    private const double CeilingDb = -12;
    private const double Attack = 0.6;
    private const double DecayPerSecond = 2.5;

    private readonly double[] _window = new double[Size];
    private readonly float[] _buffer = new float[Size];
    private readonly double[] _re = new double[Size];
    private readonly double[] _im = new double[Size];
    private readonly int[] _bandEdges = new int[Bands + 1];
    private readonly float[] _levels = new float[Bands];
    private int _filled;

    public BandAnalyzer(int sampleRate)
    {
        SampleRate = sampleRate > 0 ? sampleRate : throw new ArgumentOutOfRangeException(nameof(sampleRate));
        for (var i = 0; i < Size; i++)
        {
            _window[i] = 0.5 * (1 - Math.Cos(2 * Math.PI * i / (Size - 1)));
        }

        var binHz = sampleRate / (double)Size;
        for (var b = 0; b <= Bands; b++)
        {
            var hz = MinHz * Math.Pow(MaxHz / MinHz, b / (double)Bands);
            _bandEdges[b] = Math.Clamp((int)Math.Round(hz / binHz), 1, (Size / 2) - 1);
        }

        for (var b = 1; b <= Bands; b++)
        {
            _bandEdges[b] = Math.Max(_bandEdges[b], _bandEdges[b - 1] + 1);
        }
    }

    public int SampleRate { get; }

    public IReadOnlyList<float> Levels => _levels;

    /// <summary>Adds samples (mono, -1…1). Returns true each time a new FFT frame was analysed.</summary>
    public bool Add(ReadOnlySpan<float> samples, double elapsedSeconds)
    {
        var analysed = false;
        foreach (var s in samples)
        {
            _buffer[_filled++] = s;
            if (_filled == Size)
            {
                Analyse(elapsedSeconds);
                analysed = true;

                // 50% overlap keeps the bars lively at ~43 frames/s for 44.1 kHz.
                Array.Copy(_buffer, Size / 2, _buffer, 0, Size / 2);
                _filled = Size / 2;
            }
        }

        return analysed;
    }

    /// <summary>Lets the bars fall when no audio arrives (silence or pause).</summary>
    public void Decay(double elapsedSeconds)
    {
        for (var b = 0; b < Bands; b++)
        {
            _levels[b] = (float)Math.Max(0, _levels[b] - (DecayPerSecond * elapsedSeconds));
        }
    }

    private void Analyse(double elapsedSeconds)
    {
        for (var i = 0; i < Size; i++)
        {
            _re[i] = _buffer[i] * _window[i];
            _im[i] = 0;
        }

        Fft(_re, _im);
        for (var b = 0; b < Bands; b++)
        {
            double peak = 0;
            for (var k = _bandEdges[b]; k < _bandEdges[b + 1]; k++)
            {
                peak = Math.Max(peak, Math.Sqrt((_re[k] * _re[k]) + (_im[k] * _im[k])));
            }

            // Normalise by the window's gain so a full-scale sine is ~0 dB.
            var db = 20 * Math.Log10((peak / (Size / 4.0)) + 1e-12);
            var target = (float)Math.Clamp((db - FloorDb) / (CeilingDb - FloorDb), 0, 1);
            _levels[b] = target > _levels[b]
                ? (float)(_levels[b] + ((target - _levels[b]) * Attack))
                : (float)Math.Max(target, _levels[b] - (DecayPerSecond * elapsedSeconds));
        }
    }

    /// <summary>In-place iterative radix-2 FFT.</summary>
    private static void Fft(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = -2 * Math.PI / len;
            var (wr, wi) = (Math.Cos(angle), Math.Sin(angle));
            for (var i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (var k = 0; k < len / 2; k++)
                {
                    var (ur, ui) = (re[i + k], im[i + k]);
                    var vr = (re[i + k + (len / 2)] * cr) - (im[i + k + (len / 2)] * ci);
                    var vi = (re[i + k + (len / 2)] * ci) + (im[i + k + (len / 2)] * cr);
                    re[i + k] = ur + vr;
                    im[i + k] = ui + vi;
                    re[i + k + (len / 2)] = ur - vr;
                    im[i + k + (len / 2)] = ui - vi;
                    (cr, ci) = ((cr * wr) - (ci * wi), (cr * wi) + (ci * wr));
                }
            }
        }
    }
}
