using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using VoiceInput.Desktop;

namespace VoiceInput.Tests;

static class Live
{
    [DllImport("user32.dll")]
    static extern void mouse_event(uint flags, int x, int y, uint data, nint extra);

    [DllImport("user32.dll")]
    static extern void keybd_event(byte key, byte scan, uint flags, nint extra);

    [DllImport("user32.dll")]
    static extern bool SetCursorPos(int x, int y);

    public static void Run(Action<string, object, object> check)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Двигает мышь, запускать только на GitHub");
        var folder = Directory.CreateTempSubdirectory("voice-input").FullName;
        var release = Updates.LatestAsync("VoiceInput.exe", Environment.GetEnvironmentVariable("GH_TOKEN")).GetAwaiter().GetResult();
        var file = Path.Combine(folder, "VoiceInput.exe");
        Updates.DownloadAsync(release, file, new Progress<double>()).GetAwaiter().GetResult();
        check($"обновление {release.Version} скачалось", release.Size, new FileInfo(file).Length);
        File.WriteAllText("update.txt", file);
        foreach (var shared in new[] { false, true })
            Chats(shared, check).GetAwaiter().GetResult();
        Pulling(check).GetAwaiter().GetResult();
        Taking(check).GetAwaiter().GetResult();
        Choosing(check).GetAwaiter().GetResult();
    }

    static async Task Pulling(Action<string, object, object> check)
    {
        var ready = new TaskCompletionSource();
        Views.Pill pill = null!;
        var thread = new Thread(() =>
        {
            pill = new Views.Pill();
            pill.Apply(new Update(0, "Первая строка текста, за которую тянут мышкой", ""));
            pill.SetMode(Views.PillMode.Listening, "");
            pill.ShowNear(0, default);
            pill.Dispatcher.BeginInvoke(ready.SetResult, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            System.Windows.Threading.Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await ready.Task;
        await Task.Delay(500);
        foreach (var (place, down) in new[] { ("полоска сверху", 0.12), ("текст", 0.4) })
        {
            var before = Rect();
            await PullAsync(before.Left + before.Width / 3, before.Top + (int)(before.Height * down), -90, -120);
            var after = Rect();
            check($"плашка едет, {place}", (-90, -120), (after.Left - before.Left, after.Top - before.Top));
            check($"фокус не забрала, {place}", false, pill.Dispatcher.Invoke(() => pill.IsActive));
        }
        var stood = Rect();
        await PullAsync(stood.Left + stood.Width / 3, stood.Top + (int)(stood.Height * 0.4), 0, 0);
        await Task.Delay(300);
        check("щелчок по тексту включает правку", true, pill.Dispatcher.Invoke(() => pill.IsActive));
        await PullAsync(stood.Left + stood.Width / 3, stood.Top + (int)(stood.Height * 0.4), 90, 0);
        check("при правке мышь выделяет, а не тащит", (stood.Left, stood.Top), (Rect().Left, Rect().Top));
        check("слова выделились", true, pill.Dispatcher.Invoke(() => !pill.Editor.Selection.IsEmpty));
        var done = 0;
        pill.DoneClicked += () => done++;
        var spot = pill.Dispatcher.Invoke(() => pill.Done.PointToScreen(new System.Windows.Point(20, 10)));
        await PullAsync((int)spot.X, (int)spot.Y, 0, 0);
        check("кнопка «Готово» нажимается", 1, done);
        pill.Dispatcher.Invoke(pill.Close);
        pill.Dispatcher.InvokeShutdown();
        thread.Join();

        Native.Rect Rect()
        {
            Native.GetWindowRect(pill.Dispatcher.Invoke(() => pill.Handle), out var rect);
            return rect;
        }
    }

    static async Task Choosing(Action<string, object, object> check)
    {
        var ready = new TaskCompletionSource();
        var settings = new Settings();
        var (tried, read, quiet) = (0, 0, 0);
        Views.Tray bar = null!;
        ContextMenuStrip menu = null!;
        ToolStripMenuItem group = null!, women = null!;
        System.Windows.Threading.Dispatcher window = null!;
        var thread = new Thread(() =>
        {
            window = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            using var tray = new Views.Tray(settings, () => { }, () => { }, _ => { }, () => { }, () => { }, () => { }, () => read++, () => tried++, () => quiet++);
            var icon = (NotifyIcon)typeof(Views.Tray).GetField("_icon", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(tray)!;
            bar = tray;
            menu = icon.ContextMenuStrip!;
            group = Item(menu.Items, "Чтение вслух");
            women = Item(group.DropDownItems, "Женские голоса");
            window.BeginInvoke(() =>
            {
                menu.Show(200, 100);
                group.ShowDropDown();
                women.ShowDropDown();
                ready.SetResult();
            });
            System.Windows.Threading.Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await ready.Task;
        await Task.Delay(500);
        foreach (var voice in Reading.Voices.All.Where(voice => !voice.Man).Skip(2).Take(2))
        {
            await ClickAsync(() => Item(women.DropDownItems, voice.Name));
            check($"выбран голос: {voice.Name}", voice.Id, settings.Voice);
            check("меню осталось открытым", (true, true), window.Invoke(() => (menu.Visible, women.DropDown.Visible)));
        }
        check("голос отозвался оба раза", 2, tried);
        window.Invoke(() =>
        {
            var stop = Item(menu.Items, "Остановить чтение");
            stop.PerformClick();
            check("молчит, останавливать нечего", (false, 0), (stop.Enabled, quiet));
            bar.SetReading(true);
            stop.PerformClick();
            check("«Остановить чтение» в меню", (true, 1), (stop.Enabled, quiet));
        });
        if (!window.Invoke(() => menu.Visible))
            window.Invoke(() =>
            {
                menu.Show(200, 100);
                group.ShowDropDown();
            });
        await Task.Delay(500);
        await ClickAsync(() => Item(group.DropDownItems, "Прочитать скопированное"));
        check("обычный пункт закрыл меню", (false, 1), (window.Invoke(() => menu.Visible), read));
        window.InvokeShutdown();
        thread.Join();

        async Task ClickAsync(Func<ToolStripMenuItem> find)
        {
            var spot = window.Invoke(() =>
            {
                var item = find();
                var place = item.GetCurrentParent()!.RectangleToScreen(item.Bounds);
                return new Point(place.X + place.Width / 2, place.Y + place.Height / 2);
            });
            SetCursorPos(spot.X, spot.Y - 3);
            await Task.Delay(100);
            SetCursorPos(spot.X, spot.Y);
            await Task.Delay(1000);
            await PullAsync(spot.X, spot.Y, 0, 0);
            await Task.Delay(300);
        }

        static ToolStripMenuItem Item(ToolStripItemCollection items, string name) =>
            items.OfType<ToolStripMenuItem>().First(item => item.Text == name);
    }

    sealed class Drawn : Control
    {
        public Drawn() => SetStyle(ControlStyles.Selectable, true);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.C && Text.Length > 0)
                Clipboard.SetText(Text);
        }
    }

    static async Task Taking(Action<string, object, object> check)
    {
        var ready = new TaskCompletionSource();
        Form form = null!;
        TextBox box = null!, secret = null!;
        Drawn drawn = null!;
        var thread = new Thread(() =>
        {
            form = new Form { Width = 500, Height = 300, StartPosition = FormStartPosition.CenterScreen, TopMost = true };
            box = new TextBox { Text = "раз два три", Top = 10, Width = 300 };
            secret = new TextBox { Text = "пароль", Top = 50, Width = 300, UseSystemPasswordChar = true };
            drawn = new Drawn { Text = "нарисованный текст", Top = 90, Width = 300, Height = 40, BackColor = Color.White };
            form.Controls.AddRange([box, secret, drawn]);
            form.Shown += (_, _) => ready.SetResult();
            Application.Run(form);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await ready.Task;
        await new Target(form.Invoke(() => form.Handle)).ActivateAsync();
        form.Invoke(() => Clipboard.SetText("было в буфере"));
        form.Invoke(Selection.Watch);
        check("выделенное из поля", "два", await TakeAsync(box, () => box.Select(4, 3)));
        check("выделенное через копирование", "нарисованный текст", await TakeAsync(drawn, () => { }));
        check("буфер вернулся", "было в буфере", form.Invoke(Clipboard.GetText));
        check("ничего не выделено", "", await TakeAsync(drawn, () => drawn.Text = ""));
        check("буфер не тронут", "было в буфере", form.Invoke(Clipboard.GetText));
        check("пароль не читает", "", await TakeAsync(secret, secret.SelectAll));
        form.Invoke(() => Clipboard.SetText("сообщение из чата"));
        check("пароль рядом со скопированным не читает", "", await TakeAsync(secret, secret.SelectAll));
        check("только что скопированное", "сообщение из чата", await TakeAsync(drawn, () => { }));
        check("выделенное важнее скопированного", "раз", await TakeAsync(box, () => box.Select(0, 3)));
        form.Invoke(() =>
        {
            var hidden = new DataObject();
            hidden.SetText("пароль из хранилища");
            hidden.SetData("ExcludeClipboardContentFromMonitorProcessing", new byte[] { 1 });
            Clipboard.SetDataObject(hidden, true);
        });
        check("скрытое хранилищем паролей не читает", "", await TakeAsync(drawn, () => { }));
        var corner = form.Invoke(() => box.PointToScreen(new Point(0, 0)));
        form.Invoke(() => box.Select(0, 0));
        await PullAsync(corner.X + 2, corner.Y + 10, 250, 0);
        await Task.Delay(200);
        check("выделенное мышкой", (false, "раз два три"), await Selection.MarkedAsync());
        form.Invoke(() => secret.Focus());
        form.Invoke(secret.SelectAll);
        check("выделенный пароль не предлагает", (true, ""), await Selection.MarkedAsync());
        form.Invoke(() => (drawn.Text, drawn.Cursor) = ("сообщение без подсказок", Cursors.IBeam));
        form.Invoke(() => drawn.Focus());
        var picker = new Picker();
        var drawing = form.Invoke(() => drawn.PointToScreen(new Point(0, 0)));
        var pull = PullAsync(drawing.X + 10, drawing.Y + 15, 200, 0);
        var (noticed, hidden) = (false, true);
        while (!pull.IsCompleted || !noticed && await SettledAsync())
        {
            Native.GetCursorPos(out var mouse);
            noticed |= picker.Selected(Native.GetAsyncKeyState(1) < 0, mouse, DateTime.Now, Native.OverText());
            hidden &= Native.CursorHidden();
            await Task.Delay(20);
        }
        Console.WriteLine($"курсор на этой машине виден: {!hidden}");
        check("потянул по тексту без подсказок", (true, !hidden), (noticed, picker.OverText));
        check("программа о выделении молчит", (false, ""), await Selection.MarkedAsync());
        check("текст взят по щелчку", "сообщение без подсказок", await form.Invoke(() => Selection.CopyMarkedAsync(form.Handle)));
        form.Invoke(() => box.Focus());
        var shown = new TaskCompletionSource();
        Views.ReadButton button = null!;
        var (asked, stopped) = ("", 0);
        var second = new Thread(() =>
        {
            button = new Views.ReadButton();
            button.Asked += text =>
            {
                asked = text;
                button.Begin(false, "Эльфийка");
            };
            button.Stopped += () => stopped++;
            button.Dispatcher.BeginInvoke(shown.SetResult, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            System.Windows.Threading.Dispatcher.Run();
        });
        second.SetApartmentState(ApartmentState.STA);
        second.Start();
        await shown.Task;
        button.Dispatcher.Invoke(() => button.Offer("прочитай меня"));
        await Task.Delay(300);
        var spot = button.Dispatcher.Invoke(() => button.PointToScreen(new System.Windows.Point(button.ActualWidth / 2, button.ActualHeight / 2)));
        await PullAsync((int)spot.X, (int)spot.Y, 0, 0);
        await Task.Delay(300);
        check("щелчок по «Прочитать»", "прочитай меня", asked);
        check("фокус остался в поле", (true, false), (form.Invoke(() => box.Focused), button.Dispatcher.Invoke(() => button.IsActive)));
        check("кнопка стала «Стоп»", (true, true), button.Dispatcher.Invoke(() => (button.IsVisible, button.Reading)));
        spot = button.Dispatcher.Invoke(() => button.PointToScreen(new System.Windows.Point(button.ActualWidth / 2, button.ActualHeight / 2)));
        await PullAsync((int)spot.X, (int)spot.Y, 0, 0);
        await Task.Delay(200);
        check("щелчок по «Стоп»", 1, stopped);
        button.Dispatcher.Invoke(button.End);
        check("после чтения спряталась", false, button.Dispatcher.Invoke(() => button.IsVisible));
        button.Dispatcher.InvokeShutdown();
        second.Join();
        form.Invoke(form.Close);
        thread.Join();

        async Task<bool> SettledAsync()
        {
            await Task.Delay(20);
            return Native.GetAsyncKeyState(1) < 0;
        }

        async Task<string> TakeAsync(Control control, Action select)
        {
            form.Invoke(() =>
            {
                control.Focus();
                select();
            });
            await Task.Delay(300);
            return await form.Invoke(Selection.TakeAsync);
        }
    }

    static async Task PullAsync(int x, int y, int right, int down)
    {
        SetCursorPos(x, y);
        await Task.Delay(100);
        mouse_event(2, 0, 0, 0, 0);
        for (var i = 1; i <= 10; i++)
        {
            await Task.Delay(30);
            SetCursorPos(x + right * i / 10, y + down * i / 10);
        }
        await Task.Delay(60);
        mouse_event(4, 0, 0, 0, 0);
        await Task.Delay(200);
    }

    static async Task Chats(bool shared, Action<string, object, object> check)
    {
        var name = Environment.ProcessPath is { } path ? Path.GetFileNameWithoutExtension(path) : "";
        var kind = shared ? "одно поле на все чаты" : "у каждого чата своё поле";
        var ready = new TaskCompletionSource();
        var sent = 0;
        Form form = null!;
        TextBox first = null!, second = null!;
        Button toFirst = null!, toSecond = null!;
        var thread = new Thread(() =>
        {
            form = new Form { Text = name, StartPosition = FormStartPosition.Manual, Location = new(60, 60), ClientSize = new(800, 500), TopMost = true };
            first = new TextBox { Bounds = new(300, 440, 400, 30), AccessibleName = shared ? "Сообщение" : "Чат А" };
            second = shared ? first : new TextBox { Bounds = first.Bounds, AccessibleName = "Чат Б", Visible = false };
            toFirst = new Button { Bounds = new(10, 20, 150, 40), Text = "А" };
            toSecond = new Button { Bounds = new(10, 80, 150, 40), Text = "Б" };
            toFirst.Click += (_, _) => Show(first, second);
            toSecond.Click += (_, _) => Show(second, first);
            first.KeyDown += (_, press) =>
            {
                if (press.KeyCode != Keys.Enter)
                    return;
                sent++;
                first.Clear();
            };
            second.KeyDown += (_, press) => sent += press.KeyCode == Keys.Enter ? 1 : 0;
            form.Controls.AddRange(shared ? [first, toFirst, toSecond] : [first, second, toFirst, toSecond]);
            form.Shown += (_, _) =>
            {
                first.Focus();
                ready.SetResult();
            };
            Application.Run(form);

            void Show(TextBox next, TextBox old)
            {
                old.Visible = false;
                next.Visible = true;
                next.Focus();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await ready.Task;
        await Task.Delay(500);
        await ClickAsync(first);
        var target = Target.Current(name);
        check($"{kind}: окно на месте", form.Invoke(() => form.Handle), target.Window);
        await target.CheckAsync();
        check($"{kind}: пишет", InsertResult.Done, (await target.InsertAsync("раз", false)).Result);
        check($"{kind}: текст в поле", "раз", await ArrivedAsync(first, "раз"));
        await WatchAsync(target);
        await ClickAsync(first);
        await WatchAsync(target);
        check($"{kind}: правка в том же поле не мешает", InsertResult.Done, (await target.InsertAsync(" два", false)).Result);
        await WatchAsync(target);
        await ClickAsync(toSecond);
        await WatchAsync(target);
        check($"{kind}: чужой чат замечен", InsertResult.ChatChanged, (await target.InsertAsync("MARKER-B", true)).Result);
        check($"{kind}: в чужой чат ничего не попало", shared ? "раз два" : "", Text(second));
        check($"{kind}: Enter не нажат", 0, sent);
        await ClickAsync(second);
        await WatchAsync(target);
        check($"{kind}: щелчок в новое поле понят", true, target.TakeClickElsewhere() is { } click && click.Window == target.Window);
        if (!shared)
        {
            await ClickAsync(toFirst);
            await WatchAsync(target);
            check($"{kind}: вернулся и дописал", InsertResult.Done, (await target.InsertAsync(" три", false)).Result);
            check($"{kind}: всё в своём чате", "раз два три", await ArrivedAsync(first, "раз два три"));
            check($"{kind}: второй чат так и пуст", "", Text(second));
            check($"{kind}: поле ещё с текстом", false, await target.EmptiedAsync());
            keybd_event(0x0D, 0x1C, 0, 0);
            await Task.Delay(30);
            keybd_event(0x0D, 0x1C, 2, 0);
            await WatchAsync(target);
            check($"{kind}: отправленное ушло", "", Text(first));
            check($"{kind}: хвост старого текста не вставлен", InsertResult.Emptied, (await target.InsertAsync(". хвост", false)).Result);
            check($"{kind}: поле осталось пустым", "", Text(first));
            check($"{kind}: Enter замечен, точка не нужна", true, await target.EmptiedAsync());
            check($"{kind}: замечен один раз", false, await target.EmptiedAsync());
            await target.InsertAsync("четыре", false);
            await Task.Delay(1200);
            check($"{kind}: новый текст на месте", false, await target.EmptiedAsync());
            form.Invoke(first.Clear);
            check($"{kind}: отправка мышкой замечена", true, await target.EmptiedAsync());
        }
        form.Invoke(form.Close);
        thread.Join();

        string Text(TextBox box) => form.Invoke(() => box.Text);

        async Task<string> ArrivedAsync(TextBox box, string text)
        {
            for (var i = 0; i < 40 && Text(box) != text; i++)
                await Task.Delay(50);
            return Text(box);
        }

        async Task ClickAsync(Control control)
        {
            var spot = form.Invoke(() => control.PointToScreen(new Point(control.Width / 2, control.Height / 2)));
            SetCursorPos(spot.X, spot.Y);
            await Task.Delay(100);
            mouse_event(2, 0, 0, 0, 0);
            await Task.Delay(60);
            mouse_event(4, 0, 0, 0, 0);
        }
    }

    static async Task WatchAsync(Target target)
    {
        for (var i = 0; i < 8; i++)
        {
            target.Watch();
            await Task.Delay(50);
        }
    }
}
