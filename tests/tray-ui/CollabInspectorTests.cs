using System.Drawing;
using ZeroIDE.Mcp;

// #W5RY T6: the members rail and the context inspector painted on their own (previews: collab-rail-*.png, collab-inspector-*.png).
internal static partial class TrayUiTests
{
    static partial void CollabSidePart(string temp)
    {
        var work = PartsTable(PartsWorkSpec());

        // ---- facts the rail shows
        Check(CollabTableWindow.CurrentTaskOf(work, "agent1")?.Id == "T6" && CollabTableWindow.CurrentTaskOf(work, "agent0")?.Id == "T2",
            "rail: a member's current task is the one in progress first, then the one in review");
        var stepLimited = work.Members[0] with { State = "step_limit" };
        Check(CollabTableWindow.RailState(stepLimited).Text == "лимит шагов" && CollabTableWindow.RailState(stepLimited).Color == Theme.Danger
            && CollabTableWindow.RailState(work.Members[1]).Text == "молчит 7 мин",
            "rail: a step limit from the server is a Danger state; silence is said in minutes");
        var ideasPhase = PartsTable(new
        {
            id = "t_ip", code = "IDEP", title = "Идеи", scenario = "full", status = "open", phase = "ideas", updatedAt = PartsAgo(1), waitingFor = new[] { "@agent1" },
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "waiting", 1), ["b"] = PartsMember("agent1", "", "working", 2) },
            posts = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        Check(CollabTableWindow.TableWaitsFor(ideasPhase, "agent1") && !CollabTableWindow.TableWaitsFor(ideasPhase, "agent0")
            && !work.Members.Any(m => CollabTableWindow.TableWaitsFor(work, m.Handle)),
            "rail: «table waits» marks only the member the phase waits for, not owners of unfinished tasks");

        using (var win = PartsWindow(temp, work))
        {
            // ---- rail, full
            win.SetViewForTest(CollabView.Tasks);
            using (var b = win.RenderPartForTest("rail", 250, 680)) Save(b, "collab-rail");
            var a0 = win.GetRailCardRectForTest("agent0");
            Check(!a0.IsEmpty && !win.GetRailCardRectForTest("agent1").IsEmpty && !win.GetRailCardRectForTest("linear").IsEmpty, "rail: one card per member");
            var tips = win.PartTipsForTest;
            Check(tips.Any(t => t.StartsWith("T2 «Каркас") && t.Contains("Клик: подробности задачи справа")) && tips.Any(t => t.Contains("Точка восстановления: T2")),
                "rail: the current task chip and the restore point are in the tooltips");

            // click in the Tasks view: the member in the inspector and the board filtered by them; again — both off
            Check(win.ClickPartForTest(new PointF(a0.X + 30, a0.Y + 20)) && win.Selection.Is("member", "agent0") && win.BoardMemberForTest == "agent0",
                "rail: a click in the Tasks view selects the member and filters the board by them");
            using (var b = win.RenderPartForTest("rail", 250, 680)) { }
            Check(win.ClickPartForTest(new PointF(a0.X + 30, a0.Y + 20)) && win.Selection.IsNone && win.BoardMemberForTest == "",
                "rail: a second click clears the selection and the board filter");

            // the task chip opens the task
            using (var b = win.RenderPartForTest("rail", 250, 680)) { }
            var chip = win.TipRectForTest(t => t.StartsWith("T2 «Каркас"));
            Check(!chip.IsEmpty && win.ClickPartForTest(Mid(chip)) && win.Selection.Is("task", "T2"), "rail: the current task chip opens the task in the inspector");

            // click in the Chat view filters the chat
            win.SetViewForTest(CollabView.Chat);
            win.ClearSelectionForTest();
            using (var b = win.RenderPartForTest("rail", 250, 680)) { }
            Check(win.ClickPartForTest(new PointF(a0.X + 30, a0.Y + 20)) && win.MemberFilterForTest == "agent0" && win.View == CollabView.Chat,
                "rail: a click in the Chat view filters the chat by the member");
            using (var b = win.RenderPartForTest("rail", 250, 680)) { }
            win.ClickPartForTest(new PointF(a0.X + 30, a0.Y + 20));
            Check(win.MemberFilterForTest == "" && win.Selection.IsNone, "rail: a second click in the Chat view clears the chat filter");

            // compact rail
            using (var b = win.RenderPartForTest("rail-compact", 72, 520)) Save(b, "collab-rail-compact");
            Check(!win.GetRailCardRectForTest("linear").IsEmpty && win.PartTipsForTest.Any(t => t.StartsWith("@agent1") && t.Contains("молчит 7 мин")),
                "rail: the compact rail keeps every member with the state in the tooltip");

            // ---- right column: the task checklist (nothing selected)
            win.ClearSelectionForTest();
            using (var b = win.RenderPartForTest("inspector", 316, 820)) Save(b, "collab-inspector-overview");
            tips = win.PartTipsForTest;
            Check(tips.Any(t => t.StartsWith(CollabMode.UsageDisclaimer)) && tips.Any(t => t == "Открыть доску задач"),
                "right column: the usage line has the caveat in full in its tooltip; «Board» is in the head");
            Check(!win.GetChecklistRowRectForTest("T2").IsEmpty && !win.GetChecklistRowRectForTest("T5").IsEmpty && win.GetChecklistRowRectForTest("T7").IsEmpty,
                "right column: the checklist lists the live subtasks; dropped ones are folded");
            Check(tips.Any(t => t.StartsWith("T5 «") && t.Contains("Блокер: ")), "right column: a blocked task says its blocker in the tooltip");
            var t5 = win.GetChecklistRowRectForTest("T5");
            Check(win.ClickPartForTest(Mid(t5)) && win.Selection.Is("task", "T5"), "right column: a click on a task opens its details in place");
            win.ClearSelectionForTest();
            using (var b = win.RenderPartForTest("inspector", 316, 820)) { }
            var board = win.TipRectForTest(t => t == "Открыть доску задач");
            Check(win.ClickPartForTest(Mid(board)) && win.View == CollabView.Tasks, "right column: «Board» opens the board over the chat");
            using (var b = win.RenderPartForTest("inspector", 316, 820)) Save(b, "collab-inspector-board-open");
            var boardOff = win.TipRectForTest(t => t == "Закрыть доску");
            Check(win.ClickPartForTest(Mid(boardOff)) && win.View == CollabView.Chat, "right column: «Board» again closes it");
            using (var b = win.RenderPartForTest("inspector", 316, 820)) { }
            var dline = win.TipRectForTest(t => t.StartsWith("D1 — "));
            Check(!dline.IsEmpty && win.ClickPartForTest(Mid(dline)) && win.View == CollabView.Decisions, "right column: the decision line opens all options and ideas over the chat");
            win.SetViewForTest(CollabView.Tasks);

            // ---- inspector: a blocked task
            win.SelectForTest("task", "T5");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) Save(b, "collab-inspector-task-blocked");
            tips = win.PartTipsForTest;
            Check(tips.Any(t => t.StartsWith("tray/CollabWindow.Decisions.cs") && t.Contains("скопировать путь")) && tips.Any(t => t == "Только сообщения по T5")
                && tips.Any(t => t.StartsWith("T1 «Разрез")) && tips.Any(t => t.Contains("нет доступа к _tools")),
                "inspector: a task shows its files to copy, its dependency, its progress posts and «Show in chat»");
            var back = win.TipRectForTest(t => t.StartsWith("Назад к задачам"));
            var dep = win.TipRectForTest(t => t.StartsWith("T1 «Разрез"));
            Check(win.ClickPartForTest(Mid(dep)) && win.Selection.Is("task", "T1"), "inspector: a dependency row opens that task");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) { }
            var waiting = win.TipRectForTest(t => t.StartsWith("T2 «Каркас"));
            Check(!waiting.IsEmpty, "inspector: a task lists the tasks waiting for it");
            win.SelectForTest("task", "T5");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) { }
            var inChat = win.TipRectForTest(t => t == "Только сообщения по T5");
            Check(win.ClickPartForTest(Mid(inChat)) && win.TaskFilterForTest == "T5" && win.View == CollabView.Chat, "inspector: «Show in chat» opens the chat filtered to the task");
            win.ShowTaskInFeedForTest("");
            Check(!back.IsEmpty, "inspector: a selection has a way back to the overview");

            // ---- inspector: a member
            win.SelectForTest("member", "agent1");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) Save(b, "collab-inspector-member");
            var write = win.TipRectForTest(t => t == "Сообщение @agent1");
            Check(!write.IsEmpty && win.ClickPartForTest(Mid(write)) && win.GetDraftStateForTest().To == "agent1",
                "inspector: «Write» on a member addresses the composer to them");
            win.SetDraftForTest("", "");

            // ---- inspector: a post with its reply chain
            win.SelectForTest("post", "5");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) Save(b, "collab-inspector-post");
            var parent = win.TipRectForTest(t => t == "Открыть это сообщение");
            Check(!parent.IsEmpty && win.ClickPartForTest(Mid(parent)) && win.Selection.Is("post", "4"), "inspector: a post shows the message it answers, and that one opens on click");
            using (var b = win.RenderPartForTest("inspector", 340, 820)) { }
            back = win.TipRectForTest(t => t.StartsWith("Назад к задачам"));
            Check(win.ClickPartForTest(Mid(back)) && win.Selection.IsNone, "inspector: «← Tasks» goes back to the checklist");

            // over the chat (narrow window): × closes the panel, «← Overview» shows the overview and keeps the panel open
            win.SetInspectorOverlayForTest(true, false);
            win.SelectForTest("task", "T2");
            using (var b = win.RenderPartForTest("inspector", 340, 600)) Save(b, "collab-inspector-overlay");
            var overlayBack = win.TipRectForTest(t => t.StartsWith("Назад к задачам"));
            Check(win.ClickPartForTest(Mid(overlayBack)) && win.Selection.IsNone && win.OverlayOpenForTest, "inspector over the chat: «← Tasks» shows the checklist and keeps the panel open");
            using (var b = win.RenderPartForTest("inspector", 340, 600)) { }
            var close = win.TipRectForTest(t => t == "Закрыть панель (Esc)");
            Check(!close.IsEmpty && win.ClickPartForTest(Mid(close)) && !win.OverlayOpenForTest && win.Selection.IsNone, "inspector over the chat: × closes the panel");
            win.SetInspectorOverlayForTest(false, false);
            Check(win.AvatarText("agent0") != win.AvatarText("agent1"), "avatars: agent0 and agent1 get different letters");

            string lang = I18n.CurrentLanguage;
            I18n.CurrentLanguage = "en";
            try
            {
                win.SelectForTest("task", "T2");
                using (var b = win.RenderPartForTest("inspector", 340, 820)) Save(b, "collab-inspector-task-en");
                Check(win.PartTipsForTest.Any(t => t == "Only the messages about T2"), "inspector: texts are translated to English");
            }
            finally { I18n.CurrentLanguage = lang; }
        }

        // ---- inspector: an option on a tie
        var tie = PartsTable(new
        {
            id = "t_tie", code = "TIE2", title = "Редизайн", scenario = "full", status = "open", phase = "decide", updatedAt = PartsAgo(1), revealed = true,
            members = new Dictionary<string, object> { ["a"] = PartsMember("agent0", "", "waiting", 1), ["b"] = PartsMember("agent1", "", "waiting", 2) },
            options = new[]
            {
                new { id = "I1", author = "agent0", label = "Командный центр", text = "Шапка со шкалой фаз, доска задач и инспектор." },
                new { id = "I2", author = "agent1", label = "Чат плюс доска", text = "Чат остаётся главным, доска во вкладке." },
            },
            votes = new Dictionary<string, string[]> { ["agent0"] = new[] { "I1", "I2" }, ["agent1"] = new[] { "I2", "I1" } },
            pendingOwner = new { kind = "tie", options = new[] { "I1", "I2" }, at = PartsAgo(1) },
            posts = Array.Empty<object>(), ideas = new { }, tasks = Array.Empty<object>(),
        });
        using (var win = PartsWindow(temp, tie))
        {
            win.SelectForTest("option", "I2");
            using (var b = win.RenderPartForTest("inspector", 340, 600)) Save(b, "collab-inspector-option-tie");
            Check(win.PartTipsForTest.Any(t => t.StartsWith("Агенты не договорились")), "inspector: an option on a tie has the owner's «Pick» button");
        }
    }
}
