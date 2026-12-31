using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using VoiceInput;
using VoiceInput.Desktop;
using VoiceInput.Tests;
using VoiceInput.Speech;
using VoiceInput.Views;

static class Program
{
    static int failed;

    static void Check<T>(string name, T expected, T actual)
    {
        var ok = Equals(expected, actual);
        if (!ok)
            failed++;
        Console.WriteLine(ok ? $"верно: {name}" : $"ОШИБКА: {name}\n  ждали: {expected}\n  вышло: {actual}");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--speech", var only, "--only"])
        {
            Console.OutputEncoding = Encoding.UTF8;
            Speech(only);
            return failed;
        }
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--read", var text, var voice, var target])
        {
            Aloud.Speak(text == "-" ? null : text, voice, target);
            return 0;
        }
        if (args is ["--play", var voices])
        {
            Aloud.Play(voices).GetAwaiter().GetResult();
            return 0;
        }
        if (args is ["--menu", var picture])
        {
            using var tray = new Tray(new Settings(), () => { }, () => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, () => { });
            var icon = (System.Windows.Forms.NotifyIcon)typeof(Tray).GetField("_icon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(tray)!;
            var item = icon.ContextMenuStrip!.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().First(entry => entry.Text == "Чтение вслух");
            var women = item.DropDownItems.OfType<System.Windows.Forms.ToolStripMenuItem>().First(entry => entry.Text == "Женские голоса");
            foreach (var (list, name) in new[] { (item.DropDown, "menu"), (women.DropDown, "women") })
            {
                var form = new System.Windows.Forms.Form { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new(-9000, -9000), ShowInTaskbar = false, Opacity = 0 };
                form.CreateControl();
                list.TopLevel = false;
                list.AutoClose = false;
                list.Parent = form;
                list.Visible = true;
                list.PerformLayout();
                using var bitmap = new System.Drawing.Bitmap(list.Width, list.Height);
                list.DrawToBitmap(bitmap, new(0, 0, list.Width, list.Height));
                foreach (var host in list.Items.OfType<System.Windows.Forms.ToolStripControlHost>())
                {
                    Console.WriteLine($"{host.Control.GetType().Name}: виден {host.Control.Visible}, место {host.Control.Bounds}");
                    host.Control.DrawToBitmap(bitmap, host.Control.Bounds);
                }
                bitmap.Save(Path.Combine(picture, name + ".png"));
            }
            return 0;
        }
        Aloud.Run(Check);
        Words();
        Snapping();
        Switching();
        Updating();
        Hearing();
        Covering();
        var link = Path.Combine(Path.GetTempPath(), "Голосовой ввод こんにちは.lnk");
        Shortcut.Create(link, Environment.ProcessPath!, Path.GetTempPath());
        Check("ярлык с любыми буквами", true, File.Exists(link));
        File.Delete(link);
        Check("portable по имени", true, Paths.IsPortable(@"D:\Флешка\VoiceInput-portable (1).exe", false));
        Check("portable по папке рядом", true, Paths.IsPortable(@"D:\VoiceInput.exe", true));
        Check("обычная не portable", false, Paths.IsPortable(@"D:\portable\VoiceInput.exe", false));
        Editing();
        Carets();
        if (args.Contains("--net"))
            Loading();
        if (Option(args, "--clean") is { } file)
            foreach (var line in File.ReadLines(file))
                if (Stammer.Clean(line) is var cleaned && cleaned != line)
                    Console.WriteLine($"- {line}\n+ {cleaned}");
        if (args.Contains("--live"))
            Task.Run(() => Live.Run(Check)).GetAwaiter().GetResult();
        if (Option(args, "--shots") is { } shots)
            Render(shots, Option(args, "--voice"));
        if (Option(args, "--speech") is { } speech)
            Speech(speech);
        Console.WriteLine(failed == 0 ? "всё сошлось" : $"не сошлось: {failed}");
        return failed;
    }

    static string? Option(string[] args, string name) =>
        Array.IndexOf(args, name) is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;

    static void Words()
    {
        var fixer = new WordFixer(WordFixer.Starter);
        foreach (var (said, clean) in new[]
        {
            ("Ну хуй хуя тебе.", "Ну хуя тебе."), ("Именно из-за из-за моей речи", "Именно из-за моей речи"), ("Немецкие-то немецкие, а дрянь", "Немецкие-то немецкие, а дрянь"),
            ("Я я хочу", "Я хочу"), ("Открой программу программы список", "Открой программы список"), ("я хочу я хочу спать", "я хочу спать"),
            ("Да да, очень очень надо", "Да да, очень очень надо"), ("Чуть-чуть, да, да", "Чуть-чуть, да, да"), ("Они любят друг друга", "Они любят друг друга"),
            ("Работа работает", "Работа работает"), ("Набери 100 100 500", "Набери 100 100 500"), ("Никто, никто не знает", "Никто, никто не знает"),
            ("Так там всё все знают", "Так там всё все знают"), ("Скачай скачай. Скачай ещё", "Скачай. Скачай ещё"), ("", ""), (". Да", ". Да"), ("полноценные тренажёрные тренажёрные залы", "полноценные тренажёрные залы"), ("далеко далеко", "далеко далеко"),
        })
            Check($"повтор: {said}", clean, Stammer.Clean(said));
        var mimic = new Mimic();
        Check("дракончик спит с открытым глазом", 8, mimic.Frame);
        mimic.Blink();
        Check("моргнул", 9, mimic.Frame);
        mimic.Blink();
        mimic.Listen(true);
        Check("молчит с закрытым ртом", 0, mimic.Frame);
        for (var i = 0; i < 20; i++)
            mimic.Hear(0.0005f);
        Check("шум рот не открывает", 0, mimic.Frame);
        mimic.Hear(0.05f);
        Check("на голос открыл рот", 3, mimic.Frame);
        for (var i = 0; i < 10; i++)
            mimic.Hear(0.0005f);
        Check("договорил и закрыл", 0, mimic.Frame);
        Check("точка липнет", "привет. Пока", Transcriber.Join("привет", ". Пока"));
        Check("дефис липнет", "чуть-чуть", Transcriber.Join("чуть", "-чуть"));
        Check("начало поля без точки", "Пока", Transcriber.Lead(". Пока", true));
        Check("пробел после диктовки", " ", Transcriber.Ending("", "писать не хочу"));
        Check("точка с пробелом", ". ", Transcriber.Ending(".", "писать не хочу"));
        Check("второй пробел не нужен", "", Transcriber.Ending("", "писать не хочу "));
        Check("ничего не сказано", "", Transcriber.Ending("", ""));
        Check("ровный голос не вопрос", false, Melody.Asks("Черняш обновился", Sing(120, 120)));
        Check("голос подскочил", true, Melody.Asks("Черняш обновился", Sing(100, 200)));
        Check("голос упал", false, Melody.Asks("Черняш обновился", Sing(200, 100)));
        Check("длинная фраза не вопрос", false, Melody.Asks("Раз два три четыре пять шесть семь восемь девять", Sing(100, 200)));
        Check("вопрос по словам", true, Melody.Asks("Понял. А почему он лагает", []));
        Check("почему-то не вопрос", false, Melody.Asks("Почему-то он не работает", []));
        Check("вопрос не потерялся", ("?", "Ну, это надо решать."), Transcriber.Question("не хочешь ставить", "?", ".", "Ну, это надо решать."));
        Check("вопрос из одного слова", ("?", "Это где я играл"), Transcriber.Question("Да. Метро", "?", "", "это где я играл"));
        Check("вопрос продолжился", ("", "у нас?"), Transcriber.Question("не хочешь ставить голос", "?", "", "у нас"));
        Check("вопрос внутри куска", ("", "у нас? Ну ладно."), Transcriber.Question("не хочешь ставить голос", "?", "", "у нас. Ну ладно."));
        Check("не вопрос", (".", "Ладно"), Transcriber.Question("всё есть", ".", ".", "Ладно"));
        Check("две точки в хвосте", ("гит создаст", "."), Transcriber.Split("гит создаст. ."));
        Check("многоточие в хвосте", ("ну", "..."), Transcriber.Split("ну..."));
        Check("повтор на стыке", "включить", Stammer.Follow("всё, можно", "Можно включить"));
        Check("новое предложение не повтор", ". Можно включить", Stammer.Follow("всё, можно", ". Можно включить"));
        Check("да-да на стыке", "да, конечно", Stammer.Follow("ну да", "да, конечно"));
        Check("другое слово на стыке", "можно включить", Stammer.Follow("нужно", "можно включить"));
        Check("продолжение", " и пока", Transcriber.Lead("и пока", false));
        Check("названия", "Скачай этот мод с Modrinth", fixer.Fix("Скачай этот мод с модринт"));
        Check("окончание", "Поставь Fabric, а не NeoForge.", fixer.Fix("Поставь Фабрик, а не неофорджа."));
        Check("слитно", "Поставь Fabric, а не NeoForge, иначе", fixer.Fix("Поставь фабрик, а неупорш, иначе"));
        Check("OBS", "Включи OBS заранее. Абсолютно.", fixer.Fix("Включи АБС заранее. Абсолютно."));
        Check("GPT", "Доступ к GPT-4 и GPT", fixer.Fix("Доступ к ГБТ 4 и ГПТ"));
        Check("YouTube", "Включи YouTube Music на YouTube, скачай с Мака", fixer.Fix("Включи Ютуб Мьюзик на ютуб, скачай с Mac'а"));
        Check("две точки", "не, всё хуйня. Тут лучше", fixer.Fix("не, всё хуйня. . Тут лучше"));
        Check("точка и запятая", "привет, как", fixer.Fix("привет, . как"));
        Check("многоточие цело", "ну... ладно?! Версия 1.9", fixer.Fix("ну... ладно?! Версия 1.9"));
        Check("одинокая точка цела", ". Да", fixer.Fix(". Да"));
        Check("ChatGPT", "Спроси ChatGPT", fixer.Fix("Спроси чат ГПТ"));
        Check("новые слова", "Б = бб, ббб" + Environment.NewLine, WordFixer.Fresh("А = аа, ааа\nБ = бб, ббб", "Своё = аа", "ааа"));
        Check("новое в старую строку", ("# А = x\r\nА = аа, ааа\r\nВ = вв", "Б = бб\r\n"),
            WordFixer.Merge("# А = x\r\nА = аа\r\nВ = вв", "А = ааа\r\nБ = бб\r\n"));
        Check("новое по разделам", "\n# --- Игры ---\nБ = бб\n\n# --- Железо ---\nВ = вв\n",
            WordFixer.Shelve("# --- Игры ---\nА = аа\nБ = бб\n# --- Железо ---\nВ = вв", "Б = бб\r\nВ = вв\r\n").Replace("\r", ""));
        Check("новые названия", "Открой OBS Studio, модпак и VS Code в Steam", fixer.Fix("Открой АП Студия, матпак и ВС Кот в стиме"));
        Check("название вперемешку", "Открой OBS Studio и Claude Code", fixer.Fix("Открой OBS Студио и Claude Кот"));
        Check("обычные слова целы", "Стимул, комитет, радиан и питон", fixer.Fix("Стимул, комитет, радиан и питон"));
        Check("удалённое не вернулось", "", WordFixer.Fresh("А = аа", "", "аа"));
        Check("пак", "Ресурспак готов", fixer.Fix("Ресурс Пак готов"));
        Check("до минуты слушаем", false, Controller.TimedOut(1000, 60999));
        Check("минута без слов", true, Controller.TimedOut(1000, 61000));
        Check("новые слова продлевают диктовку", false, Controller.TimedOut(60000, 61000));
        Check("черновик со словами", true, Controller.HasWords(new Update(1, "", "один")));
        Check("готовая фраза", true, Controller.HasWords(new Update(1, "два", "")));
        Check("пунктуация без слов", false, Controller.HasWords(new Update(1, ".", " ")));
        Check("игра на другом экране", false, Controller.HideButton(true, 1, 2));
        Check("игра на том же экране", true, Controller.HideButton(true, 2, 2));
        Check("обычное окно", false, Controller.HideButton(false, 2, 2));
        Check("уход в игру", true, Controller.WaitForTarget(false, false, true));
        Check("после игры открыто другое окно", true, Controller.WaitForTarget(true, false, false));
        Check("возвращение в исходное окно", false, Controller.WaitForTarget(true, true, false));
        Check("обычная фоновая вставка", false, Controller.WaitForTarget(false, false, false));
        Check("отправить", ("Привет.", true), Controller.TakeSend("Привет. Отправить."));
        Check("не команда", ("Не забудь отправить", false), Controller.TakeSend("Не забудь отправить"));
        Check("перенос строки без Enter", 0x10, (int)Target.Keys("\n")[0].Keyboard.Key);
        Check("буква", 'Ж', (char)Target.Keys("Ж")[0].Keyboard.Scan);
    }

    static void Snapping()
    {
        var info = new Native.MonitorInfo
        {
            Monitor = new() { Right = 1920, Bottom = 1080 },
            Work = new() { Right = 1920, Bottom = 1032 },
        };
        Check("к правому краю", (1876, 500, false), FloatingButton.Snap(1860, 500, 44, 44, info));
        Check("к панели сверху", (700, 988, false), FloatingButton.Snap(700, 975, 44, 44, info));
        Check("на панель", (700, 1034, true), FloatingButton.Snap(700, 1030, 44, 44, info));
        Check("огромная на панели", (700, 984, true), FloatingButton.Snap(700, 1020, 96, 96, info));
        Check("растёт от края", (1824, 474), FloatingButton.Grow(new Native.Rect { Left = 1876, Top = 500, Right = 1920, Bottom = 544 }, 96, 96, info.Work) is var grown ? (grown.X, grown.Y) : default);
        var button = new FloatingButton();
        var handle = new System.Windows.Interop.WindowInteropHelper(button).EnsureHandle();
        Native.GetWindowRect(handle, out var small);
        button.Dress(ButtonLook.Dragon, 88);
        Native.GetWindowRect(handle, out var large);
        Check("окно кнопки выросло вдвое", (small.Width * 2, small.Height * 2), (large.Width, large.Height));
        button.Close();
        Check("посреди экрана", (700, 500, false), FloatingButton.Snap(700, 500, 44, 44, info));
    }

    static void Switching()
    {
        var first = new Native.MonitorInfo
        {
            Monitor = new Native.Rect { Right = 2560, Bottom = 1440 }, Work = new Native.Rect { Right = 2560, Bottom = 1392 },
        };
        var far = new Native.Rect { Left = -1000, Top = 500, Right = -956, Bottom = 544 };
        Check("прилетает на этот монитор", (1258, 1348), FloatingButton.Meet(far, first) is { } spot ? (spot.X, spot.Y) : (0, 0));
        Check("уже здесь, не двигается", true, FloatingButton.Meet(new Native.Rect { Left = 100, Top = 100, Right = 144, Bottom = 144 }, first) is null);
        var window = new Native.Rect { Right = 1000, Bottom = 800 };
        Check("поле подсказано", true, Target.Chosen(true, false, window, 100));
        Check("низ мессенджера", true, Target.Chosen(false, true, window, 770));
        Check("лента мессенджера", false, Target.Chosen(false, true, window, 400));
        Check("низ чужого окна", false, Target.Chosen(false, false, window, 770));
        var discord = new Place("1.2", "Написать #общий", "(3) #общий | Сервер - Discord");
        Check("тот же чат", false, discord.Moved(discord with { Title = "• #общий | Сервер - Discord" }, true, "Discord", true, true, true));
        Check("другой чат по полю", true, discord.Moved(discord with { Name = "Написать @Вася" }, true, "Discord", false, false, true));
        Check("при возврате счётчик изменился", false, discord.Differs(discord with { Title = "(7) #общий | Сервер - Discord" }, true));
        Check("при возврате чат сменился без щелчка", true, discord.Differs(discord with { Title = "#другой | Сервер - Discord" }, true));
        Check("при возврате поле сменилось", true, discord.Differs(discord with { Id = "2.4" }, true));
        var telegram = new Place("", "", "Вася – (12)");
        Check("другой чат по заголовку", true, telegram.Moved(telegram with { Title = "Петя – (12)" }, true, "Telegram", false, true, true));
        Check("пришло сообщение", false, telegram.Moved(telegram with { Title = "Вася – (13)" }, true, "Telegram", false, true, true));
        Check("заголовок сам сменился", false, telegram.Moved(telegram with { Title = "Петя" }, true, "Telegram", false, false, false));
        var silent = new Place("", "", "Telegram (5)");
        Check("заголовок молчит, щёлкнули список", true, silent.Moved(silent, true, "Telegram", false, true, true));
        Check("заголовок молчит, никто не щёлкал", false, silent.Moved(silent, true, "Telegram", false, false, false));
        var web = new Place("7.1", "Message", "Chat");
        Check("сайт сменил поле", true, web.Moved(web with { Id = "7.2" }, false, "chrome", true, false, true));
        Check("правка в поле", false, web.Moved(web, false, "chrome", true, false, true));
        var claude = new Place("4.2", "Промпт", "Голосовой ввод — Claude");
        Check("щёлкнул по окну мимо поля", false, claude.Moved(claude, Place.App(true, "claude"), "claude", true, true, true));
        Check("подпись поля сменилась сама", false, claude.Moved(claude with { Name = "Ответить" }, true, "claude", false, false, false));
        Check("другой разговор", true, claude.Moved(claude with { Title = "Сайт — Claude" }, true, "claude", true, true, true));
        Check("окно без названия чата", true, claude.Moved(claude with { Title = "Claude" }, true, "claude", true, true, true));
        Check("сайту в браузере не верим", false, Place.App(true, "chrome"));
        Check("щелчок на сайте мимо поля", true, web.Moved(web, false, "chrome", true, true, true));
        Check("блокнот сменил заголовок", false, new Place("1", "", "Без имени").Moved(new Place("1", "", "*привет"), false, "notepad", true, false, true));
        var line = new System.Windows.Rect(400, 700, 500, 40);
        Check("щелчок в поле", true, Target.Near(line, true, window, new Click(1, 600, 720)));
        Check("кнопка отправки", true, Target.Near(line, true, window, new Click(1, 950, 720)));
        Check("список чатов", false, Target.Near(line, true, window, new Click(1, 100, 300)));
        var button = new Native.Rect { Left = 1301, Top = 1270, Right = 1345, Bottom = 1314 };
        Check("плашка над кнопкой", 1260, Pill.Above(button, 960, 1600, 1368));
        Check("кнопка сбоку", 1368, Pill.Above(button, 100, 740, 1368));
        Check("кнопка на панели", 1368, Pill.Above(new Native.Rect { Left = 1301, Top = 1394, Right = 1345, Bottom = 1438 }, 960, 1600, 1368));
        Check("кнопка скрыта", 1368, Pill.Above(default, 960, 1600, 1368));
    }

    static void Covering()
    {
        var windows = new[] { true, false, false }.Select(topmost => new Window
        {
            Left = -20000, Top = -20000, Width = 50, Height = 50, WindowStyle = WindowStyle.None,
            ShowActivated = false, ShowInTaskbar = false, Topmost = topmost,
        }).ToArray();
        var handles = windows.Select(window =>
        {
            window.Show();
            return new System.Windows.Interop.WindowInteropHelper(window).Handle;
        }).ToArray();
        var (pill, front, target) = (handles[0], handles[1], handles[2]);
        using (new Cover(front, pill))
        {
            Native.SetWindowPos(target, 0, 0, 0, 0, 0, Native.NoMove | Native.NoSize | Native.NoActivate);
            Check("окно прикрывает", true, Cover.IsTopmost(front) && Above(front, target));
            Check("плашка поверх", true, Above(pill, front));
        }
        Check("окно снова обычное", false, Cover.IsTopmost(front));
        Check("окно осталось сверху", true, Above(front, target));
        foreach (var window in windows)
            window.Close();
    }

    static bool Above(nint upper, nint lower)
    {
        for (var next = Native.GetWindow(upper, 2); next != 0; next = Native.GetWindow(next, 2))
            if (next == lower)
                return true;
        return false;
    }

    static void Editing()
    {
        var pill = new Pill();
        var frozen = 0;
        pill.Frozen += version => frozen = version;
        pill.Begin();
        pill.Apply(new Update(0, "", "привет как"));
        pill.Apply(new Update(0, "Привет, как дела?", "я сейчас"));
        Check("текст", "Привет, как дела? я сейчас", pill.Text);
        Check("сам не правил", 0, frozen);
        var start = pill.Editor.Document.ContentStart;
        new TextRange(start.GetPositionAtOffset(2), start.GetPositionAtOffset(10)).Text = "";
        Check("стёр в готовом, черновик жив", 0, frozen);
        Check("стёрлось", "как дела? я сейчас", pill.Text);
        pill.Apply(new Update(0, "Я сейчас занят.", ""));
        Check("дописал после правки", "как дела? Я сейчас занят.", pill.Text);
        pill.Apply(new Update(0, "", "лишнее"));
        pill.Editor.SelectAll();
        pill.Editor.Selection.Text = "";
        Check("стёр всё", 1, frozen);
        pill.Apply(new Update(0, "Лишнее.", "и ещё"));
        Check("старое не вернулось", "", pill.Text);
        pill.Apply(new Update(1, "Новое.", ""));
        Check("пишет дальше", "Новое.", pill.Text);
        pill.Apply(new Update(1, "", "хвост"));
        Check("отдал готовое", "Новое.", pill.TakeReady());
        Check("черновик остался", "хвост", pill.Text);
        pill.Apply(new Update(1, "Хвост.", "ещё"));
        pill.PutBack("Новое.");
        Check("вернул по порядку", "Новое. Хвост. ещё", pill.Text);
        Check("черновик не застыл", 1, frozen);
        Check("отдал всё", "Новое. Хвост.", pill.TakeReady());
        Check("готового нет", false, pill.HasReady);
        pill.Clear();
        Check("очистка", "", pill.Text);
    }

    static void Hearing()
    {
        Check("тишина замечена", true, Deaf(0, 7));
        Check("рано судить", false, Deaf(0, 5));
        Check("тихий голос слышно", false, Deaf(0.003f, 7));
        foreach (var (id, name) in Microphone.List())
            Check("микрофон с именем", true, id.Length > 0 && name.Length > 0);

        static bool Deaf(float loud, int seconds)
        {
            var ear = new Ear();
            for (var i = 0; i < seconds * 10; i++)
                ear.Hear(loud, 1600);
            return ear.Deaf;
        }
    }

    static void Updating()
    {
        const string start = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/download/";
        string Answer(string address, string label, string digest) => $$"""
            {"tag_name":"v1.10.0","assets":[{"name":"a.exe","label":"{{label}}","browser_download_url":"{{address}}","digest":"{{digest}}","size":4}]}
            """;
        var release = Updates.Read(Answer(start + "v1.10.0/a.exe", "", "sha256:ab"), "a.exe");
        Check("новая версия больше старой", true, release.Version > new Version(1, 9, 9));
        Check("сумма файла", "ab", release.Hash);
        Check("файл от прошлой версии", new Version(1, 6, 1), Updates.Read(Answer(start + "v1.10.0/a.exe", "a.exe (1.6.1)", "sha256:ab"), "a.exe").Version);
        Check("чужой адрес не берёт", true, Refuses(() => Updates.Read(Answer("https://example.com/a.exe", "", "sha256:ab"), "a.exe")));
        Check("без суммы не берёт", true, Refuses(() => Updates.Read(Answer(start + "a.exe", "", ""), "a.exe")));
        Check("нет файла", true, Refuses(() => Updates.Read(Answer(start + "a.exe", "", "sha256:ab"), "b.exe")));
        Check("версия программы", 3, Updates.Current.ToString().Split('.').Length);
        var folder = Directory.CreateTempSubdirectory("voice-input").FullName;
        try
        {
            var (program, fresh) = (Path.Combine(folder, "a.exe"), Path.Combine(folder, "a.exe.new"));
            File.WriteAllText(program, "старая");
            Check("нет нового файла, старый цел", true, Refuses(() => Setup.Replace(program, fresh)) && File.ReadAllText(program) == "старая");
            File.WriteAllText(fresh, "новая");
            Setup.Replace(program, fresh);
            Check("portable заменился", "новая", File.ReadAllText(program));
            var small = ModelStore.Files.First(file => file.Size < 10_000);
            var address = "https://github.com/b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0/voice-input/releases/download/model-gigaam-v4/" + Path.GetFileName(small.Path);
            var good = new Release(new Version(1, 0, 0), address, small.Hash, small.Size);
            Check("скачалось и сошлось", false, Refuses(() => Fetch(good)));
            Check("подменённый файл не берёт", true, Refuses(() => Fetch(good with { Hash = new string('0', 64) })) && !File.Exists(fresh));
        }
        finally
        {
            Directory.Delete(folder, true);
        }

        void Fetch(Release from) => Task.Run(() => Updates.DownloadAsync(from, Path.Combine(folder, "a.exe.new"), new Progress<double>())).GetAwaiter().GetResult();

        bool Refuses(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (Exception error) when (error is InvalidDataException or IOException)
            {
                return true;
            }
        }
    }

    static void Loading()
    {
        var folder = Directory.CreateTempSubdirectory("voice-input").FullName;
        try
        {
            var small = ModelStore.Files.Where(file => file.Size < 1_000_000).ToArray();
            var part = Path.Combine(folder, small[0].Path) + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(part)!);
            File.WriteAllText(part, "старый обрывок");
            Task.Run(() => ModelStore.DownloadAsync(folder, small, new Progress<double>())).GetAwaiter().GetResult();
            foreach (var file in small)
                Check("скачался " + Path.GetFileName(file.Path), file.Size, new FileInfo(Path.Combine(folder, file.Path)).Length);
            var big = ModelStore.Files.Where(file => file.Size is > 1_000_000 and < 5_000_000).ToArray();
            var peak = 0.0;
            Task.Run(() => ModelStore.DownloadAsync(folder, big, new Progress<double>(share => peak = Math.Max(peak, share)))).GetAwaiter().GetResult();
            Check("файлы побольше", big.Length, big.Count(file => new FileInfo(Path.Combine(folder, file.Path)).Length == file.Size));
            Check("обрывков не осталось", 0, Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories).Count(file => file.EndsWith(".part") || file.EndsWith(".map")));
            Check("неполная модель", false, ModelStore.Ready(folder));
            Check("модель на месте", true, ModelStore.Ready(Paths.Models));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    static float[] Sing(double from, double to)
    {
        var (sound, phase) = (new float[16000], 0.0);
        for (var i = 0; i < sound.Length; i++)
        {
            phase += 2 * Math.PI * (i < 8000 ? from : i < 11000 ? from + (to - from) * (i - 8000) / 3000 : to) / 16000;
            sound[i] = (float)(0.1 * Math.Sin(phase) + 0.05 * Math.Sin(2 * phase));
        }
        return sound;
    }

    static void Carets()
    {
        using var form = new System.Windows.Forms.Form
        {
            ShowInTaskbar = false,
            StartPosition = System.Windows.Forms.FormStartPosition.Manual,
            Location = new(-32000, -32000),
        };
        var box = new System.Windows.Forms.TextBox { Text = "раз два три" };
        form.Controls.Add(box);
        var handle = box.Handle;
        Check("курсор в конце", (true, false), At(11, 0));
        Check("курсор в середине", (false, false), At(4, 0));
        Check("слово выделено", (false, true), At(4, 3));

        (bool, bool) At(int start, int length)
        {
            box.Select(start, length);
            var question = Task.Run(() => Target.Caret(System.Windows.Automation.AutomationElement.FromHandle(handle)));
            var watch = Stopwatch.StartNew();
            while (!question.IsCompleted && watch.ElapsedMilliseconds < 5000)
                System.Windows.Forms.Application.DoEvents();
            return question.IsCompleted ? question.Result : throw new TimeoutException();
        }
    }

    static void Render(string folder, string? voice)
    {
        Directory.CreateDirectory(folder);
        var pill = new Pill();
        pill.Apply(new Update(0, "Скачай этот мод с Modrinth, на CurseForge старая версия.", "и поставь fabric иначе датапак не"));
        pill.SetMode(PillMode.Listening, "");
        if (voice is not null)
            foreach (var part in Read(voice).Skip(16000 * 2).Take(16000 * 4).Chunk(800))
                pill.SetLevel(MathF.Sqrt(part.Sum(sample => sample * sample) / part.Length));
        Shoot(pill, 640, Path.Combine(folder, "listening.png"));
        pill.Apply(new Update(0, "И поставь Fabric, иначе датапак не заработает.", ""));
        pill.SetMode(PillMode.Holding, "Окно сменилось, вслепую не вставляю. Щёлкни в поле и нажми «Вставить»");
        Shoot(pill, 640, Path.Combine(folder, "holding.png"));
        pill.SetMode(PillMode.Notice, "Это поле с паролем, здесь не слушаю и не печатаю");
        Shoot(pill, 640, Path.Combine(folder, "notice.png"));
        var button = new FloatingButton();
        Shoot(button, 44, Path.Combine(folder, "button.png"));
        button.Dress(ButtonLook.Microphone, 44);
        Shoot(button, 44, Path.Combine(folder, "button-microphone.png"));
        button.Dress(ButtonLook.Dragon, 44);
        button.SetListening(true);
        button.SetLevel(0.08f);
        Shoot(button, 44, Path.Combine(folder, "button-on.png"));
        button.SetListening(true);
        Shoot(button, 44, Path.Combine(folder, "button-calm.png"));
        var pulse = new Pulse();
        pulse.SetTime(1);
        Shoot(pulse, 420, Path.Combine(folder, "pulse.png"));
        var read = new ReadButton();
        Shoot(read, 124, Path.Combine(folder, "read.png"));
        read.Begin(true, "Эльфийка, загадочная");
        Shoot(read, 200, Path.Combine(folder, "stop.png"));
        read.End();
    }

    static void Shoot(Window window, double width, string path)
    {
        var content = (FrameworkElement)window.Content;
        content.UpdateLayout();
        content.Measure(new Size(width, 600));
        var size = new Size(width, Math.Max(content.DesiredSize.Height, window switch { FloatingButton => 44, Pulse => 420, _ => 0 }));
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        var image = new RenderTargetBitmap((int)width * 2, (int)Math.Ceiling(size.Height) * 2, 192, 192, PixelFormats.Pbgra32);
        image.Render(content);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    static float[] Read(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var data = bytes.AsSpan(bytes.AsSpan().IndexOf("data"u8) + 8);
        var samples = new float[data.Length / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToInt16(data[(i * 2)..]) / 32768f;
        return samples;
    }

    static float[] Hesitate(float[] samples, int pause)
    {
        float Loud(int start) => samples.Skip(start).Take(1600).Sum(sample => sample * sample);
        var quiet = Enumerable.Range(0, (samples.Length - 1600) / 800).Select(i => i * 800).MinBy(Loud);
        var noise = samples.Skip(quiet).Take(1600).ToArray();
        var gap = Enumerable.Range(0, samples.Length / 4 / 160).Select(i => samples.Length * 3 / 8 + i * 160).MinBy(Loud) + 800;
        return [.. samples.Take(gap), .. Enumerable.Range(0, pause).Select(i => noise[i % 3200 < 1600 ? i % 1600 : 1599 - i % 1600]), .. samples.Skip(gap)];
    }

    static void Speech(string folder)
    {
        var fixer = new WordFixer(WordFixer.Starter);
        var watch = Stopwatch.StartNew();
        using var model = new SpeechModel(Paths.Models);
        Console.WriteLine($"загрузка {watch.Elapsed.TotalSeconds:F1} с");
        foreach (var file in Directory.GetFiles(folder, "*.wav").Order())
        {
            var samples = Read(file);
            if (Environment.GetEnvironmentVariable("PAUSES") is { } pause)
                samples = Hesitate(samples, (int)(double.Parse(pause, System.Globalization.CultureInfo.InvariantCulture) * 16000));
            var text = "";
            var dictation = new Dictation(() => model, fixer, update => text = update.Ready.Length > 0 ? text + "|" + update.Ready : text, true, false, "", Environment.GetEnvironmentVariable("ASK") is not null);
            foreach (var part in samples.Chunk(960))
                dictation.Push(part);
            watch.Restart();
            dictation.FinishAsync().GetAwaiter().GetResult();
            if (Environment.GetEnvironmentVariable("ASK") is not null)
                Console.WriteLine($"подъём {Melody.Rise(samples):F1}");
            Check($"{Path.GetFileNameWithoutExtension(file)} без сбоя", null, dictation.Error);
            Console.WriteLine($"   {samples.Length / 16000.0:F0} с речи за {watch.ElapsedMilliseconds} мс: {text}");
        }
        Console.WriteLine($"память {Process.GetCurrentProcess().WorkingSet64 / 1048576} МБ");
    }
}
