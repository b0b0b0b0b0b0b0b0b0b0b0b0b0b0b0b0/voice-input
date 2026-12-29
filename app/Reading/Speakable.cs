using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VoiceInput.Reading;

sealed partial class Speakable
{
    const int Merged = 200, Longest = 280;

    readonly Stress _stress;
    readonly Dictionary<string, string> _spoken = new(StringComparer.OrdinalIgnoreCase);
    readonly Regex? _known;

    public Speakable(Stress stress, IEnumerable<string> words)
    {
        _stress = stress;
        foreach (var line in words)
            if (!line.StartsWith('#') && line.Split('=', 2, StringSplitOptions.TrimEntries) is [{ Length: > 0 } word, { Length: > 0 } sound])
                _spoken[word] = Voweled().Replace(sound, vowel => vowel.Value.ToLowerInvariant() + '\u0301').Replace("ё\u0301", "ё");
        if (_spoken.Count > 0)
            _known = new Regex(@"(?<![\p{L}\p{N}_])(" + string.Join('|', _spoken.Keys.OrderByDescending(word => word.Length).Select(Regex.Escape))
                + @")(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public static Speakable Load(Stress stress)
    {
        using var source = new StreamReader(typeof(Speakable).Assembly.GetManifestResourceStream("pronounce.txt")!);
        var starter = source.ReadToEnd();
        try
        {
            if (!File.Exists(Paths.Pronounce))
                File.WriteAllText(Paths.Pronounce, "# Как читать слова вслух. Слева слово, справа как его произносить.\n"
                    + "# Ударная гласная пишется большой буквой, например:\n# Minecraft = майнкрАфт\n\n");
            return new(stress, starter.Split('\n').Concat(File.ReadAllLines(Paths.Pronounce)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(error);
            return new(stress, starter.Split('\n'));
        }
    }

    public List<string> Lines(string text)
    {
        var lines = new List<string>();
        foreach (var paragraph in Clean(text).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var joined = "";
            foreach (var sentence in Sentences(paragraph.Trim(',', ' ')))
            {
                var alone = lines.Count == 0 || sentence.EndsWith('?');
                if (joined.Length > 0 && (alone || joined.Length + sentence.Length > Merged))
                {
                    lines.Add(joined);
                    joined = "";
                }
                if (alone)
                    lines.Add(sentence);
                else
                    joined = joined.Length > 0 ? joined + " " + sentence : sentence;
            }
            if (joined.Length > 0)
                lines.Add(joined);
        }
        return [.. lines.Select(Sound)];
    }

    static IEnumerable<string> Sentences(string paragraph)
    {
        foreach (var part in Ends().Split(paragraph))
        {
            var rest = part.Trim();
            if (!rest.Any(char.IsLetterOrDigit))
                continue;
            while (rest.Length > Longest)
            {
                var cut = rest.LastIndexOfAny([',', ';', ':'], Longest);
                if (cut < 40)
                    cut = rest.LastIndexOf(' ', Longest);
                if (cut < 40)
                    cut = Longest - 1;
                yield return rest[..(cut + 1)].Trim();
                rest = rest[(cut + 1)..].Trim();
            }
            if (rest.Any(char.IsLetterOrDigit))
                yield return ".!?…".Contains(rest[^1]) ? rest : rest.TrimEnd(',', ':', ';', ' ') + ".";
        }
    }

    internal static string Clean(string text)
    {
        text = Chat.Clean(text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\u0301", ""));
        text = Fence().Replace(text, "\n");
        text = Link().Replace(text, "$1");
        text = Address().Replace(text, " ");
        text = Code().Replace(text, found => found.Groups[1].Value is var code && Plain().IsMatch(code) ? code : " ");
        text = FilePath().Replace(text, " ");
        text = Rule().Replace(text, "");
        text = Lead().Replace(text, "");
        text = text.Replace("**", "").Replace("__", "").Replace("*", "").Replace("|", ", ").Replace("→", ", ");
        var clean = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
            if (rune.Value is '\n' or '\u200D' || (Rune.GetUnicodeCategory(rune) is not (System.Globalization.UnicodeCategory.OtherSymbol
                or System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.PrivateUse or System.Globalization.UnicodeCategory.Surrogate
                or System.Globalization.UnicodeCategory.NonSpacingMark)))
                clean.Append(rune.Value == '\u200D' ? "" : rune.ToString());
        return Spaces().Replace(Hanging().Replace(Numbers.Spell(clean.ToString()), "$1"), " ");
    }

    string Sound(string line)
    {
        var ready = new StringBuilder();
        var from = 0;
        for (var found = _known?.Match(line); found is { Success: true }; found = found.NextMatch())
        {
            ready.Append(Accent(line[from..found.Index])).Append(_spoken[found.Value]);
            from = found.Index + found.Length;
        }
        return ready.Append(Accent(line[from..])).ToString();
    }

    string Accent(string text) => Word().Replace(text, word => _stress.Mark(word.Value));

    [GeneratedRegex("[АЕИОУЫЭЮЯЁ]")]
    private static partial Regex Voweled();
    [GeneratedRegex(@"(?<=[.!?…][»""')\]]*)\s+")]
    private static partial Regex Ends();
    [GeneratedRegex(@"^[ \t]*(```|~~~).*?(^[ \t]*\1[^\n]*$|\z)", RegexOptions.Singleline | RegexOptions.Multiline)]
    private static partial Regex Fence();
    [GeneratedRegex(@"!?\[([^\]\n]*)\]\([^)\n]*\)")]
    private static partial Regex Link();
    [GeneratedRegex(@"<?\b(?:https?://|www\.)[^\s>)]+>?", RegexOptions.IgnoreCase)]
    private static partial Regex Address();
    [GeneratedRegex("`([^`\n]*)`")]
    private static partial Regex Code();
    [GeneratedRegex(@"^[\p{L}\d][\p{L}\d .,+-]{0,40}$")]
    private static partial Regex Plain();
    [GeneratedRegex(@"(?<![\p{L}\d])(?:[A-Za-z]:\\|~/|\.{0,2}/)[^\s,;)]{3,}")]
    private static partial Regex FilePath();
    [GeneratedRegex(@"^[ \t|:=_*-]{3,}$", RegexOptions.Multiline)]
    private static partial Regex Rule();
    [GeneratedRegex(@"^[ \t]*(?:#{1,6}[ \t]+|>[ \t]*|[-*+•][ \t]+)+", RegexOptions.Multiline)]
    private static partial Regex Lead();
    [GeneratedRegex(@"[ \t]+([.,!?:;])")]
    private static partial Regex Hanging();
    [GeneratedRegex(@"[ \t\u00A0]+")]
    private static partial Regex Spaces();
    [GeneratedRegex("[А-Яа-яЁё]+")]
    private static partial Regex Word();
}
