using System.Text.RegularExpressions;

namespace VoiceInput.Reading;

static partial class Question
{
    const int Rate = 8000, Window = 400, Step = 40, Shortest = 20, Longest = 110;
    const double Enough = 3.5;
    const string Vowels = "аеёиоуыэюя";

    static readonly Func<string, string>[] Ways =
        [line => line, line => "— " + line, line => line[..^1] + " ?", line => line[..^1] + "?!"];

    public static async Task SayAsync(VoiceEngine engine, string line, Action<float[]> sound, Func<bool> enough)
    {
        if (!Rising(line))
        {
            var said = new List<float>();
            await engine.SayAsync(Ended(line), part =>
            {
                if (said.Count < 24000 * 4)
                    said.AddRange(part);
                sound(part);
            });
            var usual = Heights(said.ToArray()).Where(height => height > 0).Order().ToArray();
            if (usual.Length > 20)
                engine.Usual = usual[usual.Length / 2];
            return;
        }
        float[] best = [];
        var height = double.MinValue;
        foreach (var way in Ways)
        {
            var parts = new List<float>();
            await engine.SayAsync(way(line), parts.AddRange);
            var taken = parts.ToArray();
            var rise = Rise(taken, Tail(line), engine.Usual);
            if (best.Length == 0 || rise > height && taken.Length < best.Length * 1.6 && taken.Length > best.Length * 0.6)
                (best, height) = (taken, rise);
            if (height >= Enough || enough())
                break;
        }
        sound(best);
    }

    internal static string Ended(string line) =>
        line.EndsWith('.') ? line.Replace("«", "").Replace("»", "").Replace("\"", "") + " ." : line;

    internal static bool Rising(string line)
    {
        if (!line.EndsWith('?') || line.EndsWith("??") || line.EndsWith("!?"))
            return false;
        var clause = line.Replace("\u0301", "").Split(',', ':', ';', '—', '…')[^1];
        return !Asking().IsMatch(clause);
    }

    internal static int Tail(string line)
    {
        var word = line.TrimEnd('?', ' ', '»', '"', ')').Split(' ')[^1].ToLowerInvariant();
        var mark = word.IndexOf('\u0301');
        var from = mark > 0 ? mark - 1 : word.Contains('ё') ? word.IndexOf('ё') : word.LastIndexOfAny(Vowels.ToCharArray());
        var letters = word[Math.Max(from, 0)..].Count(char.IsLetter);
        return 120 + 70 * Math.Clamp(letters, 1, 6);
    }

    internal static double Rise(float[] sound, int tail, double usual = 0)
    {
        var heights = Heights(sound);
        var voiced = Enumerable.Range(0, heights.Length).Where(i => heights[i] > 0).ToArray();
        if (voiced.Length < 20)
            return -99;
        var border = voiced[^1] - tail * Rate / 1000 / Step;
        var last = voiced.Where(i => i > border).Select(i => heights[i]).Order().ToArray();
        var before = voiced.Where(i => i <= border).Select(i => heights[i]).Order().ToArray();
        if (last.Length == 0)
            return -99;
        var top = last[(int)((last.Length - 1) * 0.85)];
        if (before.Length >= 15)
            return 12 * Math.Log2(top / before[before.Length / 2]);
        return usual > 0 ? 12 * Math.Log2(top / usual) : 12 * Math.Log2(top / last[last.Length / 10]) - 4;
    }

    static double[] Heights(float[] sound)
    {
        var low = new float[sound.Length / 3];
        for (var i = 0; i < low.Length; i++)
            low[i] = (sound[i * 3] + sound[i * 3 + 1] + sound[i * 3 + 2]) / 3;
        var heights = new double[Math.Max(0, (low.Length - Window - Longest) / Step)];
        var likes = new double[Longest + 2];
        for (var frame = 0; frame < heights.Length; frame++)
        {
            var at = frame * Step;
            var energy = Like(at, 0);
            if (energy < Window * 0.008 * 0.008)
                continue;
            var best = 0;
            for (var lag = Shortest - 1; lag <= Longest; lag++)
            {
                likes[lag] = Like(at, lag) / Math.Sqrt(energy * Like(at + lag, 0) + 1e-12) - lag * 0.0006;
                if (lag >= Shortest && (best == 0 || likes[lag] > likes[best]))
                    best = lag;
            }
            if (likes[best] < 0.55 || best == Longest)
                continue;
            var (left, middle, right) = (likes[best - 1], likes[best], likes[best + 1]);
            var bend = left - 2 * middle + right;
            heights[frame] = Rate / (best + (bend < 0 ? Math.Clamp((left - right) / (2 * bend), -0.5, 0.5) : 0));
        }
        return heights;

        double Like(int from, int lag)
        {
            var sum = 0f;
            for (var i = from; i < from + Window; i++)
                sum += low[i] * low[Math.Min(i + lag, low.Length - 1)];
            return sum;
        }
    }

    [GeneratedRegex(@"(?<!\p{L})(кто|кого|кому|кем|ком|что|чего|чему|чем|где|когда|почему|зачем|отчего|как|какой|какая|какое|какие|какого|каких|какую|каким|какими|каком|куда|откуда|сколько|скольких|чей|чья|чьё|чьи|который|которая|которое|которые|насколько|ли|или)(?!\p{L}|-то|-нибудь)", RegexOptions.IgnoreCase)]
    private static partial Regex Asking();
}
