using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using VoiceInput.Desktop;
using VoiceInput.Speech;
using VoiceInput.Views;

namespace VoiceInput;

sealed class Controller : IDisposable
{
    enum State { Idle, Loading, Listening, Finishing, Holding }

    const double IdleMinutes = 10, SilenceSeconds = 90;

    readonly Settings _settings = Settings.Load();
    readonly IDesktop _desktop;
    readonly FloatingButton _button;
    readonly Pill _pill;
    readonly Pulse _pulse;
    readonly TrayIcon _tray = new();
    readonly WindowIcon _idle, _busy;
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly DispatcherTimer _sleep = new() { Interval = TimeSpan.FromMinutes(1) };
    readonly Lock _modelLock = new();
    readonly Control _done, _cancel, _again, _close;
    SpeechModel? _model;
    Dictation? _dictation;
    State _state;
    DateTime _used = DateTime.Now, _next;
    Task _flush = Task.CompletedTask;
    string _ready = "", _draft = "", _said = "", _last = "", _trouble = "";
    int _notice;
    bool _deaf;
    readonly NativeMenu _microphones = new();
    (string Id, string Name)[] _known = [];

    public Controller(IDesktop desktop, Action exit)
    {
        _desktop = desktop;
        _button = new FloatingButton(desktop);
        _pill = new Pill(desktop);
        _pulse = new Pulse(desktop);
        _done = Look.Button("Готово", Look.Green, Toggle);
        _cancel = Look.Button("Отмена", Look.Plain, () => Run(CancelAsync));
        _again = Look.Button("Вставить", Look.Green, () => Run(InsertHeldAsync));
        _close = Look.Button("Закрыть", Look.Plain, Close);
        _idle = new WindowIcon(Look.Picture("idle.png"));
        _busy = new WindowIcon(Look.Picture("listening.png"));
        _button.Pressed += Toggle;
        _button.Dropped += at =>
        {
            (_settings.ButtonX, _settings.ButtonY) = (at.X, at.Y);
            _settings.Save();
        };
        _meter.Tick += (_, _) => Meter();
        _sleep.Tick += (_, _) =>
        {
            Unload();
            FillMicrophones();
        };
        _sleep.Start();
        MakeTray(exit);
        _settings.Save();
        _desktop.SetAutostart(_settings.Autostart);
        _desktop.Hotkey += Toggle;
        _desktop.Start();
        _button.Dress(_settings.ButtonLook, _settings.ButtonSize);
        if (_settings.ShowButton)
        {
            _button.Show();
            _button.Place(_settings.ButtonX, _settings.ButtonY);
        }
        if (!ModelStore.Ready(Paths.Models))
            AskModel();
    }

