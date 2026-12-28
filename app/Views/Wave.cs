using System.Windows;
using System.Windows.Media;

namespace VoiceInput.Views;

public sealed class Wave : FrameworkElement
{
    const double Step = 7;
    const double Thickness = 2;
    const double Range = 26;

    static readonly Pen Bar = MakePen();

    readonly List<double> _bars = [];
    double _floor = -50;
    double _smooth;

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
        _smooth = 0;
        InvalidateVisual();
    }

    public void Push(float level)
    {
        var loudness = 20 * Math.Log10(Math.Max(level, 1e-5));
        _floor = loudness < _floor ? Math.Max(-75, _floor + (loudness - _floor) * 0.3) : Math.Min(-30, _floor + 0.03);
        var height = Math.Clamp((loudness - _floor - 8) / Range, 0, 1);
        _smooth = height > _smooth ? height : _smooth * 0.45 + height * 0.55;
        _bars.Add(_smooth);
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
