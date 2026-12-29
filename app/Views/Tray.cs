using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using VoiceInput.Reading;
using VoiceInput.Speech;

namespace VoiceInput.Views;

sealed class Tray : IDisposable
{
    readonly NotifyIcon _icon;
    readonly Icon _idle = Load("idle.ico");
    readonly Icon _busy = Load("listening.ico");
    readonly string _hint;
    readonly ToolStripMenuItem _quiet = new("Остановить чтение") { Enabled = false };

    public Tray(Settings settings, Action toggle, Action restore, Action<bool> reveal, Action changed, Action update, Action exit, Action read, Action voiced, Action quiet)
    {
        _hint = $"Голосовой ввод, {settings.Hotkey}";
        var menu = new ContextMenuStrip();
        menu.Items.Add($"Начать или закончить диктовку ({settings.Hotkey})", null, (_, _) => toggle());
        _quiet.Click += (_, _) => quiet();
        menu.Items.Add(_quiet);
        menu.Items.Add("Вернуть последний текст", null, (_, _) => restore());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Switch("Показывать кнопку", settings.ShowButton, on => settings.ShowButton = on));
        menu.Items.Add(Choice("Размер кнопки", Settings.Sizes, () => settings.ButtonSize, size => settings.ButtonSize = size));
        menu.Items.Add(Choice("Вид кнопки", Settings.Looks, () => settings.ButtonLook, look => settings.ButtonLook = look));
        menu.Items.Add(Choice("Боковая кнопка мыши",
        [
            ("Не использовать", SideButton.Off), ("Ближняя, «Назад»", SideButton.Near), ("Дальняя, «Вперёд»", SideButton.Far),
        ], () => settings.SideButton, button => settings.SideButton = button));
        var microphones = new ToolStripMenuItem("Микрофон") { DropDownItems = { "" } };
        microphones.DropDownOpening += (_, _) => FillMicrophones();
        menu.Items.Add(microphones);
        menu.Items.Add(Switch("Писать сразу в поле, пока говорю", settings.WriteAtOnce, on => settings.WriteAtOnce = on));
        menu.Items.Add(Switch("Убирать слова, сказанные дважды", settings.CleanRepeats, on => settings.CleanRepeats = on));
        menu.Items.Add(Switch("Узнавать вопрос по голосу", settings.AskByVoice, on => settings.AskByVoice = on));
        menu.Items.Add(Switch("Голосом «отправить» нажимать Enter", settings.SendCommand, on => settings.SendCommand = on));
        menu.Items.Add(Aloud());
        menu.Items.Add(Switch("Запускать вместе с Windows", settings.Autostart, on => settings.Autostart = on));
        menu.Items.Add("Открыть словарь", null, (_, _) =>
        {
            WordFixer.Load();
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Paths.Dictionary}\""));
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add($"Проверить обновления (сейчас {Updates.Current})", null, (_, _) => update());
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

        ToolStripMenuItem Aloud()
        {
            var group = new ToolStripMenuItem("Чтение вслух");
            group.DropDownItems.Add(new ToolStripMenuItem($"Выдели или скопируй текст и нажми {settings.ReadHotkey}") { Enabled = false });
            group.DropDownItems.Add(Switch("Кнопка «Прочитать» рядом с мышкой", settings.ReadButton, on => settings.ReadButton = on));
            group.DropDownItems.Add("Прочитать скопированное", null, (_, _) => read());
            group.DropDownItems.Add(new ToolStripSeparator());
            var women = new ToolStripMenuItem("Женские голоса");
            var men = new ToolStripMenuItem("Мужские голоса");
            var items = new List<(ToolStripMenuItem Item, Voice Voice)>();
            foreach (var voice in Voices.All)
            {
                var item = new ToolStripMenuItem(voice.Name);
                item.Click += (_, _) =>
                {
                    settings.Voice = voice.Id;
                    Mark();
                    changed();
                    voiced();
                };
                (voice.Man ? men : women).DropDownItems.Add(item);
                items.Add((item, voice));
            }
            group.DropDownItems.Add(women);
            group.DropDownItems.Add(men);
            group.DropDownItems.Add(new ToolStripSeparator());
            var label = new ToolStripMenuItem { Enabled = false };
            var slider = new TrackBar
            {
                Minimum = 12, Maximum = 40, TickFrequency = 4, SmallChange = 1, LargeChange = 2, Width = 220,
                Value = (int)Math.Round(settings.ReadSpeed * 20), AccessibleName = "Скорость чтения",
            };
            slider.ValueChanged += (_, _) =>
            {
                settings.ReadSpeed = slider.Value / 20.0;
                Name();
            };
            group.DropDownItems.Add(label);
            group.DropDownItems.Add(new ToolStripControlHost(slider) { AutoSize = false, Width = 230, Height = 45 });
            group.DropDownItems.Add(new ToolStripSeparator());
            group.DropDownItems.Add("Как произносить слова", null, (_, _) =>
            {
                Speakable.Load(new Stress([]));
                Process.Start(new ProcessStartInfo("notepad.exe", $"\"{Paths.Pronounce}\""));
            });
            group.DropDownClosed += (_, _) => settings.Save();
            foreach (var list in new[] { menu, group.DropDown, women.DropDown, men.DropDown })
                list.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked
                    && new[] { women.DropDown, men.DropDown }.Any(voices => voices.Visible && voices.Bounds.Contains(Cursor.Position));
            Mark();
            Name();
            return group;

            void Name() => label.Text = $"Скорость: {settings.ReadSpeed:0.00}";

            void Mark()
            {
                var chosen = Voices.Find(settings.Voice);
                foreach (var (item, voice) in items)
                    item.Checked = voice == chosen;
                (women.Checked, men.Checked) = (!chosen.Man, chosen.Man);
            }
        }

        void FillMicrophones()
        {
            microphones.DropDownItems.Clear();
            var known = Desktop.Microphone.List();
            Add("", "Как в Windows");
            foreach (var (id, name) in known)
                Add(id, name);
            if (settings.Microphone.Length > 0 && known.All(device => device.Id != settings.Microphone))
                Add(settings.Microphone, settings.MicrophoneName + " (не подключён)");

            void Add(string id, string name)
            {
                var item = new ToolStripMenuItem(name.Replace("&", "&&")) { Checked = settings.Microphone == id };
                item.Click += (_, _) =>
                {
                    if (settings.Microphone == id)
                        return;
                    (settings.Microphone, settings.MicrophoneName) = (id, id.Length > 0 ? name : "");
                    changed();
                };
                microphones.DropDownItems.Add(item);
            }
        }

        ToolStripMenuItem Choice<T>(string name, (string Name, T Value)[] options, Func<T> get, Action<T> set)
        {
            var group = new ToolStripMenuItem(name);
            foreach (var (title, value) in options)
            {
                var item = new ToolStripMenuItem(title) { Checked = Equals(get(), value) };
                item.Click += (_, _) =>
                {
                    foreach (ToolStripMenuItem other in group.DropDownItems)
                        other.Checked = other == item;
                    set(value);
                    changed();
                };
                group.DropDownItems.Add(item);
            }
            return group;
        }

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

    public void SetReading(bool on) => _quiet.Enabled = on;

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
