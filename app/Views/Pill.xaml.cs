using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using VoiceInput.Desktop;

namespace VoiceInput.Views;

enum PillMode { Listening, Working, Holding, Notice, Loading }

public partial class Pill : Window
{
    static readonly Brush Ready = Solid(Color.FromRgb(0xF2, 0xF2, 0xF2));
    static readonly Brush Gray = Solid(Color.FromRgb(0x8C, 0x8C, 0x8C));

    Run _draft = new();
    string _shown = "";
    int _version;
    bool _applying;
    nint _handle;
    int _centerX, _bottom;
    readonly Drag _body, _text;

    public event Action<int>? Frozen;
    public event Action? DoneClicked;
    public event Action? CancelClicked;
    public event Action? InsertClicked;

    public Pill()
    {
        InitializeComponent();
        Clear();
        Done.Click += (_, _) => DoneClicked?.Invoke();
        Cancel.Click += (_, _) => CancelClicked?.Invoke();
        Insert.Click += (_, _) => InsertClicked?.Invoke();
        Copy.Click += (_, _) => CopyText();
        Editor.TextChanged += (_, _) => Edited();
        Editor.PreviewMouseRightButtonDown += (_, _) => TakeFocus();
        DataObject.AddPastingHandler(Editor, (_, paste) => paste.FormatToApply = DataFormats.UnicodeText);
        Deactivated += (_, _) => Native.SetNoActivate(_handle, true);
        SizeChanged += (_, _) => Place();
        _body = new Drag(Body, () => _handle, _ => !Editor.IsMouseOver && !Buttons.IsMouseOver);
        _body.Moved += Stay;
        _text = new Drag(Editor, () => _handle, press => !IsActive && !OnScrollBar(press.OriginalSource));
        _text.Moved += Stay;
        _text.Clicked += () =>
        {
            TakeFocus();
            if (Editor.GetPositionFromPoint(Mouse.GetPosition(Editor), true) is { } spot)
                Editor.CaretPosition = spot;
        };
        SourceInitialized += (_, _) =>
        {
            _handle = new WindowInteropHelper(this).Handle;
            Native.SetNoActivate(_handle, true);
            HwndSource.FromHwnd(_handle).AddHook(Hook);
        };
    }

    internal static Brush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public nint Handle => _handle;

