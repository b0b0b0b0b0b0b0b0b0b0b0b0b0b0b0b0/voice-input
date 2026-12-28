using System.Windows;
using System.Windows.Input;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

sealed class Drag
{
    const int Threshold = 5;

    Native.Point _mouse;
    Native.Rect _window;
    bool _moving;

    public event Action<Native.Rect>? Moved;
    public event Action? Clicked;

    public Drag(UIElement area, Func<nint> handle)
    {
        area.MouseLeftButtonDown += (_, e) =>
        {
            Native.GetCursorPos(out _mouse);
            Native.GetWindowRect(handle(), out _window);
            _moving = false;
            area.CaptureMouse();
            e.Handled = true;
        };
        area.MouseMove += (_, _) =>
        {
            if (!area.IsMouseCaptured)
                return;
            Native.GetCursorPos(out var now);
            var (x, y) = (now.X - _mouse.X, now.Y - _mouse.Y);
            if (!_moving && Math.Abs(x) < Threshold && Math.Abs(y) < Threshold)
                return;
            _moving = true;
            Native.Move(handle(), _window.Left + x, _window.Top + y);
        };
        area.MouseLeftButtonUp += (_, _) =>
        {
            if (!area.IsMouseCaptured)
                return;
            area.ReleaseMouseCapture();
            if (!_moving)
            {
                Clicked?.Invoke();
                return;
            }
            Native.GetWindowRect(handle(), out var rect);
            Moved?.Invoke(rect);
        };
    }
}
