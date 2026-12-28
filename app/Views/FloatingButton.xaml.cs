using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

public partial class FloatingButton : Window
{
    const int Reach = 32;

    static readonly Brush Idle = new SolidColorBrush(Color.FromArgb(0xF5, 0x1A, 0x1A, 0x1A));
    static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xD6, 0x3A, 0x2C));

    nint _handle;

    public event Action? Pressed;
    public event Action<int, int>? Dropped;

    public FloatingButton()
    {
        InitializeComponent();
        var drag = new Drag(Area, () => _handle);
        drag.Clicked += () => Pressed?.Invoke();
        drag.Moved += rect =>
        {
            Stick(rect.Left, rect.Top);
            Native.GetWindowRect(_handle, out var now);
            Dropped?.Invoke(now.Left, now.Top);
        };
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
    }

    public void Place(int? x, int? y)
    {
        Native.GetWindowRect(_handle, out var rect);
        if (x is int left && y is int top)
        {
            Stick(left, top);
            return;
        }
        var work = Native.MonitorAt(0, 0).Work;
        Stick(work.Right - rect.Width, work.Bottom - rect.Height * 3);
    }

    void Stick(int left, int top)
    {
        Native.GetWindowRect(_handle, out var rect);
        var info = Native.MonitorAt(left + rect.Width / 2, top + rect.Height / 2);
        (left, top, _) = Snap(left, top, rect.Width, rect.Height, info);
        Native.Move(_handle, left, top);
    }

    internal static (int Left, int Top, bool OnTaskbar) Snap(
        int left, int top, int width, int height, Native.MonitorInfo info)
    {
        var (screen, work) = (info.Monitor, info.Work);
        var (x, y) = (left + width / 2, top + height / 2);
        if (y >= work.Bottom && work.Bottom < screen.Bottom)
            return (Math.Clamp(left, screen.Left, screen.Right - width), (work.Bottom + screen.Bottom - height) / 2, true);
        if (y < work.Top && work.Top > screen.Top)
            return (Math.Clamp(left, screen.Left, screen.Right - width), (work.Top + screen.Top - height) / 2, true);
        if (left - work.Left < Reach)
            left = work.Left;
        else if (work.Right - left - width < Reach)
            left = work.Right - width;
        if (top - work.Top < Reach)
            top = work.Top;
        else if (work.Bottom - top - height < Reach)
            top = work.Bottom - height;
        return (left, top, false);
    }

    public void KeepAbove()
    {
        if (IsVisible)
            Native.SetWindowPos(_handle, Native.Topmost, 0, 0, 0, 0,
                Native.NoMove | Native.NoSize | Native.NoActivate);
    }

    public void SetListening(bool on)
    {
        Face.Fill = on ? Red : Idle;
        Ring.StrokeThickness = 0;
    }

    public void SetLevel(float level) => Ring.StrokeThickness = Math.Min(6, Math.Sqrt(level) * 14);
}
