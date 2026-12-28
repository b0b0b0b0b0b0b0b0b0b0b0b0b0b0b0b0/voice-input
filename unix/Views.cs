using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

static class Look
{
    public static readonly IBrush Dark = new SolidColorBrush(Color.FromArgb(0xF5, 0x1A, 0x1A, 0x1A));
    public static readonly IBrush Edge = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A));
    public static readonly IBrush Bright = new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2));
    public static readonly IBrush Gray = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C));
    public static readonly IBrush Red = new SolidColorBrush(Color.FromRgb(0xD6, 0x3A, 0x2C));
    public static readonly IBrush Green = new SolidColorBrush(Color.FromRgb(0x28, 0x80, 0x4A));
    public static readonly IBrush Plain = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x2E));

    public static Bitmap Picture(string name)
    {
        using var stream = typeof(Look).Assembly.GetManifestResourceStream(name)!;
        return new Bitmap(stream);
    }

    public static Border Button(string text, IBrush color, Action pressed)
    {
        var button = new Border
        {
            Background = color, CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 6), Margin = new Thickness(8, 0, 0, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock { Text = text, FontSize = 13, Foreground = Bright },
        };
        button.PointerReleased += (_, _) => pressed();
        return button;
    }
}

abstract class Overlay : Window
{
    protected Overlay(IDesktop desktop, string title, bool clickThrough = false)
    {
        Title = title;
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        desktop.Float(this, clickThrough);
    }

    protected PixelRect Area(PixelPoint point) =>
        (Screens.ScreenFromPoint(point) ?? Screens.Primary ?? Screens.All[0]).WorkingArea;
}

sealed class FloatingButton : Overlay
{
    const int Reach = 32;

    readonly IImage[] _faces = Cut(Look.Picture("alive.png"));
    readonly Mimic _mimic = new();
    readonly DispatcherTimer _blink = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly Image _face = new() { Width = 32, Height = 32 };
    readonly Ellipse _circle = new() { Fill = Look.Dark, Stroke = Look.Edge, StrokeThickness = 1, Margin = new Thickness(2) };
    readonly Avalonia.Controls.Shapes.Path _microphone = new()
    {
        Data = Geometry.Parse("M12,3 A3,3 0 0 1 15,6 L15,11 A3,3 0 0 1 9,11 L9,6 A3,3 0 0 1 12,3 Z M6,11 A6,6 0 0 0 18,11 M12,17 L12,21 M9,21 L15,21"),
        Stroke = Look.Bright, StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, Width = 24, Height = 24,
    };
    int _size = 56;
    PixelPoint? _from;
    PixelPoint _start;
    bool _moving;

    public event Action? Pressed;
    public event Action<PixelPoint>? Dropped;

