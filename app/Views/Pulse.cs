using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

public sealed class Pulse : Window
{
    const double Side = 420;
    const double Seconds = 2.4;

    readonly Rings _rings = new();
    readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch _clock = new();
    nint _handle;

    public Pulse()
    {
        Title = "Где кнопка";
        Width = Height = Side;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = ShowActivated = IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _rings;
        SourceInitialized += (_, _) =>
        {
            _handle = new WindowInteropHelper(this).Handle;
            Native.SetNoActivate(_handle, true);
            Native.SetClickThrough(_handle);
        };
        _timer.Tick += (_, _) =>
        {
            SetTime(_clock.Elapsed.TotalSeconds);
            if (_clock.Elapsed.TotalSeconds < Seconds)
                return;
            _timer.Stop();
            Hide();
        };
    }

    public void SetTime(double seconds) => _rings.Time = seconds;

    internal void Around(Native.Rect target)
    {
        SetTime(0);
        Show();
        for (var i = 0; i < 2; i++)
        {
            Native.GetWindowRect(_handle, out var rect);
            Native.Move(_handle, (target.Left + target.Right - rect.Width) / 2, (target.Top + target.Bottom - rect.Height) / 2);
        }
        _clock.Restart();
        _timer.Start();
    }

    sealed class Rings : FrameworkElement
    {
        const double Life = 1.2;
        const double Gap = 0.4;

        double _time;

        public double Time
        {
            set
            {
                _time = value;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext canvas)
        {
            var center = new Point(Side / 2, Side / 2);
            for (var start = 0.0; start + Life <= Seconds + 0.001; start += Gap)
            {
                var age = (_time - start) / Life;
                if (age is <= 0 or >= 1)
                    continue;
                var grown = 1 - Math.Pow(1 - age, 2);
                var radius = 24 + (Side / 2 - 32) * grown;
                var color = Color.FromArgb((byte)(255 * (1 - age)), 0xFF, 0x4F, 0x8B);
                canvas.DrawEllipse(null, new Pen(new SolidColorBrush(color), 10 - 5 * age), center, radius, radius);
            }
        }
    }
}
