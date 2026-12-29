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
    string _offered = "";
    DateTime _offeredAt;

    void Look()
    {
        Native.GetCursorPos(out var mouse);
        var selected = _picker.Selected(Native.GetAsyncKeyState(1) < 0, mouse, DateTime.Now);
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
            Run(OfferMarkedAsync);
    }

    static bool Mine()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var process);
        return process == Environment.ProcessId;
    }

    async Task OfferMarkedAsync()
    {
        var mine = ++_offer;
        await Task.Delay(120);
        var text = await Selection.MarkedAsync();
        if (mine != _offer || _state != State.Idle || text == _offered && DateTime.Now - _offeredAt < TimeSpan.FromSeconds(10))
            return;
        (_offered, _offeredAt) = (text, DateTime.Now);
        Offer(text);
    }

    void Offer(string text)
    {
        if (text.Count(char.IsLetter) > 2)
            _read.Offer(text);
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
        if (_state != State.Idle || !VoiceStore.Ready(Paths.Voice))
            return;
        var man = Voices.Find(_settings.Voice).Man;
        await ReadAsync(man ? "Привет. Теперь вслух читаю я. Нравится?" : "Приветик. Теперь вслух читаю я. Нравится?");
    }

    async Task ReadAsync(string text)
    {
        if (!VoiceStore.Ready(Paths.Voice) && !await LoadVoiceAsync())
            return;
        var mine = ++_reading;
        _read.Begin(_reader.Warm);
        try
        {
            await _reader.ReadAsync(text, Voices.Find(_settings.Voice), () => _pill.Dispatcher.BeginInvoke(() =>
            {
                if (mine == _reading)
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
                _read.End();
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
