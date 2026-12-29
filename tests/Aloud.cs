using System.IO;
using VoiceInput;
using VoiceInput.Reading;

namespace VoiceInput.Tests;

static class Aloud
{
    public static void Run(Action<string, object?, object?> check)
    {
        var plain = new Speakable(new Stress([]), ["# пояснение", "GitHub = гитхАб", "Claude Code = клОд кОуд", "Claude = клОд", "OBS = О-бэ-Эс", "CurseForge = кёрсфОрдж"]);
        string Say(string text) => string.Join(" / ", plain.Lines(text)).Replace("\u0301", "'");
        foreach (var (name, text, wait) in new[]
        {
            ("слова из списка", "Открой GitHub и claude code.", "Открой гитха'б и кло'д ко'уд."),
            ("ё в списке", "Мод на CurseForge", "Мод на кёрсфо'рдж."),
            ("чужие слова целиком", "GitHubber и OBSидиан", "GitHubber и OBSидиан."),
            ("ссылка", "Смотри [тут](https://a.ru/b?c=1), там https://github.com/a/b всё.", "Смотри тут, там всё."),
            ("код", "Запусти `dotnet build -c Release` и готово.\n```java\nint a = 5;\n```\nДальше сам.", "Запусти dotnet build -c Release и готово. / Дальше сам."),
            ("код со знаками", "Поменяй `a[i] => b;` тут.", "Поменяй тут."),
            ("разметка", "## Итог\n\n- **Первое** дело\n- Второе дело\n---\n> цитата", "Итог. / Первое дело. / Второе дело. / цитата."),
            ("таблица", "| Имя | Вес |\n|---|---|\n| Лис | 5 |", "Имя, Вес. / Лис, пять."),
            ("вопрос отдельно", "Готово. Всё работает. Проверила дважды. А ты отдыхал? Налей чаю. Посиди.", "Готово. / Всё работает. Проверила дважды. / А ты отдыхал? / Налей чаю. Посиди."),
            ("смайлы и пути", "Готово \U0001F600, лежит в E:\\projects\\a.txt точно", "Готово, лежит в точно."),
            ("дата", "Стрим 29.12.2026, релиз 03.01.2027 г.", "Стрим двадцать девятое декабря две тысячи двадцать шестого года, релиз третье января две тысячи двадцать седьмого года."),
            ("не дата", "Версия 45.12.2026", "Версия сорок пять двенадцать две тысячи двадцать шесть."),
            ("Telegram, один автор", "[29.12.2026 18:22] Denis hhiiii: Еще давай\n[29.12.2026 18:23] Denis hhiiii: Не подходя!!!", "Еще давай. / Не подходя!!!"),
            ("Telegram, разговор", "[29.12.2026 18:08] Лис: \nПереслано от Служба: два\nЗапрет\n[29.12.2026 18:09] Волк в ответ Лис:\n> Запрет\nПравда?\nну и ну\n[29.12.2026 18:09] Волк: да\n[29.12.2026 18:10] Лис: [ GIF ]\n[29.12.2026 18:10] Лис: всё", "Лис. / Запрет. / Волк. / Правда? / ну и ну. / да. / Лис. / всё."),
            ("Telegram, старый вид", "Лис, [29.12.2026 18:22]\nПривет\n\nВолк, [29.12.2026 18:23]\nИ тебе", "Лис. / Привет. / Волк. / И тебе."),
            ("WhatsApp", "[18:22, 29.12.2026] Лис: Привет\n[18:23, 29.12.2026] Лис: Пока", "Привет. / Пока."),
            ("Discord", "Лис — 18:22\nПривет\nВолк — сегодня в 18:23\nИ тебе", "Лис. / Привет. / Волк. / И тебе."),
            ("Discord, пачка из записи", "Kypid0n4ik\n — \n13:11\nвторник, 29 декабря 2026 г. в 13:11\nиго-го\nиго-го\n:cat_love:\nНажмите, чтобы отреагировать\nok_pan\nНажмите, чтобы отреагировать\n:like:, нажмите, чтобы отреагировать\nДобавить реакцию\nДобавить реакцию\nОтветить\nОтветить\nПереслать\nПереслать\nЕщё\nЕщё\nПетрушка 😳\n — \n13:38\nвторник, 29 декабря 2026 г. в 13:38\nОпять флуданули неподецки\n1\nДобавить реакцию\n@NetStormer\nЯ бы L повертел\nFrutik\nHELP\n — \n15:07\nвторник, 29 декабря 2026 г. в 15:07\nповертели бы тебя\n@Frutik\nHELP\nповертели бы тебя\nXylbix\n — \n15:43\nвторник, 29 декабря 2026 г. в 15:43\nфрукт привет", "Kypidonchik. / иго-го. / иго-го. / Петрушка. / Опять флуданули неподецки. / Frutik. / повертели бы тебя. / Xylbix. / фрукт привет."),
            ("Discord, в строку", "Лис — 13:11вторник, 29 декабря 2026 г. в 13:11\nраз\n[13:12]вторник, 29 декабря 2026 г. в 13:12\nдва\nВолк HELP — Вчера в 13:38 вторник, 29 декабря 2026 г. в 13:38\n@Лис ещё\nещё", "Лис. / раз. / два. / Волк. / @Лис ещё. / ещё."),
            ("Discord, одно сообщение", "Правда?\n2\nДобавить реакцию", "Правда?"),
            ("просто слова", "Нажми\nОтветить\nЕщё", "Нажми. / Ответить. / Ещё."),
            ("расписание не чат", "Подъём — 8:00\nСтрим — 19:30\nПотом чай", "Подъём — восемь ноль ноль. / Стрим — девятнадцать тридцать. / Потом чай."),
            ("скобки не чат", "[важно] Лис: привет", "[важно] Лис: привет."),
            ("версия", "Вышла 1.9.8, стоит v2.0", "Вышла один девять восемь, стоит два ноль."),
            ("время", "Стрим в 19:05, до 23:30", "Стрим в девятнадцать ноль пять, до двадцать три тридцать."),
            ("проценты", "Готово 21%, было 3 % и 100%", "Готово двадцать один процент, было три процента и сто процентов."),
            ("дробь", "Весит 1,5 гига", "Весит один и пять гига."),
            ("большое число", "Скачали 3 144 661 раз и 21000", "Скачали три миллиона сто сорок четыре тысячи шестьсот шестьдесят один раз и двадцать одна тысяча."),
            ("род", "1 минута, 2 недели, 22 минуты, 2 мода, 31 окно, 1 раз, 25 раз", "одна минута, две недели, двадцать две минуты, два мода, тридцать одно окно, один раз, двадцать пять раз."),
            ("год", "В 2026 году, 2003 год, до 1998 года, 2000 год, 1500 модов", "В две тысячи двадцать шестом году, две тысячи третий год, до тысяча девятьсот девяносто восьмого года, двухтысячный год, тысяча пятьсот модов."),
            ("слитно с буквами", "Наушники H310, мышь G502", "Наушники H триста десять, мышь G пятьсот два."),
            ("пусто", "``` \n код\n```", ""),
            ("одни знаки", "... !!! ---", ""),
        })
            check("вслух, " + name, wait, Say(text));
        var lines = plain.Lines(string.Join(" ", Enumerable.Repeat("очень длинное предложение, которое никак не кончается", 40)));
        check("вслух, длинное режется", true, lines.Count > 5 && lines.All(line => line.Length <= 281));
        check("вслух, ничего не теряется", 40, lines.Sum(line => line.Split("предложение").Length - 1));
        var seconds = 3;
        foreach (var speed in new[] { 0.6, 1, 1.37, 2 })
        {
            var source = Enumerable.Range(0, 24000 * seconds).Select(i => (float)Math.Sin(i * 2 * Math.PI * 200 / 24000) * 0.5f).ToArray();
            var stretch = new Stretch();
            var got = new List<float>();
            var piece = new float[700];
            for (var i = 0; i < source.Length; i += 1000)
            {
                stretch.Add(source.AsSpan(i, Math.Min(1000, source.Length - i)));
                for (int count; (count = stretch.Read(piece, speed)) > 0;)
                    got.AddRange(piece[..count]);
            }
            stretch.End();
            for (int count; (count = stretch.Read(piece, speed)) > 0;)
                got.AddRange(piece[..count]);
            var length = got.Count / 24000.0;
            var tone = Enumerable.Range(1, got.Count - 1).Count(i => got[i - 1] < 0 && got[i] >= 0) / length;
            var jump = Enumerable.Range(1, got.Count - 1).Max(i => Math.Abs(got[i] - got[i - 1]));
            check($"скорость {speed}: длина", true, Math.Abs(length - seconds / speed) < 0.12);
            check($"скорость {speed}: высота та же", true, Math.Abs(tone - 200) < 4);
            check($"скорость {speed}: без щелчков", true, jump < 0.05);
            check($"скорость {speed}: всё отдано", 0, stretch.Waiting);
            if (speed == 1)
                check("обычная скорость не меняет звук", (source.Length, true), (got.Count, got.Zip(source).Max(pair => Math.Abs(pair.First - pair.Second)) < 1e-4));
        }
        foreach (var voice in Voices.All)
        {
            var folder = Path.Combine(Path.GetTempPath(), "voice-input-" + voice.Id);
            Voices.Unpack(voice, folder);
            check("голос на месте: " + voice.Name, true, new FileInfo(Path.Combine(folder, "voice.spk")).Length == 8192
                && new FileInfo(Path.Combine(folder, "voice.rvq")).Length > 500 && File.ReadAllText(Path.Combine(folder, "voice.txt")).Contains(voice.Id switch { "tsundere" => "уста", "sukkub-hrip" => "яви", _ => "слу" }));
            check("своя речь: " + voice.Name, true, voice.Sample.Length > 100 && voice.Sample.Contains('?') && Voices.All.Count(other => other.Sample == voice.Sample) == 1);
            Directory.Delete(folder, true);
        }
        check("незнакомый голос", Voices.First, Voices.Find("нет такого").Id);
        foreach (var (name, parts, wait) in new (string, (int Time, float Loud)[], int)[]
        {
            ("шорох убран", [(90, 0.04f), (400, 0), (600, 0.2f)], 650),
            ("шорох после щелчка убран", [(20, 0), (80, 0.04f), (300, 0.001f), (600, 0.2f)], 650),
            ("тишина в начале короче", [(300, 0), (600, 0.2f)], 650),
            ("речь сразу", [(600, 0.2f)], 600),
            ("короткое слово цело", [(180, 0.2f), (200, 0), (600, 0.2f)], 980),
            ("глухой звук в слове цел", [(60, 0.05f), (50, 0), (600, 0.2f)], 710),
            ("одна тишина", [(100, 0)], 50),
        })
        {
            var line = parts.SelectMany(part => Enumerable.Range(0, part.Time * 24).Select(i => i % 2 == 0 ? part.Loud : -part.Loud)).ToArray();
            var got = 0;
            var opening = new Opening(part => got += part.Length);
            foreach (var part in line.Chunk(777))
                opening.Add(part);
            opening.Finish();
            check("начало фразы: " + name, wait, got / 24);
        }
        foreach (var (text, rising, tail) in new[]
        {
            ("А ты отдыха\u0301л?", true, 260), ("Ну как тебе э\u0301то?", false, 0), ("Что ска\u0301жешь, выкла\u0301дываем?", true, 540),
            ("Мод?", true, 260), ("Проверил ли ты?", false, 0), ("Готово.", false, 0), ("Кто-то пришёл?", true, 260),
        })
        {
            check("подъём нужен: " + text, rising, Question.Rising(text));
            if (rising)
                check("длина хвоста: " + text, tail, Question.Tail(text));
        }
        foreach (var steps in new[] { -5, 0, 7 })
        {
            var phase = 0.0;
            var tone = Enumerable.Range(0, 36000).Select(i =>
            {
                phase += 200 * Math.Pow(2, i > 27000 ? steps / 12.0 : 0) / 24000;
                return (float)(0.2 * Math.Sin(phase * 2 * Math.PI) + 0.1 * Math.Sin(phase * 4 * Math.PI));
            }).ToArray();
            check($"подъём измерен: {steps}", true, Math.Abs(Question.Rise(tone, 260) - steps) < 0.6);
        }
        var picker = new VoiceInput.Desktop.Picker();
        var now = DateTime.Now;
        bool Move(bool down, int x, int y, int later) => picker.Selected(down, new() { X = x, Y = y }, now = now.AddMilliseconds(later));
        picker.Selected(true, new() { X = 5, Y = 5 }, now, false);
        picker.Selected(true, new() { X = 90, Y = 5 }, now, true);
        check("мышь: палочка появилась по дороге", (true, true), (picker.Selected(false, new() { X = 90, Y = 5 }, now, false), picker.OverText));
        picker.Selected(true, new() { X = 5, Y = 5 }, now, false);
        check("мышь: тянет не текст", (true, false), (picker.Selected(false, new() { X = 90, Y = 5 }, now, true), picker.OverText));
        bool Click(int later) => Move(true, 50, 50, later) | Move(false, 51, 50, 40);
        check("мышь: простой щелчок", false, Click(1000));
        check("мышь: двойной щелчок", false, Click(100));
        check("мышь: тройной щелчок", true, Click(100));
        check("мышь: нажал", false, Move(true, 50, 50, 2000));
        check("мышь: тянет", false, Move(true, 200, 60, 300));
        check("мышь: протянул и отпустил", true, Move(false, 200, 60, 40));
        check("мышь: просто едет", false, Move(false, 10, 10, 40));
        var work = new VoiceInput.Desktop.Native.Rect { Left = 0, Top = 0, Right = 1920, Bottom = 1040 };
        foreach (var (x, y, left, top) in new[] { (100, 100, 118, 118), (1900, 100, 1762, 118), (100, 1030, 118, 982), (1910, 1035, 1772, 987) })
        {
            var spot = VoiceInput.Views.ReadButton.Beside(new() { X = x, Y = y }, 120, 30, work);
            check($"кнопка у курсора {x},{y}", (left, top), (spot.X, spot.Y));
        }
        foreach (var (name, x, y, left, top) in new[] { ("посередине", 900, 500, 862, 550), ("в углу", 1876, 996, 1800, 940), ("на панели", 900, 1040, 862, 984), ("слева сверху", 0, 0, 0, 50) })
        {
            var spot = VoiceInput.Views.ReadButton.Under(new() { Left = x, Top = y, Right = x + 44, Bottom = y + 44 }, 120, 50, work);
            check($"«Остановить» у дракончика {name}", (left, top), (spot.X, spot.Y));
        }
        foreach (var (line, wait) in new[] { ("Нажми «Стоп».", "Нажми Стоп. ."), ("Закрой «рот»!", "Закрой «рот»!"), ("Где он?", "Где он?") })
            check($"конец не глотает: {line}", wait, Question.Ended(line));
        var file = Path.Combine(Paths.Voice, "stress.bin");
        if (!File.Exists(file))
            return;
        var stress = Stress.Load(file);
        foreach (var (word, wait) in new[]
        {
            ("проверила", "прове'рила"), ("Обновление", "Обновле'ние"), ("пойдем", "пойдём"), ("ёлка", "ёлка"), ("замок", "замок"),
            ("дом", "дом"), ("абракадабрище", "абракадабрище"), ("КОРОВА", "КОРО'ВА"),
        })
            check("ударение: " + word, wait, stress.Mark(word).Replace("\u0301", "'"));
    }

