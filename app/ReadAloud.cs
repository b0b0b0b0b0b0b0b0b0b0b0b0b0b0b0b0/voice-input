using System.IO;
using System.Windows;
using VoiceInput.Desktop;
using VoiceInput.Reading;
using VoiceInput.Speech;
using VoiceInput.Views;

namespace VoiceInput;

sealed partial class Controller
{
    int _reading;
    nint _marked;
    string _offered = "";
    DateTime _offeredAt;

    void Look()
    {
        Native.GetCursorPos(out var mouse);
        var selected = _picker.Selected(Native.GetAsyncKeyState(1) < 0, mouse, DateTime.Now, Native.OverText());
        var copied = Selection.Watch();
        if (_picker.Pressed && !_read.Covers(mouse))
        {
            _offer++;
            _read.Leave();
        }
        if (!_settings.ReadButton || _fullScreen || _state != State.Idle || _read.Reading || _read.Covers(mouse) || !(copied || selected) || !VoiceStore.Ready(Paths.Voice))
            return;
        if (copied && !Selection.Ours() && Native.GetAsyncKeyState(0x11) >= 0)
        {
            _offer++;
            Offer(Selection.JustCopied());
        }
        else if (selected && !Mine())
        {
            var over = _picker.OverText;
            Run(() => OfferMarkedAsync(over));
        }
    }

    static bool Mine()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var process);
        return process == Environment.ProcessId;
    }

    async Task OfferMarkedAsync(bool over)
    {
        var window = Native.GetForegroundWindow();
        var mine = ++_offer;
        await Task.Delay(120);
        var (secret, text) = await Selection.MarkedAsync();
        if (secret || mine != _offer || _state != State.Idle)
            return;
        if (text.Length == 0)
        {
            if (over && Selection.Copyable(window) && Native.GetForegroundWindow() == window)
            {
                _marked = window;
                _read.Offer("");
            }
            return;
        }
        if (text == _offered && DateTime.Now - _offeredAt < TimeSpan.FromSeconds(10))
            return;
        (_offered, _offeredAt) = (text, DateTime.Now);
        Offer(text);
    }

    void Offer(string text)
    {
        if (text.Count(char.IsLetter) > 2)
            _read.Offer(text);
    }

    async Task ReadOfferedAsync(string text)
    {
        if (text.Length == 0)
            text = await Selection.CopyMarkedAsync(_marked);
        if (text.Length == 0)
        {
            _target = Target.Current(_settings.AlwaysToEnd);
            Notice("Не вижу выделенного. Нажми в программе «Копировать», и кнопка появится снова");
        }
        else
            await ReadAsync(text);
    }

    async Task ReadSelectedAsync()
    {
        if (_reader.Busy)
        {
            _reader.Stop();
            return;
        }
        if (_state != State.Idle)
            return;
        _target = Target.Current(_settings.AlwaysToEnd);
        var text = await Selection.TakeAsync();
        if (text.Length == 0)
            Notice($"Выдели или скопируй текст и нажми {_settings.ReadHotkey}");
        else
            await ReadAsync(text);
    }

    async Task ReadCopiedAsync()
    {
        if (_state != State.Idle)
            return;
        var text = Selection.Copied();
        if (text.Length == 0)
            Notice("Скопируй текст, тогда прочитаю");
        else
            await ReadAsync(text);
    }

    async Task TryVoiceAsync()
    {
        if (_state == State.Idle)
            await ReadAsync(Voices.Find(_settings.Voice).Sample, false);
    }

    async Task ReadAsync(string text, bool button = true)
    {
        if (!VoiceStore.Ready(Paths.Voice) && !await LoadVoiceAsync())
            return;
        var mine = ++_reading;
        var voice = Voices.Find(_settings.Voice);
        button |= _button.IsVisible;
        _tray.SetReading(true);
        if (button)
            _read.Begin(_reader.Warm, voice.Name);
        else
            _read.End();
        try
        {
            await _reader.ReadAsync(text, voice, () => _pill.Dispatcher.BeginInvoke(() =>
            {
                if (button && mine == _reading)
                    _read.Started();
            }));
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception
            or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            Log.Write(error);
            if (_state == State.Idle)
                Notice("Прочитать не вышло, подробности в файле errors.log");
        }
        finally
        {
            if (mine == _reading)
            {
                _read.End();
                _tray.SetReading(false);
            }
        }
    }

    async Task<bool> LoadVoiceAsync()
    {
        var size = VoiceStore.Files.Sum(file => file.Size) / 1_000_000;
        var answer = MessageBox.Show(
            $"Чтобы читать вслух, нужны голоса. Скачать?\n\n{size} МБ, лягут в папку {Paths.Voice}\n"
            + "Быстро читает с видеокартой, у которой свободно 2 ГБ памяти. Без неё возможны паузы.",
            "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes || _state != State.Idle)
            return false;
        _state = State.Loading;
        _notice++;
        _pill.SetMode(PillMode.Loading, "Скачиваю голоса");
        _pill.ShowNear(Native.GetForegroundWindow(), _button.Bounds);
        try
        {
            await VoiceStore.DownloadAsync(Paths.Voice, new Progress<double>(share =>
            {
                if (_state == State.Loading)
                    _pill.SetMode(PillMode.Loading, $"Скачиваю голоса, {share:P0}");
            }));
            Notice($"Голоса готовы. Выдели текст и нажми {_settings.ReadHotkey}");
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or System.Net.Http.HttpRequestException or OperationCanceledException)
        {
            Log.Write(error);
            Notice("Голоса не скачались. Проверь интернет и попробуй ещё раз, продолжу с того же места");
            return false;
        }
    }
}
