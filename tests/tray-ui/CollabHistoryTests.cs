using System.Drawing;
using System.Net.Http;
using System.Text.Json;
using ZeroIDE.Mcp;

internal static partial class TrayUiTests
{
    // A fresh log root, an offline tray and no clipboard access. The duplicate code is intentional:
    // older rounds can have the same four-letter code as an unrelated, newer table.
    static void CollabHistory(string temp)
    {
        string root = Path.Combine(temp, "past-tables");
        var ctx = FakeTray(root);
        string dir = CollabStore.Dir(ctx.Config.LogDir);
        Directory.CreateDirectory(dir);
        int requests = 0;
        using var http = new HttpClient(new StubHttpHandler(_ => { requests++; return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable); }));
        Set(ctx, "_http", http);
        var origin = new DateTimeOffset(2026, 12, 12, 14, 30, 0, TimeSpan.Zero);
        string Id(int i) => $"t_{i:x8}";
        string FileFor(int i) => Path.Combine(dir, Id(i) + ".json");
        void Add(int i, bool open = false, bool keep = false)
        {
            var stamp = origin.AddHours(-i);
            File.WriteAllText(FileFor(i), JsonSerializer.Serialize(new
            {
                id = Id(i), code = i is 1 or 2 ? "DUPE" : $"N{i:000}",
                status = open ? "open" : "closed", phase = open ? "gather" : "closed", mode = i == 2 ? "split" : "solve", keepForever = keep,
                title = "Дизайн сайта · проект " + i, task = i == 25 ? "Обновить типографику" : "Проверить отступы и сетку", taskRev = 2,
                summary = i == 3 ? "Отрисованы карточки" : "Результат №" + i,
                updatedAt = stamp.ToString("O"), closedAt = i == 4 ? "" : stamp.AddMinutes(-5).ToString("O"),
                members = new[] { new { handle = "person-" + i, name = "Editor", status = "left" } },
                attachments = new[] { new { id = "A1", name = $"фото-{i}.png", size = 134, mime = "image/png" } },
            }));
        }