    void MakeTray(Action exit)
    {
        var menu = new NativeMenu();
        Add($"Начать или закончить диктовку ({_desktop.HotkeyName})", Toggle);
        Add("Где кнопка", Reveal);
        Add("Вернуть последний текст", Restore);
        menu.Add(new NativeMenuItemSeparator());
        Switch("Показывать кнопку", () => _settings.ShowButton, on =>
        {
            _settings.ShowButton = on;
            if (on)
            {
                _button.Show();
                _button.Place(_settings.ButtonX, _settings.ButtonY);
            }
            else
                _button.Hide();
        });
        Choice("Размер кнопки", Settings.Sizes, () => _settings.ButtonSize, size => _settings.ButtonSize = size);
        Choice("Вид кнопки", Settings.Looks, () => _settings.ButtonLook, look => _settings.ButtonLook = look);
        if (!OperatingSystem.IsMacOS())
        {
            menu.Add(new NativeMenuItem("Микрофон") { Menu = _microphones });
            FillMicrophones();
        }
        Switch("Запускать вместе с системой", () => _settings.Autostart, on =>
        {
            _settings.Autostart = on;
            _desktop.SetAutostart(on);
        });
        Switch("Убирать слова, сказанные дважды", () => _settings.CleanRepeats, on => _settings.CleanRepeats = on);
        Switch("Узнавать вопрос по голосу", () => _settings.AskByVoice, on => _settings.AskByVoice = on);
        Add("Открыть словарь", () =>
        {
            WordFixer.Load();
            _desktop.Open(Paths.Dictionary);
        });
        menu.Add(new NativeMenuItemSeparator());
        Add($"Проверить обновления (сейчас {Updates.Current})", () => Run(CheckAsync));
        Add("Выход", exit);
        _tray.Icon = _idle;
        _tray.ToolTipText = "Голосовой ввод";
        _tray.Menu = menu;
        _tray.Clicked += (_, _) => Reveal();
        _tray.IsVisible = true;

        void Add(string name, Action action)
        {
            var item = new NativeMenuItem(name);
            item.Click += (_, _) => action();
            menu.Add(item);
        }

        void Choice<T>(string name, (string Name, T Value)[] options, Func<T> get, Action<T> set)
        {
            var group = new NativeMenu();
            foreach (var (title, value) in options)
            {
                var item = new NativeMenuItem(title) { ToggleType = NativeMenuItemToggleType.Radio, IsChecked = Equals(get(), value) };
                item.Click += (_, _) =>
                {
                    set(value);
                    foreach (var other in group.Items.OfType<NativeMenuItem>())
                        other.IsChecked = other == item;
                    _button.Dress(_settings.ButtonLook, _settings.ButtonSize);
                    _settings.Save();
                };
                group.Add(item);
            }
            menu.Add(new NativeMenuItem(name) { Menu = group });
        }

        void Switch(string name, Func<bool> get, Action<bool> set)
        {
            var item = new NativeMenuItem(name) { ToggleType = NativeMenuItemToggleType.CheckBox, IsChecked = get() };
            item.Click += (_, _) =>
            {
                set(!get());
                item.IsChecked = get();
                _settings.Save();
            };
            menu.Add(item);
        }
    }

    public void Toggle()
    {
        if (_state is State.Idle or State.Holding)
            Start();
        else if (_state == State.Listening)
            Run(() => FinishAsync(""));
    }

    public void Reveal()
    {
        if (_button.IsVisible)
            _pulse.Around(_button.Bounds2);
        else
            Notice("Кнопка спрятана. Включить её можно в меню дракончика");
    }

