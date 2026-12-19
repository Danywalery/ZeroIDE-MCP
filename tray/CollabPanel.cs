namespace ZeroIDE.Mcp;

// The tray panel in table mode (docs/COLLAB_MODE.md §6.4). While a table is open and the mode is on, the whole panel is
// the table: the header shows the code and the phase, the body shows the phase track with whom the table waits for,
// the members, a block for the current phase and a line for the owner's messages; the footer opens the table window,
// copies the phrase for the chats and closes the table. The table button in the header lets the owner glance at the
// ordinary panel and come back. The state comes from the server's table file, read on every refresh tick.
internal sealed partial class TrayPopupForm
{
    /// <summary>The owner is looking at the ordinary panel while a table is open (kept for the tray session).</summary>
    internal static bool CollabShowNormal;
    static string? collabOpenPost, collabOpenTask;
    static bool collabSummaryOpen;
    static string collabTarget = "";
    CollabTable? _table, _collabPreview, _lastClosedTable;
    static string _hiddenTableRound = "";
    float _collabBodyH = 300f;
    string _collabMeasureKey = "";

    bool CollabActive => _mode == "panel" && CollabSwitch.Enabled && _table is { IsOpen: true } && !CollabShowNormal;

    void RefreshCollab()
    {
        if (!CollabSwitch.Enabled) { _table = _lastClosedTable = null; return; }
        if (_collabPreview != null) { SetCollabTableForPreview(_collabPreview); return; }
        // Do not turn a finished table back into a live composer. Keep the result reachable
        // on the ordinary panel, even if nobody had the panel open when the agents finished.
        var tables = CollabStore.All(_ctx.Config.LogDir);
        _table = tables.Where(t => t.IsOpen).MaxBy(t => t.UpdatedAt, StringComparer.Ordinal);
        _lastClosedTable = tables.Where(t => !t.IsOpen).MaxBy(t => t.ClosedAt.Length > 0 ? t.ClosedAt : t.UpdatedAt, StringComparer.Ordinal);
    }

    /// <summary>Previews and tests draw this table instead of the files.</summary>
    internal void SetCollabTableForPreview(CollabTable? table)
    {
        _collabPreview = table;
        _table = table is { IsOpen: true } ? table : null;
        _lastClosedTable = table is { IsOpen: false } ? table : null;
        _collabMeasureKey = "";
    }

    // Hiding the card lasts for this tray session and this round only. The history is untouched.
    static string RoundKey(CollabTable t) => t.Id + ":" + t.ReopenCount;
    float ClosedTableHeight => CollabSwitch.Enabled && _table == null && _lastClosedTable is { } t
        && RoundKey(t) != _hiddenTableRound ? 84f : 0f;

    float DrawClosedTable(Graphics g, float y)
    {
        if (_lastClosedTable is not { } t || ClosedTableHeight == 0) return y;
        var card = new RectangleF(14, y, PanelWidth - 28, 72);
        Theme.DrawCard(g, card, border: Theme.WithAlpha(Theme.Teal, 82));
        var hide = new RectangleF(card.Right - 38, y + 19, 32, 34);
        var open = new RectangleF(hide.Left - 100, y + 18, 94, 36);
        string title = I18n.Format("Table #{0} closed", "Стол #{0} закрыт", t.Code);
        string excerpt = (string.IsNullOrWhiteSpace(t.Summary) ? t.Title : t.Summary).ReplaceLineEndings(" ").Trim();
        Theme.DrawIcon(g, IconKind.History, new RectangleF(28, y + 25, 20, 20), Theme.Teal, 1.8f);
        float width = open.Left - 66;
        Theme.DrawText(g, title, PanelTypography.Get(14f, true), TextPri, new RectangleF(58, y + 12, width, 22));
        Theme.DrawText(g, excerpt, PanelTypography.Get(12.5f), TextSec, new RectangleF(58, y + 36, width, 22));
        Theme.DrawButton(g, open, I18n.T("Open", "Открыть"), ButtonKind.Secondary,
            open.Contains(BodyMousePos) ? ButtonState.Hover : ButtonState.Normal, PanelTypography.Get(13f, true));
        Theme.DrawIcon(g, IconKind.Close, RectangleF.Inflate(hide, -9, -10), hide.Contains(BodyMousePos) ? TextPri : TextSec);
        _tips.Add((open, title + " · " + I18n.T("Read the feed and summary", "Открыть ленту и итог")));
        _hits.Add((open, () => { Close(); _ctx.OpenCollabWindow(t.Id); }));
        _tips.Add((hide, I18n.T("Hide until the tray restarts. The table stays in history.", "Скрыть до перезапуска трея. Стол останется в истории.")));
        _hits.Add((hide, () => ChangeView(() => _hiddenTableRound = RoundKey(t))));
        return y + ClosedTableHeight;
    }

    void CollabView(Action change) { change(); _collabMeasureKey = ""; ReflowPanel(); Invalidate(); }

    // Fire and forget: the answer comes back as a line under the message field, the file brings the new state.
    void CollabAction(string route, object body, string done = "")
    {
        _composerFeedback = I18n.T("Sending…", "Отправка…");
        _composerFeedbackUntil = DateTime.Now.AddSeconds(5);
        Invalidate();
        _ = Task.Run(async () =>
        {
            var (ok, err, _) = await _ctx.CollabCallAsync(route, body);
            try
            {
                BeginInvoke(new Action(() =>
                {
                    _composerFeedback = ok ? done : err;
                    _composerFeedbackUntil = DateTime.Now.AddSeconds(ok ? 4 : 8);
                    RefreshCollab(); _collabMeasureKey = ""; ReflowPanel(); Invalidate();
                }));
            }
            catch { }
        });
    }

    void SubmitCollabMessage(string text)
    {
        var t = _table;
        if (t == null) return;
        _composerText = "";
        string to = collabTarget;
        object body = to.Length > 0 ? new { table = t.Id, text, to } : new { table = t.Id, text };
        CollabAction("post", body, to.Length > 0
            ? I18n.Format("Sent to @{0}", "Отправлено @{0}", to)
            : I18n.T("Sent to the whole table", "Отправлено всему столу"));
    }

    void CopyJoinPrompt(CollabTable t)
    {
        try
        {
            Clipboard.SetText(t.JoinPrompt);
            _composerFeedback = I18n.T("The phrase is copied: paste it into a chat", "Фраза скопирована: вставьте её в чат");
            _composerFeedbackUntil = DateTime.Now.AddSeconds(5);
        }
        catch { }
        Invalidate();
    }

    // ---------------------------------------------------------------- header
    /// <summary>The table button (left of the MCP switch). Returns its left edge.</summary>
    float DrawTableButton(Graphics g, RectangleF r)
    {
        var t = _table;
        bool open = t is { IsOpen: true }, inTable = CollabActive, hover = r.Contains(_mousePos);
        if (inTable)
        {
            Theme.FillRound(g, r, 8, Theme.WithAlpha(Theme.Teal, hover ? 64 : 40));
            Theme.StrokeRound(g, r, 8, Theme.WithAlpha(Theme.Teal, 130));
        }
        else if (hover) Theme.FillRound(g, r, 8, Theme.SurfaceHover);
        Theme.DrawIcon(g, IconKind.Table, new RectangleF(r.X + 7, r.Y + 7, 18, 18), open ? Theme.Teal : hover ? TextPri : TextSec, 1.7f);
        if (open)
        {
            bool attention = t!.PendingOwner || t.BudgetHit;
            Theme.DrawStatusDot(g, new PointF(r.Right - 5, r.Y + 5), 3.2f, attention ? Theme.Warning : Theme.Teal, halo: true);
        }
        string tip = !open && _lastClosedTable != null ? I18n.T("New table or Past tables", "Новый стол или прошлые столы")
            : !open ? I18n.T("New table — several chats work on one task together", "Новый стол — несколько чатов работают над одной задачей вместе")
            : inTable ? I18n.T("Show the ordinary panel (the table stays open)", "Показать обычную панель (стол останется открытым)")
            : I18n.Format("Table #{0} — {1}. Click to go back to the table", "Стол #{0} — {1}. Нажмите, чтобы вернуться к столу", t!.Code, t.PhaseLabel);
        _tips.Add((r, tip));
        _hits.Add((r, () =>
        {
            if (!open)
            {
                if (_lastClosedTable == null) { Close(); _ctx.OpenCollabNewTable(); return; }
                var menu = new ContextMenuStrip();
                Theme.StyleMenu(menu);
                menu.Items.Add(I18n.T("New table…", "Новый стол…"), null, (_, _) => { Close(); _ctx.OpenCollabNewTable(); });
                menu.Items.Add(I18n.T("Past tables…", "Прошлые столы…"), null, (_, _) => { Close(); _ctx.OpenCollabHistory(); });
                menu.Closed += (_, _) => { try { BeginInvoke(new Action(menu.Dispose)); } catch (InvalidOperationException) { menu.Dispose(); } };
                menu.Show(PointToScreen(new Point((int)(r.X * ScaleFactor), (int)(r.Bottom * ScaleFactor))));
                return;
            }
            ChangeView(() => { CollabShowNormal = inTable; _collabMeasureKey = ""; });
        }));
        return r.X;
    }

