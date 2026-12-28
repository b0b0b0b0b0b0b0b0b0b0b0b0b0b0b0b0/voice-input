using System.IO;
using System.Text.RegularExpressions;

namespace VoiceInput.Speech;

sealed class WordFixer
{
    public const string Starter = """
        # Слева то, как надо писать. Справа то, что слышит программа, через запятую.
        # Звёздочка в конце слова значит «с любым окончанием».
        # Сохрани файл, и новые слова заработают со следующей диктовки.

        Modrinth = модринт*, мадринт*, модрин, модрит, modrint
        CurseForge = кёрсфордж*, керсфордж*, курсфордж*, курс фордж*, кёрс фордж*, керс фордж*, curse forge
        SourceForge = сорсфордж*, сорс фордж*, sourceworth, sourcewash
        NeoForge = неофордж*, неофорж*, неофорге, неофорш, нео фордж*, нео форж*, neo forge
        не NeoForge = неупорш
        мод с Modrinth = мод с modern
        Forge = фордж
        Fabric = фабрик, фебрик, фэбрик
        BM Launcher = бм лаунчер*, би эм лаунчер*
        Minecraft = майнкрафт
        Discord = дискорд
        Telegram = телеграм, телеграмм
        GitHub = гитхаб*, гит хаб*
        OBS = обс, абс, авс
        RTX 4060 Ti = rtx 4060 ti, rtx 4060 т, rtx 4060 t, rtx 40 60 ti
        RTX 4060 = rtx 40 60
        инпут = вымбут*, вымбуд*, импут*
        датапак = дата пак, датапок
        ресурспак = ресурс пак
        """;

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

    public static WordFixer Load()
    {
        if (!File.Exists(Paths.Dictionary))
            File.WriteAllText(Paths.Dictionary, Starter);
        return new WordFixer(File.ReadAllText(Paths.Dictionary));
    }

    public string Fix(string text)
    {
        foreach (var (heard, written) in _rules)
            text = heard.Replace(text, match =>
                char.IsLower(written[0]) && char.IsUpper(match.Value[0])
                    ? char.ToUpper(written[0]) + written[1..]
                    : written);
        return text;
    }
}
