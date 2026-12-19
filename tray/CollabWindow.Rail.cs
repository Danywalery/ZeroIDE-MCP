namespace ZeroIDE.Mcp;

// Left column (#GPXK v3, after the owner's reference), the sidebar of an AI chat app: the ZeroIDE mark and name on top,
// then short lists without frames or connector lines, the active item on a soft graphite fill.
// «Stages»: the table's phases as list items (done — a quiet ✓, current — highlighted with a Teal dot, the round and one
// line of what it waits for, future — a ring); a click shows where the stage began in the chat.
// «Agents»: avatar with a state dot, name, the state in a word and the current T* small. A click selects the member
// (details on the right) and filters the chat / the board by them, a second click clears both; «⋯» on hover.
// Compact (narrow window): icons only — the stage dots and the avatars, everything else is in the tooltips.
internal sealed partial class CollabTableWindow
{
    float _railScroll, _railH, _railViewH;
    RectangleF _railView;
    readonly Dictionary<string, RectangleF> _railCardRects = new(StringComparer.OrdinalIgnoreCase);

    internal RectangleF GetRailCardRectForTest(string handle) => _railCardRects.TryGetValue(handle, out var r) ? r : RectangleF.Empty;
    internal string MemberFilterForTest => _memberFilter;

    /// <summary>The task a member holds now: in progress first, then in review.</summary>
    internal static CollabTask? CurrentTaskOf(CollabTable t, string handle) =>
        t.Tasks.Where(k => string.Equals(k.Owner, handle, StringComparison.OrdinalIgnoreCase) && k.Status is "claimed" or "review")
            .OrderBy(k => k.Status == "claimed" ? 0 : 1).ThenBy(k => TaskOrder(k.Id)).FirstOrDefault();

    /// <summary>The table cannot move to the next phase without this member («@handle» in waitingFor). In the Work phase
    /// waitingFor lists unfinished tasks («T2 @x»): those are in the task list, so they do not mark the member here.</summary>
    internal static bool TableWaitsFor(CollabTable t, string handle) =>
        t.IsOpen && t.WaitingFor.Any(w => string.Equals(w.Trim().TrimStart('@'), handle, StringComparison.OrdinalIgnoreCase));

    /// <summary>State in words; a step limit reported by the server outranks everything else.</summary>
    internal static (string Text, Color Color) RailState(CollabMember m) =>
        m.Status == "active" && m.State == "step_limit"
            ? (I18n.T("step limit reached", "лимит шагов"), Theme.Danger)
            : (CollabMode.MemberStateName(m), CollabMode.MemberStateColor(m));

    /// <summary>Index of the current stage in <see cref="CollabTable.Phases"/>; Phases.Count once the table is closed.</summary>
    internal static int CurrentStageIndex(CollabTable t) => !t.IsOpen ? t.Phases.Count : Math.Max(0, t.Phases.IndexOf(t.Phase));

    /// <summary>One calm line under the current stage: pause, the owner's decision, subtasks done, or whom the stage waits for.</summary>
    internal static string StageNote(CollabTable t)
    {
        if (!t.IsOpen) return "";
        if (t.Paused) return I18n.T("paused", "на паузе");
        if (t.PendingOwner) return I18n.T("waiting for your decision", "ждёт вашего решения");
        if (t.Phase is "work" or "split")
        {
            var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
            if (live.Count > 0)
                return I18n.Format("{0} of {1} done", "готово {0} из {1}", live.Count(k => k.Status == "done"), live.Count);
        }
        var who = t.WaitingFor.Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
        if (who.Count == 0) return "";
        return I18n.T("waiting: ", "ждём: ") + string.Join(", ", who.Take(2)) + (who.Count > 2 ? " +" + (who.Count - 2) : "");
    }

    /// <summary>The colour a state word is written in. Only what needs attention keeps a colour (a step limit, silence);
    /// working / waiting / done are quiet gray words — the coloured dot on the avatar already says it.</summary>
    static Color StateTextColor(Color c) =>
        c == Theme.Danger ? Theme.DangerText
        : c == Theme.Warning ? Theme.WarningText
        : c == Theme.Teal || c == Theme.Success ? Calm.Text2
        : Calm.Text3;

