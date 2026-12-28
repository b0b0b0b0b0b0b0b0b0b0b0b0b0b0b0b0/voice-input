using System.IO;
using System.Text.RegularExpressions;

namespace VoiceInput.Speech;

sealed class WordFixer
{
    public static string Starter
    {
        get
        {
            using var stream = typeof(WordFixer).Assembly.GetManifestResourceStream("dictionary.txt")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    readonly List<(Regex Heard, string Written)> _rules = [];

    public WordFixer(string text)
    {
        var pairs = new List<(string Heard, string Written)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var cut = line.IndexOf('=');
            if (line.StartsWith('#') || cut <= 0)
                continue;
            var written = line[..cut].Trim();
            foreach (var heard in line[(cut + 1)..].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                if (heard.Any(char.IsLetterOrDigit))
                    pairs.Add((heard, written));
        }
        foreach (var (heard, written) in pairs.OrderByDescending(pair => pair.Heard.Length))
        {
            var body = string.Join(@"[\s\-]+", heard.TrimEnd('*').Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries)
                .Select(word => Regex.Escape(word).Replace("ё", "[её]").Replace("Ё", "[её]")));
            var ending = heard.EndsWith('*') ? @"\p{L}{0,3}" : "";
            _rules.Add((new Regex($@"(?<![\p{{L}}\d]){body}{ending}(?![\p{{L}}\d])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), written));
        }
    }

    public static WordFixer Load(bool clean = true)
    {
        if (!File.Exists(Paths.Dictionary))
            File.WriteAllText(Paths.Dictionary, Starter);
        return new WordFixer(File.ReadAllText(Paths.Dictionary)) { Clean = clean };
    }

    public bool Clean { get; init; } = true;

    public string Fix(string text)
    {
        if (Clean)
            text = Stammer.Clean(text);
        foreach (var (heard, written) in _rules)
            text = heard.Replace(text, match =>
                char.IsLower(written[0]) && char.IsUpper(match.Value[0])
                    ? char.ToUpper(written[0]) + written[1..]
                    : written);
        return text;
    }
}
