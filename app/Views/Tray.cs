using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using VoiceInput.Speech;

namespace VoiceInput.Views;

sealed class Tray : IDisposable
{
    readonly NotifyIcon _icon;
    readonly Icon _idle = Load("idle.ico");
    readonly Icon _busy = Load("listening.ico");
    readonly string _hint;

    public Tray(Settings settings, Action toggle, Action restore, Action<bool> reveal, Action changed, Action exit)
    {
        _hint = $"Голосовой ввод, {settings.Hotkey}";
        var menu = new ContextMenuStrip();
        menu.Items.Add($"Начать или закончить диктовку ({settings.Hotkey})", null, (_, _) => toggle());
        menu.Items.Add("Вернуть последний текст", null, (_, _) => restore());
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
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                reveal(false);
        };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                reveal(true);
        };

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

    static Icon Load(string name)
    {
        using var stream = typeof(Tray).Assembly.GetManifestResourceStream(name)!;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