    public FloatingButton(IDesktop desktop) : base(desktop, "Кнопка голосового ввода")
    {
        Width = Height = _size;
        Draw();
        _blink.Tick += (_, _) =>
        {
            _blink.Interval = _mimic.Blink();
            Draw();
        };
        _blink.Start();
        RenderOptions.SetBitmapInterpolationMode(_face, BitmapInterpolationMode.HighQuality);
        var area = new Panel { Width = 48, Height = 48, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Children = { _circle, _face, _microphone } };
        Content = new Viewbox { Child = area };
        area.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(area).Properties.IsLeftButtonPressed)
                return;
            (_from, _start, _moving) = (this.PointToScreen(e.GetPosition(this)), Position, false);
            e.Pointer.Capture(area);
        };
        area.PointerMoved += (_, e) =>
        {
            if (_from is not { } from)
                return;
            var now = this.PointToScreen(e.GetPosition(this));
            var (x, y) = (now.X - from.X, now.Y - from.Y);
            if (!_moving && Math.Abs(x) < 5 && Math.Abs(y) < 5)
                return;
            _moving = true;
            Position = new PixelPoint(_start.X + x, _start.Y + y);
        };
        area.PointerReleased += (_, e) =>
        {
            if (_from is null)
                return;
            _from = null;
            e.Pointer.Capture(null);
            if (!_moving)
            {
                Pressed?.Invoke();
                return;
            }
            Stick(Position);
            Dropped?.Invoke(Position);
        };
    }

    static IImage[] Cut(Bitmap strip)
    {
        var side = strip.PixelSize.Height;
        return [.. Enumerable.Range(0, Mimic.Frames).Select(i => new CroppedBitmap(strip, new PixelRect(i * side, 0, side, side)))];
    }

    void Draw() => _face.Source = _faces[_mimic.Frame];

    public void SetLevel(float level)
    {
        _mimic.Hear(level);
        Draw();
    }

    public PixelRect Bounds2 => new(Position, PixelSize.FromSize(new Size(_size, _size), RenderScaling));

    public void Dress(ButtonLook look, int size)
    {
        _face.IsVisible = look == ButtonLook.Dragon;
        _microphone.IsVisible = look == ButtonLook.Microphone;
        _blink.IsEnabled = _face.IsVisible;
        if (_size == size)
            return;
        var before = Bounds2;
        _size = size;
        Width = Height = size;
        if (!IsVisible)
            return;
        var work = Area(before.Center);
        var side = Bounds2.Width;
        Stick(new PixelPoint(Keep(before.X, before.Right, work.X, work.Right), Keep(before.Y, before.Bottom, work.Y, work.Bottom)));
        Dropped?.Invoke(Position);

        int Keep(int start, int end, int first, int last) =>
            start == first ? first : end == last ? last - side : (start + end - side) / 2;
    }

    public void Place(int? x, int? y)
    {
        var primary = (Screens.Primary ?? Screens.All[0]).WorkingArea;
        Stick(x is int left && y is int top ? new PixelPoint(left, top) : new PixelPoint(primary.Right, primary.Bottom - Bounds2.Height * 3));
    }

    void Stick(PixelPoint at)
    {
        var side = Bounds2.Width;
        var work = Area(new PixelPoint(at.X + side / 2, at.Y + side / 2));
        var x = Math.Clamp(at.X, work.X, work.Right - side);
        var y = Math.Clamp(at.Y, work.Y, work.Bottom - side);
        x = x - work.X < Reach ? work.X : work.Right - side - x < Reach ? work.Right - side : x;
        y = y - work.Y < Reach ? work.Y : work.Bottom - side - y < Reach ? work.Bottom - side : y;
        Position = new PixelPoint(x, y);
    }

    public void SetListening(bool on)
    {
        _circle.Fill = on ? Look.Red : Look.Dark;
        _mimic.Listen(on);
        Draw();
    }
}

sealed class Wave : Control
{
    readonly List<double> _bars = [];
    readonly Loudness _loudness = new();

    public void Reset()
    {
        _bars.Clear();
        _loudness.Reset();
        InvalidateVisual();
    }

    public void Push(float level)
    {
        _bars.Add(_loudness.Push(level));
        if (_bars.Count > 400)
            _bars.RemoveRange(0, 100);
        InvalidateVisual();
    }

    public override void Render(DrawingContext canvas)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)), 2, lineCap: PenLineCap.Round);
        var middle = Bounds.Height / 2;
        for (var i = 0; i < (int)(Bounds.Width / 7); i++)
        {
            var x = Bounds.Width - (i + 0.5) * 7;
            var half = Math.Max(0.05, i < _bars.Count ? _bars[^(i + 1)] * (middle - 2) : 0);
            canvas.DrawLine(pen, new Point(x, middle - half), new Point(x, middle + half));
        }
    }
}

sealed class Pill : Overlay
{
    readonly TextBlock _status = new() { FontSize = 13, Foreground = Look.Bright, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    readonly TextBlock _text = new() { FontSize = 18, TextWrapping = TextWrapping.Wrap, MaxHeight = 220, Margin = new Thickness(0, 0, 0, 10) };
    readonly Run _ready = new() { Foreground = Look.Bright }, _draft = new() { Foreground = Look.Gray };
    readonly Ellipse _dot = new() { Fill = Look.Red, Width = 10, Height = 10, Margin = new Thickness(0, 0, 12, 0) };
    readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal };
    PixelRect _button;
    PixelPoint? _from, _stay;
    PixelPoint _start;

    public Wave Wave { get; } = new() { Height = 30 };

