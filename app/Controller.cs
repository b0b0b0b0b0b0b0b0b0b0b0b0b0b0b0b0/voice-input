using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using VoiceInput.Desktop;
using VoiceInput.Reading;
using VoiceInput.Speech;
using VoiceInput.Views;

namespace VoiceInput;

sealed partial class Controller : IDisposable
{
    enum State { Loading, Idle, Starting, Listening, Finishing, Waiting, Holding }

    const double IdleMinutes = 10;
    long _lastWords;
    bool _deferred;
    nint _front;

    internal static bool TimedOut(long last, long now) => now - last >= 60_000;

    internal static bool HasWords(Update update) =>
        update.Ready.Any(char.IsLetterOrDigit) || update.Draft.Any(char.IsLetterOrDigit);

    internal static bool HideButton(bool quiet, nint frontMonitor, nint buttonMonitor) =>
        quiet && frontMonitor != 0 && frontMonitor == buttonMonitor;

    internal static bool WaitForTarget(bool deferred, bool sameWindow, bool blocked) =>
        !sameWindow && (deferred || blocked);

    readonly Settings _settings = Settings.Load();
    readonly Pill _pill = new();
    readonly FloatingButton _button = new();
    readonly Pulse _pulse = new();
    readonly Tray _tray;
    readonly Hotkey _hotkey;
    readonly Hotkey _readKey;
    readonly Reader _reader;
    bool _readTold, _fullScreen;
    readonly ReadButton _read;
    readonly Picker _picker = new();
    readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromMilliseconds(40) };
    int _offer;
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
    bool _deaf;
    Task _flush = Task.CompletedTask;
    Click? _click;
    bool _switching;
    DateTime _nextFlush;
    string _said = "";
    bool _fresh = true, _torn;
    string _last = "";

    public Controller()
    {
        _tray = new Tray(_settings, Toggle, Restore, Reveal, SettingsChanged, () => Run(UpdateAsync), () => Application.Current.Shutdown(),
            () => Run(ReadCopiedAsync), () => Run(TryVoiceAsync), () => _reader?.Stop());
        _read = new ReadButton { Home = () => _button.Bounds };
        _button.LocationChanged += (_, _) => _read.Follow();
        _reader = new Reader(Paths.Voice, () => _settings.ReadSpeed);
        _readKey = new Hotkey(_settings.ReadHotkey, () => Run(ReadSelectedAsync));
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
        _read.Asked += text => Run(() => ReadOfferedAsync(text));
        _read.Stopped += () => _reader.Stop();
        _look.Tick += (_, _) =>
        {
            if (_front != Native.GetForegroundWindow())
                Watch();
            Look();
        };
        _look.Start();
        _watch.Tick += (_, _) => Watch();
        _meter.Tick += (_, _) => Meter();
        new System.Windows.Interop.WindowInteropHelper(_button).EnsureHandle();
        _button.Dress(_settings.ButtonLook, _settings.ButtonSize);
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
        _button.Dress(_settings.ButtonLook, _settings.ButtonSize);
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
        {
            if (key.GetValue("VoiceInput") is string known && known.Contains(path, StringComparison.OrdinalIgnoreCase))
                key.DeleteValue("VoiceInput", false);
        }
    }

    void Watch()
    {
        _front = Native.GetForegroundWindow();
        if (_state == State.Waiting)
        {
            _target.Watch();
            if (!_target.Exists)
                Hold("Прежнее окно закрыто. Выбери поле и нажми «Вставить»");
            else if (_front == _target.Window && _target.Calm)
                Run(ResumeAsync);
        }
        var quiet = (_state is State.Idle or State.Waiting) && Target.FullScreen(_front);
        if (!_hotkey.Enable(!quiet) && !_hotkeyTold)
        {
            _hotkeyTold = true;
            _tray.Tell($"Клавиши {_settings.Hotkey} заняты другой программой. Пользуйся кнопкой на экране.");
        }
        if (!_readKey.Enable(!quiet) && !_readTold)
        {
            _readTold = true;
            _tray.Tell($"Клавиши {_settings.ReadHotkey} для чтения вслух заняты другой программой. Другие можно вписать в settings.json, строка ReadHotkey.");
        }
        _reader.Rest(TimeSpan.FromMinutes(5));
        _fullScreen = quiet;
        if (_mouse is not null)
            _mouse.Paused = quiet;
        var visible = _settings.ShowButton && !HideButton(quiet,
            Native.MonitorFromWindow(_front, 2), _button.MonitorHandle);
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
        var front = Native.GetForegroundWindow();
        if (!_deferred && _obstacle == Obstacle.None && front != _target.Window && !_target.IsShell && !Target.CanLeave(front))
            _deferred = true;
        if (_deferred && front == _target.Window && _pill.Text.Length == 0 && _flush.IsCompleted)
            _deferred = false;
        if (_target.TakeClickElsewhere() is { } click && !_deferred)
        {
            _click = click;
            if (!_switching)
                Run(SwitchAsync);
        }
        var level = _dictation.TakeLevel();
        if (level >= 0)
        {
            _pill.SetLevel(level);
            _button.SetLevel(level);
        }
        if (_dictation.Deaf != _deaf && _obstacle == Obstacle.None)
        {
            _deaf = !_deaf;
            _pill.SetMode(PillMode.Listening, _deaf ? $"Пока ничего не слышу. Микрофон: {_dictation.Source}" : "");
        }
        if (_dictation.Error is not null)
            Run(() => FinishAsync("Распознавание сломалось, подробности в файле errors.log"));
        else if (_dictation.Broken)
            Run(() => FinishAsync("Микрофон отключился"));
        else if (TimedOut(_lastWords, Environment.TickCount64))
            Run(() => FinishAsync(null));
        else if (_atOnce && _flush.IsCompleted && !_pill.IsActive && _pill.HasReady && DateTime.Now >= _nextFlush)
        {
            if (_deferred && front != _target.Window)
                return;
            if (_target.IsShell)
                _pill.SetMode(PillMode.Listening, "Щёлкни в поле, куда писать");
            else if (front == _target.Window)
                Run(() => _flush = FlushAsync());
            else if (_switching || !_target.Calm || Target.Popup(front))
                return;
            else if (_target.Open && Target.CanLeave(front))
                Run(() => _flush = FlushAsync());
            else
                _pill.SetMode(PillMode.Listening, Explain(InsertResult.WindowChanged));
        }
    }

    void Toggle()
    {
        if (_state == State.Waiting)
            Hold("Остался текст. Выбери поле и нажми «Вставить»");
        else if (_state is State.Idle or State.Holding)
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
            $"Для распознавания речи нужна модель GigaAM. Скачать?\n\n{size} МБ, ляжет в папку {Paths.Models}",
            "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            _state = State.Idle;
            return;
        }
        _notice++;
        _pill.SetMode(PillMode.Loading, "Скачиваю модель");
        _pill.ShowNear(Native.GetForegroundWindow(), _button.Bounds);
        try
        {
            await ModelStore.DownloadAsync(Paths.Models, ModelStore.Files, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    _pill.SetMode(PillMode.Loading, $"Скачиваю модель, {share:P0}");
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

    async Task UpdateAsync()
    {
        if (_state != State.Idle)
        {
            _tray.Tell("Сначала закончи диктовку, потом проверю обновления");
            return;
        }
        _state = State.Loading;
        _notice++;
        _pill.SetMode(PillMode.Loading, "Проверяю обновления");
        _pill.ShowNear(Native.GetForegroundWindow(), _button.Bounds);
        try
        {
            var release = await Updates.LatestAsync("VoiceInput.exe");
            if (release.Version <= Updates.Current)
            {
                Notice($"У тебя последняя версия, {Updates.Current}");
                return;
            }
            var answer = MessageBox.Show(
                $"Вышла версия {release.Version}, у тебя {Updates.Current}. Скачать и поставить?\n\n"
                + $"{release.Size / 1_000_000} МБ. Настройки, словарь и модель останутся, программа перезапустится сама.",
                "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
            {
                Close();
                return;
            }
            var file = Setup.Download;
            await Updates.DownloadAsync(release, file, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    _pill.SetMode(PillMode.Loading, $"Скачиваю версию {release.Version}, {share:P0}");
            }));
            _pill.SetMode(PillMode.Loading, "Ставлю и перезапускаюсь");
            Setup.Update(file);
            if (Paths.Portable)
                Application.Current.Shutdown();
        }
        catch (Exception error) when (Updates.Broken(error) || error is System.ComponentModel.Win32Exception)
        {
            Log.Write(error);
            Notice("Обновление не скачалось или не поставилось. Проверь интернет и попробуй ещё раз");
        }
    }

    async Task StartAsync()
    {
        if (!ModelStore.Ready(Paths.Models))
        {
            await LoadAsync();
            return;
        }
        _reader.Stop();
        var keep = _state == State.Holding;
        _deferred = false;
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
            (_fresh, _torn) = (true, false);
            _atOnce = _settings.WriteAtOnce && _obstacle == Obstacle.None;
            Dictation? mine = null;
            mine = new Dictation(Model, WordFixer.Load(_settings.CleanRepeats), update => _pill.Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(_dictation, mine))
                {
                    if (HasWords(update))
                        _lastWords = Environment.TickCount64;
                    _pill.Apply(update);
                }
            }), _atOnce, true, _settings.Microphone, _settings.AskByVoice);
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
        _lastWords = Environment.TickCount64;
        _state = State.Listening;
        _pill.SetMode(PillMode.Listening, _obstacle switch
        {
            Obstacle.Elevated => "Слушаю. Это окно запущено от администратора, вставить туда не смогу, текст останется здесь",
            Obstacle.Game => "Слушаю. В игру не печатаю, текст останется здесь",
            _ when _dictation.Missing => $"Выбранный микрофон не подключён, слушаю {_dictation.Source}",
            _ => "",
        });
        _deaf = false;
        _pill.ShowNear(_target.Window, _button.Bounds);
        _button.SetListening(true);
        _tray.SetListening(true);
        _meter.Start();
    }

    async Task FlushAsync()
    {
        var text = _pill.TakeReady();
        var enter = false;
        if (_settings.SendCommand)
            (text, enter) = TakeSend(text);
        var full = await LeadAsync(text);
        if (full.Length == 0 && !enter)
            return;
        var report = new InsertReport(InsertResult.Failed, 0);
        var away = Native.GetForegroundWindow() != _target.Window;
        var deferred = _deferred;
        try
        {
            report = await DeliverAsync(full, enter);
            if (report.Result == InsertResult.Emptied)
            {
                full = await LeadAsync(text);
                report = await DeliverAsync(full, enter);
            }
        }
        finally
        {
            Wrote(full, report.Sent, enter);
            if (report.Result != InsertResult.Done)
                _pill.PutBack(full[Math.Min(report.Sent, full.Length)..].Trim());
        }
        if (deferred && _state == State.Listening && report.Result is InsertResult.ChatChanged or InsertResult.FieldLost or InsertResult.Password)
        {
            Run(() => FinishAsync(Explain(report.Result)));
            return;
        }
        if (deferred && report.Result == InsertResult.Done)
            _deferred = false;
        if (_deferred && report.Result == InsertResult.WindowChanged)
            return;
        _nextFlush = DateTime.Now.AddSeconds(away ? 2 : report.Result == InsertResult.Done ? 0 : 1);
        if (_state == State.Listening)
            _pill.SetMode(PillMode.Listening,
                report.Result == InsertResult.Done ? "" : Explain(report.Result));
    }

    async Task<string> LeadAsync(string text)
    {
        await RenewAsync();
        return _torn ? text : Transcriber.Lead(text, _fresh);
    }

    async Task RenewAsync()
    {
        if (_fresh)
            _target.ForgetEntered();
        else if (await _target.EmptiedAsync())
            (_fresh, _torn) = (true, false);
    }

    void Wrote(string full, int sent, bool enter)
    {
        sent = Math.Min(sent, full.Length);
        _said += full[..sent];
        if (sent > 0)
            (_fresh, _torn) = (false, sent < full.Length && !char.IsWhiteSpace(full[sent]));
        if (enter && sent == full.Length)
            _fresh = true;
    }

    static string Explain(InsertResult result) => result switch
    {
        InsertResult.WindowChanged => "Допишу в прежнее поле, когда смогу вернуться в то окно",
        InsertResult.KeysHeld => "Допишу, когда отпустишь Ctrl, Alt, Shift или Win",
        InsertResult.Password => "Это поле с паролем, туда не пишу",
        InsertResult.FieldLost => "Допишу, когда щёлкнешь в поле",
        InsertResult.ChatChanged => "Тут другой чат. Вернись в прежний или щёлкни в поле, куда писать",
        _ => "Windows не дала вставить текст",
    };

    async Task SwitchAsync()
    {
        _switching = true;
        try
        {
            for (var tries = 0; tries < 8 && _state == State.Listening && _click is { } click; tries++)
            {
                await Task.Delay(tries == 0 ? 150 : 350);
                if (_click != click)
                {
                    tries = -1;
                    continue;
                }
                if (Native.GetForegroundWindow() != click.Window)
                    continue;
                var target = new Target(click.Window, _settings.AlwaysToEnd);
                if (await target.CheckAsync() != Obstacle.None || !target.Chosen(click))
                    continue;
                await _flush;
                if (_state != State.Listening || _click != click || _deferred)
                    continue;
                (_target, _obstacle, _click) = (target, Obstacle.None, null);
                (_fresh, _torn) = (true, false);
                _atOnce = _settings.WriteAtOnce;
                _nextFlush = DateTime.MinValue;
                _pill.SetMode(PillMode.Listening, "");
            }
        }
        finally
        {
            _click = null;
            _switching = false;
        }
    }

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
        if (reason is null && _obstacle == Obstacle.None && !_target.IsShell && _target.Exists)
        {
            var front = Native.GetForegroundWindow();
            if (WaitForTarget(_deferred, front == _target.Window, !Target.CanLeave(front)) &&
                text.Length > 0)
            {
                WaitForReturn();
                return;
            }
        }
        if (_deferred && reason is null && text.Length > 0 && _obstacle == Obstacle.None && _target.Exists)
        {
            await ResumeAsync();
            return;
        }
        if (text.All(char.IsPunctuation))
        {
            await RenewAsync();
            var tail = Transcriber.Ending(text, _said);
            if (!_fresh && _obstacle == Obstacle.None && tail.Length > 0 && (text.Length > 0 || Native.GetForegroundWindow() == _target.Window))
                Wrote(tail, (await _target.ReturnAndInsertAsync(tail, false, _pill.Handle)).Sent, false);
            _pill.Clear();
            text = "";
        }
        if (text.Length == 0)
        {
            Close();
            if (reason is not null)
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
        await InsertAsync(text);
    }

    void WaitForReturn()
    {
        _deferred = true;
        _state = State.Waiting;
        _pill.Hide();
    }

    Task<InsertReport> DeliverAsync(string text, bool enter) => _deferred
        ? _target.InsertAsync(text, enter, true)
        : _target.ReturnAndInsertAsync(text, enter, _pill.Handle);

    async Task ResumeAsync()
    {
        _state = State.Finishing;
        var text = _pill.Text;
        if (text.All(char.IsPunctuation))
        {
            await RenewAsync();
            var tail = Transcriber.Ending(text, _said);
            if (_fresh || tail.Length == 0)
            {
                Close();
                return;
            }
            _pill.SetText(tail);
            await InsertAsync(tail, true);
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
        _deferred = false;
        _target = target;
        (_fresh, _torn) = (true, false);
        await InsertAsync(_pill.Text);
    }

    async Task InsertAsync(string text, bool ending = false)
    {
        var enter = false;
        if (_settings.SendCommand)
            (text, enter) = TakeSend(text);
        var full = ending ? text : await LeadAsync(text);
        if (!ending && full.Length > 0 && !enter)
            full += " ";
        var report = await DeliverAsync(full, enter);
        if (report.Result == InsertResult.Emptied)
        {
            full = ending ? text : await LeadAsync(text);
            if (!ending && full.Length > 0 && !enter)
                full += " ";
            report = await DeliverAsync(full, enter);
        }
        Wrote(full, report.Sent, enter);
        if (report.Result == InsertResult.Done)
        {
            _pill.Clear();
            Close();
            return;
        }
        if (report.Sent > 0)
            _pill.SetText(full[Math.Min(report.Sent, full.Length)..].Trim());
        if (_deferred && report.Result == InsertResult.WindowChanged && _target.Exists)
        {
            WaitForReturn();
            return;
        }
        var tail = report.Sent > 0 ? ". Здесь то, что не успело вставиться" : "";
        Hold(report.Result switch
        {
            InsertResult.WindowChanged => "Не смог вернуться в прежнее окно. Щёлкни в поле и нажми «Вставить»",
            InsertResult.KeysHeld => "Зажата клавиша Ctrl, Alt, Shift или Win. Отпусти её и нажми «Вставить»",
            InsertResult.Password => "Это поле с паролем, туда не пишу",
            InsertResult.ChatChanged => "Тут другой чат, туда не пишу. Щёлкни в нужное поле и нажми «Вставить»",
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
        var dropped = _pill.Text.Length > 0;
        Close();
        if (dropped)
            Notice("Убрал. Вернуть текст можно правой кнопкой по розовому дракончику у часов");
    }

    public void Reveal(bool bring)
    {
        if (!_button.IsVisible)
        {
            _tray.Tell("Кнопка на экране сейчас спрятана. Включить её можно здесь же, правой кнопкой мыши");
            return;
        }
        if (bring)
            _button.Bring();
        _pulse.Around(_button.Bounds);
        _button.KeepAbove();
    }

    void Restore()
    {
        if (_state != State.Idle)
            return;
        if (_last.Length == 0)
        {
            _tray.Tell("Возвращать пока нечего");
            return;
        }
        _notice++;
        _target = new Target(Native.GetForegroundWindow());
        _pill.SetText(_last);
        Hold("Последний текст. Щёлкни в поле и нажми «Вставить»");
    }

    void Close()
    {
        _notice++;
        var text = Transcriber.Join(_said.Trim(), _pill.Text);
        if (text.Length > 0)
            _last = text;
        _said = "";
        _pill.Hide();
        _pill.Clear();
        _state = State.Idle;
    }

    void Hold(string reason)
    {
        _state = State.Holding;
        _pill.SetMode(PillMode.Holding, reason);
        _pill.ShowNear(_target.Window, _button.Bounds);
    }

    async void Notice(string text)
    {
        _state = State.Idle;
        _pill.SetMode(PillMode.Notice, text);
        _pill.ShowNear(_target.Window, _button.Bounds);
        var mine = ++_notice;
        await Task.Delay(4000);
        if (mine == _notice)
            _pill.Hide();
    }

    public void Dispose()
    {
        _watch.Stop();
        _look.Stop();
        _meter.Stop();
        _hotkey.Dispose();
        _readKey.Dispose();
        _reader.Dispose();
        _mouse?.Dispose();
        _tray.Dispose();
    }
}