    void DrawCollabHeader(Graphics g)
    {
        var t = _table!;
        Theme.DrawLogo(g, new RectangleF(17, 12, 28, 28));
        Theme.DrawText(g, I18n.Format("Table #{0}", "Стол #{0}", t.Code), PanelTypography.Get(14.5f, true), TextPri,
            new RectangleF(53, 7, PanelWidth - 250, 22));
        DrawFitted(g, CollabMode.ModeName(t.IsSplit) + "  ·  " + t.PhaseLabel, PanelTypography.Get(11.5f, true),
            t.Paused ? Theme.WarningText : Theme.WithAlpha(Theme.Teal, 235), new RectangleF(53, 28, PanelWidth - 250, 17));
        bool isOn = _ctx.CurrentState is "on" or "starting";
        var toggle = new RectangleF(PanelWidth - 106, 15, 44, 24);
        var edit = new RectangleF(toggle.X - 80, 11, 32, 32);
        if (edit.Contains(_mousePos)) Theme.FillRound(g, edit, 8, Theme.SurfaceHover);
        Theme.DrawIcon(g, IconKind.Edit, RectangleF.Inflate(edit, -7, -7), edit.Contains(_mousePos) ? TextPri : TextSec, 1.7f);
        _tips.Add((edit, I18n.T("Edit table task", "Изменить задачу стола")));
        _hits.Add((edit, () => { Close(); _ctx.EditCollabTask(t); }));
        DrawTableButton(g, new RectangleF(toggle.X - 42, 11, 32, 32));
        Theme.DrawToggle(g, new RectangleF(toggle.X + 3, toggle.Y + 1, 38, 22), isOn, toggle.Contains(_mousePos), false, Theme.Accent);
        _tips.Add((toggle, isOn ? I18n.T("Turn MCP off", "Выключить MCP") : I18n.T("Turn MCP on", "Включить MCP")));
        _hits.Add((toggle, () => { if (isOn) _ctx.StopServerFromUi("disabled from panel"); else _ctx.StartServerFromUi(null); Invalidate(); }));
        var close = new RectangleF(PanelWidth - 48, 10, 34, 32);
        if (close.Contains(_mousePos)) Theme.FillRound(g, close, 8, Theme.SurfaceHover);
        Theme.DrawIcon(g, IconKind.Close, new RectangleF(close.X + 9, close.Y + 8, 16, 16), TextSec);
        _tips.Add((close, I18n.T("Close panel · Esc", "Закрыть панель · Esc")));
        _hits.Add((close, Close));
    }

    void DrawCollabFooter(Graphics g)
    {
        var t = _table!;
        float y = LogicalHeight - 54, w = (PanelWidth - 48) / 3;
        void Button(float x, string text, ButtonKind kind, IconKind icon, string tip, Action action)
        {
            var r = new RectangleF(x, y, w, 40);
            Theme.DrawButton(g, r, text, kind, r.Contains(_mousePos) ? ButtonState.Hover : ButtonState.Normal, PanelTypography.Get(13f, true), icon: icon);
            _hits.Add((r, action)); _tips.Add((r, tip));
        }
        string id = t.Id, code = t.Code;
        Button(14, I18n.T("Table window", "Окно стола"), ButtonKind.Primary, IconKind.Eye,
            I18n.T(
                "The whole feed with filters, options, decisions, notes and subtasks",
                "Вся лента с фильтрами, варианты, решения, заметки и подзадачи"),
            () => { Close(); _ctx.OpenCollabWindow(id); });
        Button(24 + w, I18n.T("Phrase", "Фраза"), ButtonKind.Secondary, IconKind.Copy,
            I18n.T("Copy the phrase for one more chat", "Скопировать фразу для ещё одного чата"), () => CopyJoinPrompt(t));
        Button(34 + w * 2, I18n.T("Close table", "Закрыть стол"), ButtonKind.Danger, IconKind.Close,
            I18n.T("End the table for everyone", "Завершить стол для всех"), () =>
        {
            Close();
            _ctx.CollabConfirmAndRun(id,
                I18n.Format(
                    "Close table #{0}?\n\nThe members learn it on their next call and stop. The feed stays readable for 30 days.",
                    "Закрыть стол #{0}?\n\nУчастники узнают об этом при следующем вызове и остановятся. Ленту можно будет посмотреть ещё 30 дней.",
                    code),
                I18n.T("Close the table", "Закрытие стола"), "close", new { table = id });
        });
    }

    // ---------------------------------------------------------------- body
    float CollabBodyHeight()
    {
        var t = _table;
        if (t == null) return 100f;
        string key = string.Join("|", t.Id, t.UpdatedAt, t.Posts.Count, collabOpenPost, collabOpenTask, collabSummaryOpen,
            PanelWidth, I18n.CurrentLanguage, _ctx.CurrentState);
        if (key == _collabMeasureKey) return _collabBodyH;
        using var b = new Bitmap(1, 1);
        using var g = Graphics.FromImage(b);
        Theme.PrepareGraphics(g);
        int hits = _hits.Count, tips = _tips.Count;
        float end = DrawCollabBody(g, 52f);
        if (_hits.Count > hits) _hits.RemoveRange(hits, _hits.Count - hits);
        if (_tips.Count > tips) _tips.RemoveRange(tips, _tips.Count - tips);
        _collabBodyH = end - 52f;
        _collabMeasureKey = key;
        return _collabBodyH;
    }

    float DrawCollabBody(Graphics g, float y)
    {
        var t = _table!;
        float x = 14, w = PanelWidth - 28;
        if (_ctx.CurrentState == "off")
            y = DrawCollabStrip(g, x, w, y, Theme.Info, IconKind.Power,
                I18n.T("MCP is off: the agents cannot reach the table", "MCP выключен: агенты не достучатся до стола"),
                I18n.T("Turn on", "Включить"), () => { _ctx.StartServerFromUi(null); Invalidate(); });
        if (t.Paused)
            y = DrawCollabStrip(g, x, w, y, Theme.Warning, IconKind.Pause,
                t.BudgetHit
                    ? I18n.T("The budget is used up: the table is paused", "Бюджет исчерпан: стол на паузе")
                    : I18n.T("The table is paused", "Стол на паузе"),
                I18n.T("Resume", "Продолжить"),
                () => CollabAction("pause", new { table = t.Id, paused = false }, I18n.T("The table goes on", "Стол продолжает работу")));
        y = DrawCollabPhases(g, x, w, y, t);
        if (t.PendingOwner) y = DrawCollabTie(g, x, w, y, t);
        y = DrawCollabMembers(g, x, w, y, t);
        y = t.Phase switch
        {
            "gather" => DrawCollabBriefs(g, x, w, y, t),
            "ideas" => DrawCollabIdeas(g, x, w, y, t),
            "discuss" => DrawCollabFeed(g, x, w, y, t,
                I18n.Format("DISCUSSION · ROUND {0} OF {1}", "ОБСУЖДЕНИЕ · РАУНД {0} ИЗ {1}", t.Round, t.MaxRounds), DiscussShown, 6),
            "decide" => DrawCollabOptions(g, x, w, y, t),
            "plan" or "split" or "work" => DrawCollabFeed(g, x, w, DrawCollabBoard(g, x, w, y, t), t,
                I18n.T("TALK AT THE TABLE", "СВЯЗЬ ЗА СТОЛОМ"), TalkShown, 4),
            "wrapup" => DrawCollabSummary(g, x, w, y, t),
            _ => y,
        };
        return DrawCollabComposer(g, x, w, y, t);
    }

