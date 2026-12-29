using System.Numerics;
using System.Text.RegularExpressions;

namespace VoiceInput.Speech;

static partial class Melody
{
    const int Window = 1280;
    const int Hop = 160;
    const int Shortest = MelFrames.Rate / 400;
    const int Longest = MelFrames.Rate / 65;
    const int Last = 150;
    const int Climb = 25;
    const int Words = 5;
    const float Jump = 9.5f;

    [GeneratedRegex(@"[^.!?…]+$")]
    private static partial Regex LastSentence();

    [GeneratedRegex(@"^(?:(?:а|ну|и|так)[\s,]+)*(?:зачем|почему)\b(?!-)[^,]*$|\b(?:или что|что ли)$", RegexOptions.IgnoreCase)]
    private static partial Regex Worded();

    public static bool Asks(string text, ReadOnlySpan<float> sound)
    {
        var sentence = LastSentence().Match(text.TrimEnd(' ', '.', ',')).Value.Trim();
        if (sentence.Length == 0)
            return false;
        return Worded().IsMatch(sentence)
            || sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= Words && Rise(sound) >= Jump;
    }

    public static float Rise(ReadOnlySpan<float> sound)
    {
        var tones = new List<(int Frame, float Hertz, float Loud)>();
        var part = new float[Window];
        for (var start = 0; start + Window <= sound.Length; start += Hop)
        {
            sound.Slice(start, Window).CopyTo(part);
            var mean = part.Average();
            for (var i = 0; i < Window; i++)
                part[i] -= mean;
            var loud = MathF.Sqrt(Dot(part, part) / Window);
            tones.Add((start / Hop, loud < 0.0008f ? 0 : Hertz(part), loud));
        }
        if (tones.Count == 0)
            return 0;
        var quiet = tones.Max(tone => tone.Loud) * 0.06f;
        var voiced = tones.Where(tone => tone.Hertz > 0 && tone.Loud >= quiet).ToList();
        voiced = voiced.Where(tone => tone.Frame > voiced[^1].Frame - Last).ToList();
        if (voiced.Count < 12)
            return 0;
        var middle = Median(voiced.Select(tone => tone.Hertz));
        var notes = voiced.Select(tone => 12 * MathF.Log2(tone.Hertz / middle)).Where(note => MathF.Abs(note) < 14).ToArray();
        var smooth = notes.Select((_, i) => Median(notes[Math.Max(0, i - 3)..Math.Min(notes.Length, i + 4)])).ToArray();
        var rise = 0f;
        for (var i = 0; i < smooth.Length; i++)
            rise = Math.Max(rise, smooth[i] - smooth[Math.Max(0, i - Climb)..(i + 1)].Min());
        return rise;
    }

    static float Hertz(ReadOnlySpan<float> part)
    {
        var (best, found, score) = (0, 0f, float.MinValue);
        for (var lag = Shortest; lag < Longest; lag++)
        {
            var left = part[..^lag];
            var right = part[lag..];
            var alike = Dot(left, right) / MathF.Sqrt(Dot(left, left) * Dot(right, right) + 1e-12f);
            if (alike - 0.0004f * lag > score)
                (best, found, score) = (lag, alike, alike - 0.0004f * lag);
        }
        return found > 0.6f ? (float)MelFrames.Rate / best : 0;
    }

    static float Median(IEnumerable<float> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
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
}