    public Pill(IDesktop desktop) : base(desktop, "Голосовой ввод")
    {
        Width = 640;
        SizeToContent = SizeToContent.Height;
        _text.Inlines!.AddRange([_ready, _draft]);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(Wave, 1);
        Grid.SetColumn(_buttons, 2);
        row.Children.AddRange([_dot, Wave, _buttons]);
        var body = new Border
        {
            Background = Look.Dark, BorderBrush = Look.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 12), Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new StackPanel
            {
                Children =
                {
                    new Border { Width = 44, Height = 4, CornerRadius = new CornerRadius(2), Background = Look.Edge, Margin = new Thickness(0, -3, 0, 9) },
                    _status, _text, row,
                },
            },
        };
        Content = body;
        body.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(body).Properties.IsLeftButtonPressed || _buttons.IsPointerOver)
                return;
            (_from, _start) = (this.PointToScreen(e.GetPosition(this)), Position);
            e.Pointer.Capture(body);
        };
        body.PointerMoved += (_, e) =>
        {
            if (_from is not { } from)
                return;
            var now = this.PointToScreen(e.GetPosition(this));
            Position = new PixelPoint(_start.X + now.X - from.X, _start.Y + now.Y - from.Y);
        };
        body.PointerReleased += (_, e) =>
        {
            if (_from is null)
                return;
            _from = null;
            e.Pointer.Capture(null);
            if (Position == _start)
                return;
            var size = PixelSize.FromSize(new Size(Width, Bounds.Height), RenderScaling);
            _stay = new PixelPoint(Position.X + size.Width / 2, Position.Y + size.Height);
        };
        SizeChanged += (_, _) => Place();
    }

    public void Set(string status, string ready, string draft, bool listening, params Control[] buttons)
    {
        _status.Text = status;
        _status.IsVisible = status.Length > 0;
        _ready.Text = ready.Length > 0 && draft.Length > 0 ? ready + " " : ready;
        _draft.Text = draft;
        _text.IsVisible = ready.Length + draft.Length > 0;
        _dot.IsVisible = Wave.IsVisible = listening;
        if (_buttons.Children.SequenceEqual(buttons))
            return;
        _buttons.Children.Clear();
        _buttons.Children.AddRange(buttons);
    }

    public void ShowBy(PixelRect button)
    {
        _button = button;
        if (!IsVisible)
            _stay = null;
        Place();
        if (!IsVisible)
            Show();
        Place();
    }

    void Place()
    {
        if (_from is not null)
            return;
        var size = PixelSize.FromSize(new Size(Width, Bounds.Height), RenderScaling);
        if (_stay is { } stay)
        {
            Position = new PixelPoint(stay.X - size.Width / 2, Math.Max(Area(new PixelPoint(stay.X, stay.Y - 1)).Y, stay.Y - size.Height));
            return;
        }
        var work = Area(_button.Center);
        var x = work.X + (work.Width - size.Width) / 2;
        var bottom = work.Bottom - 24;
        if (_button.Right > x && _button.X < x + size.Width && _button.Bottom > bottom - 300)
            bottom = _button.Y - 10;
        Position = new PixelPoint(x, Math.Max(work.Y, bottom - size.Height));
    }
}

sealed class Pulse : Overlay
{
    const double Side = 420, Seconds = 2.4;

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch _clock = new();
    readonly Rings _rings = new();

    public Pulse(IDesktop desktop) : base(desktop, "Где кнопка", true)
    {
        Width = Height = Side;
        IsHitTestVisible = false;
        Content = _rings;
        _timer.Tick += (_, _) =>
        {
            _rings.Time = _clock.Elapsed.TotalSeconds;
            _rings.InvalidateVisual();
            if (_rings.Time < Seconds)
                return;
            _timer.Stop();
            Hide();
        };
    }

    public void Around(PixelRect target)
    {
        var half = (int)(Side * RenderScaling / 2);
        Position = new PixelPoint(target.Center.X - half, target.Center.Y - half);
        Show();
        _clock.Restart();
        _timer.Start();
    }

    sealed class Rings : Control
    {
        public double Time;

        public override void Render(DrawingContext canvas)
        {
            for (var start = 0.0; start < 1.3; start += 0.4)
            {
                var age = (Time - start) / 1.2;
                if (age is <= 0 or >= 1)
                    continue;
                var radius = 24 + (Side / 2 - 32) * (1 - Math.Pow(1 - age, 2));
                var color = Color.FromArgb((byte)(255 * (1 - age)), 0xFF, 0x4F, 0x8B);
                canvas.DrawEllipse(null, new Pen(new SolidColorBrush(color), 10 - 5 * age), new Point(Side / 2, Side / 2), radius, radius);
            }
        }
    }
}
