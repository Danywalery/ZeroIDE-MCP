using System.Drawing;
using System.Text.Json;
using ZeroIDE.Mcp;

// #W5RY: parts of the table window painted on their own, before and after the frame shows them —
// the task board (T4) here; the Decisions view (T5) and the members rail + inspector (T6) in their own files.
// Previews go to the captures folder as collab-board-*.png.
internal static partial class TrayUiTests
{
    static partial void CollabDecisionsPart(string temp);
    static partial void CollabSidePart(string temp);

    static void CollabParts(string temp)
    {
        CollabBoardPart(temp);
        CollabDecisionsPart(temp);
        CollabSidePart(temp);
        CollabPartsAtDpi(temp);
    }

    /// <summary>Every part at 150% text (fonts grow, the layout stays in pixels): previews collab-*-dpi150.png.</summary>
    static void CollabPartsAtDpi(string temp)
    {
        var work = PartsTable(PartsWorkSpec());
        using var win = PartsWindow(temp, work);
        foreach (var dpi in new[] { 120f, 144f })
        {
            string pct = dpi == 120f ? "125" : "150";
            using (var b = win.RenderPartForTest("board", 1100, 700, dpi)) Save(b, "collab-board-dpi" + pct);
            using (var b = win.RenderPartForTest("rail", 250, 520, dpi)) Save(b, "collab-rail-dpi" + pct);
            using (var b = win.RenderPartForTest("rail-compact", 72, 520, dpi)) Save(b, "collab-rail-compact-dpi" + pct);
            win.ClearSelectionForTest();
            using (var b = win.RenderPartForTest("inspector", 340, 820, dpi)) Save(b, "collab-inspector-overview-dpi" + pct);
            win.SelectForTest("task", "T5");
            using (var b = win.RenderPartForTest("inspector", 340, 820, dpi)) Save(b, "collab-inspector-task-dpi" + pct);
            win.SelectForTest("member", "agent1");
            using (var b = win.RenderPartForTest("inspector", 340, 820, dpi)) Save(b, "collab-inspector-member-dpi" + pct);
            win.ClearSelectionForTest();
            using (var b = win.RenderPartForTest("decisions", 900, 700, dpi)) Save(b, "collab-decisions-dpi" + pct);
        }
        Check(true, "parts at 125% and 150% text are rendered for review");
    }

    internal static CollabTable PartsTable(object spec) { using var d = JsonDocument.Parse(JsonSerializer.Serialize(spec)); return CollabTable.Parse(d.RootElement); }
    internal static string PartsAgo(int min) => DateTime.UtcNow.AddMinutes(-min).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

    internal static object PartsMember(string h, string model, string state, int joined, string brief = "Редизайн окна стола", string status = "active", int quietSec = 0, string checkpoint = "") =>
        new { key = "actor_tok_" + h, handle = h, name = h, model, brief, joinedAt = PartsAgo(60 - joined), lastSeenAt = PartsAgo(1), lastCallAt = PartsAgo(1),
              status, state, quietSec, checkpoint, stats = new { calls = 20, toolCalls = 40, posts = 6, chars = 30000, estTokens = 9000.0 } };

