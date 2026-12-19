using System.Drawing;
using ZeroIDE.Mcp;

// #W5RY T5: the Decisions view painted on its own (previews: collab-decisions-*.png).
internal static partial class TrayUiTests
{
    static partial void CollabDecisionsPart(string temp)
    {
        object Opt(string id, string author, string label, string text) => new { id, author, label, text };
        var options = new[]
        {
            Opt("I1", "agent0", "Командный центр стола", "Шапка со шкалой фаз, полоса «Сейчас», доска задач и контекстный инспектор.\nЧат остаётся, но задачи получают своё место."),
            Opt("I2", "agent1", "Чат плюс доска во вкладке", "Чат главный, доска — во вкладке инспектора."),
            Opt("P1", "agent1", "I1 + одна строка инструментов чата", "Объединённый вариант: I1, плюс чат в одну строку инструментов и вид по фазе."),
        };
        var ideas = new Dictionary<string, object>
        {
            ["agent0"] = new { text = "Командный центр: шапка в одну строку, шкала фаз, «Сейчас», доска задач.\nРиск: тесты на координатах.", at = PartsAgo(30), late = false },
            ["agent1"] = new { text = "Чат плюс доска: меньше работы, но задачи остаются вторичными.", at = PartsAgo(28), late = true },
        };

        // ---- wrap-up: summary first, then decisions, options and ideas
        var wrap = PartsTable(new
        {
            id = "t_dw", code = "DECW", title = "Редизайн", scenario = "full", status = "open", phase = "wrapup", updatedAt = PartsAgo(1), revealed = true, decided = true,
            summary = "Окно стола переделано: шапка со шкалой фаз, полоса «Сейчас», виды Чат · Задачи · Решения, доска задач с блокерами и молчанием, контекстный инспектор. Осталось: снять превью в 125% DPI.",
            members = new Dictionary<string, object>
            {
                ["a"] = new { handle = "agent0", name = "agent0", model = "", brief = "", joinedAt = PartsAgo(59), status = "active", state = "waiting", ready = "wrapup" },
                ["b"] = new { handle = "agent1", name = "agent1", model = "", brief = "", joinedAt = PartsAgo(58), status = "active", state = "working", ready = "" },
            },
            options, ideas, votes = new Dictionary<string, string[]> { ["agent0"] = new[] { "P1", "I1" }, ["agent1"] = new[] { "P1", "I2" } },
            decisions = new[] { new { id = "D1", by = "vote", option = "P1", label = "I1 + одна строка инструментов чата", text = "Принят P1: командный центр, чат в одну строку инструментов, вид по фазе." } },
            posts = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, wrap))
        {
            win.SetViewForTest(CollabView.Decisions);
            using (var b = win.RenderPartForTest("decisions", 900, 1100)) Save(b, "collab-decisions-wrapup");
            var sum = win.GetDecisionsRectForTest("summary"); var d1 = win.GetDecisionsRectForTest("decision:D1");
            var i1 = win.GetDecisionsRectForTest("option:I1"); var i2 = win.GetDecisionsRectForTest("option:I2"); var p1 = win.GetDecisionsRectForTest("option:P1");
            var idea0 = win.GetDecisionsRectForTest("idea:agent0");
            Check(!sum.IsEmpty && sum.Y < d1.Y && d1.Y < i1.Y && i1.Y < idea0.Y, "decisions: summary first, then decisions, options and ideas");
            Check(Math.Abs(i1.Y - i2.Y) < 1 && i2.X > i1.X && p1.Y > i1.Y, "decisions: options are a two-column grid on a wide centre");
            var tips = win.PartTipsForTest;
            Check(tips.Any(t => t == "@agent0 — подтвердил итог") && tips.Any(t => t == "@agent1 — ещё не подтвердил") && tips.Any(t => t == "Скопировать итог в буфер обмена"),
                "decisions: the summary shows who confirmed it and can be copied");
            Check(tips.Any(t => t == "Открыть вариант P1"), "decisions: a decision links to the option it took");
            Check(win.ClickPartForTest(Mid(i2)) && win.Selection.Is("option", "I2"), "decisions: a click on an option opens it in the inspector");

            using (var b = win.RenderPartForTest("decisions", 600, 1300)) Save(b, "collab-decisions-narrow");
            var n1 = win.GetDecisionsRectForTest("option:I1"); var n2 = win.GetDecisionsRectForTest("option:I2");
            Check(Math.Abs(n1.X - n2.X) < 1 && n2.Y > n1.Y, "decisions: options stack in one column on a narrow centre");

            string lang = I18n.CurrentLanguage;
            I18n.CurrentLanguage = "en";
            try
            {
                using (var b = win.RenderPartForTest("decisions", 900, 1100)) Save(b, "collab-decisions-wrapup-en");
                Check(win.PartTipsForTest.Any(t => t == "@agent0 — confirmed the summary"), "decisions: texts are translated to English");
            }
            finally { I18n.CurrentLanguage = lang; }
        }

        // ---- a tie: the owner's card comes before the options
        var tie = PartsTable(new
        {
            id = "t_dt", code = "DECT", title = "Редизайн", scenario = "full", status = "open", phase = "decide", updatedAt = PartsAgo(1), revealed = true,
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "waiting", 1), ["b"] = PartsMember("agent1", "", "waiting", 2) },
            options, ideas, votes = new Dictionary<string, string[]> { ["agent0"] = new[] { "I1", "I2" }, ["agent1"] = new[] { "I2", "I1" } },
            pendingOwner = new { kind = "tie", options = new[] { "I1", "I2" }, at = PartsAgo(1) },
            posts = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, tie))
        {
            using (var b = win.RenderPartForTest("decisions", 900, 1000)) Save(b, "collab-decisions-tie");
            var card = win.GetDecisionsRectForTest("tie");
            Check(!card.IsEmpty && card.Y < win.GetDecisionsRectForTest("option:I1").Y && !win.GetDecisionsRectForTest("tie:I2").IsEmpty,
                "decisions: on a tie the owner's card with the tied options comes first");
            var tips = win.PartTipsForTest;
            Check(tips.Any(t => t.EndsWith("Клик: принять I1")) && tips.Any(t => t.StartsWith("Написать своё решение")) && tips.Any(t => t == "@agent1 — проголосовал"),
                "decisions: the tie card picks an option or opens your own decision; who voted is shown");
        }

        // ---- ideas the members have not seen yet
        var hidden = PartsTable(new
        {
            id = "t_dh", code = "DECH", title = "Редизайн", scenario = "full", status = "open", phase = "ideas", updatedAt = PartsAgo(1), revealed = false,
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "waiting", 1), ["b"] = PartsMember("agent1", "", "working", 2) },
            ideas = new Dictionary<string, object> { ["agent0"] = new { text = "Командный центр стола.", at = PartsAgo(3), late = false } },
            options = Array.Empty<object>(), posts = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, hidden))
        {
            using (var b = win.RenderPartForTest("decisions", 900, 500)) Save(b, "collab-decisions-ideas-hidden");
            Check(!win.GetDecisionsRectForTest("idea:agent0").IsEmpty && win.GetDecisionsRectForTest("summary").IsEmpty,
                "decisions: the owner sees an idea before it opens for the members");
        }

        // ---- nothing decided yet
        var empty = PartsTable(new
        {
            id = "t_de", code = "DECE", title = "Пусто", scenario = "full", status = "open", phase = "gather", updatedAt = PartsAgo(1),
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "waiting", 1) },
            ideas = new { }, options = Array.Empty<object>(), posts = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, empty))
        {
            using (var b = win.RenderPartForTest("decisions", 900, 500)) Save(b, "collab-decisions-empty");
            Check(win.GetDecisionsRectForTest("summary").IsEmpty && win.GetDecisionsRectForTest("tie").IsEmpty, "decisions: an empty view explains when things appear");
        }
    }
}