    static readonly HashSet<string> DiscussShown = new(StringComparer.Ordinal)
    {
        "idea", "critique", "question", "answer", "proposal", "agree", "info", "owner", "decision"
    };
    static readonly HashSet<string> TalkShown = new(StringComparer.Ordinal)
    {
        "question", "answer", "info", "result", "blocker", "progress", "owner", "proposal", "critique", "agree", "submit", "review"
    };

    float DrawCollabStrip(Graphics g, float x, float w, float y, Color c, IconKind icon, string text, string button, Action action)
    {
        var r = new RectangleF(x, y, w, 44);
        Theme.FillRound(g, r, 12, Theme.Composite(Theme.WithAlpha(c, 34), Theme.Bg1));
        Theme.StrokeRound(g, r, 12, Theme.WithAlpha(c, 110));
        Theme.DrawIcon(g, icon, new RectangleF(x + 14, y + 13, 18, 18), c, 1.8f);
        DrawFitted(g, text, PanelTypography.Get(12.5f, true), Theme.TextVariant(c), new RectangleF(x + 42, y, w - 176, 44));
        var btn = new RectangleF(r.Right - 124, y + 8, 112, 28);
        Theme.DrawButton(g, btn, button, ButtonKind.Secondary, btn.Contains(BodyMousePos) ? ButtonState.Hover : ButtonState.Normal,
            PanelTypography.Get(12f, true), 8);
        _hits.Add((btn, action));
        return y + 56;
    }

    static void CardCaption(Graphics g, float x, float y, float w, string text) =>
        Theme.DrawText(g, text, PanelTypography.Get(12f, true), Theme.WithAlpha(Theme.Teal, 235), new RectangleF(x + 16, y + 10, w - 32, 20));

    // Phase track: done steps are green with a check, the current one is teal and breathes, the rest are hollow.
    float DrawCollabPhases(Graphics g, float x, float w, float y, CollabTable t)
    {
        const float H = 104;
        var r = new RectangleF(x, y, w, H);
        Surface(g, r);
        Wash(g, r, Theme.Teal, 22);
        var phases = t.Phases;
        int cur = phases.IndexOf(t.Phase), n = Math.Max(1, phases.Count);
        float left = x + 26, right = x + w - 26, step = n > 1 ? (right - left) / (n - 1) : 0, cy = y + 26;
        using (var line = new Pen(Theme.BorderStrong, 2f)) g.DrawLine(line, left, cy, right, cy);
        if (cur > 0) using (var done = new Pen(Theme.WithAlpha(Theme.Success, 170), 2f)) g.DrawLine(done, left, cy, left + step * cur, cy);
        double pulse = (Math.Sin(_motion.Seconds * 3.0) + 1) / 2;
        Color live = t.Paused ? Theme.Warning : Theme.Teal;
        for (int i = 0; i < phases.Count; i++)
        {
            float cx = n > 1 ? left + step * i : (left + right) / 2;
            if (i < cur)
            {
                Theme.DrawStatusDot(g, new PointF(cx, cy), 7.5f, Theme.Success);
                Theme.DrawIcon(g, IconKind.Check, new RectangleF(cx - 5, cy - 5, 10, 10), Theme.Bg1, 2.6f);
            }
            else if (i == cur)
            {
                float hr = 10f + (float)pulse * 4f;
                Theme.FillRound(g, new RectangleF(cx - hr, cy - hr, hr * 2, hr * 2), hr, Theme.WithAlpha(live, 34 + (int)((1 - pulse) * 34)));
                Theme.DrawStatusDot(g, new PointF(cx, cy), 8f, live);
            }
            else
            {
                var hollow = new RectangleF(cx - 6.5f, cy - 6.5f, 13, 13);
                Theme.FillRound(g, hollow, 6.5f, Theme.Surface);
                Theme.StrokeRound(g, hollow, 6.5f, Theme.TextTertiary, 1.5f);
            }
            float lw = Math.Max(step + 16, 80);
            Theme.DrawText(g, CollabMode.PhaseName(phases[i]), PanelTypography.Get(n >= 7 ? 10.5f : 11f, i == cur),
                i == cur ? TextPri : i < cur ? TextSec : Theme.TextTertiary,
                new RectangleF(cx - lw / 2, cy + 13, lw, 17), StringAlignment.Center);
        }
        using (var p = new Pen(Theme.Divider)) g.DrawLine(p, x + 16, y + 62, x + w - 16, y + 62);
        string wait = t.PendingOwner ? I18n.T("Waiting for you: pick the decision below", "Ждём вас: выберите решение ниже")
            : t.WaitingFor.Count > 0 ? I18n.T("Waiting for: ", "Ждём: ") + string.Join(", ", t.WaitingFor)
            : I18n.T("Moving on…", "Переходим дальше…");
        Theme.DrawIcon(g, IconKind.Clock, new RectangleF(x + 16, y + 74, 15, 15), t.PendingOwner ? Theme.Warning : Theme.TextTertiary);
        DrawFitted(g, wait, PanelTypography.Get(12.5f), t.PendingOwner ? Theme.WarningText : TextSec, new RectangleF(x + 38, y + 68, w - 132, 28));
        var pause = new RectangleF(x + w - 88, y + 67, 34, 30);
        var next = new RectangleF(x + w - 48, y + 67, 34, 30);
        foreach (var (rect, icon, tip) in new[] {
            (pause, t.Paused ? IconKind.Play : IconKind.Pause, t.Paused
                ? I18n.T("Resume the table", "Снять стол с паузы")
                : I18n.T("Pause: every action except waiting is refused", "Пауза: все действия, кроме ожидания, отклоняются")),
            (next, IconKind.Skip, I18n.T("Next phase now, without waiting for everyone", "Следующая фаза сейчас, не дожидаясь всех")) })
        {
            bool hov = rect.Contains(BodyMousePos);
            Theme.FillRound(g, rect, 8, hov ? Theme.SurfaceHover : Theme.SurfaceRaised);
            Theme.StrokeRound(g, rect, 8, hov ? Theme.BorderStrong : Theme.Border);
            Theme.DrawIcon(g, icon, new RectangleF(rect.X + 9, rect.Y + 7, 16, 16), TextPri);
            _tips.Add((rect, tip));
        }
        string id = t.Id, phase = CollabMode.PhaseName(t.Phase);
        _hits.Add((pause, () => CollabAction("pause", new { table = id, paused = !t.Paused }, t.Paused
            ? I18n.T("The table goes on", "Стол продолжает работу")
            : I18n.T("The table is paused", "Стол на паузе"))));
        _hits.Add((next, () =>
        {
            Close();
            _ctx.CollabConfirmAndRun(id,
                I18n.Format(
                    "Move the table to the next phase now?\n\nNow: {0}. Members who have not finished this phase are not waited for.",
                    "Перевести стол в следующую фазу сейчас?\n\nСейчас: {0}. Тех, кто не закончил эту фазу, стол ждать не будет.",
                    phase),
                I18n.T("Next phase", "Следующая фаза"), "advance", new { table = id });
        }));
        return y + H + 12;
    }