    static Color RailRowFill(Color tint, int alpha) => Theme.Composite(Theme.WithAlpha(tint, alpha), Calm.Side);

    void RailClick(string handle)
    {
        bool again = _sel.Is("member", handle);
        if (_view == CollabView.Tasks)
        {
            bool on = string.Equals(_boardMember, handle, StringComparison.OrdinalIgnoreCase);
            _boardMember = again && on ? "" : handle;
            _boardScroll = 0;
        }
        else if (_view == CollabView.Chat)
        {
            bool on = string.Equals(_memberFilter, handle, StringComparison.OrdinalIgnoreCase);
            if (again == on) FilterByMember(handle);   // toggles: on with the first click, off with the second
        }
        if (again) ClearSelection(); else SelectItem("member", handle);
    }

    string RailTip(CollabTable t, CollabMember m)
    {
        var lines = new List<string> { "@" + m.Handle + (m.Model.Length > 0 ? " · " + m.Model : "") + " — " + RailState(m).Text };
        var cur = CurrentTaskOf(t, m.Handle);
        if (cur != null) lines.Add(cur.Id + " «" + cur.Title + "» — " + CollabMode.TaskStatusName(cur.Status));
        if (m.Brief.Length > 0) lines.Add(I18n.T("Task: ", "Задача: ") + (m.Brief.Length > 200 ? m.Brief[..199] + "…" : m.Brief));
        if (m.Checkpoint.Length > 0) lines.Add(I18n.T("Restore point: ", "Точка восстановления: ") + m.Checkpoint);
        lines.Add(CollabMode.UsageMetrics(m));
        lines.Add(_view == CollabView.Tasks ? I18n.T("Click: details and only this member's tasks", "Клик: подробности и только его задачи")
            : _view == CollabView.Chat ? I18n.T("Click: details and only this member's messages", "Клик: подробности и только его сообщения")
            : I18n.T("Click: details", "Клик: подробности"));
        return string.Join(Environment.NewLine, lines);
    }

    string RailTaskTip(CollabTask k) =>
        k.Id + " «" + k.Title + "» — " + CollabMode.TaskStatusName(k.Status)
        + (k.Progress.Length > 0 ? Environment.NewLine + k.Progress : "")
        + Environment.NewLine + I18n.T("Click: the task's details on the right", "Клик: подробности задачи справа");

    /// <param name="under">The colour behind the avatar: the state dot gets a ring of it.</param>
    void PaintRailAvatar(Graphics g, RectangleF ar, CollabMember m, Color under)
    {
        bool active = m.Status == "active";
        Color av = AgentColor(m.Handle);
        float rad = ar.Width / 2;
        Theme.FillRound(g, ar, rad, Theme.Composite(Theme.WithAlpha(av, active ? 60 : 22), under));
        Theme.DrawText(g, m.Handle.Length > 0 ? AvatarText(m.Handle) : "?", Theme.SmallStrong, active ? av : Calm.Text3, ar, StringAlignment.Center);
        var (_, sc) = RailState(m);
        var dot = new PointF(ar.Right - 3, ar.Bottom - 3);
        Theme.DrawStatusDot(g, dot, 5.4f, under);
        Theme.DrawStatusDot(g, dot, 3.8f, sc, halo: active && m.DisplayState == "working");
    }

