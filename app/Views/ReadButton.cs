using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

sealed class ReadButton : Window
{
    static readonly Brush Idle = Pill.Solid(Color.FromArgb(0xF5, 0x1A, 0x1A, 0x1A));
    static readonly Brush Over = Pill.Solid(Color.FromRgb(0x33, 0x33, 0x33));
    static readonly Brush Edge = Pill.Solid(Color.FromRgb(0x4A, 0x4A, 0x4A));
    static readonly Brush Ink = Pill.Solid(Color.FromRgb(0xF2, 0xF2, 0xF2));

    readonly TextBlock _icon = new() { FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _label = new() { FontSize = 14, Foreground = Ink, Margin = new(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _voice = new()
    {
        FontSize = 12, Foreground = Pill.Solid(Color.FromRgb(0xA8, 0xA8, 0xA8)), Margin = new(0, 0, 0, 3),
        HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed,
    };
    readonly DispatcherTimer _away = new() { Interval = TimeSpan.FromSeconds(5) };
    nint _handle;
    string _text = "";

    public event Action<string>? Asked;
    public event Action? Stopped;

    public bool Reading { get; private set; }
    internal Func<Native.Rect> Home { get; init; } = () => default;

    public ReadButton()
    {
        (Title, WindowStyle, ResizeMode, AllowsTransparency, Background) = ("Прочитать вслух", WindowStyle.None, ResizeMode.NoResize, true, Brushes.Transparent);
        (Topmost, ShowInTaskbar, ShowActivated, SizeToContent, WindowStartupLocation) = (true, false, false, SizeToContent.WidthAndHeight, WindowStartupLocation.Manual);
        var body = new Border
        {
            Background = Idle, BorderBrush = Edge, BorderThickness = new(1), CornerRadius = new(16), Padding = new(12, 6, 14, 6), Cursor = Cursors.Hand,
            Child = new StackPanel
            {
                Children = { _voice, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _icon, _label } } },
            },
        };
        Content = body;
        body.MouseEnter += (_, _) =>
        {
            body.Background = Over;
            _away.Stop();
        };
        body.MouseLeave += (_, _) =>
        {
            body.Background = Idle;
            if (!Reading)
                _away.Start();
        };
        body.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (Reading)
                Stopped?.Invoke();
            else
            {
                Hide();
                Asked?.Invoke(_text);
            }
        };
        _away.Tick += (_, _) => Leave();
        SizeChanged += (_, _) => Follow();
        SourceInitialized += (_, _) =>
        {
            _handle = new WindowInteropHelper(this).Handle;
            Native.SetNoActivate(_handle, true);
            HwndSource.FromHwnd(_handle).AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
            {
                if (message != Native.WmMouseActivate)
                    return 0;
                handled = true;
                return Native.MaNoActivate;
            });
        };
        new WindowInteropHelper(this).EnsureHandle();
        Look("\uE767", "Прочитать");
    }

    void Look(string icon, string label) => (_icon.Text, _label.Text) = (icon, label);

    public void Offer(string text)
    {
        if (Reading)
            return;
        _text = text;
        _voice.Visibility = Visibility.Collapsed;
        Look("\uE767", "Прочитать");
        ShowAtMouse();
        _away.Stop();
        _away.Start();
    }

    public void Begin(bool warm, string voice)
    {
        Reading = true;
        _away.Stop();
        _voice.Text = voice;
        _voice.Visibility = Visibility.Visible;
        Look("\uE71A", warm ? "Остановить" : "Готовлю голос");
        if (Home().Width == 0)
        {
            if (!IsVisible)
                ShowAtMouse();
            return;
        }
        Show();
        UpdateLayout();
        Follow();
        Native.SetWindowPos(_handle, Native.Topmost, 0, 0, 0, 0, Native.NoMove | Native.NoSize | Native.NoActivate);
    }

    public void Started() => Look("\uE71A", "Остановить");

    public void Follow()
    {
        if (!Reading || !IsVisible || Home() is not { Width: > 0 } home)
            return;
        Native.GetWindowRect(_handle, out var rect);
        var spot = Under(home, rect.Width, rect.Height, Native.MonitorAt((home.Left + home.Right) / 2, (home.Top + home.Bottom) / 2).Work);
        Native.Move(_handle, spot.X, spot.Y);
    }

    internal static Native.Point Under(Native.Rect home, int width, int height, Native.Rect work)
    {
        const int gap = 6;
        var y = home.Bottom + gap;
        if (y + height > work.Bottom)
            y = Math.Min(home.Top - gap, work.Bottom) - height;
        return new()
        {
            X = Math.Max(work.Left, Math.Min((home.Left + home.Right - width) / 2, work.Right - width)),
            Y = Math.Max(work.Top, y),
        };
    }

    public void End()
    {
        Reading = false;
        Leave();
    }

    public void Leave()
    {
        _away.Stop();
        if (Reading)
            return;
        _text = "";
        Hide();
    }

    internal bool Covers(Native.Point point)
    {
        Native.GetWindowRect(_handle, out var rect);
        return IsVisible && point.X >= rect.Left && point.X < rect.Right && point.Y >= rect.Top && point.Y < rect.Bottom;
    }

    void ShowAtMouse()
    {
        Native.GetCursorPos(out var mouse);
        Native.Move(_handle, mouse.X, mouse.Y);
        Show();
        UpdateLayout();
        Native.GetWindowRect(_handle, out var rect);
        var spot = Beside(mouse, rect.Width, rect.Height, Native.MonitorAt(mouse.X, mouse.Y).Work);
        Native.Move(_handle, spot.X, spot.Y);
        Native.SetWindowPos(_handle, Native.Topmost, 0, 0, 0, 0, Native.NoMove | Native.NoSize | Native.NoActivate);
    }

    internal static Native.Point Beside(Native.Point mouse, int width, int height, Native.Rect work)
    {
        const int gap = 18;
        var (x, y) = (mouse.X + gap, mouse.Y + gap);
        if (x + width > work.Right)
            x = mouse.X - gap - width;
        if (y + height > work.Bottom)
            y = mouse.Y - gap - height;
        return new() { X = Math.Max(work.Left, x), Y = Math.Max(work.Top, y) };
    }
}