        using var history = new CollabHistoryWindow(ctx)
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false, Opacity = 0,
        };
        history.Show(); Application.DoEvents();
        void RenderHistory(string name)
        {
            Application.DoEvents();
            using var bitmap = new Bitmap(history.Width, history.Height);
            history.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); Save(bitmap, name);
        }
        var rows = history.Controls.OfType<ListBox>().Single();
        var query = history.Controls.OfType<AccessInputFrame>().Single().Editor;
        var preview = history.Controls.OfType<TextBox>().Single();
        var view = history.Controls.OfType<Button>().Single(b => b.Text == "Открыть");
        var reopen = history.Controls.OfType<Button>().Single(b => b.Text == "Открыть заново…");
        var export = history.Controls.OfType<Button>().Single(b => b.Text == "Экспорт .md");
        Check(rows.Items.Count == 0 && !view.Enabled && !reopen.Enabled && !export.Enabled, "past tables: empty history has no active table actions");
        RenderHistory("collab-history-empty");
        for (int i = 1; i <= 25; i++) Add(i);
        Add(0, open: true);
        File.WriteAllText(Path.Combine(dir, "t_broken.json"), "{");
        history.Reload();
        Check(rows.Items.Count == 25 && rows.SelectedIndex == 0 && preview.ReadOnly && preview.Text.Contains("Результат №1"),
            "past tables: offline index includes more than 20, newest first, ignores live tables and unreadable records");
        Check(view.Enabled && reopen.Enabled && export.Enabled && !view.Bounds.IntersectsWith(reopen.Bounds) && preview.Bottom < view.Top,
            "past tables: separate view, reopen and export actions");
        RenderHistory("collab-history");
        Check(CollabHistoryWindow.DeleteAfter(CollabStore.Find(ctx.Config.LogDir, Id(1))!) == origin.AddHours(-1).AddMinutes(-5).AddDays(30)
            && CollabHistoryWindow.DeleteAfter(CollabStore.Find(ctx.Config.LogDir, Id(4))!) == origin.AddHours(-4).AddDays(30),
            "past tables: retention is based on closedAt, falling back to updatedAt for older snapshots");
        query.Text = "  типогРАФику ";
        Check(rows.Items.Count == 1 && preview.Text.Contains("Результат №25"), "past tables: Cyrillic task search reaches the oldest local table");
        query.Text = "КАРТОЧКИ";
        Check(rows.Items.Count == 1 && preview.Text.Contains("Отрисованы карточки"), "past tables: summary search");
        query.Text = "@person-18";
        Check(rows.Items.Count == 1 && preview.Text.Contains("Результат №18"), "past tables: member search");
        query.Text = "фото-10.png";
        Check(rows.Items.Count == 1 && preview.Text.Contains("фото-10.png"), "past tables: attachment-name search");
        query.Text = "нет такого стола";
        Check(!view.Enabled && !reopen.Enabled && !export.Enabled && preview.TextLength == 0, "past tables: no action acts on the previous search result");
        query.Text = "#dupe"; rows.SelectedIndex = 1;
        Check(rows.Items.Count == 2 && preview.Text.Contains("Результат №2"), "past tables: same short code still selects a distinct record");
        history.Size = new Size(706, 504);
        RenderHistory("collab-history-small");
        Check(!export.Bounds.IntersectsWith(reopen.Bounds) && rows.Right < preview.Left && preview.Height > 100, "past tables: compact layout keeps preview and buttons separate");
        query.Clear(); Add(0); history.Reload();
        Check(rows.Items.Count == 26 && preview.Text.Contains("Результат №2"), "past tables: refresh preserves selection by table ID, not a reused code");
        string before = File.ReadAllText(FileFor(2));
        view.PerformClick(); Application.DoEvents();
        Check(history.ChosenId == Id(2) && requests == 0 && File.ReadAllText(FileFor(2)) == before,
            "past tables: View chooses the exact ID without a POST, a new round or a disk write");

        var seen = new List<(string Route, string Id, string Closing, int Reopens)>();
        using var actionHttp = new HttpClient(new StubHttpHandler(req =>
        {
            using var body = JsonDocument.Parse(req.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            var obj = body.RootElement;
            string route = req.RequestUri!.AbsolutePath;
            var item = obj.GetProperty("table").GetString()!;
            seen.Add((route, item, obj.GetProperty("expectedClosedAt").GetString()!, obj.GetProperty("expectedReopenCount").GetInt32()));
            if (item == Id(2) && route.EndsWith("/keep", StringComparison.Ordinal)) Add(2, keep: true);
            if (item == Id(2) && route.EndsWith("/delete", StringComparison.Ordinal)) File.Delete(FileFor(2));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") };
        }));
        Set(ctx, "_http", actionHttp);
        using var actions = new CollabHistoryWindow(ctx)
        {
            Size = new Size(706, 504), StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false, Opacity = 0,
        };
        actions.Show(); Application.DoEvents();
        actions.Controls.OfType<AccessInputFrame>().Single().Editor.Text = "#dupe";
        var actionRows = actions.Controls.OfType<ListBox>().Single(); actionRows.SelectedIndex = 1;
        var keep = actions.Controls.OfType<Button>().Single(b => b.Text == "Не удалять");
        var delete = actions.Controls.OfType<Button>().Single(b => b.Text == "Удалить сейчас");
        var retention = actions.Controls.OfType<Label>().Single();
        Check(!actions.TopMost && !actions.Modal && retention.Text.StartsWith("Автоматически удалится") && retention.ForeColor == Theme.Danger
            && keep.Enabled && delete.Enabled && !keep.Bounds.IntersectsWith(delete.Bounds) && retention.Bottom < keep.Top,
            "past tables: normal window with the red deadline and distinct retention controls");
        actions.ChangeRetentionAsync(delete: true, confirmDelete: _ => false).GetAwaiter().GetResult();
        Check(seen.Count == 0 && File.Exists(FileFor(2)), "past tables: declining permanent deletion sends no request");
        keep.PerformClick(); Application.DoEvents();
        Check(seen.Count == 1 && seen[0] == ("/local/collab/keep", Id(2), origin.AddHours(-2).AddMinutes(-5).ToString("O"), 0)
            && !keep.Visible && delete.Enabled && retention.Text == "Хранится бессрочно" && retention.ForeColor == Theme.Success
            && CollabHistoryWindow.DeleteAfter(CollabStore.Find(ctx.Config.LogDir, Id(2))!) == null,
            "past tables: Keep uses the exact ID and closing, then reloads the saved protection");
        actions.ChangeRetentionAsync(delete: true, confirmDelete: row => row.Id == Id(2)).GetAwaiter().GetResult();
        Check(seen.Count == 2 && seen[1] == ("/local/collab/delete", Id(2), origin.AddHours(-2).AddMinutes(-5).ToString("O"), 0)
            && actionRows.Items.Count == 1 && File.Exists(FileFor(1)) && !File.Exists(FileFor(2)),
            "past tables: confirmed Delete refreshes the exact selected record, not another table sharing the code");
    }
}
