using System.Windows;
using System.Windows.Media;

namespace VoiceInput.Views;

public sealed class Wave : FrameworkElement
{
    const double Step = 7;
    const double Thickness = 2;

    static readonly Pen Bar = MakePen();

    readonly List<double> _bars = [];
    readonly Loudness _loudness = new();

    static Pen MakePen()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xB4, 0xB4, 0xB4)), Thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        pen.Freeze();
        return pen;
    }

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

    protected override void OnRender(DrawingContext canvas)
    {
        var middle = ActualHeight / 2;
        var reach = middle - Thickness;
        var count = (int)(ActualWidth / Step);
        for (var i = 0; i < count; i++)
        {
            var x = ActualWidth - (i + 0.5) * Step;
            var half = Math.Max(0.05, i < _bars.Count ? _bars[^(i + 1)] * reach : 0);
            canvas.DrawLine(Bar, new Point(x, middle - half), new Point(x, middle + half));
        }
    }
}