    // A tie (or a dead end): the owner picks an option or writes a decision of their own.
    float DrawCollabTie(Graphics g, float x, float w, float y, CollabTable t)
    {
        var opts = t.PendingOptions.Select(id => t.Options.FirstOrDefault(o => o.Id == id)).OfType<CollabOption>().ToList();
        float H = 60 + opts.Count * 40 + 44;
        var r = new RectangleF(x, y, w, H);
        Theme.FillRound(g, r, 13, Theme.Composite(Theme.WithAlpha(Theme.Warning, 24), Theme.Bg1));
        Theme.StrokeRound(g, r, 13, Theme.WithAlpha(Theme.Warning, 150), 1.4f);
        Theme.DrawIconTile(g, new RectangleF(x + 14, y + 14, 32, 32), IconKind.Warning, Theme.Warning, 17);
        Theme.DrawText(g, I18n.T("The agents could not agree", "Агенты не договорились"), PanelTypography.Get(13.5f, true), TextPri,
            new RectangleF(x + 56, y + 10, w - 70, 22));
        Theme.DrawText(g, I18n.T("A tie in the vote: the decision is yours.", "Ничья в голосовании: решение за вами."),
            PanelTypography.Get(12f), TextSec, new RectangleF(x + 56, y + 32, w - 70, 20));
        float ry = y + 60;
        foreach (var o in opts)
        {
            var row = new RectangleF(x + 14, ry, w - 28, 34);
            bool hov = row.Contains(BodyMousePos);
            Theme.FillRound(g, row, 9, hov ? Theme.SurfaceHover : Theme.SurfaceRaised);
            Theme.StrokeRound(g, row, 9, hov ? Theme.WithAlpha(Theme.Warning, 150) : Theme.Border);
            Theme.DrawChip(g, new RectangleF(row.X + 8, row.Y + 7, 34, 20), o.Id, Theme.WarningText, Theme.WarningSubtle);
            DrawFitted(g, "@" + o.Author + " · " + o.Label, PanelTypography.Get(12.5f), TextPri, new RectangleF(row.X + 50, row.Y, row.Width - 140, 34));
            Theme.DrawText(g, I18n.Format("Choose {0}", "Выбрать {0}", o.Id), PanelTypography.Get(12f, true), Theme.WarningText,
                new RectangleF(row.Right - 96, row.Y, 86, 34), StringAlignment.Far);
            string oid = o.Id, tid = t.Id;
            _hits.Add((row, () => CollabAction("decide", new { table = tid, option = oid }, I18n.Format("Decision: {0}", "Решение: {0}", oid))));
            _tips.Add((row, WrapTooltipText(o.Text)));
            ry += 40;
        }
        var own = new RectangleF(x + 14, ry + 2, 186, 30);
        Theme.DrawButton(g, own, I18n.T("Your own decision…", "Своё решение…"), ButtonKind.Outline,
            own.Contains(BodyMousePos) ? ButtonState.Hover : ButtonState.Normal, PanelTypography.Get(12f, true), 8, icon: IconKind.Edit);
        string table = t.Id;
        _hits.Add((own, () => { Close(); _ctx.CollabDecideOwn(table); }));
        return y + H + 12;
    }