    async void Run(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception error)
        {
            Log.Write(error);
            Stopped();
            Hold("Что-то сломалось, подробности в файле errors.log");
        }
    }

    void Show(string status, bool listening, params Control[] buttons)
    {
        _pill.Set(status, _ready, _draft, listening, buttons);
        _pill.ShowBy(_button.Bounds2);
    }

    void AskModel()
    {
        _state = State.Loading;
        var size = ModelStore.Files.Sum(file => file.Size) / 1_000_000;
        Show($"Для распознавания речи нужна модель GigaAM, {size} МБ. Скачать?", false,
            Look.Button("Скачать", Look.Green, () => Run(LoadAsync)), Look.Button("Не сейчас", Look.Plain, Close));
    }

    async Task LoadAsync()
    {
        Show("Скачиваю модель", false);
        try
        {
            await ModelStore.DownloadAsync(Paths.Models, ModelStore.Files, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    Show($"Скачиваю модель, {share:P0}", false);
            }));
            Notice($"Готово. Щёлкни в поле, нажми {_desktop.HotkeyName} или кнопку на экране и говори", 10);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or HttpRequestException or OperationCanceledException)
        {
            Log.Write(error);
            Notice("Модель не скачалась. Проверь интернет и нажми кнопку ещё раз, продолжу с того же места", 10);
        }
    }

    async void FillMicrophones()
    {
        if (OperatingSystem.IsMacOS())
            return;
        var known = await Task.Run(Microphone.List);
        if (_microphones.Items.Count > 0 && known.SequenceEqual(_known))
            return;
        _known = known;
        _microphones.Items.Clear();
        Add("", "Как в системе");
        foreach (var (id, name) in known)
            Add(id, name);
        if (_settings.Microphone.Length > 0 && known.All(device => device.Id != _settings.Microphone))
            Add(_settings.Microphone, _settings.MicrophoneName + " (не подключён)");

        void Add(string id, string name)
        {
            var item = new NativeMenuItem(name) { ToggleType = NativeMenuItemToggleType.Radio, IsChecked = _settings.Microphone == id };
            item.Click += (_, _) =>
            {
                if (_settings.Microphone != id)
                    (_settings.Microphone, _settings.MicrophoneName) = (id, id.Length > 0 ? name : "");
                foreach (var other in _microphones.Items.OfType<NativeMenuItem>())
                    other.IsChecked = other == item;
                _settings.Save();
            };
            _microphones.Add(item);
        }
    }

    async Task CheckAsync()
    {
        if (_state != State.Idle)
            return;
        _state = State.Loading;
        _notice++;
        Show("Проверяю обновления", false);
        try
        {
            var release = await Updater.LatestAsync();
            if (release.Version <= Updates.Current)
                Notice($"У тебя последняя версия, {Updates.Current}");
            else
                Show($"Вышла версия {release.Version}, у тебя {Updates.Current}, {release.Size / 1_000_000} МБ. Поставить? "
                    + (OperatingSystem.IsMacOS() ? "«Универсальный доступ» потом включи ещё раз" : "Система спросит пароль"), false,
                    Look.Button("Поставить", Look.Green, () => Run(() => UpdateAsync(release))), Look.Button("Не сейчас", Look.Plain, Close));
        }
        catch (Exception error) when (Updates.Broken(error))
        {
            Log.Write(error);
            Notice("Не смог узнать про обновления. Проверь интернет и попробуй ещё раз", 8);
        }
    }

    async Task UpdateAsync(Release release)
    {
        Show($"Скачиваю версию {release.Version}", false);
        var done = false;
        try
        {
            done = await Updater.InstallAsync(release, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    Show(share < 1 ? $"Скачиваю версию {release.Version}, {share:P0}" : "Ставлю и перезапускаюсь", false);
            }));
        }
        catch (Exception error) when (Updates.Broken(error) || error is System.ComponentModel.Win32Exception)
        {
            Log.Write(error);
        }
        if (!done)
            Notice("Обновление не поставилось. Поставь его командой со страницы программы, подробности в файле update.log", 12);
    }

    SpeechModel Model()
    {
        lock (_modelLock)
            return _model ??= new SpeechModel(Paths.Models);
    }

    void Unload()
    {
        if (_state != State.Idle || _model is null || (DateTime.Now - _used).TotalMinutes < IdleMinutes)
            return;
        lock (_modelLock)
        {
            _model.Dispose();
            _model = null;
        }
        GC.Collect();
    }

    void Start()
    {
        if (!ModelStore.Ready(Paths.Models))
        {
            AskModel();
            return;
        }
        if (_desktop.Trouble() is { } trouble)
        {
            Notice(trouble, 12);
            return;
        }
        _notice++;
        _trouble = "";
        _pill.Wave.Reset();
        try
        {
            _desktop.Begin();
            Dictation? mine = null;
            mine = new Dictation(Model, WordFixer.Load(_settings.CleanRepeats), update => Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_dictation, mine))
                    return;
                _ready = Transcriber.Join(_ready, update.Ready);
                _draft = update.Draft;
                if (_state == State.Listening)
                    Show(_trouble, true, _done, _cancel);
            }), true, true, _settings.Microphone, _settings.AskByVoice);
            _dictation = mine;
            _deaf = false;
            if (mine.Missing)
                _trouble = $"Выбранный микрофон не подключён, слушаю {mine.Source}";
        }
        catch (Exception error)
        {
            Log.Write(error);
            Notice("Микрофон не открылся. Проверь, что он подключён и включён");
            return;
        }
        _state = State.Listening;
        _button.SetListening(true);
        _tray.Icon = _busy;
        Show("", true, _done, _cancel);
        _meter.Start();
    }

    void Meter()
    {
        if (_state != State.Listening || _dictation is null)
            return;
        var level = _dictation.TakeLevel();
        if (level >= 0)
        {
            _pill.Wave.Push(level);
            _button.SetLevel(level);
        }
        if (_dictation.Deaf != _deaf)
        {
            _deaf = !_deaf;
            _trouble = !_deaf ? "" : "Пока ничего не слышу" + (_dictation.Source.Length > 0 ? $". Микрофон: {_dictation.Source}" : ", проверь микрофон");
            Show(_trouble, true, _done, _cancel);
        }
        if (_dictation.Error is not null)
            Run(() => FinishAsync("Распознавание сломалось, подробности в файле errors.log"));
        else if (_dictation.Broken)
            Run(() => FinishAsync("Микрофон отключился"));
        else if (_dictation.SilentSeconds > SilenceSeconds)
            Run(() => FinishAsync("Долго было тихо, я выключил микрофон"));
        else if (_ready.Length > 0 && _flush.IsCompleted && DateTime.Now >= _next)
            Run(() => _flush = FlushAsync());
    }

    async Task<bool> FlushAsync()
    {
        var text = _ready;
        _ready = "";
        var lead = Transcriber.Lead(text, _said.Length == 0);
        if (_state == State.Finishing)
            lead += " ";
        var done = lead.Length == 0 || await _desktop.InsertAsync(lead);
        if (done)
            _said = Transcriber.Join(_said, text);
        else
        {
            _ready = Transcriber.Join(text, _ready);
            _next = DateTime.Now.AddSeconds(3);
        }
        _trouble = done ? "" : "Не получается вставить текст, он останется здесь";
        if (_state == State.Listening)
            Show(_trouble, true, _done, _cancel);
        return done;
    }

    void Stopped()
    {
        _meter.Stop();
        _button.SetListening(false);
        _tray.Icon = _idle;
        _used = DateTime.Now;
    }

    async Task FinishAsync(string reason)
    {
        _state = State.Finishing;
        Stopped();
        Show("Дописываю", false);
        var dictation = _dictation!;
        await dictation.FinishAsync();
        await _flush;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        _dictation = null;
        _draft = "";
        if (_ready.Length == 0 && Transcriber.Ending("", _said) is { Length: > 0 } space)
            await _desktop.InsertAsync(space);
        if (_ready.Length > 0 && !await FlushAsync())
        {
            Hold("Не получилось вставить. Щёлкни в поле и нажми «Вставить»");
            return;
        }
        Close();
        if (reason.Length > 0)
            Notice(reason);
    }

    async Task InsertHeldAsync()
    {
        if (_state != State.Holding)
            return;
        _state = State.Finishing;
        _desktop.Begin();
        if (_ready.Length == 0 || await FlushAsync())
            Close();
        else
            Hold("Не получилось вставить, подробности в файле errors.log");
    }

    async Task CancelAsync()
    {
        if (_state != State.Listening)
            return;
        _state = State.Finishing;
        Stopped();
        var dictation = _dictation;
        _dictation = null;
        if (dictation is not null)
            await dictation.CancelAsync();
        await _flush;
        _ready = Transcriber.Join(_ready, _draft);
        Close();
    }

    void Hold(string reason)
    {
        _state = State.Holding;
        Show(reason, false, _again, _close);
    }

    void Restore()
    {
        if (_state != State.Idle)
            return;
        if (_last.Length == 0)
        {
            Notice("Возвращать пока нечего");
            return;
        }
        _notice++;
        _ready = _last;
        Hold("Последний текст. Щёлкни в поле и нажми «Вставить»");
    }

    void Close()
    {
        _notice++;
        var text = Transcriber.Join(_said, _ready);
        if (text.Length > 0)
            _last = text;
        _said = _ready = _draft = "";
        _state = State.Idle;
        _pill.Hide();
        _desktop.End();
    }

    async void Notice(string text, int seconds = 4)
    {
        _state = State.Idle;
        Show(text, false, _close);
        var mine = ++_notice;
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        if (mine == _notice)
            _pill.Hide();
    }

    public void Dispose()
    {
        _meter.Stop();
        _tray.Dispose();
        _desktop.Dispose();
    }
}
