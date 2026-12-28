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

    public bool Moving => _moving;

    public event Action<Native.Rect>? Moved;
    public event Action? Clicked;

    public Drag(UIElement area, Func<nint> handle, Func<MouseButtonEventArgs, bool>? first = null)
    {
        if (first is null)
            area.MouseLeftButtonDown += Take;
        else
            area.PreviewMouseLeftButtonDown += (sender, e) =>
            {
                if (first(e))
                    Take(sender, e);
            };

        void Take(object sender, MouseButtonEventArgs e)
        {
            Native.GetCursorPos(out _mouse);
            Native.GetWindowRect(handle(), out _window);
            _moving = false;
            area.CaptureMouse();
            e.Handled = true;
        }

        area.PreviewMouseMove += (_, _) =>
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
        area.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (!area.IsMouseCaptured)
                return;
            area.ReleaseMouseCapture();
            if (!_moving)
            {
                Clicked?.Invoke();
                return;
            }
            _moving = false;
            Native.GetWindowRect(handle(), out var rect);
            Moved?.Invoke(rect);
        };
    }
}
