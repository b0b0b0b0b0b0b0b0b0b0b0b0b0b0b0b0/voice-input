using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using VoiceInput.Desktop;
using VoiceInput.Speech;

namespace VoiceInput.Views;

sealed class Tray : IDisposable
{
    readonly NotifyIcon _icon;
    readonly Icon _idle = Draw(Color.FromArgb(0xF2, 0xF2, 0xF2));
    readonly Icon _busy = Draw(Color.FromArgb(0xD6, 0x3A, 0x2C));
    readonly string _hint;

    public Tray(Settings settings, Action toggle, Action changed, Action exit)
    {
        _hint = $"Голосовой ввод, {settings.Hotkey}";
        var menu = new ContextMenuStrip();
        menu.Items.Add($"Начать или закончить диктовку ({settings.Hotkey})", null, (_, _) => toggle());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Switch("Показывать кнопку", settings.ShowButton, on => settings.ShowButton = on));
        var side = new ToolStripMenuItem("Боковая кнопка мыши");
        foreach (var (name, value) in new[]
        {
            ("Не использовать", SideButton.Off), ("Ближняя, «Назад»", SideButton.Near), ("Дальняя, «Вперёд»", SideButton.Far),
        })
        {
            var item = new ToolStripMenuItem(name) { Checked = settings.SideButton == value };
            item.Click += (_, _) =>
            {
                foreach (ToolStripMenuItem other in side.DropDownItems)
                    other.Checked = other == item;
                settings.SideButton = value;
                changed();
            };
            side.DropDownItems.Add(item);
        }
        menu.Items.Add(side);
        menu.Items.Add(Switch("Писать сразу в поле, пока говорю", settings.WriteAtOnce, on => settings.WriteAtOnce = on));
        menu.Items.Add(Switch("Голосом «отправить» нажимать Enter", settings.SendCommand, on => settings.SendCommand = on));
        menu.Items.Add(Switch("Запускать вместе с Windows", settings.Autostart, on => settings.Autostart = on));
        menu.Items.Add("Открыть словарь", null, (_, _) =>
        {
            WordFixer.Load();
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Paths.Dictionary}\""));
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => exit());
        _icon = new NotifyIcon { Icon = _idle, Text = _hint, ContextMenuStrip = menu, Visible = true };

        ToolStripMenuItem Switch(string name, bool on, Action<bool> set)
        {
            var item = new ToolStripMenuItem(name) { Checked = on, CheckOnClick = true };
            item.CheckedChanged += (_, _) =>
            {
                set(item.Checked);
                changed();
            };
            return item;
        }
    }

    public void SetListening(bool on)
    {
        _icon.Icon = on ? _busy : _idle;
        _icon.Text = on ? "Голосовой ввод: микрофон включён" : _hint;
    }

    public void Tell(string text) => _icon.ShowBalloonTip(5000, "Голосовой ввод", text, ToolTipIcon.Info);

    static Icon Draw(Color color)
    {
        using var image = new Bitmap(32, 32);
        using (var canvas = Graphics.FromImage(image))
        using (var brush = new SolidBrush(color))
        using (var pen = new Pen(color, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            using var body = new GraphicsPath();
            body.AddArc(11, 2, 10, 10, 180, 180);
            body.AddArc(11, 10, 10, 10, 0, 180);
            body.CloseFigure();
            canvas.FillPath(brush, body);
            canvas.DrawArc(pen, 6, 6, 20, 18, 0, 180);
            canvas.DrawLine(pen, 16, 25, 16, 29);
            canvas.DrawLine(pen, 11, 29, 21, 29);
        }
        var handle = image.GetHicon();
        using var temporary = Icon.FromHandle(handle);
        var icon = (Icon)temporary.Clone();
        Native.DestroyIcon(handle);
        return icon;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
