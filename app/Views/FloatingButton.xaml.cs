using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

public partial class FloatingButton : Window
{
    const int Reach = 32;

    static readonly Brush Idle = Pill.Solid(Color.FromArgb(0xF5, 0x1A, 0x1A, 0x1A));
    static readonly Brush Red = Pill.Solid(Color.FromRgb(0xD6, 0x3A, 0x2C));

    static readonly ImageSource[] Faces = Cut(Picture("alive.png"));

    readonly Mimic _mimic = new();
    readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromSeconds(3) };

    nint _handle;

    public event Action? Pressed;
    public event Action<int, int>? Dropped;

    public FloatingButton()
    {
        InitializeComponent();
        Look();
        _blink.Tick += (_, _) =>
        {
            _blink.Interval = _mimic.Blink();
            Look();
        };
        IsVisibleChanged += (_, _) => _blink.IsEnabled = IsVisible && Dragon.Visibility == Visibility.Visible;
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

    static ImageSource[] Cut(BitmapSource strip)
    {
        var side = strip.PixelHeight;
        return [.. Enumerable.Range(0, Mimic.Frames).Select(i =>
        {
            var face = new CroppedBitmap(strip, new Int32Rect(i * side, 0, side, side));
            face.Freeze();
            return face;
        })];
    }

    void Look() => Dragon.Source = Faces[_mimic.Frame];

    static BitmapFrame Picture(string name)
    {
        using var stream = typeof(FloatingButton).Assembly.GetManifestResourceStream(name)!;
        return BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    internal void Dress(ButtonLook look, int size)
    {
        Dragon.Visibility = look == ButtonLook.Dragon ? Visibility.Visible : Visibility.Collapsed;
        Microphone.Visibility = look == ButtonLook.Microphone ? Visibility.Visible : Visibility.Collapsed;
        _blink.IsEnabled = IsVisible && look == ButtonLook.Dragon;
        if (Width == size)
            return;
        Native.GetWindowRect(_handle, out var before);
        Width = Height = size;
        if (!IsVisible)
            return;
        Native.GetWindowRect(_handle, out var now);
        var spot = Grow(before, now.Width, now.Height,
            Native.MonitorAt((before.Left + before.Right) / 2, (before.Top + before.Bottom) / 2).Work);
        Stick(spot.X, spot.Y);
        Native.GetWindowRect(_handle, out now);
        Dropped?.Invoke(now.Left, now.Top);
    }

    internal static Native.Point Grow(Native.Rect before, int width, int height, Native.Rect work)
    {
        return new Native.Point
        {
            X = Keep(before.Left, before.Right, width, work.Left, work.Right),
            Y = Keep(before.Top, before.Bottom, height, work.Top, work.Bottom),
        };

        static int Keep(int start, int end, int size, int first, int last) =>
            start == first ? first : end == last ? last - size : (start + end - size) / 2;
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

    public void Bring()
    {
        Native.GetCursorPos(out var mouse);
        Native.GetWindowRect(_handle, out var rect);
        var there = Native.MonitorAt(mouse.X, mouse.Y);
        if (Meet(rect, there) is not { } spot)
            return;
        Stick(spot.X, spot.Y);
        Native.GetWindowRect(_handle, out var now);
        Stick(spot.X, there.Work.Bottom - now.Height);
        Native.GetWindowRect(_handle, out now);
        Dropped?.Invoke(now.Left, now.Top);
    }

    internal static Native.Point? Meet(Native.Rect button, Native.MonitorInfo there)
    {
        var (x, y) = ((button.Left + button.Right) / 2, (button.Top + button.Bottom) / 2);
        var screen = there.Monitor;
        if (x >= screen.Left && x < screen.Right && y >= screen.Top && y < screen.Bottom)
            return null;
        return new Native.Point
        {
            X = (there.Work.Left + there.Work.Right - button.Width) / 2,
            Y = there.Work.Bottom - button.Height,
        };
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
            return (Math.Clamp(left, screen.Left, screen.Right - width), Math.Min((work.Bottom + screen.Bottom - height) / 2, screen.Bottom - height), true);
        if (y < work.Top && work.Top > screen.Top)
            return (Math.Clamp(left, screen.Left, screen.Right - width), Math.Max((work.Top + screen.Top - height) / 2, screen.Top), true);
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

    internal nint MonitorHandle => Native.MonitorFromWindow(_handle, 2);

    internal Native.Rect Bounds
    {
        get
        {
            Native.GetWindowRect(_handle, out var rect);
            return IsVisible ? rect : default;
        }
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
        _mimic.Listen(on);
        Look();
        Ring.StrokeThickness = 0;
    }

    public void SetLevel(float level)
    {
        Ring.StrokeThickness = Math.Min(6, Math.Sqrt(level) * 14);
        _mimic.Hear(level);
        Look();
    }
}