    /// <summary>A joint-solution table in the Work phase with every kind of task card.</summary>
    internal static object PartsWorkSpec(string scenario = "full")
    {
        int seq = 0;
        object P(string from, string type, string text, string? task = null, string? to = null, int ago = 3, int replyTo = 0) =>
            new { seq = ++seq, ts = PartsAgo(ago), from, type, text, task, to, replyTo };
        object K(string id, string title, string status, string? owner, string[] files, string[] deps, string progress = "", string result = "",
                 bool early = false, string handoffFrom = "", object[]? notes = null, string detail = "") =>
            new { id, title, detail, files, deps, status, owner, progress, result, early, handoffFrom, notes = notes ?? Array.Empty<object>() };
        return new
        {
            id = "t_w5ry", code = "W5RY", title = "Редизайн окна стола", task = "Сделать удобный редизайн окна стола: задачи, решения и что нужно от владельца на виду.",
            scenario, mode = scenario == "split" ? "split" : "solve", ideasMode = "full", maxRounds = 2, status = "open", phase = "work", updatedAt = PartsAgo(1), revealed = true, decided = true,
            members = new Dictionary<string, object>
            {
                ["a"] = PartsMember("agent0", "Claude Opus", "working", 1, checkpoint: "T2: шапка и шкала фаз готовы"),
                ["b"] = PartsMember("agent1", "Claude Opus", "quiet", 2, quietSec: 420),
                ["c"] = PartsMember("linear", "GPT-5", "working", 3),
            },
            tasks = new[]
            {
                K("T1", "Разрез CollabWindow.cs на partial + контракт", "done", "agent0", new[] { "tray/CollabWindow.cs", "tray/CollabWindow.Ui.cs" }, Array.Empty<string>(),
                    result: "4 файла, сборка 0/0, 52/52"),
                K("T2", "Каркас, шапка со шкалой фаз, полоса «Сейчас», виды", "claimed", "agent0", new[] { "tray/CollabWindow.cs", "tray/CollabWindow.Feed.cs", "tray/CollabWindow.Ui.cs" },
                    new[] { "T1" }, progress: "шапка и шкала фаз готовы, делаю «Сейчас»", detail: "Шапка в одну строку, шкала фаз, меню ⋯, полоса «Сейчас»."),
                K("T3", "Матрица превью, адаптеры хуков и документация", "open", null, new[] { "tests/tray-ui/CollabTests.cs", "docs/COLLAB_MODE.md" }, new[] { "T2", "T4" }),
                K("T4", "Вид «Задачи»: доска и список на узком центре", "review", "agent1", new[] { "tray/CollabWindow.Board.cs" }, new[] { "T1" },
                    progress: "доска готова, жду ревью",
                    notes: new object[] { new { by = "agent0", text = "Проверь рамку блокера на узком центре", at = PartsAgo(4) } }),
                K("T5", "Вид «Решения»: идеи, варианты, голоса", "claimed", "linear", new[] { "tray/CollabWindow.Decisions.cs" }, new[] { "T1" }, early: true),
                K("T6", "Участники и контекстный инспектор", "claimed", "agent1", new[] { "tray/CollabWindow.Rail.cs", "tray/CollabWindow.Inspector.cs" }, new[] { "T1" },
                    progress: "рейл готов", handoffFrom: "linear"),
                K("T7", "Старый инспектор с вкладками", "dropped", null, Array.Empty<string>(), Array.Empty<string>()),
            },
            posts = new[]
            {
                P("agent0", "submit", "T1 готова: 4 файла, сборка 0/0", task: "T1", ago: 30),
                P("agent0", "progress", "шапка и шкала фаз готовы, делаю «Сейчас»", task: "T2", ago: 6),
                P("linear", "blocker", "Не собирается: нет доступа к _tools\\dotnet. Нужна помощь владельца.", task: "T5", ago: 4),
                P("agent1", "submit", "T4: доска готова, жду ревью", task: "T4", ago: 3),
                P("owner", "owner", "Главное — чтобы задачи было видно сразу.", ago: 2, replyTo: 4),
            },
            notes = new Dictionary<string, object> { ["contract"] = new { text = "CollabView, CollabSel, SelectItem, partial void точки входа", by = "agent0", at = PartsAgo(20) } },
            ideas = new { }, options = Array.Empty<object>(), decisions = new[] { new { id = "D1", by = "vote", option = "P2", label = "Командный центр", text = "Шапка со шкалой фаз, «Сейчас», виды Чат · Задачи · Решения." } },
        };
    }

    static CollabTableWindow PartsWindow(string temp, CollabTable t)
    {
        string root = Path.Combine(temp, "collab-parts");
        Directory.CreateDirectory(Path.Combine(root, "logs", "collab"));
        var win = new CollabTableWindow(FakeTray(root), t.Id);
        win.SetTableForPreview(t);
        return win;
    }