    void ShowRailMenu(CollabTable t, CollabMember m)
    {
        var menu = new ContextMenuStrip();
        Theme.StyleMenu(menu);
        string handle = m.Handle, tid = t.Id, brief = m.Brief;
        menu.Items.Add(I18n.Format("Write to @{0}", "Написать @{0}", handle), null, (_, _) => SetComposerTarget(handle));
        bool filtered = string.Equals(_memberFilter, handle, StringComparison.OrdinalIgnoreCase);
        menu.Items.Add(filtered
                ? I18n.T("Show all messages", "Показать все сообщения")
                : I18n.Format("Only @{0}'s messages", "Только сообщения @{0}", handle),
            null, (_, _) => FilterByMember(handle));
        if (m.Status == "active")
            menu.Items.Add(I18n.T("Mark away — table stops waiting", "Отметить «отошёл» — стол не ждёт"), null,
                (_, _) => Act("member", new { table = tid, member = handle, status = "away" }));
        else if (m.Status == "away")
            menu.Items.Add(I18n.T("Mark back", "Отметить «вернулся»"), null, (_, _) => Act("member", new { table = tid, member = handle, status = "active" }));
        if (brief.Length > 0)
            menu.Items.Add(I18n.T("Copy member's task", "Скопировать задачу участника"), null, (_, _) =>
            {
                try { Clipboard.SetText(brief); Toast(I18n.T("Task copied", "Задача скопирована")); } catch { }
            });
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(menu.Dispose)); } catch { menu.Dispose(); } };
        menu.Show(Cursor.Position);
    }

    // ---------------------------------------------------------------- entry point
    partial void PaintRail(Graphics g, CollabTable t, RectangleF r, bool compact)
    {
        _railCardRects.Clear();
        // The window's own background, no frame. Flush with the window edge — a plain rectangle, otherwise soft corners.
        if (r.X < 2) using (var b = new SolidBrush(Calm.Side)) g.FillRectangle(b, r);
        else Theme.FillRound(g, r, 12, Calm.Side);

        var members = t.Members.Where(m => m.Status != "left").ToList();
        var left = t.Members.Where(m => m.Status == "left" && !m.Retired).ToList();
        // A reopened table keeps its earlier agents below the current ones, under a caption of their own
        var retired = t.Members.Where(m => m.Retired).ToList();
        if (compact) { PaintRailCompact(g, t, r, members); return; }

        // Brand row, as tall as the chat panel's header: the ZeroIDE mark and name (as the reference's logo row)
        float brandH = PanelInset + HeaderH;
        var logo = new RectangleF(r.X + 18, r.Y + (brandH - 30) / 2f, 30, 30);
        Theme.DrawLogo(g, logo);
        float bh = LineH(g, Theme.Title, 2f);
        Theme.DrawText(g, Theme.ProductName, Theme.Title, Calm.Text1, new RectangleF(logo.Right + 11, r.Y + (brandH - bh) / 2f, r.Width - 80, bh));

        var view = new RectangleF(r.X, r.Y + brandH, r.Width, Math.Max(40, r.Height - brandH - 8));
        _railView = view;
        var save = g.Save();
        g.SetClip(view);
        float x = r.X + 12, w = r.Width - 24;
        float startY = view.Y + 6 - _railScroll, y = startY;

        if (t.Phases.Count > 0)
        {
            int cur = CurrentStageIndex(t);
            string pos = !t.IsOpen
                ? I18n.T("finished", "завершён")
                : I18n.Format("{0} of {1}", "{0} из {1}", Math.Min(cur + 1, t.Phases.Count), t.Phases.Count);
            y = RailCaption(g, x + 6, y, w - 12, I18n.T("Stages", "Этапы"), pos);
            y = PaintStages(g, t, view, x, y, w);
            y += 20;
        }

        y = RailCaption(g, x + 6, y, w - 12, I18n.T("Agents", "Агенты"), members.Count > 0 ? members.Count.ToString() : "");
        foreach (var m in members.Concat(left)) y = PaintAgentRow(g, t, m, view, x, y, w);

        if (members.Count == 0)
        {
            Theme.DrawText(g, I18n.T("Nobody yet. Paste the join phrase into a chat.", "Пока никого. Вставьте фразу подключения в чат."),
                Theme.Small, Calm.Text3, new RectangleF(x + 6, y + 2, w - 12, 60), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
            y += 62;
        }
        else if (t.Expected is int exp && exp > members.Count && t.IsOpen)
        {
            // A free seat: a dashed ring where the avatar will be
            float h = Math.Max(44f, StrongH(g) + 14);
            var ar = new RectangleF(x + 10, y + (h - 32) / 2, 32, 32);
            using (var pen = new Pen(Theme.BorderStrong, 1.2f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
                g.DrawEllipse(pen, ar.X, ar.Y, ar.Width, ar.Height);
            Theme.DrawText(g, I18n.Format("Waiting for {0} more", "Ждём ещё {0}", exp - members.Count), Theme.Small, Calm.Text3,
                new RectangleF(ar.Right + 12, y, w - ar.Width - 30, h));
            y += h + 2;
        }

        if (retired.Count > 0)
        {
            y += 14;
            y = RailCaption(g, x + 6, y, w - 12, I18n.T("Earlier agents", "Прежний состав"), retired.Count.ToString());
            foreach (var m in retired) y = PaintAgentRow(g, t, m, view, x, y, w);
        }

        _railH = y - startY + 8;
        _railViewH = view.Height;
        if (_railScroll > _railH - _railViewH) _railScroll = Math.Max(0, _railH - _railViewH);
        g.Restore(save);
        DrawScrollbar(g, view, _railScroll, _railH, _railViewH);
    }

    /// <summary>A quiet section label in sentence case, with an optional note on the right.</summary>
    static float RailCaption(Graphics g, float x, float y, float w, string text, string right = "")
    {
        float h = Math.Max(CapH(g), StrongH(g));
        float rw = right.Length > 0 ? Theme.MeasureText(g, right, Theme.Caption).Width + 4 : 0;
        Theme.DrawText(g, text, Theme.Small, Calm.Text3, new RectangleF(x, y, w - rw - 4, h));
        if (rw > 0) Theme.DrawText(g, right, Theme.Caption, Calm.Text3, new RectangleF(x + w - rw, y, rw, h), StringAlignment.Far);
        return y + h + 6;
    }

    // ---------------------------------------------------------------- stages: list items, the current one highlighted
    static void DrawStageDot(Graphics g, PointF c, int i, int cur, bool open, bool paused)
    {
        if (i < cur) Theme.DrawIcon(g, IconKind.Check, new RectangleF(c.X - 6f, c.Y - 6f, 12, 12), Calm.Text3, 1.9f);
        else if (i == cur && open) Theme.DrawStatusDot(g, c, 4.6f, paused ? Theme.Warning : Theme.Teal, halo: true);
        else Theme.StrokeRound(g, new RectangleF(c.X - 4.5f, c.Y - 4.5f, 9, 9), 4.5f, Theme.TextDisabled, 1.4f);
    }

    float PaintStages(Graphics g, CollabTable t, RectangleF view, float x, float y, float w)
    {
        var phases = t.Phases;
        int n = phases.Count, cur = CurrentStageIndex(t);
        float lh = LineH(g, Theme.BodyStrong, 2f), capH = CapH(g);
        float rowH = Math.Max(34f, lh + 12);
        string note = StageNote(t);
        float dotX = x + 18, labelX = dotX + 16;

        for (int i = 0; i < n; i++)
        {
            bool isCur = i == cur && t.IsOpen, done = i < cur, reach = i <= cur || !t.IsOpen;
            float h = rowH + (isCur && note.Length > 0 ? capH - 4 : 0);
            var row = new RectangleF(x, y, w, h);
            bool hov = reach && Hover(row) && view.Contains(_mouse);
            Color under = isCur ? Calm.Raised2 : hov ? Calm.Veil(Calm.Side, 10) : Calm.Side;
            if (under != Calm.Side) Theme.FillRound(g, row, 10, under);

            float cy = y + rowH / 2f;
            DrawStageDot(g, new PointF(dotX, cy), i, cur, t.IsOpen, t.Paused);
            string right = isCur && phases[i] == "discuss" && t.MaxRounds > 1 ? I18n.Format("round {0}/{1}", "раунд {0}/{1}", t.Round, t.MaxRounds) : "";
            float rw = right.Length > 0 ? Theme.MeasureText(g, right, Theme.Caption).Width + 4 : 0;
            Theme.DrawText(g, CollabMode.PhaseName(phases[i]), isCur ? Theme.BodyStrong : Theme.Body,
                isCur ? Calm.Text1 : done ? Calm.Text2 : Calm.Text3,
                new RectangleF(labelX, cy - lh / 2f, Math.Max(0, row.Right - 12 - rw - labelX), lh));
            if (rw > 0)
                Theme.DrawText(g, right, Theme.Caption, Calm.Text2, new RectangleF(row.Right - 12 - rw, cy - capH / 2f, rw, capH), StringAlignment.Far);
            if (isCur && note.Length > 0)
                Theme.DrawText(g, note, Theme.Caption, t.Paused || t.PendingOwner ? Theme.WarningText : Calm.Text2,
                    new RectangleF(labelX, cy + lh / 2f - 4, Math.Max(0, row.Right - 12 - labelX), capH));

            var hit = RectangleF.Intersect(row, view);
            if (!hit.IsEmpty)
            {
                _tips.Add((hit, PhaseTip(t, i, cur)));
                if (reach) { string ph = phases[i]; _hits.Add((hit, () => JumpToPhase(t, ph))); }
            }
            y += h + 2;
        }
        return y - 2;
    }

    // ---------------------------------------------------------------- agents: avatar, name, state in a word, current T*
    float PaintAgentRow(Graphics g, CollabTable t, CollabMember m, RectangleF view, float x, float y, float w)
    {
        float lhS = LineH(g, Theme.BodyStrong, 3f), lhC = CapH(g);
        float h = Math.Max(50f, lhS + lhC + 14);
        var row = new RectangleF(x, y, w, h);
        bool gone = m.Status == "left";
        bool sel = _sel.Is("member", m.Handle);
        bool filtered = (_view == CollabView.Chat && string.Equals(_memberFilter, m.Handle, StringComparison.OrdinalIgnoreCase))
            || (_view == CollabView.Tasks && string.Equals(_boardMember, m.Handle, StringComparison.OrdinalIgnoreCase));
        bool hov = Hover(row) && view.Contains(_mouse);
        var (stateText, stateColor) = RailState(m);

        Color under = sel || filtered ? Calm.Raised2 : hov ? Calm.Veil(Calm.Side, 10) : Calm.Side;
        if (under != Calm.Side) Theme.FillRound(g, row, 10, under);

        // The row's own click goes first: the T* and «⋯» registered later win inside their rectangles
        var hitRow = RectangleF.Intersect(row, view);
        if (!hitRow.IsEmpty)
        {
            string handle = m.Handle;
            _hits.Add((hitRow, () => RailClick(handle)));
            _tips.Add((hitRow, RailTip(t, m)));
            _railCardRects[m.Handle] = hitRow;
        }

        var ar = new RectangleF(row.X + 10, row.Y + (h - 32) / 2f, 32, 32);
        PaintRailAvatar(g, ar, m, under);

        bool showMenu = !gone && (hov || sel);
        float tx = ar.Right + 12, textRight = row.Right - (showMenu ? 36 : 12);
        float ty = row.Y + (h - lhS - lhC) / 2f;
        // The name as the chat writes it (no «@»); tooltips and menus keep «@handle»
        Theme.DrawText(g, m.Handle, Theme.BodyStrong, gone ? Calm.Text3 : Calm.Text1, new RectangleF(tx, ty, Math.Max(0, textRight - tx), lhS));

        bool waits = TableWaitsFor(t, m.Handle);
        string line2 = stateText + (waits ? " · " + I18n.T("table waits", "ждём его") : "");
        Color c2 = waits && stateColor != Theme.Danger ? Theme.WarningText : StateTextColor(stateColor);
        float l2w = Math.Min(Theme.MeasureText(g, line2, Theme.Caption).Width + 2, Math.Max(0, textRight - tx));
        float ly = ty + lhS - 2;
        Theme.DrawText(g, line2, Theme.Caption, c2, new RectangleF(tx, ly, l2w, lhC));

        var cur = CurrentTaskOf(t, m.Handle);
        if (cur != null && !gone)
        {
            float sepW = Theme.MeasureText(g, "·", Theme.Caption).Width + 8;
            float idW = Theme.MeasureText(g, cur.Id, Theme.Caption).Width + 10;
            float idX = tx + l2w + sepW;
            if (idX + idW <= textRight + 4)
            {
                Theme.DrawText(g, "·", Theme.Caption, Calm.Text3, new RectangleF(tx + l2w, ly, sepW, lhC), StringAlignment.Center);
                var idR = new RectangleF(idX - 3, ly, idW, lhC);
                bool ih = Hover(idR) && view.Contains(_mouse);
                if (ih) Theme.FillRound(g, idR, 6, Calm.Hover);
                Theme.DrawText(g, cur.Id, Theme.Caption, ih ? Calm.Text1 : Calm.Text3, idR, StringAlignment.Center);
                var idHit = RectangleF.Intersect(idR, view);
                if (!idHit.IsEmpty)
                {
                    string kid = cur.Id;
                    _hits.Add((idHit, () => SelectItem("task", kid)));
                    _tips.Add((idHit, RailTaskTip(cur)));
                }
            }
        }

        if (showMenu)
        {
            var mb = new RectangleF(row.Right - 32, row.Y + (h - 26) / 2f, 26, 26);
            if (Hover(mb) && view.Contains(_mouse)) Theme.FillRound(g, mb, 8, Calm.Hover);
            Theme.DrawText(g, "⋯", Theme.SmallStrong, Calm.Text2, mb, StringAlignment.Center);
            var hitMenu = RectangleF.Intersect(mb, view);
            var member = m;
            if (!hitMenu.IsEmpty)
            {
                _hits.Add((hitMenu, () => ShowRailMenu(t, member)));
                _tips.Add((hitMenu, I18n.T("Actions for member", "Действия с участником")));
            }
        }
        return y + h + 2;
    }

    // ---------------------------------------------------------------- compact: the mark, stage dots and avatars only
    void PaintRailCompact(Graphics g, CollabTable t, RectangleF r, List<CollabMember> members)
    {
        _railView = r;
        var save = g.Save();
        g.SetClip(r);
        float cx = r.X + r.Width / 2f;
        float brandH = PanelInset + HeaderH;
        Theme.DrawLogo(g, new RectangleF(cx - 15, r.Y + (brandH - 30) / 2f, 30, 30));
        float y = r.Y + brandH + 4;
        int n = t.Phases.Count, cur = CurrentStageIndex(t);
        const float step = 24;
        for (int i = 0; i < n; i++)
        {
            var c = new PointF(cx, y + step / 2f);
            var hit = new RectangleF(r.X + 8, y, r.Width - 16, step);
            bool reach = i <= cur || !t.IsOpen;
            bool isCur = i == cur && t.IsOpen;
            Color under = isCur ? Calm.Raised2 : reach && Hover(hit) ? Calm.Veil(Calm.Side, 10) : Calm.Side;
            if (under != Calm.Side) Theme.FillRound(g, hit, 8, under);
            DrawStageDot(g, c, i, cur, t.IsOpen, t.Paused);
            string tip = PhaseTip(t, i, cur);
            if (i == cur && StageNote(t) is { Length: > 0 } note) tip = note + Environment.NewLine + tip;
            _tips.Add((hit, tip));
            if (reach) { string ph = t.Phases[i]; _hits.Add((hit, () => JumpToPhase(t, ph))); }
            y += step;
        }
        if (n > 0)
        {
            y += 10;
            using (var pen = new Pen(Calm.Line)) g.DrawLine(pen, r.X + 16, y, r.Right - 16, y);
            y += 14;
        }

        float capC = CapH(g);
        foreach (var m in members)
        {
            var ar = new RectangleF(cx - 16, y, 32, 32);
            var hit = RectangleF.Inflate(ar, 5, 5);
            bool sel = _sel.Is("member", m.Handle);
            Color under = sel ? Calm.Raised2 : Hover(hit) ? Calm.Veil(Calm.Side, 10) : Calm.Side;
            if (under != Calm.Side) Theme.FillRound(g, hit, 12, under);
            PaintRailAvatar(g, ar, m, under);
            if (TableWaitsFor(t, m.Handle)) Theme.DrawStatusDot(g, new PointF(ar.Right - 2, ar.Y + 3), 3.4f, Theme.Warning);
            var curTask = CurrentTaskOf(t, m.Handle);
            if (curTask != null)
                Theme.DrawText(g, curTask.Id, Theme.Caption, Calm.Text3, new RectangleF(r.X, hit.Bottom, r.Width, capC), StringAlignment.Center);
            string h = m.Handle;
            _hits.Add((hit, () => RailClick(h)));
            _tips.Add((hit, RailTip(t, m)));
            _railCardRects[m.Handle] = hit;
            y = hit.Bottom + (curTask != null ? capC : 0) + 8;
        }
        g.Restore(save);
    }

    partial void WheelRail(float delta, ref bool handled)
    {
        if (handled || !_railView.Contains(_mouse)) return;
        _railScroll = Math.Clamp(_railScroll - delta, 0, Math.Max(0, _railH - _railViewH));
        handled = true;
        Invalidate();
    }
}
