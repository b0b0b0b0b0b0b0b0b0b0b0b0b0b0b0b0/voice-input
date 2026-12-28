using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using VoiceInput;
using VoiceInput.Desktop;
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
        Console.OutputEncoding = Encoding.UTF8;
        Words();
        Snapping();
        Editing();
        Carets();
        if (args.Contains("--net"))
            Loading();
        if (Option(args, "--shots") is { } shots)
            Render(shots);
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
        Check("названия", "Скачай этот мод с Modrinth", fixer.Fix("Скачай этот мод с модринт"));
        Check("окончание", "Поставь Fabric, а не NeoForge.", fixer.Fix("Поставь Фабрик, а не неофорджа."));
        Check("слитно", "Поставь Fabric, а не NeoForge, иначе", fixer.Fix("Поставь фабрик, а неупорш, иначе"));
        Check("OBS", "Включи OBS заранее. Абсолютно.", fixer.Fix("Включи АБС заранее. Абсолютно."));
        Check("пак", "Ресурспак готов", fixer.Fix("Ресурс Пак готов"));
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
        Check("посреди экрана", (700, 500, false), FloatingButton.Snap(700, 500, 44, 44, info));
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

    static void Loading()
    {
        var folder = Directory.CreateTempSubdirectory("voice-input").FullName;
        try
        {
            var small = ModelStore.Files.Where(file => file.Size < 1_000_000).ToArray();
            var part = Path.Combine(folder, small[0].Path) + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(part)!);
            File.WriteAllBytes(part, File.ReadAllBytes(Path.Combine(Paths.Models, small[0].Path))[..3000]);
            Task.Run(() => ModelStore.DownloadAsync(folder, small, new Progress<double>())).GetAwaiter().GetResult();
            foreach (var file in small)
                Check("скачался " + Path.GetFileName(file.Path), file.Size, new FileInfo(Path.Combine(folder, file.Path)).Length);
            Check("неполная модель", false, ModelStore.Ready(folder));
            Check("модель на месте", true, ModelStore.Ready(Paths.Models));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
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

    static void Render(string folder)
    {
        Directory.CreateDirectory(folder);
        var pill = new Pill();
        pill.Apply(new Update(0, "Скачай этот мод с Modrinth, на CurseForge старая версия.", "и поставь fabric иначе датапак не"));
        pill.SetMode(PillMode.Listening, "Слушаю");
        pill.SetLevel(0.08f);
        Shoot(pill, 640, Path.Combine(folder, "listening.png"));
        pill.Apply(new Update(0, "И поставь Fabric, иначе датапак не заработает.", ""));
        pill.SetMode(PillMode.Holding, "Окно сменилось, вслепую не вставляю. Щёлкни в поле и нажми «Вставить»");
        Shoot(pill, 640, Path.Combine(folder, "holding.png"));
        pill.SetMode(PillMode.Notice, "Это поле с паролем, здесь не слушаю и не печатаю");
        Shoot(pill, 640, Path.Combine(folder, "notice.png"));
        var button = new FloatingButton();
        Shoot(button, 44, Path.Combine(folder, "button.png"));
        button.SetListening(true);
        button.SetLevel(0.08f);
        Shoot(button, 44, Path.Combine(folder, "button-on.png"));
    }

    static void Shoot(Window window, double width, string path)
    {
        var content = (FrameworkElement)window.Content;
        content.UpdateLayout();
        content.Measure(new Size(width, 600));
        var size = new Size(width, Math.Max(content.DesiredSize.Height, window is FloatingButton ? 44 : 0));
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        var image = new RenderTargetBitmap((int)width * 2, (int)Math.Ceiling(size.Height) * 2, 192, 192, PixelFormats.Pbgra32);
        image.Render(content);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    static void Speech(string folder)
    {
        var fixer = new WordFixer(WordFixer.Starter);
        var watch = Stopwatch.StartNew();
        using var model = new SpeechModel(Paths.Models);
        Console.WriteLine($"загрузка {watch.Elapsed.TotalSeconds:F1} с");
        foreach (var file in Directory.GetFiles(folder, "*.wav").Order())
        {
            var bytes = File.ReadAllBytes(file);
            var data = bytes.AsSpan(bytes.AsSpan().IndexOf("data"u8) + 8);
            var samples = new float[data.Length / 2];
            for (var i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(data[(i * 2)..]) / 32768f;
            var text = "";
            var dictation = new Dictation(() => model, fixer, update => text = update.Ready.Length > 0 ? text + "|" + update.Ready : text, true, false);
            foreach (var part in samples.Chunk(960))
                dictation.Push(part);
            watch.Restart();
            dictation.FinishAsync().GetAwaiter().GetResult();
            Check($"{Path.GetFileNameWithoutExtension(file)} без сбоя", null, dictation.Error);
            Console.WriteLine($"   {samples.Length / 16000.0:F0} с речи за {watch.ElapsedMilliseconds} мс: {text}");
        }
        Console.WriteLine($"память {Process.GetCurrentProcess().WorkingSet64 / 1048576} МБ");
    }
}
