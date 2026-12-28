using System.Windows;
using System.Windows.Input;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

sealed class Drag
{
    const int Threshold = 5;

    readonly Func<nint> _handle;
    Native.Point _mouse;
    Native.Rect _window;
    bool _held;

    public bool Moving { get; private set; }

    public event Action<Native.Rect>? Moved;
    public event Action? Clicked;

    public Drag(UIElement area, Func<nint> handle, Func<MouseButtonEventArgs, bool>? first = null)
    {
        _handle = handle;
        if (first is null)
            area.MouseLeftButtonDown += Take;
        else
            area.PreviewMouseLeftButtonDown += (sender, e) =>
            {
                if (first(e))
                    Take(sender, e);
            };
        area.PreviewMouseMove += (_, e) =>
        {
            if (!_held)
                return;
            Follow();
            e.Handled = true;
        };
        area.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_held)
                return;
            Follow();
            var moved = Moving;
            _held = Moving = false;
            area.ReleaseMouseCapture();
            e.Handled = true;
            if (!moved)
            {
                Clicked?.Invoke();
                return;
            }
            Native.GetWindowRect(handle(), out var rect);
            Moved?.Invoke(rect);
        };
        area.LostMouseCapture += (_, e) =>
        {
            if (e.OriginalSource != area || !_held)
                return;
            var moved = Moving;
            _held = Moving = false;
            if (!moved)
                return;
            Native.GetWindowRect(handle(), out var rect);
            Moved?.Invoke(rect);
        };

        void Take(object sender, MouseButtonEventArgs e)
        {
            Native.GetCursorPos(out _mouse);
            Native.GetWindowRect(handle(), out _window);
            Moving = false;
            _held = area.CaptureMouse();
            e.Handled = true;
        }
    }

    void Follow()
    {
        Native.GetCursorPos(out var now);
        var (x, y) = (now.X - _mouse.X, now.Y - _mouse.Y);
        if (!Moving && Math.Abs(x) < Threshold && Math.Abs(y) < Threshold)
            return;
        Moving = true;
        Native.Move(_handle(), _window.Left + x, _window.Top + y);
    }
}
