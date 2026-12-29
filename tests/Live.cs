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
