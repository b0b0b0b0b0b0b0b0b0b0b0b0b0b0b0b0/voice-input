using System.Numerics;

namespace VoiceInput.Speech;

sealed class MelFrames
{
    public const int Rate = 16000;
    public const int Bands = 64;
    const int Size = 320;
    const int Hop = 160;
    const int Bins = Size / 2 + 1;

    static readonly float[][] Cos = Wave(Math.Cos);
    static readonly float[][] Sin = Wave(Math.Sin);
    static readonly float[][] Filters = BuildFilters();

    readonly List<float> _tail = [];

    public List<float[]> Push(ReadOnlySpan<float> samples)
    {
        _tail.AddRange(samples);
        var frames = new List<float[]>();
        var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_tail);
        var start = 0;
        var power = new float[Bins];
        for (; start + Size <= all.Length; start += Hop)
        {
            var window = all.Slice(start, Size);
            for (var bin = 0; bin < Bins; bin++)
            {
                var re = Dot(window, Cos[bin]);
                var im = Dot(window, Sin[bin]);
                power[bin] = re * re + im * im;
            }
            var frame = new float[Bands];
            for (var band = 0; band < Bands; band++)
                frame[band] = MathF.Log(Math.Clamp(Dot(power, Filters[band]), 1e-9f, 1e9f));
            frames.Add(frame);
        }
        _tail.RemoveRange(0, start);
        return frames;
    }

    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
        var total = Vector.Sum(sum);
        for (; i < a.Length; i++)
            total += a[i] * b[i];
        return total;
    }

    static float[][] Wave(Func<double, double> function)
    {
        var table = new float[Bins][];
        for (var bin = 0; bin < Bins; bin++)
        {
            table[bin] = new float[Size];
            for (var n = 0; n < Size; n++)
            {
                var hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * n / Size);
                table[bin][n] = (float)(hann * function(2 * Math.PI * bin * n / Size));
            }
        }
        return table;
    }

    static float[][] BuildFilters()
    {
        var top = 2595 * Math.Log10(1 + Rate / 2 / 700.0);
        var hz = new double[Bands + 2];
        for (var i = 0; i < hz.Length; i++)
            hz[i] = 700 * (Math.Pow(10, top * i / (Bands + 1) / 2595) - 1);
        var filters = new float[Bands][];
        for (var band = 0; band < Bands; band++)
        {
            filters[band] = new float[Bins];
            for (var bin = 0; bin < Bins; bin++)
            {
                var f = (double)bin * Rate / Size;
                var up = (f - hz[band]) / (hz[band + 1] - hz[band]);
                var down = (hz[band + 2] - f) / (hz[band + 2] - hz[band + 1]);
                filters[band][bin] = (float)Math.Max(0, Math.Min(up, down));
            }
        }
        return filters;
    }
}
