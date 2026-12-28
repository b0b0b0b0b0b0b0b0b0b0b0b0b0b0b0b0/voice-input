using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using VoiceInput.Desktop;
using VoiceInput.Speech;
using VoiceInput.Views;

namespace VoiceInput;

sealed partial class Controller : IDisposable
{
    enum State { Loading, Idle, Starting, Listening, Finishing, Holding }

    const double IdleMinutes = 10;
    const double SilenceSeconds = 90;

    readonly Settings _settings = Settings.Load();
    readonly Pill _pill = new();
    readonly FloatingButton _button = new();
    readonly Tray _tray;
    readonly Hotkey _hotkey;
    readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) };
    readonly Lock _modelLock = new();
    MouseTrigger? _mouse;
    SideButton _mouseButton;
    SpeechModel? _model;
    DateTime _used = DateTime.Now;
    State _state = State.Idle;
    Target _target = new(0);
    Obstacle _obstacle;
    Dictation? _dictation;
    bool _hotkeyTold;
    int _notice;
    bool _atOnce;
    Task _flush = Task.CompletedTask;
    DateTime _nextFlush;

    public Controller()
    {
        _tray = new Tray(_settings, Toggle, SettingsChanged, () => Application.Current.Shutdown());
        _hotkey = new Hotkey(_settings.Hotkey, Toggle);
        _button.Pressed += Toggle;
        _button.Dropped += (x, y) =>
        {
            (_settings.ButtonX, _settings.ButtonY) = (x, y);
            _settings.Save();
        };
        _pill.DoneClicked += Toggle;
        _pill.CancelClicked += () => Run(CancelAsync);
        _pill.InsertClicked += () => Run(InsertHeldAsync);
        _pill.Frozen += version => _dictation?.Freeze(version);
        _watch.Tick += (_, _) => Watch();
        _meter.Tick += (_, _) => Meter();
        new System.Windows.Interop.WindowInteropHelper(_button).EnsureHandle();
        _button.Place(_settings.ButtonX, _settings.ButtonY);
        SettingsChanged();
        Watch();
        _watch.Start();
        if (!ModelStore.Ready(Paths.Models))
            Run(LoadAsync);
    }

    void SettingsChanged()
    {
        _settings.Save();
        if (_settings.SideButton != _mouseButton)
        {
            _mouse?.Dispose();
            _mouseButton = _settings.SideButton;
            _mouse = _mouseButton == SideButton.Off
                ? null
                : new MouseTrigger(_mouseButton, () => _pill.Dispatcher.BeginInvoke(Toggle));
        }
        ApplyAutostart();
        Watch();
    }

    void ApplyAutostart()
    {
        var path = Environment.ProcessPath;
        if (path is null || path.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
            return;
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (_settings.Autostart)
            key.SetValue("VoiceInput", $"\"{path}\"");
        else
            key.DeleteValue("VoiceInput", false);
    }

    void Watch()
    {
        var quiet = _state == State.Idle && Target.FullScreen(Native.GetForegroundWindow());
        if (!_hotkey.Enable(!quiet) && !_hotkeyTold)
        {
            _hotkeyTold = true;
            _tray.Tell($"Клавиши {_settings.Hotkey} заняты другой программой. Пользуйся кнопкой на экране.");
        }
        if (_mouse is not null)
            _mouse.Paused = quiet;
        var visible = _settings.ShowButton && !quiet;
        if (visible && !_button.IsVisible)
            _button.Show();
        else if (!visible && _button.IsVisible)
            _button.Hide();
        _button.KeepAbove();
        if (_state == State.Idle && _model is not null && (DateTime.Now - _used).TotalMinutes > IdleMinutes)
            Unload();
    }

    void Unload()
    {
        lock (_modelLock)
        {
            _model?.Dispose();
            _model = null;
        }
        GC.Collect();
    }

    SpeechModel Model()
    {
        lock (_modelLock)
            return _model ??= new SpeechModel(Paths.Models);
    }

    void Meter()
    {
        if (_state != State.Listening || _dictation is null)
            return;
        _target.Watch();
        _pill.SetLevel(_dictation.Level);
        _button.SetLevel(_dictation.Level);
        if (_dictation.Error is not null)
            Run(() => FinishAsync("Распознавание сломалось, подробности в файле errors.log"));
        else if (_dictation.Broken)
            Run(() => FinishAsync("Микрофон отключился"));
        else if (_dictation.SilentSeconds > SilenceSeconds)
            Run(() => FinishAsync("Долго было тихо, я выключил микрофон"));
        else if (_atOnce && _flush.IsCompleted && !_pill.IsActive && _pill.HasReady && DateTime.Now >= _nextFlush)
        {
            if (Native.GetForegroundWindow() == _target.Window)
                Run(() => _flush = FlushAsync());
            else
                _pill.SetMode(PillMode.Listening, "Слушаю. " + Explain(InsertResult.WindowChanged));
        }
    }

    void Toggle()
    {
        if (_state is State.Idle or State.Holding)
            Run(StartAsync);
        else if (_state == State.Listening)
            Run(() => FinishAsync(null));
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
            var dictation = _dictation;
            _dictation = null;
            Stopped();
            if (dictation is not null)
                await dictation.CancelAsync();
            Hold("Что-то сломалось, подробности в файле errors.log");
        }
    }

    async Task LoadAsync()
    {
        _state = State.Loading;
        var size = ModelStore.Files.Sum(file => file.Size) / 1_000_000;
        var answer = MessageBox.Show(
            $"Для распознавания речи нужна модель GigaAM. Скачать её с Hugging Face?\n\n{size} МБ, ляжет в папку {Paths.Models}",
            "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            _state = State.Idle;
            return;
        }
        _notice++;
        _pill.SetMode(PillMode.Notice, "Скачиваю модель");
        _pill.ShowNear(Native.GetForegroundWindow());
        try
        {
            await ModelStore.DownloadAsync(Paths.Models, ModelStore.Files, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    _pill.SetMode(PillMode.Notice, $"Скачиваю модель, {share:P0}");
            }));
            Notice($"Готово. Щёлкни в поле, нажми {_settings.Hotkey} или кнопку на экране и говори");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            Log.Write(error);
            Notice("Модель не скачалась. Проверь интернет и нажми кнопку ещё раз, продолжу с того же места");
        }
    }

    async Task StartAsync()
    {
        if (!ModelStore.Ready(Paths.Models))
        {
            await LoadAsync();
            return;
        }
        var keep = _state == State.Holding;
        _state = State.Starting;
        _notice++;
        if (!keep)
            _pill.Clear();
        var current = Target.Current(_settings.AlwaysToEnd);
        if (current.Window != _pill.Handle || current.Window == 0)
            _target = current;
        _obstacle = await _target.CheckAsync();
        if (_obstacle == Obstacle.Password)
        {
            if (keep)
                Hold("Это поле с паролем, туда не пишу");
            else
                Notice("Это поле с паролем, здесь не слушаю и не печатаю");
            return;
        }
        try
        {
            _pill.Begin();
            _atOnce = _settings.WriteAtOnce && _obstacle == Obstacle.None;
            Dictation? mine = null;
            mine = new Dictation(Model, WordFixer.Load(), update => _pill.Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_dictation, mine))
                    _pill.Apply(update);
            }), _atOnce);
            _dictation = mine;
        }
        catch (Exception error)
        {
            Log.Write(error);
            _dictation = null;
            if (keep)
                Hold("Микрофон не открылся. Проверь, что он подключён");
            else
                Notice("Микрофон не открылся. Проверь, что он подключён и разрешён в Windows");
            return;
        }
        _state = State.Listening;
        _pill.SetMode(PillMode.Listening, _obstacle switch
        {
            Obstacle.Elevated => "Слушаю. Это окно запущено от администратора, вставить туда не смогу, текст останется здесь",
            Obstacle.Game => "Слушаю. В игру не печатаю, текст останется здесь",
            _ => ListeningText,
        });
        _pill.ShowNear(_target.Window);
        _button.SetListening(true);
        _tray.SetListening(true);
        _meter.Start();
    }

    string ListeningText => _atOnce ? "Слушаю и пишу сразу в поле" : "Слушаю";

    async Task FlushAsync()
    {
        var text = _pill.TakeReady();
        var enter = false;
        if (_settings.SendCommand)
            (text, enter) = TakeSend(text);
        var full = text.Length > 0 && !enter ? text + " " : text;
        var report = new InsertReport(InsertResult.Failed, 0);
        try
        {
            report = await _target.InsertAsync(full, enter);
        }
        finally
        {
            if (report.Result != InsertResult.Done)
                _pill.PutBack(full[Math.Min(report.Sent, full.Length)..].Trim());
        }
        _nextFlush = DateTime.Now.AddSeconds(report.Result == InsertResult.Done ? 0 : 1);
        if (_state == State.Listening)
            _pill.SetMode(PillMode.Listening,
                report.Result == InsertResult.Done ? ListeningText : "Слушаю. " + Explain(report.Result));
    }

    static string Explain(InsertResult result) => result switch
    {
        InsertResult.WindowChanged => "Допишу, когда вернёшься в то окно",
        InsertResult.KeysHeld => "Допишу, когда отпустишь Ctrl, Alt, Shift или Win",
        InsertResult.Password => "Это поле с паролем, туда не пишу",
        InsertResult.FieldLost => "Допишу, когда щёлкнешь в поле",
        _ => "Windows не дала вставить текст",
    };

    void Stopped()
    {
        _meter.Stop();
        _button.SetListening(false);
        _tray.SetListening(false);
        _used = DateTime.Now;
    }

    async Task FinishAsync(string? reason)
    {
        _state = State.Finishing;
        Stopped();
        _pill.SetMode(PillMode.Working, "Дописываю");
        var dictation = _dictation!;
        await dictation.FinishAsync();
        await _flush;
        await _pill.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
        _dictation = null;
        if (dictation.Error is not null)
            reason ??= "Распознавание сломалось, подробности в файле errors.log";
        var text = _pill.Text;
        if (text.Length == 0)
        {
            if (reason is null)
                Close();
            else
                Notice(reason);
            return;
        }
        if (reason is not null)
        {
            Hold(reason);
            return;
        }
        if (_obstacle != Obstacle.None)
        {
            Hold(_obstacle == Obstacle.Elevated
                ? "Окно запущено от администратора, вставить туда не могу. Скопируй и вставь сам"
                : "В игру не печатаю. Скопируй текст или вставь в другое окно");
            return;
        }
        if (_pill.IsActive && !await _target.ActivateAsync())
        {
            Hold("Не получилось вернуться в окно. Щёлкни в поле и нажми «Вставить»");
            return;
        }
        await InsertAsync(text);
    }

    async Task InsertHeldAsync()
    {
        if (_state != State.Holding)
            return;
        var target = Target.Current(_settings.AlwaysToEnd);
        if (target.Window == _pill.Handle || target.Window == 0)
        {
            Hold("Щёлкни в поле, куда вставить, и нажми «Вставить»");
            return;
        }
        _state = State.Finishing;
        var obstacle = await target.CheckAsync();
        if (obstacle != Obstacle.None)
        {
            Hold(obstacle switch
            {
                Obstacle.Password => "Это поле с паролем, туда не пишу",
                Obstacle.Elevated => "Окно запущено от администратора, вставить туда не могу",
                _ => "В игру не печатаю",
            });
            return;
        }
        _target = target;
        await InsertAsync(_pill.Text);
    }

    async Task InsertAsync(string text)
    {
        var enter = false;
        if (_settings.SendCommand)
            (text, enter) = TakeSend(text);
        var full = text.Length > 0 && !enter ? text + " " : text;
        var report = await _target.InsertAsync(full, enter);
        if (report.Result == InsertResult.Done)
        {
            Close();
            return;
        }
        if (report.Sent > 0)
            _pill.SetText(full[Math.Min(report.Sent, full.Length)..].Trim());
        var tail = report.Sent > 0 ? ". Здесь то, что не успело вставиться" : "";
        Hold(report.Result switch
        {
            InsertResult.WindowChanged => "Окно сменилось, вслепую не вставляю. Щёлкни в поле и нажми «Вставить»",
            InsertResult.KeysHeld => "Зажата клавиша Ctrl, Alt, Shift или Win. Отпусти её и нажми «Вставить»",
            InsertResult.Password => "Это поле с паролем, туда не пишу",
            InsertResult.FieldLost => "Курсор ушёл из поля. Щёлкни в него и нажми «Вставить»",
            _ => "Windows не дала вставить текст. Скопируй его и вставь сам",
        } + tail);
    }

    [GeneratedRegex(@"(?:^|(?<=[.!?…\n]))\s*отправить[.!]?$", RegexOptions.IgnoreCase)]
    private static partial Regex SendWord();

    internal static (string Text, bool Enter) TakeSend(string text)
    {
        var match = SendWord().Match(text);
        return match.Success ? (text[..match.Index].Trim(), true) : (text, false);
    }

    async Task CancelAsync()
    {
        if (_state == State.Loading)
            _pill.Hide();
        if (_state is State.Loading or State.Starting or State.Finishing)
            return;
        var dictation = _dictation;
        _dictation = null;
        _state = State.Finishing;
        Stopped();
        _pill.Hide();
        if (dictation is not null)
            await dictation.CancelAsync();
        Close();
    }

    void Close()
    {
        _notice++;
        _pill.Hide();
        _pill.Clear();
        _state = State.Idle;
    }

    void Hold(string reason)
    {
        _state = State.Holding;
        _pill.SetMode(PillMode.Holding, reason);
        _pill.ShowNear(_target.Window);
    }

    async void Notice(string text)
    {
        _state = State.Idle;
        _pill.SetMode(PillMode.Notice, text);
        _pill.ShowNear(_target.Window);
        var mine = ++_notice;
        await Task.Delay(4000);
        if (mine == _notice)
            _pill.Hide();
    }

    public void Dispose()
    {
        _watch.Stop();
        _meter.Stop();
        _hotkey.Dispose();
        _mouse?.Dispose();
        _tray.Dispose();
    }
}