    const float MemberRowH = 46f;
    float DrawCollabMembers(Graphics g, float x, float w, float y, CollabTable t)
    {
        var list = t.Members.Where(m => m.Status != "left").ToList();
        float H = 40 + Math.Max(1, list.Count) * MemberRowH + 6;
        Surface(g, new RectangleF(x, y, w, H));
        int expected = t.Expected ?? 0;
        CardCaption(g, x, y, w * 0.48f, I18n.T("MEMBERS", "УЧАСТНИКИ") + (expected > 0
            ? I18n.Format(" · {0} OF {1}", " · {0} ИЗ {1}", t.Members.Count, expected)
            : " · " + t.Members.Count));
        var tr = new RectangleF(x + w * 0.44f, y + 10, w * 0.56f - 16, 20);
        string tokLabel = !t.HasUsageData
            ? I18n.T("usage: no data", "расход: нет данных")
            : t.HasPartialUsage
                ? I18n.Format("≈{0} tok. · partial, excl. reasoning", "≈{0} ток. · част., без рассужд.", Tokens(t.ApproxTokens))
                : I18n.Format("≈{0} tok. · excl. reasoning", "≈{0} ток. · без рассужд.", Tokens(t.ApproxTokens));
        Theme.DrawText(g, tokLabel, PanelTypography.Get(11f), TextSec, tr, StringAlignment.Far);
        _tips.Add((tr, WrapTooltipText(CollabMode.UsageDisclaimer)));
        float ry = y + 38;
        if (list.Count == 0)
        {
            Theme.DrawText(g, I18n.T("Nobody yet: paste the phrase into the chats", "Пока никого: вставьте фразу в чаты"),
                PanelTypography.Get(12.5f), TextSec, new RectangleF(x + 16, ry, w - 170, MemberRowH));
            var copy = new RectangleF(x + w - 150, ry + 8, 134, 30);
            Theme.DrawButton(g, copy, I18n.T("Copy phrase", "Копировать фразу"), ButtonKind.Secondary,
                copy.Contains(BodyMousePos) ? ButtonState.Hover : ButtonState.Normal, PanelTypography.Get(12f, true), 8, icon: IconKind.Copy);
            _hits.Add((copy, () => CopyJoinPrompt(t)));
            return y + H + 12;
        }
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            if (i > 0) using (var p = new Pen(Theme.Divider)) g.DrawLine(p, x + 54, ry, x + w - 16, ry);
            var row = new RectangleF(x + 6, ry, w - 12, MemberRowH);
            if (row.Contains(BodyMousePos)) Theme.FillRound(g, RectangleF.Inflate(row, 0, -2), 9, Theme.HoverOverlay);
            Color av = MemberColor(t, m.Handle);
            var ar = new RectangleF(x + 16, ry + 9, 28, 28);
            Theme.FillRound(g, ar, 14, Theme.WithAlpha(av, m.Status == "active" ? 50 : 22));
            Theme.StrokeRound(g, ar, 14, Theme.WithAlpha(av, m.Status == "active" ? 150 : 60));
            Theme.DrawText(g, m.Handle.Length > 0 ? m.Handle[..1].ToUpperInvariant() : "?", PanelTypography.Get(12.5f, true),
                m.Status == "active" ? av : Theme.TextTertiary, ar, StringAlignment.Center);
            var nameFont = PanelTypography.Get(13f, true);
            string name = "@" + m.Handle;
            float nw = Math.Min(Theme.MeasureText(g, name, nameFont).Width + 2, w * 0.34f);
            DrawFitted(g, name, nameFont, m.Status == "active" ? TextPri : TextSec, new RectangleF(x + 54, ry + 5, nw, 20));
            if (m.Model.Length > 0)
            {
                var mf = PanelTypography.Get(10.5f, true);
                float cw = Math.Min(Theme.MeasureChipWidth(g, m.Model, mf), w * 0.28f);
                Theme.DrawChip(g, new RectangleF(x + 60 + nw, ry + 7, cw, 17), m.Model, TextSec, Theme.SurfaceRaised, mf);
            }
            var mine = t.Tasks.FirstOrDefault(k => k.Owner == m.Handle && k.Status is "claimed" or "review");
            string line2 = m.Status == "away" ? I18n.T("Another chat can take this seat over", "Это место может занять другой чат")
                : mine != null ? $"{mine.Id} «{mine.Title}» — {CollabMode.TaskStatusName(mine.Status)}"
                : m.Checkpoint.Length > 0 ? m.Checkpoint : m.Brief;
            DrawFitted(g, line2, PanelTypography.Get(11.5f), Theme.TextTertiary, new RectangleF(x + 54, ry + 25, w - 54 - 128, 17));
            Color sc = CollabMode.MemberStateColor(m);
            string st = CollabMode.MemberStateName(m);
            var sf = PanelTypography.Get(11.5f, true);
            float sw = Theme.MeasureText(g, st, sf).Width + 2;
            Theme.DrawStatusDot(g, new PointF(x + w - 27 - sw, ry + 15), 3.4f, sc, halo: m.Status == "active" && m.State is "" or "working");
            Theme.DrawText(g, st, sf, sc, new RectangleF(x + w - 19 - sw, ry + 5, sw + 4, 20));
            string mTok = m.HasUsageData ? "≈" + Tokens(m.ApproxTokens) + I18n.T(" tok.", " ток.") : I18n.T("no data", "нет данных");
            Theme.DrawText(g, mTok, PanelTypography.Get(11f), Theme.TextTertiary, new RectangleF(x + w - 124, ry + 25, 108, 17), StringAlignment.Far);
            string handle = m.Handle, status = m.Status, brief = m.Brief, tid = t.Id;
            _hits.Add((row, () => ShowMemberMenu(tid, handle, status, brief)));
            _tips.Add((row, WrapTooltipText((m.Name.Length > 0 && !string.Equals(m.Name, m.Handle, StringComparison.OrdinalIgnoreCase) ? m.Name + "\n" : "")
                + CollabMode.UsageDetails(m) + "\n"
                + I18n.T("Task: ", "Задача: ") + m.Brief
                + (m.Checkpoint.Length > 0 ? "\n" + I18n.T("Restore point: ", "Точка восстановления: ") + m.Checkpoint : "")
                + "\n" + I18n.T("Click: write to the member, mark away / back", "Клик: написать участнику, отметить «отошёл» / «вернулся»"))));
            ry += MemberRowH;
        }
        return y + H + 12;
    }

    internal static string Tokens(int n) => n >= 1000
        ? (n / 1000.0).ToString(n >= 10000 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture) + "k"
        : n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // Distinct palette for AI members (no Theme.Accent = owner, no Theme.Teal = table chrome)
    static readonly Color[] MemberPalette =
    {
        Theme.Violet,
        Theme.Warning,
        Theme.Info,
        Color.FromArgb(0xF4, 0x72, 0xB6),
        Theme.Success,
        Color.FromArgb(0xFB, 0x92, 0x3C),
    };

    internal static Color MemberColor(CollabTable? t, string handle)
    {
        if (t != null)
        {
            for (int i = 0; i < t.Members.Count; i++)
                if (string.Equals(t.Members[i].Handle, handle, StringComparison.OrdinalIgnoreCase))
                    return MemberPalette[i % MemberPalette.Length];
        }
        return AvatarColor(handle);
    }

    internal static Color AvatarColor(string handle)
    {
        uint s = 2166136261;
        foreach (char c in handle) s = unchecked((s ^ c) * 16777619);
        return MemberPalette[(int)(s % (uint)MemberPalette.Length)];
    }

    void ShowMemberMenu(string tableId, string handle, string status, string brief)
    {
        var menu = new ContextMenuStrip();
        Theme.StyleMenu(menu);
        menu.Items.Add(I18n.Format("Write to @{0}", "Написать @{0}", handle), null, (_, _) => { collabTarget = handle; _composerOpen = true; Invalidate(); });
        if (status == "active")
            menu.Items.Add(I18n.T("Mark away — the table stops waiting for this seat", "Отметить «отошёл» — стол не ждёт это место"), null,
                (_, _) => CollabAction("member", new { table = tableId, member = handle, status = "away" },
                    I18n.Format("@{0} is marked away", "@{0} отмечен как отошедший", handle)));
        else
            menu.Items.Add(I18n.T("Mark back", "Отметить «вернулся»"), null,
                (_, _) => CollabAction("member", new { table = tableId, member = handle, status = "active" },
                    I18n.Format("@{0} is back", "@{0} вернулся", handle)));
        menu.Items.Add(I18n.T("Copy this member's task", "Скопировать задачу участника"), null, (_, _) => { try { Clipboard.SetText(brief); } catch { } });
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(menu.Dispose)); } catch { menu.Dispose(); } };
        menu.Show(Cursor.Position);
    }

    // One chat-styled row: 3px author accent bar, tinted mini-card for owner, author + chip + time + text + explicit expand link.
    float EntryHeight(Graphics g, string key, string text, float w)
    {
        bool open = collabOpenPost == key;
        var lines = WrapLinesWithTruncation(g, text, PanelTypography.Get(12f), w - 12, open ? 18 : 2, out bool cut, preserveNewlines: true);
        return 22 + lines.Count * 16 + (cut || open ? 17 : 0) + 12;
    }

    float DrawCollabEntry(Graphics g, float x, float w, float y, string key, string author, string type, string note, string time, string text)
    {
        bool open = collabOpenPost == key;
        bool isOwner = author == "owner", isSystem = author == "system";
        Color barColor = isOwner ? Theme.Accent : isSystem ? Theme.TextTertiary : MemberColor(_table, author);
        var f = PanelTypography.Get(12f);
        var fb = PanelTypography.Get(12f, true);
        var lines = WrapLinesWithTruncation(g, text, f, w - 12, open ? 18 : 2, out bool cut, preserveNewlines: true);
        float blockH = 22 + lines.Count * 16 + (cut || open ? 17 : 0) + 4;

        var box = new RectangleF(x, y, w, blockH);
        Theme.FillRound(g, box, 8, isOwner
            ? Theme.Composite(Theme.WithAlpha(Theme.Accent, 32), Theme.Surface)
            : Theme.Composite(Theme.WithAlpha(barColor, 10), Theme.SurfaceRaised));
        Theme.FillRound(g, new RectangleF(box.X + 1, box.Y + 4, 3, box.Height - 8), 1.5f, barColor);

        float ix = x + 10, iw = w - 14, iy = y + 3;
        string who = isOwner ? I18n.T("Owner", "Владелец") : isSystem ? I18n.T("Table", "Стол") : "@" + author;
        Color wc = isOwner ? Theme.AccentText : isSystem ? Theme.TextTertiary : barColor;
        float aw = Math.Min(Theme.MeasureText(g, who, fb).Width + 2, iw * 0.4f);
        DrawFitted(g, who, fb, wc, new RectangleF(ix, iy, aw, 18));
        float cx = ix + aw + 6;
        if (type.Length > 0)
        {
            string tn = CollabMode.TypeName(type);
            var cf = PanelTypography.Get(9.5f, true);
            float cw = Theme.MeasureChipWidth(g, tn, cf);
            Color tc = CollabMode.TypeColor(type);
            Theme.DrawChip(g, new RectangleF(cx, iy + 1, cw, 16), tn, tc, Theme.WithAlpha(tc, 36), cf);
            cx += cw + 6;
        }
        if (note.Length > 0) DrawFitted(g, note, PanelTypography.Get(11f), Theme.TextTertiary, new RectangleF(cx, iy, Math.Max(10, ix + iw - cx - 44), 18));
        if (time.Length > 0)
            Theme.DrawText(g, time, PanelTypography.Get(11f), Theme.TextTertiary, new RectangleF(ix + iw - 42, iy, 42, 18), StringAlignment.Far);
        float ly = iy + 19;
        foreach (var l in lines) { Theme.DrawText(g, l, f, isOwner ? TextPri : TextSec, new RectangleF(ix, ly, iw, 16)); ly += 16; }
        if (cut || open)
        {
            Theme.DrawText(g, open ? I18n.T("Fold ▴", "Свернуть ▴") : I18n.T("Show full ▾", "Развернуть ▾"), PanelTypography.Get(10.5f, true),
                Theme.Teal, new RectangleF(ix, ly + 1, 130, 15));
            _hits.Add((box, () => CollabView(() => collabOpenPost = open ? null : key)));
            _tips.Add((box, open ? I18n.T("Click to fold", "Нажмите, чтобы свернуть") : I18n.T("Click to read in full", "Нажмите, чтобы прочитать полностью")));
        }
        return y + blockH + 8;
    }

    static string Hm(string ts) => DateTimeOffset.TryParse(ts, out var d) ? d.ToLocalTime().ToString("HH:mm") : "";

    float DrawCollabBriefs(Graphics g, float x, float w, float y, CollabTable t)
    {
        var rows = new List<(string Who, string Text)>();
        if (t.Task.Length > 0) rows.Add(("owner", t.Task));
        rows.AddRange(t.Members.Where(m => m.Brief.Length > 0).Select(m => (m.Handle, m.Brief)));
        float iw = w - 32, H = 40 + 30;
        foreach (var r in rows) H += EntryHeight(g, "brief:" + r.Who, r.Text, iw);
        if (rows.Count == 0) H += 40;
        Surface(g, new RectangleF(x, y, w, H));
        CardCaption(g, x, y, w, I18n.T("TASKS OF THE MEMBERS", "ЗАДАЧИ УЧАСТНИКОВ"));
        if (t.BriefsDiffer)
        {
            string chip = I18n.T("The tasks differ", "Задачи различаются");
            float cw = Theme.MeasureChipWidth(g, chip) + 6;
            var cr = new RectangleF(x + w - 16 - cw, y + 10, cw, 20);
            Theme.DrawChip(g, cr, chip, Theme.WarningText, Theme.WarningSubtle);
            _tips.Add((cr, I18n.T(
                "The chats came with different tasks. If one of them sits at the wrong table, it leaves by itself; you can also mark it away.",
                "Чаты пришли с разными задачами. Если кто-то сел не за свой стол, он выйдет сам; можно и отметить его «отошёл».")));
        }
        float ry = y + 40;
        foreach (var r in rows) ry = DrawCollabEntry(g, x + 16, iw, ry, "brief:" + r.Who, r.Who, r.Who == "owner" ? "owner" : "brief", "", "", r.Text);
        if (rows.Count == 0)
        {
            Theme.DrawText(g,
                I18n.T("Every chat writes here the task it was given, first of all.",
                    "Сюда каждый чат первым делом запишет задачу, которую получил."),
                PanelTypography.Get(12f), TextSec, new RectangleF(x + 16, ry, iw, 32));
        }
        int expected = t.Expected ?? 0;
        string foot = expected > 0
            ? I18n.Format("Joined {0} of {1} · the table waits for everyone, with no timer",
                "Подключились {0} из {1} · стол ждёт всех, без таймера", t.Members.Count, expected)
            : I18n.Format("Joined {0} · the table starts with two, the others catch up",
                "Подключились {0} · стол начнёт с двух, остальные догонят", t.Members.Count);
        Theme.DrawText(g, foot, PanelTypography.Get(11.5f), Theme.TextTertiary, new RectangleF(x + 16, y + H - 28, iw, 20));
        return y + H + 12;
    }

    float DrawCollabIdeas(Graphics g, float x, float w, float y, CollabTable t)
    {
        var act = t.Active.ToList();
        int need = t.IdeasMode == "lead" ? 1 : Math.Max(act.Count, t.Expected ?? 0);
        int handed = t.IdeasMode == "lead"
            ? (t.Lead != null && t.Ideas.Any(i => i.Author == t.Lead.Handle) ? 1 : 0)
            : t.Ideas.Count(i => act.Any(m => m.Handle == i.Author));
        float iw = w - 32, H = 40 + 22 + 8;
        foreach (var i in t.Ideas) H += EntryHeight(g, "idea:" + i.Author, i.Text, iw);
        if (t.Ideas.Count == 0) H += 36;
        Surface(g, new RectangleF(x, y, w, H));
        CardCaption(g, x, y, w * 0.62f, I18n.Format("IDEAS · HANDED IN {0} OF {1}", "ИДЕИ · СДАЛИ {0} ИЗ {1}", handed, Math.Max(1, need)));
        if (!t.Revealed)
        {
            string chip = I18n.T("the agents do not see them yet", "агенты пока не видят");
            float cw = Theme.MeasureChipWidth(g, chip, PanelTypography.Get(10.5f, true)) + 6;
            var cr = new RectangleF(x + w - 16 - cw, y + 10, cw, 20);
            Theme.DrawChip(g, cr, chip, Theme.InfoText, Theme.InfoSubtle, PanelTypography.Get(10.5f, true));
            _tips.Add((cr, I18n.T(
                "You see the ideas at once. The agents see them all together when everyone has written, so their views stay independent. Whether to give a hint is up to you.",
                "Вы видите идеи сразу. Агенты увидят их разом, когда напишут все, — так взгляды остаются независимыми. Подсказывать или нет — решаете вы.")));
        }
        Theme.DrawProgressBar(g, new RectangleF(x + 16, y + 36, w - 32, 6), need > 0 ? Math.Min(1f, handed / (float)need) : 0f, Theme.Teal);
        float ry = y + 54;
        foreach (var i in t.Ideas)
        {
            string opt = t.Options.FirstOrDefault(o => o.Author == i.Author && o.Id.StartsWith('I'))?.Id ?? "";
            ry = DrawCollabEntry(g, x + 16, iw, ry, "idea:" + i.Author, i.Author, "idea",
                (opt.Length > 0 ? opt + " · " : "") + (i.Late ? I18n.T("late", "поздняя") : ""), Hm(i.At), i.Text);
        }
        if (t.Ideas.Count == 0)
            Theme.DrawText(g,
                t.IdeasMode == "lead"
                    ? I18n.Format("@{0} writes a draft…", "@{0} пишет черновик…", t.Lead?.Handle ?? "?")
                    : I18n.T("The members think and write their approaches…", "Участники думают и пишут свои подходы…"),
                PanelTypography.Get(12f), TextSec, new RectangleF(x + 16, ry, iw, 28));
        return y + H + 12;
    }

    float DrawCollabOptions(Graphics g, float x, float w, float y, CollabTable t)
    {
        var act = t.Active.ToList();
        float iw = w - 32, H = 40 + 30;
        foreach (var o in t.Options) H += EntryHeight(g, "opt:" + o.Id, o.Text, iw);
        if (t.Options.Count == 0) H += 36;
        Surface(g, new RectangleF(x, y, w, H));
        CardCaption(g, x, y, w, I18n.Format("OPTIONS · VOTED {0} OF {1}", "ВАРИАНТЫ · ПРОГОЛОСОВАЛИ {0} ИЗ {1}",
            act.Count(m => t.Voted.Contains(m.Handle)), act.Count));
        float ry = y + 40;
        foreach (var o in t.Options)
            ry = DrawCollabEntry(g, x + 16, iw, ry, "opt:" + o.Id, o.Author, o.Id.StartsWith('I') ? "idea" : "proposal", o.Id, "", o.Text);
        if (t.Options.Count == 0)
            Theme.DrawText(g,
                I18n.T("No options yet: a member offers one as a proposal.",
                    "Вариантов пока нет: участник предложит его типом «предложение»."),
                PanelTypography.Get(12f), TextSec, new RectangleF(x + 16, ry, iw, 28));
        string voted = t.Voted.Count > 0
            ? I18n.T("Voted: ", "Проголосовали: ") + string.Join(", ", t.Voted.Select(h => "@" + h))
                + I18n.T(" · the votes open when everyone has voted", " · голоса откроются, когда проголосуют все")
            : I18n.T("Ranked vote (Borda): the best gets the most points; a tie comes to you.",
                "Ранжированное голосование (Борда): лучший получает больше очков; ничья придёт к вам.");
        DrawFitted(g, voted, PanelTypography.Get(11.5f), Theme.TextTertiary, new RectangleF(x + 16, y + H - 28, iw, 20));
        return y + H + 12;
    }

    // Mini kanban of subtasks (parts in split work): free · in progress · (in review) · done. A click shows the details.
    float DrawCollabBoard(Graphics g, float x, float w, float y, CollabTable t)
    {
        string[] cols = t.IsSplit ? new[] { "open", "claimed", "done" } : new[] { "open", "claimed", "review", "done" };
        var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
        int maxInCol = cols.Max(c => live.Count(k => k.Status == c));
        const float CardH = 58;
        var decision = !t.IsSplit ? t.Decisions.LastOrDefault() : null;
        float top = y + 40 + (decision != null ? 28 : 0);
        var opened = collabOpenTask != null ? live.FirstOrDefault(k => k.Id == collabOpenTask) : null;
        var detailLines = new List<string>();
        if (opened != null)
        {
            if (opened.Early) detailLines.Add(I18n.T("Early claim (waits for dependencies before submit)",
                "Ранний старт (сдача после завершения зависимостей)"));
            if (opened.HandoffFrom.Length > 0) detailLines.Add(I18n.Format("Handed off from @{0}", "Передана от @{0}", opened.HandoffFrom));
            if (opened.Detail.Length > 0) detailLines.Add(opened.Detail);
            if (opened.Files.Length > 0) detailLines.Add(I18n.T("Files: ", "Файлы: ") + string.Join(", ", opened.Files));
            if (opened.Deps.Length > 0) detailLines.Add(I18n.T("After: ", "После: ") + string.Join(", ", opened.Deps));
            if (opened.Progress.Length > 0) detailLines.Add(I18n.T("Progress: ", "Ход работы: ") + opened.Progress);
            if (opened.Result.Length > 0) detailLines.Add(I18n.T("Result: ", "Результат: ") + opened.Result);
            foreach (var tn in opened.Notes) detailLines.Add($"[{I18n.T("Note", "Заметка")} @{tn.By}] {tn.Text}");
            if (detailLines.Count == 0) detailLines.Add(I18n.T("No details yet.", "Подробностей пока нет."));
        }
        float iw = w - 32;
        var df = PanelTypography.Get(11.5f);
        var wrapped = detailLines.SelectMany(l => WrapLines(g, l, df, iw - 20, 4)).Take(14).ToList();
        float detailH = opened != null ? 30 + wrapped.Count * 15 + 12 : 0;
        float H = (top - y) + 24 + (live.Count == 0 ? 40 : maxInCol * (CardH + 6)) + 6 + detailH + 8;
        Surface(g, new RectangleF(x, y, w, H));
        int done = live.Count(k => k.Status == "done");
        string cap = (t.IsSplit ? I18n.T("PARTS OF THE TASK", "ЧАСТИ ЗАДАЧИ") : t.Phase == "plan" ? I18n.T("PLAN", "ПЛАН") : I18n.T("SUBTASKS", "ПОДЗАДАЧИ"))
            + (live.Count > 0 ? I18n.Format(" · DONE {0} OF {1}", " · ГОТОВО {0} ИЗ {1}", done, live.Count) : "");
        CardCaption(g, x, y, w, cap);
        if (decision != null)
        {
            var dr = new RectangleF(x + 16, y + 36, iw, 22);
            Theme.DrawChip(g, new RectangleF(dr.X, dr.Y + 2, 30, 18), decision.Id, Theme.SuccessText, Theme.SuccessSubtle, PanelTypography.Get(10.5f, true));
            DrawFitted(g, (decision.By == "owner" ? I18n.T("owner: ", "владелец: ") : "") + decision.Label, PanelTypography.Get(12f), TextSec,
                new RectangleF(dr.X + 38, dr.Y, dr.Width - 38, 22));
            _tips.Add((dr, WrapTooltipText(decision.Text)));
        }
        float gap = 6, cw = (iw - gap * (cols.Length - 1)) / cols.Length;
        for (int c = 0; c < cols.Length; c++)
        {
            float cx = x + 16 + c * (cw + gap);
            var items = live.Where(k => k.Status == cols[c]).ToList();
            string head = CollabMode.TaskStatusName(cols[c]);
            head = char.ToUpper(head[0]) + head[1..];
            Theme.DrawText(g, head + (items.Count > 0 ? " · " + items.Count : ""), PanelTypography.Get(11f, true),
                cols[c] == "done" ? Theme.SuccessText
                    : cols[c] == "review" ? Theme.WarningText
                    : cols[c] == "claimed" ? Theme.WithAlpha(Theme.Teal, 235)
                    : TextSec,
                new RectangleF(cx, top, cw, 18));
            float cy = top + 22;
            foreach (var k in items)
            {
                var card = new RectangleF(cx, cy, cw, CardH);
                bool sel = collabOpenTask == k.Id, hov = card.Contains(BodyMousePos);
                Theme.FillRound(g, card, 9, sel
                    ? Theme.Composite(Theme.WithAlpha(Theme.Teal, 34), Theme.Surface)
                    : hov ? Theme.SurfaceHover : Theme.SurfaceRaised);
                Theme.StrokeRound(g, card, 9, sel ? Theme.WithAlpha(Theme.Teal, 160) : Theme.Border);
                var idf = PanelTypography.Get(10f, true);
                float idw = Theme.MeasureChipWidth(g, k.Id, idf);
                Theme.DrawChip(g, new RectangleF(card.X + 6, card.Y + 6, idw, 16), k.Id, TextPri, Theme.WithAlpha(Theme.Teal, 50), idf);
                string who = k.Owner.Length > 0 ? "@" + k.Owner : "—";
                DrawFitted(g, who, PanelTypography.Get(10.5f), k.Owner.Length > 0 ? TextSec : Theme.TextTertiary,
                    new RectangleF(card.X + idw + 10, card.Y + 5, card.Width - idw - 16, 17));
                var tl = WrapLines(g, k.Title, PanelTypography.Get(11.5f, true), card.Width - 12, 2);
                float ty = card.Y + 23;
                foreach (var l in tl)
                {
                    Theme.DrawText(g, l, PanelTypography.Get(11.5f, true), TextPri, new RectangleF(card.X + 6, ty, card.Width - 10, 16));
                    ty += 15;
                }
                if (k.Deps.Length > 0 && k.Status == "open" && tl.Count < 2)
                    DrawFitted(g, I18n.T("after ", "после ") + string.Join(", ", k.Deps), PanelTypography.Get(10.5f), Theme.TextTertiary,
                        new RectangleF(card.X + 6, ty, card.Width - 10, 15));
                string id = k.Id;
                _hits.Add((card, () => CollabView(() => collabOpenTask = collabOpenTask == id ? null : id)));
                _tips.Add((card, WrapTooltipText(
                    $"{k.Id} «{k.Title}» · {CollabMode.TaskStatusName(k.Status)}{(k.Owner.Length > 0 ? " · @" + k.Owner : "")}{(k.Files.Length > 0 ? "\n" + string.Join("\n", k.Files) : "")}")));
                cy += CardH + gap;
            }
        }
        if (live.Count == 0)
            Theme.DrawText(g,
                t.IsSplit
                    ? I18n.T("No parts yet: the members agree who does what and take parts themselves.",
                        "Частей пока нет: участники договариваются, кто что делает, и берут части сами.")
                    : I18n.T("No subtasks yet: the members add them themselves.", "Подзадач пока нет: участники добавят их сами."),
                PanelTypography.Get(12f), TextSec, new RectangleF(x + 16, top + 18, iw, 36));
        if (opened != null)
        {
            float dy = y + H - 8 - detailH;
            var box = new RectangleF(x + 16, dy, iw, detailH - 6);
            Theme.FillRound(g, box, 9, Theme.Bg1);
            Theme.StrokeRound(g, box, 9, Theme.WithAlpha(Theme.Teal, 90));
            DrawFitted(g,
                $"{opened.Id} «{opened.Title}» · {CollabMode.TaskStatusName(opened.Status)}{(opened.Owner.Length > 0 ? " · @" + opened.Owner : "")}",
                PanelTypography.Get(12f, true), TextPri, new RectangleF(box.X + 10, box.Y + 6, box.Width - 20, 18));
            float ly = box.Y + 28;
            foreach (var l in wrapped) { Theme.DrawText(g, l, df, TextSec, new RectangleF(box.X + 10, ly, box.Width - 20, 15)); ly += 15; }
        }
        return y + H + 12;
    }

    float DrawCollabFeed(Graphics g, float x, float w, float y, CollabTable t, string caption, HashSet<string> types, int rows)
    {
        var pick = t.Posts.Where(p => types.Contains(p.Type) && (t.Phase != "discuss" || p.Seq > 0)).TakeLast(rows).ToList();
        float iw = w - 32, H = 40 + 6;
        foreach (var p in pick) H += EntryHeight(g, "post:" + p.Seq, p.Text, iw);
        if (pick.Count == 0) H += 34;
        Surface(g, new RectangleF(x, y, w, H));
        CardCaption(g, x, y, w, caption);
        float ry = y + 40;
        foreach (var p in pick)
        {
            string note = (p.To.Length > 0 ? "→ @" + p.To : "")
                + (p.ReplyTo > 0 ? (p.To.Length > 0 ? " · " : "") + "↩ #" + p.ReplyTo : "")
                + (p.Task.Length > 0 && p.Type != "task" ? (p.To.Length > 0 || p.ReplyTo > 0 ? " · " : "") + p.Task : "")
                + (p.Option.Length > 0 ? " " + p.Option : "");
            ry = DrawCollabEntry(g, x + 16, iw, ry, "post:" + p.Seq, p.From, p.Type, note.Trim(), Hm(p.Ts), p.Text);
        }
        if (pick.Count == 0) Theme.DrawText(g, I18n.T("Quiet so far.", "Пока тихо."), PanelTypography.Get(12f), TextSec, new RectangleF(x + 16, ry, iw, 26));
        return y + H + 12;
    }

    float DrawCollabSummary(Graphics g, float x, float w, float y, CollabTable t)
    {
        var act = t.Active.ToList();
        float iw = w - 32;
        var f = PanelTypography.Get(12f);
        bool cut = false;
        var lines = new List<string>();
        if (t.Summary.Length > 0) lines = WrapLinesWithTruncation(g, t.Summary, f, iw, collabSummaryOpen ? 40 : 6, out cut, preserveNewlines: true);
        bool more = t.Summary.Length > 0 && (collabSummaryOpen || cut);
        float H = 40 + Math.Max(1, lines.Count) * 16 + (more ? 24 : 0) + 34;
        Surface(g, new RectangleF(x, y, w, H));
        Wash(g, new RectangleF(x, y, w, H), Theme.Success, 18);
        CardCaption(g, x, y, w, I18n.Format("SUMMARY · CONFIRMED {0} OF {1}", "ИТОГ · ПОДТВЕРДИЛИ {0} ИЗ {1}", act.Count(m => m.Ready == "wrapup"), act.Count));
        float ly = y + 40;
        if (lines.Count == 0)
        {
            Theme.DrawText(g, I18n.Format("@{0} writes the joint summary…", "@{0} пишет общий итог…", t.Lead?.Handle ?? "?"), f, TextSec,
                new RectangleF(x + 16, ly, iw, 16));
            ly += 16;
        }
        foreach (var l in lines) { Theme.DrawText(g, l, f, TextPri, new RectangleF(x + 16, ly, iw, 16)); ly += 16; }
        if (more)
        {
            var link = new RectangleF(x + 16, ly + 4, 200, 18);
            Theme.DrawText(g, collabSummaryOpen ? I18n.T("Fold ▴", "Свернуть ▴") : I18n.T("Show in full ▾", "Показать полностью ▾"),
                PanelTypography.Get(11.5f, true), Theme.AccentText, link);
            _hits.Add((link, () => CollabView(() => collabSummaryOpen = !collabSummaryOpen)));
        }
        Theme.DrawText(g, I18n.T("When everyone confirms, the table closes by itself.", "Когда подтвердят все, стол закроется сам."),
            PanelTypography.Get(11.5f), Theme.TextTertiary, new RectangleF(x + 16, y + H - 28, iw, 20));
        return y + H + 12;
    }

    // The owner's line: typed straight from the keyboard (the panel catches the keys), Enter sends.
    float DrawCollabComposer(Graphics g, float x, float w, float y, CollabTable t)
    {
        const float H = 52;
        Surface(g, new RectangleF(x, y, w, H));
        var send = new RectangleF(x + w - 10 - 44, y + 9, 44, 34);
        var target = new RectangleF(send.X - 8 - 104, y + 9, 104, 34);
        var field = new RectangleF(x + 10, y + 9, target.X - 8 - (x + 10), 34);
        bool typing = _composerText.Length > 0;
        Theme.FillRound(g, field, 9, Theme.SurfaceRaised);
        Theme.StrokeRound(g, field, 9, typing ? Theme.WithAlpha(Theme.Teal, 160) : Theme.Border);
        var tf = PanelTypography.Get(12.5f);
        var inner = RectangleF.Inflate(field, -10, 0);
        if (typing)
        {
            string shown = _composerText + ((int)(_motion.Seconds * 2) % 2 == 0 ? "▏" : " ");
            while (shown.Length > 4 && Theme.MeasureText(g, shown, tf).Width > inner.Width) shown = shown[Math.Min(4, shown.Length - 1)..];
            if (shown.Length < _composerText.Length) shown = "…" + shown;
            Theme.DrawText(g, shown, tf, TextPri, inner);
        }
        else Theme.DrawText(g, I18n.T("Write to the table…", "Написать столу…"), tf, Theme.TextTertiary, inner);
        _hits.Add((field, () => { _composerOpen = true; Invalidate(); }));
        _tips.Add((field, I18n.T("Just type: the panel catches the keys. Enter sends, Esc clears.",
            "Просто печатайте: панель ловит клавиши. Enter — отправить, Esc — стереть.")));
        bool th = target.Contains(BodyMousePos);
        Theme.FillRound(g, target, 9, th ? Theme.SurfaceHover : Theme.SurfaceRaised);
        Theme.StrokeRound(g, target, 9, collabTarget.Length > 0 ? Theme.WithAlpha(Theme.Teal, 150) : Theme.Border);
        DrawFitted(g, (collabTarget.Length == 0 ? I18n.T("Everyone", "Всем") : "@" + collabTarget) + " ▾",
            PanelTypography.Get(12f, true), TextPri, RectangleF.Inflate(target, -10, 0));
        _hits.Add((target, () =>
        {
            var handles = t.Members.Where(m => m.Status != "left").Select(m => m.Handle).ToList();
            int i = handles.IndexOf(collabTarget);
            collabTarget = i + 1 < handles.Count ? handles[i + 1] : "";
            Invalidate();
        }));
        _tips.Add((target, I18n.T("Recipient: everyone or one member (click to switch)", "Получатель: все или один участник (нажмите, чтобы сменить)")));
        Theme.DrawButton(g, send, "", ButtonKind.Primary, send.Contains(BodyMousePos) ? ButtonState.Hover : ButtonState.Normal, null, 9, icon: IconKind.Send);
        _hits.Add((send, () => SubmitComposerMessage(false)));
        _tips.Add((send, I18n.T("Send · Enter. Marked «From the owner», wakes the members", "Отправить · Enter. Помечено «От владельца», будит участников")));
        bool fresh = _composerFeedback.Length > 0 && DateTime.Now < _composerFeedbackUntil;
        Theme.DrawText(g,
            fresh
                ? _composerFeedback
                : I18n.T("Enter — send · the agents get it in their next answer", "Enter — отправить · агенты получат это в следующем ответе"),
            PanelTypography.Get(11.5f), fresh ? Theme.TextSecondary : Theme.TextTertiary, new RectangleF(x + 14, y + H + 2, w - 28, 18));
        return y + H + 26;
    }
}