    public string Text =>
        new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd).Text.Replace("\r\n", "\n").Trim();

    static nint Hook(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message != Native.WmMouseActivate)
            return 0;
        handled = true;
        return Native.MaNoActivate;
    }

    void Stay(Native.Rect rect) => (_centerX, _bottom) = ((rect.Left + rect.Right) / 2, rect.Bottom);

    static bool OnScrollBar(object source)
    {
        for (var part = source as DependencyObject; part is Visual; part = VisualTreeHelper.GetParent(part))
            if (part is ScrollBar)
                return true;
        return false;
    }

    void TakeFocus()
    {
        if (IsActive)
            return;
        Native.SetNoActivate(_handle, false);
        Native.SetForegroundWindow(_handle);
        Editor.Focus();
    }

    internal void ShowNear(nint window, Native.Rect button)
    {
        if (!IsVisible)
        {
            var work = Native.Monitor(Native.MonitorFromWindow(window, 2)).Work;
            _centerX = (work.Left + work.Right) / 2;
            _bottom = work.Bottom - 24;
            var half = (int)(Width * VisualTreeHelper.GetDpi(this).DpiScaleX / 2);
            _bottom = Above(button, _centerX - half, _centerX + half, _bottom);
            Show();
        }
        Place();
    }

    internal static int Above(Native.Rect button, int left, int right, int bottom)
    {
        const int reach = 300;
        var beside = button.Right <= left || button.Left >= right;
        return beside || button.Top >= bottom || button.Bottom < bottom - reach ? bottom : button.Top - 10;
    }

    void Place()
    {
        if (_handle == 0 || _body.Moving || _text.Moving || !Native.GetWindowRect(_handle, out var rect))
            return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        var height = (int)Math.Ceiling(ActualHeight * scale);
        var top = Native.MonitorAt(_centerX, _bottom - 1).Work.Top;
        Native.Move(_handle, _centerX - rect.Width / 2, Math.Max(top, _bottom - height));
    }

    internal void SetMode(PillMode mode, string status)
    {
        Status.Text = status;
        Status.Visibility = status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Dot.Visibility = mode == PillMode.Listening ? Visibility.Visible : Visibility.Collapsed;
        Wave.Visibility = mode == PillMode.Listening ? Visibility.Visible : Visibility.Hidden;
        Done.Visibility = mode == PillMode.Listening ? Visibility.Visible : Visibility.Collapsed;
        Copy.Visibility = Insert.Visibility = mode == PillMode.Holding ? Visibility.Visible : Visibility.Collapsed;
        Cancel.Visibility = mode == PillMode.Working ? Visibility.Collapsed : Visibility.Visible;
        Cancel.Content = mode switch { PillMode.Listening => "Отмена", PillMode.Loading => "Скрыть", _ => "Закрыть" };
        Editor.Visibility = mode is PillMode.Notice or PillMode.Loading ? Visibility.Collapsed : Visibility.Visible;
        Editor.IsReadOnly = mode == PillMode.Working;
    }

    public void SetLevel(float level) => Wave.Push(level);

    public void Clear() => SetText("");

    public void SetText(string text)
    {
        _applying = true;
        Editor.Document = new FlowDocument(new Paragraph()) { PagePadding = new Thickness(0) };
        if (text.Length > 0)
            Editor.AppendText(text);
        AddDraft();
        _applying = false;
    }

    public void Begin()
    {
        _version = 0;
        Wave.Reset();
    }

    void AddDraft()
    {
        _draft = new Run { Foreground = Gray };
        _shown = "";
        if (Editor.Document.Blocks.LastBlock is not Paragraph last)
            Editor.Document.Blocks.Add(last = new Paragraph());
        last.Margin = new Thickness(0);
        last.Inlines.Add(_draft);
    }

    internal void Apply(Update update)
    {
        if (update.Version < _version)
            return;
        _applying = true;
        Editor.BeginChange();
        if (update.Ready.Length > 0 && _draft.Parent is Paragraph line)
        {
            _draft.Text = "";
            line.Inlines.InsertBefore(_draft, new Run(Spaced(update.Ready)) { Foreground = Ready });
        }
        _draft.Text = "";
        _draft.Text = _shown = Spaced(update.Draft);
        Editor.EndChange();
        _applying = false;
        if (!IsActive)
            Editor.ScrollToEnd();
    }

    TextRange ReadyRange() => new(Editor.Document.ContentStart, _draft.ContentStart);

    public bool HasReady => !string.IsNullOrWhiteSpace(ReadyRange().Text);

    public string TakeReady()
    {
        var text = ReadyRange().Text.Replace("\r\n", "\n").Trim();
        var draft = _draft.Text.TrimStart();
        SetText("");
        ShowDraft(draft);
        return text;
    }

    public void PutBack(string text)
    {
        var rest = ReadyRange().Text.Replace("\r\n", "\n").Trim();
        var draft = _draft.Text.TrimStart();
        SetText(Speech.Transcriber.Join(text, rest));
        ShowDraft(draft);
    }

    void ShowDraft(string draft)
    {
        _applying = true;
        _draft.Text = _shown = Spaced(draft);
        _applying = false;
    }

    string Spaced(string text)
    {
        if (text.Length == 0)
            return "";
        var before = ReadyRange().Text;
        return before.Length == 0 || char.IsWhiteSpace(before[^1]) || Speech.Transcriber.Sticks(text) ? text : " " + text;
    }

    void Edited()
    {
        if (_applying || (_draft.Parent is not null && _draft.Text == _shown))
            return;
        _applying = true;
        new TextRange(Editor.Document.ContentStart, Editor.Document.ContentEnd)
            .ApplyPropertyValue(TextElement.ForegroundProperty, Ready);
        AddDraft();
        _applying = false;
        Frozen?.Invoke(++_version);
    }

    void CopyText()
    {
        try
        {
            Clipboard.SetDataObject(Text, true);
            SetMode(PillMode.Holding, "Скопировал");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            SetMode(PillMode.Holding, "Буфер обмена занят другой программой, нажми ещё раз");
        }
    }
}