    public static async Task Play(string folder)
    {
        foreach (var file in new[] { VoiceEngine.Speaker, VoiceEngine.Codec, "stress.bin" })
            if (!File.Exists(Path.Combine(folder, file)))
                throw new FileNotFoundException(file);
        const string text = "Привет, это первая фраза. Скорость сейчас поменяется, а голос останется. Ну как тебе? Последняя фраза.";
        var speed = 1.0;
        using var reader = new Reader(folder, () => speed, 0);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var (name, fast) in new[] { ("холодный", 1.0), ("тёплый", 1.0), ("вдвое быстрее", 2.0) })
        {
            (speed, var from, var began) = (fast, clock.ElapsedMilliseconds, 0L);
            await reader.ReadAsync(text, Voices.All[0], () => began = clock.ElapsedMilliseconds - from);
            Console.WriteLine($"{name}: звук через {began} мс, весь текст {clock.ElapsedMilliseconds - from} мс, занят {reader.Busy}");
        }
        speed = 1;
        var start = clock.ElapsedMilliseconds;
        var reading = reader.ReadAsync(text, Voices.All[0], () => { });
        await Task.Delay(1500);
        Console.WriteLine($"читает: {reader.Busy}");
        reader.Stop();
        Console.WriteLine($"остановлен: {!reader.Busy}");
        await reader.ReadAsync("Другой голос.", Voices.Find("paladin"), () => Console.WriteLine($"новый текст после остановки зазвучал через {clock.ElapsedMilliseconds - start - 1500} мс"));
        await reading;
        reader.Rest(TimeSpan.Zero);
        Console.WriteLine($"память отдана: {!reader.Warm}");
    }

    public static void Speak(string? text, string voice, string target)
    {
        if (!VoiceStore.Ready(Paths.Voice))
            VoiceStore.Unpack(Paths.Voice);
        var speech = Speakable.Load(Stress.Load(Path.Combine(Paths.Voice, "stress.bin")));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var known in voice == "all" ? Voices.All : [Voices.Find(voice)])
        {
            using var engine = new VoiceEngine(Paths.Voice, known, false);
            var sound = new List<float>();
            foreach (var line in speech.Lines(text is null ? known.Sample : File.ReadAllText(text)))
            {
                var (from, first) = (clock.ElapsedMilliseconds, 0L);
                var before = sound.Count;
                Question.SayAsync(engine, line, part =>
                {
                    first = first == 0 ? clock.ElapsedMilliseconds - from : first;
                    sound.AddRange(part);
                }, () => false).GetAwaiter().GetResult();
                Console.WriteLine($"{known.Id}: звук через {first} мс, всё за {clock.ElapsedMilliseconds - from} мс, {(sound.Count - before) / 24000.0:0.0} с{(Question.Rising(line) ? $", подъём {Question.Rise(sound.Skip(before).ToArray(), Question.Tail(line), engine.Usual):+0.0;-0.0}" : "")}: {line}");
                sound.AddRange(new float[4800]);
            }
            using var file = new NAudio.Wave.WaveFileWriter(Path.Combine(target, $"{known.Id}.wav"), new NAudio.Wave.WaveFormat(24000, 16, 1));
            file.WriteSamples(sound.ToArray(), 0, sound.Count);
        }
    }
}