    static PointF Mid(RectangleF r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    static void CollabBoardPart(string temp)
    {
        var work = PartsTable(PartsWorkSpec());
        var t2 = work.Tasks.First(k => k.Id == "T2");
        var t3 = work.Tasks.First(k => k.Id == "T3");
        var t5 = work.Tasks.First(k => k.Id == "T5");
        var t6 = work.Tasks.First(k => k.Id == "T6");
        Check(CollabTableWindow.TaskBlocked(work, t5) && !CollabTableWindow.TaskBlocked(work, t2), "board: a task whose latest post is a BLOCKER is blocked, others are not");
        Check(CollabTableWindow.TaskOwnerQuiet(work, t6) && !CollabTableWindow.TaskOwnerQuiet(work, t2), "board: a task in progress whose owner went quiet is flagged");
        Check(CollabTableWindow.UnmetDeps(work, t3).SequenceEqual(new[] { "T2", "T4" }) && CollabTableWindow.UnmetDeps(work, t2).Count == 0, "board: unmet dependencies are the ones not done yet");

        using (var win = PartsWindow(temp, work))
        {
            win.SetViewForTest(CollabView.Tasks);
            using (var b = win.RenderPartForTest("board", 1100, 660)) Save(b, "collab-board-columns");
            var r1 = win.GetBoardCardRectForTest("T1"); var r2 = win.GetBoardCardRectForTest("T2");
            var r3 = win.GetBoardCardRectForTest("T3"); var r4 = win.GetBoardCardRectForTest("T4");
            Check(!win.BoardIsListForTest && !r1.IsEmpty && r3.X < r2.X && r2.X < r4.X && r4.X < r1.X,
                "board: four columns in order free · in progress · in review · done");
            Check(win.GetBoardCardRectForTest("T7").IsEmpty, "board: dropped tasks are folded below the columns");
            var tips = win.PartTipsForTest;
            Check(tips.Any(t => t.Contains("Ждёт T2, T4")) && tips.Any(t => t.StartsWith("Файлы:") && t.Contains("tray/CollabWindow.Board.cs"))
                && tips.Any(t => t.StartsWith("Заметки:") && t.Contains("рамку блокера")) && tips.Any(t => t.Contains("Передана от @linear"))
                && tips.Any(t => t.Contains("Взята до готовности зависимостей")),
                "board: card chips explain waiting dependencies, files, notes, hand-off and an early start");

            // a click on a card selects the task for the inspector
            Check(win.ClickPartForTest(Mid(r4)) && win.Selection.Is("task", "T4"), "board: a click on a card selects that task for the inspector");

            // hovering a card highlights related cards (painted without errors) and the selected one stays selected
            win.SetMouseForTest(Mid(r2));
            using (var b = win.RenderPartForTest("board", 1100, 660)) Save(b, "collab-board-hover");
            Check(win.Selection.Is("task", "T4"), "board: hovering another card keeps the selection");

            // filter by member
            win.SetBoardMemberForTest("agent0");
            win.SetMouseForTest(new PointF(-1, -1));
            using (var b = win.RenderPartForTest("board", 1100, 660)) Save(b, "collab-board-member");
            Check(!win.GetBoardCardRectForTest("T2").IsEmpty && win.GetBoardCardRectForTest("T5").IsEmpty && win.GetBoardCardRectForTest("T3").IsEmpty,
                "board: the member filter shows only that member's tasks");
            Check(win.PartTipsForTest.Any(t => t == "Показать задачи всех"), "board: the member filter can be cleared");
            win.SetBoardMemberForTest("");

            // dropped section opens
            win.SetBoardDroppedOpenForTest(true);
            using (var b = win.RenderPartForTest("board", 1100, 900)) Save(b, "collab-board-dropped");
            Check(!win.GetBoardCardRectForTest("T7").IsEmpty, "board: the dropped section opens on click");
            win.SetBoardDroppedOpenForTest(false);

            // a narrow centre turns the columns into a grouped list
            using (var b = win.RenderPartForTest("board", 600, 900)) Save(b, "collab-board-list");
            var l3 = win.GetBoardCardRectForTest("T3"); var l2 = win.GetBoardCardRectForTest("T2");
            Check(win.BoardIsListForTest && Math.Abs(l3.X - l2.X) < 1 && l3.Y < l2.Y, "board: a narrow centre shows a grouped list, free tasks first");

            // 4 columns need ~165 px each: a 1280 px window (centre ≈ 650 px) gets the list, 3 columns of split work fit in 600
            using (var b = win.RenderPartForTest("board", 680, 900)) { }
            Check(win.BoardIsListForTest, "board: four columns narrower than ~165 px turn into the list (centre of a 1280 px window)");
            using (var b = win.RenderPartForTest("board", 760, 900)) { }
            Check(!win.BoardIsListForTest, "board: a 760 px centre keeps four columns");

            // English
            string lang = I18n.CurrentLanguage;
            I18n.CurrentLanguage = "en";
            try
            {
                using (var b = win.RenderPartForTest("board", 1100, 660)) Save(b, "collab-board-columns-en");
                Check(win.PartTipsForTest.Any(t => t.Contains("Waits for T2, T4")), "board: texts are translated to English");
            }
            finally { I18n.CurrentLanguage = lang; }
        }

        // split work: three columns, «in review» counts as in progress
        var split = PartsTable(PartsWorkSpec("split"));
        using (var win = PartsWindow(temp, split))
        {
            using (var b = win.RenderPartForTest("board", 1100, 660)) Save(b, "collab-board-split");
            var s4 = win.GetBoardCardRectForTest("T4"); var s2 = win.GetBoardCardRectForTest("T2"); var s1 = win.GetBoardCardRectForTest("T1");
            Check(split.IsSplit && Math.Abs(s4.X - s2.X) < 1 && s2.X < s1.X, "board: split work has three columns and a part in review stays in progress");
        }

        // an empty board explains when tasks appear
        var empty = PartsTable(new
        {
            id = "t_e", code = "EMPT", title = "Пусто", scenario = "full", status = "open", phase = "discuss", updatedAt = PartsAgo(1),
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "working", 1) },
            tasks = Array.Empty<object>(), posts = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, empty))
        {
            using (var b = win.RenderPartForTest("board", 900, 500)) Save(b, "collab-board-empty");
            Check(win.GetBoardCardRectForTest("T1").IsEmpty && !win.BoardIsListForTest, "board: an empty board paints its explanation without cards");
        }
    }
}
