namespace ZeroIDE.Mcp;

// Right column (#GPXK T3), the twin of the left one: Bg0, no frames, the 8/16/24 grid.
// Nothing selected — «Tasks»: a quiet checklist of the subtasks grouped by status (in progress · in review · free · done)
// under a thin progress bar: status circle, T*, title, the owner's avatar, a red dot on a blocker. At the bottom one line
// of the decision and the summary — both open «All options and ideas» over the chat; «Board» opens the board over it.
// A click on a task, an agent (left column), a message or an option opens its details in this same column with
// «← Tasks»; Esc goes back. Over the chat (narrow window) the column gets its own ×. Usage is one quiet line at the very
// bottom; the full caveat is in its tooltip and in the Markdown export.
internal sealed partial class CollabTableWindow
{
    float _inspScroll, _inspH, _inspViewH;
    RectangleF _inspView;
    CollabSel _inspLastSel = CollabSel.None;
    readonly Dictionary<string, RectangleF> _inspTaskRects = new(StringComparer.OrdinalIgnoreCase);

    partial void ResetSideParts() { _railScroll = 0; _inspScroll = 0; _inspLastSel = CollabSel.None; _railCardRects.Clear(); _inspTaskRects.Clear(); }

    /// <summary>Where the last paint put a tooltip whose text matches (tests click buttons and rows by their tooltip).</summary>
    internal RectangleF TipRectForTest(Func<string, bool> match) => _tips.LastOrDefault(x => match(x.Tip)).Rect;
    internal List<RectangleF> TipRectsForTest(Func<string, bool> match) => _tips.Where(x => match(x.Tip)).Select(x => x.Rect).ToList();
    internal RectangleF GetChecklistRowRectForTest(string id) => _inspTaskRects.TryGetValue(id, out var r) ? r : RectangleF.Empty;
    internal void ClearSelectionForTest() => ClearSelection();
    internal void SetInspectorOverlayForTest(bool overlay, bool open) { _inspectorOverlay = overlay; _overlayOpen = open; }
    internal bool OverlayOpenForTest => _overlayOpen;

    /// <summary>One short usage cell: «≈10 250 tok. · 42 calls», «*» when the estimate is legacy or partial (details in the tooltip).</summary>
    internal static string ShortUsage(CollabMember m)
    {
        if (!m.HasUsageData) return I18n.T("no data", "нет данных");
        string s = "≈" + m.ApproxTokens.ToString("N0") + I18n.T(" tok.", " ток.") + (m.IsLegacyEstimate || m.IsPartialEstimate ? "*" : "");
        if (m.HasCallData) s += I18n.Format(" · {0} calls", " · {0} выз.", m.Calls + (m.HasToolCallData ? m.ToolCalls : 0));
        return s;
    }

    // Checklist groups, in reading order: what moves now first, what is finished last
    static readonly string[] ChecklistSolve = { "claimed", "review", "open", "done" };
    static readonly string[] ChecklistSplit = { "claimed", "open", "done" };

    static string ChecklistTitle(string col) => col switch
    {
        "claimed" => I18n.T("In progress", "В работе"),
        "review" => I18n.T("In review", "На ревью"),
        "done" => I18n.T("Done", "Готово"),
        _ => I18n.T("Free", "Свободные"),
    };

    partial void WheelInspector(float delta, ref bool handled)
    {
        if (handled || !_inspView.Contains(_mouse)) return;
        _inspScroll = Math.Clamp(_inspScroll - delta, 0, Math.Max(0, _inspH - _inspViewH));
        handled = true;
        Invalidate();
    }

    // ---------------------------------------------------------------- small building blocks
    /// <summary>A quiet section label in sentence case (the same as in the left column).</summary>
    float InspSection(Graphics g, float x, float y, float w, string title, string right = "")
    {
        float h = Math.Max(20f, StrongH(g));
        float rw = right.Length > 0 ? Theme.MeasureText(g, right, Theme.Caption).Width + 4 : 0;
        Theme.DrawText(g, title, Theme.SmallStrong, Calm.Text3, new RectangleF(x, y, Math.Max(0, w - rw - 4), h));
        if (rw > 0) Theme.DrawText(g, right, Theme.Caption, Calm.Text3, new RectangleF(x + w - rw, y, rw, h), StringAlignment.Far);
        return y + h + 4;
    }

    float InspWrapped(Graphics g, string text, Font f, Color c, float x, float y, float w, RectangleF clip, int maxLines, string key)
    {
        float lh = LineH(g, f, 2f);
        var all = WrapMultiline(g, text, f, w);
        bool open = _openedRightItems.Contains(key);
        bool cut = !open && all.Count > maxLines;
        float ly = y;
        foreach (var l in cut ? all.Take(maxLines) : all)
        {
            Theme.DrawText(g, l, f, c, new RectangleF(x, ly, w, lh), ellipsis: false);
            ly += lh;
        }
        if (cut || (open && all.Count > maxLines))
        {
            float ch = LineH(g, Theme.Caption, 2f);
            var lr = new RectangleF(x, ly + 2, 200, ch);
            Theme.DrawText(g, open ? I18n.T("Collapse ▴", "Свернуть ▴") : I18n.Format("Show all (+{0}) ▾", "Развернуть (+{0}) ▾", all.Count - maxLines),
                Theme.Caption, Theme.AccentText, lr);
            var hit = RectangleF.Intersect(lr, clip);
            if (!hit.IsEmpty) _hits.Add((hit, () => { if (!_openedRightItems.Add(key)) _openedRightItems.Remove(key); Invalidate(); }));
            ly += ch + 4;
        }
        return ly;
    }

    /// <summary>A clickable one-line row with hover; returns the next y.</summary>
    float InspRow(Graphics g, float x, float y, float w, RectangleF clip, Action? click, string tip, Action<RectangleF> draw, float h = 28)
    {
        h = Math.Max(h, LineH(g, Theme.SmallStrong, 8f));
        var row = new RectangleF(x - 6, y, w + 12, h);
        bool hov = click != null && Hover(row) && clip.Contains(_mouse);
        if (hov) Theme.FillRound(g, row, 8, RailRowFill(Calm.Text1, 12));
        draw(new RectangleF(x, y, w, h));
        var hit = RectangleF.Intersect(row, clip);
        if (!hit.IsEmpty)
        {
            if (click != null) _hits.Add((hit, click));
            if (tip.Length > 0) _tips.Add((hit, tip));
        }
        return y + h + 2;
    }

    /// <summary>Task checkbox, as in the reference's list: free — an empty rounded square; in progress — a Teal square inside;
    /// in review — a Warning one; done — filled with the accent and a ✓; dropped — struck through.</summary>
    static void DrawTaskCircle(Graphics g, PointF c, string status)
    {
        var box = new RectangleF(c.X - 8, c.Y - 8, 16, 16);
        if (status == "done")
        {
            Theme.FillRound(g, box, 5, Calm.Accent);
            Theme.DrawIcon(g, IconKind.Check, RectangleF.Inflate(box, -3.5f, -3.5f), Color.White, 2f);
        }
        else if (status is "claimed" or "review")
        {
            Color col = status == "review" ? Theme.Warning : Theme.Teal;
            Theme.StrokeRound(g, box, 5, col, 1.6f);
            Theme.FillRound(g, RectangleF.Inflate(box, -4.5f, -4.5f), 2f, col);
        }
        else if (status == "dropped")
        {
            Theme.StrokeRound(g, box, 5, Theme.TextDisabled, 1.4f);
            using var pen = new Pen(Theme.TextDisabled, 1.4f);
            g.DrawLine(pen, c.X - 4f, c.Y, c.X + 4f, c.Y);
        }
        else Theme.StrokeRound(g, box, 5, Calm.Text3, 1.5f);
    }

    float InspTaskRow(Graphics g, CollabTask k, float x, float y, float w, RectangleF clip)
    {
        string id = k.Id;
        return InspRow(g, x, y, w, clip, () => SelectItem("task", id), k.Id + " «" + k.Title + "» — " + CollabMode.TaskStatusName(k.Status)
            + (k.Owner.Length > 0 ? " · @" + k.Owner : ""), rr =>
        {
            DrawTaskCircle(g, new PointF(rr.X + 7, rr.Y + rr.Height / 2), k.Status);
            float iw = Theme.MeasureText(g, k.Id, Theme.Caption).Width + 4;
            Theme.DrawText(g, k.Id, Theme.Caption, Calm.Text3, new RectangleF(rr.X + 22, rr.Y, iw, rr.Height));
            Theme.DrawText(g, k.Title, Theme.Small, k.Status == "done" ? Calm.Text2 : Calm.Text1,
                new RectangleF(rr.X + 26 + iw, rr.Y, Math.Max(0, rr.Width - iw - 26), rr.Height));
        }, 30);
    }

    float InspPostRow(Graphics g, CollabPost p, float x, float y, float w, RectangleF clip)
    {
        int seq = p.Seq;
        return InspRow(g, x, y, w, clip, () => SelectItem("post", seq.ToString()), (p.Text.Length > 400 ? p.Text[..399] + "…" : p.Text), rr =>
        {
            string who = p.From == "owner" ? I18n.T("You", "Вы") : p.From is "system" or "" ? I18n.T("table", "стол") : "@" + p.From;
            Color wc = p.From == "owner" ? Theme.AccentText : p.From is "system" or "" ? Calm.Text3 : Calm.Text1;
            string hm = Hm(p.Ts);
            float tw = Theme.MeasureText(g, hm, Theme.Caption).Width + 6;
            Theme.DrawText(g, hm, Theme.Caption, Calm.Text3, new RectangleF(rr.X, rr.Y, tw, rr.Height));
            float ww = Math.Min(96, Theme.MeasureText(g, who, Theme.SmallStrong).Width + 6);
            Theme.DrawText(g, who, Theme.SmallStrong, wc, new RectangleF(rr.X + tw, rr.Y, ww, rr.Height));
            float cx = rr.X + tw + ww + 4;
            if (p.Type is "blocker" or "question" or "submit" or "review" or "result")
            {
                // The type is a small coloured word, not a chip
                string tn = CollabMode.TypeName(p.Type);
                float cw = Theme.MeasureText(g, tn, Theme.Caption).Width + 4;
                Theme.DrawText(g, tn, Theme.Caption, Theme.TextVariant(CollabMode.TypeColor(p.Type)), new RectangleF(cx, rr.Y, cw, rr.Height));
                cx += cw + 4;
            }
            Theme.DrawText(g, FirstLine(p.Text), Theme.Caption, Calm.Text2, new RectangleF(cx, rr.Y, Math.Max(0, rr.Right - cx), rr.Height));
        });
    }

    float InspButton(Graphics g, RectangleF r, string text, ButtonKind kind, IconKind? icon, RectangleF clip, Action click, string tip = "")
    {
        CalmButton(g, r, text, kind, icon, Hover(r) && clip.Contains(_mouse), Theme.SmallStrong);
        var hit = RectangleF.Intersect(r, clip);
        if (!hit.IsEmpty) { _hits.Add((hit, click)); if (tip.Length > 0) _tips.Add((hit, tip)); }
        return r.Bottom;
    }

    // ---------------------------------------------------------------- entry point
    partial void PaintInspector(Graphics g, CollabTable t, RectangleF r)
    {
        // The window's own background, no frame. At the window's edge — a plain rectangle, otherwise soft corners.
        if (r.Right >= ClientSize.Width - 2) using (var b = new SolidBrush(Calm.Side)) g.FillRectangle(b, r);
        else Theme.FillRound(g, r, 12, Calm.Side);
        _inspTaskRects.Clear();
        float x = r.X + 16, w = r.Width - 32;

        if (_sel != _inspLastSel) { _inspLastSel = _sel; _inspScroll = 0; }
        var task = _sel.Kind == "task" ? t.Tasks.FirstOrDefault(k => string.Equals(k.Id, _sel.Id, StringComparison.OrdinalIgnoreCase)) : null;
        var member = _sel.Kind == "member" ? t.Members.FirstOrDefault(m => string.Equals(m.Handle, _sel.Id, StringComparison.OrdinalIgnoreCase)) : null;
        var post = _sel.Kind == "post" && int.TryParse(_sel.Id, out int pseq) ? t.Posts.FirstOrDefault(p => p.Seq == pseq) : null;
        var option = _sel.Kind == "option" ? t.Options.FirstOrDefault(o => string.Equals(o.Id, _sel.Id, StringComparison.OrdinalIgnoreCase)) : null;
        bool overview = task == null && member == null && post == null && option == null;

        // Head, as tall as the chat panel's header: «Tasks  [1/2]» (the reference's «History  6/50») or «← Tasks  kind»
        float headH = PanelInset + HeaderH;
        float linkH = Math.Max(30f, CapH(g) + 10), linkY = r.Y + (headH - linkH) / 2f;
        float headRight = x + w;
        if (_inspectorOverlay)
        {
            var close = new RectangleF(x + w - 30, r.Y + (headH - 30) / 2f, 30, 30);
            if (Hover(close)) Theme.FillRound(g, close, 9, Calm.Hover);
            Theme.DrawIcon(g, IconKind.Close, new RectangleF(close.X + 8, close.Y + 8, 14, 14), Calm.Text2, 1.8f);
            _hits.Add((close, () => { _overlayOpen = false; ClearSelection(); PerformLayout(); Invalidate(); }));
            _tips.Add((close, I18n.T("Close the panel (Esc)", "Закрыть панель (Esc)")));
            headRight = close.X - 8;
        }

        if (overview)
        {
            var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
            string count = live.Count > 0 ? $"{live.Count(k => k.Status == "done")}/{live.Count}" : "";
            float pw = count.Length > 0 ? Theme.MeasureText(g, count, Theme.SmallStrong).Width + 20 : 0;
            float th = LineH(g, Theme.Title, 2f);
            Theme.DrawText(g, t.IsSplit ? I18n.T("Parts", "Части") : I18n.T("Tasks", "Задачи"), Theme.Title, Calm.Text1,
                new RectangleF(x, r.Y + (headH - th) / 2f, Math.Max(0, headRight - x - pw - 8), th));
            if (pw > 0)
            {
                var pill = new RectangleF(headRight - pw, r.Y + (headH - 26) / 2f, pw, 26);
                Theme.FillRound(g, pill, 13, Calm.Raised2);
                Theme.DrawText(g, count, Theme.SmallStrong, Calm.Text2, pill, StringAlignment.Center);
                _tips.Add((pill, I18n.Format("Done {0} of {1}", "Готово {0} из {1}", live.Count(k => k.Status == "done"), live.Count)));
            }
        }
        else
        {
            string backLbl = "←  " + (t.IsSplit ? I18n.T("Parts", "Части") : I18n.T("Tasks", "Задачи"));
            var back = new RectangleF(x - 8, linkY, Theme.MeasureText(g, backLbl, Theme.SmallStrong).Width + 20, linkH);
            Theme.FillRound(g, back, 9, Hover(back) ? Calm.Hover : Calm.Raised2);
            Theme.DrawText(g, backLbl, Theme.SmallStrong, Calm.Text1, back, StringAlignment.Center);
            _hits.Add((back, () => { if (_inspectorOverlay) _overlayOpen = true; ClearSelection(); }));
            _tips.Add((back, I18n.T("Back to the tasks (Esc)", "Назад к задачам (Esc)")));
            string kind = task != null ? (t.IsSplit ? I18n.T("Part", "Часть") : I18n.T("Subtask", "Подзадача"))
                : member != null ? I18n.T("Agent", "Агент")
                : option != null ? I18n.T("Option", "Вариант")
                : I18n.T("Message", "Сообщение");
            Theme.DrawText(g, kind, Theme.Small, Calm.Text3,
                new RectangleF(back.Right + 8, linkY, Math.Max(0, headRight - back.Right - 8), linkH), StringAlignment.Far);
        }

        // Footer of the overview: the decision, the summary, the board button and the usage line stay at the bottom
        float bottom = r.Bottom - 14;
        if (overview)
        {
            var blocks = FooterBlocks(g, t, x, w);
            float fh = blocks.Sum(b => b.H);
            float fy = bottom - fh;
            foreach (var (h, paint) in blocks) { paint(fy); fy += h; }
            bottom = bottom - fh - 12;
        }

        var view = new RectangleF(r.X, r.Y + headH, r.Width, Math.Max(40, bottom - r.Y - headH));
        _inspView = view;
        var save = g.Save();
        g.SetClip(view);
        float startY = view.Y + 4 - _inspScroll, y = startY;

        y = task != null ? InspTask(g, t, task, x, y, w, view)
            : member != null ? InspMember(g, t, member, x, y, w, view)
            : post != null ? InspPost(g, t, post, x, y, w, view)
            : option != null ? InspOption(g, t, option, x, y, w, view)
            : InspChecklist(g, t, x, y, w, view);

        _inspH = y - startY + 12;
        _inspViewH = view.Height;
        if (_inspScroll > _inspH - _inspViewH) _inspScroll = Math.Max(0, _inspH - _inspViewH);
        g.Restore(save);
        DrawScrollbar(g, view, _inspScroll, _inspH, _inspViewH);
    }

    // ---------------------------------------------------------------- overview: the task list (the reference's «History»)
    float InspChecklist(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
        var dropped = t.Tasks.Where(k => k.Status == "dropped").OrderBy(k => TaskOrder(k.Id)).ToList();
        if (live.Count == 0 && dropped.Count == 0)
        {
            float lh = LineH(g, Theme.BodyStrong, 3f);
            Theme.DrawText(g, t.IsSplit ? I18n.T("No parts yet", "Частей пока нет") : I18n.T("No tasks yet", "Задач пока нет"),
                Theme.BodyStrong, Calm.Text2, new RectangleF(x, y + 8, w, lh));
            y += 8 + lh;
            string when = t.IsSplit
                ? I18n.T("Agents split the work in the Split stage.", "Агенты поделят работу на этапе «Распределение».")
                : I18n.T("Agents add them in the Plan stage.", "Агенты добавят их на этапе «План».");
            return InspWrapped(g, when, Theme.Small, Calm.Text3, x, y, w, clip, 3, "insp:empty") + 8;
        }

        // v3.1 (the owner: «too busy once it fills up»): a thin progress bar, then the groups under a quiet head with a count,
        // what moves now first. Every task is one line; a second gray line only while it moves (who, what is happening).
        // Finished tasks fold into «Done · N» while anything still moves.
        y = PaintChecklistProgress(g, live, x, y, w);
        bool moving = live.Any(k => k.Status != "done");
        foreach (var col in t.IsSplit ? ChecklistSplit : ChecklistSolve)
        {
            var group = live.Where(k => BoardColumnOf(t, k) == col).OrderBy(k => TaskOrder(k.Id)).ToList();
            if (group.Count == 0) continue;
            const string doneKey = "insp:done";
            bool foldable = col == "done" && moving;
            bool open = !foldable || _openedRightItems.Contains(doneKey);
            y = PaintChecklistHead(g, x, y, w, clip, col, group.Count, foldable, open, doneKey);
            if (open) foreach (var k in group) y = PaintChecklistRow(g, t, k, x, y, w, clip);
            y += 8;
        }

        if (dropped.Count > 0)
        {
            const string key = "insp:dropped";
            bool open = _openedRightItems.Contains(key);
            y += 8;
            float h = Math.Max(24f, StrongH(g));
            var hr = new RectangleF(x - 6, y, w + 12, h);
            if (Hover(hr) && clip.Contains(_mouse)) Theme.FillRound(g, hr, 8, Calm.Veil(Calm.Side, 10));
            Theme.DrawText(g, (open ? "▾  " : "▸  ") + I18n.Format("Dropped · {0}", "Снятые · {0}", dropped.Count),
                Theme.Small, Calm.Text3, new RectangleF(x, y, w, h));
            var hit = RectangleF.Intersect(hr, clip);
            if (!hit.IsEmpty) _hits.Add((hit, () => { if (!_openedRightItems.Add(key)) _openedRightItems.Remove(key); Invalidate(); }));
            y += h + 4;
            if (open) foreach (var k in dropped) y = PaintChecklistRow(g, t, k, x, y, w, clip);
        }

        if (t.Notes.Count > 0)
        {
            const string key = "insp:notes";
            bool open = _openedRightItems.Contains(key);
            y += 4;
            float h = Math.Max(24f, StrongH(g));
            var hr = new RectangleF(x - 6, y, w + 12, h);
            if (Hover(hr) && clip.Contains(_mouse)) Theme.FillRound(g, hr, 8, Calm.Veil(Calm.Side, 10));
            Theme.DrawText(g, (open ? "▾  " : "▸  ") + I18n.Format("Table notes · {0}", "Заметки стола · {0}", t.Notes.Count),
                Theme.Small, Calm.Text3, new RectangleF(x, y, w, h));
            var hit = RectangleF.Intersect(hr, clip);
            if (!hit.IsEmpty) _hits.Add((hit, () => { if (!_openedRightItems.Add(key)) _openedRightItems.Remove(key); Invalidate(); }));
            y += h + 4;
            if (open)
            {
                float nh = Math.Max(18f, StrongH(g));
                foreach (var n in t.Notes)
                {
                    Theme.DrawText(g, n.Key, Theme.SmallStrong, Calm.Text1, new RectangleF(x, y, w * 0.6f, nh));
                    Theme.DrawText(g, n.By, Theme.Caption, Calm.Text3, new RectangleF(x + w * 0.6f, y, w * 0.4f, nh), StringAlignment.Far);
                    y += nh + 2;
                    y = InspWrapped(g, n.Text, Theme.Caption, Calm.Text2, x, y, w, clip, 4, "insp:note:" + n.Key) + 10;
                }
            }
        }
        return y;
    }

    /// <summary>v3.1: a thin bar of the progress (done · in review · in progress), the numbers in its tooltip.</summary>
    float PaintChecklistProgress(Graphics g, List<CollabTask> live, float x, float y, float w)
    {
        if (live.Count == 0) return y;
        int done = live.Count(k => k.Status == "done"), review = live.Count(k => k.Status == "review"), work = live.Count(k => k.Status == "claimed");
        var bar = new RectangleF(x, y + 2, w, 4);
        Theme.FillRound(g, bar, 2, Calm.Raised2);
        float bx = bar.X;
        void Seg(int n, Color c)
        {
            if (n <= 0) return;
            float sw = bar.Width * n / live.Count;
            bool last = bx + sw >= bar.Right - 0.5f;
            Theme.FillRound(g, new RectangleF(bx, bar.Y, Math.Max(3, sw - (last ? 0 : 2)), bar.Height), 2, c);
            bx += sw;
        }
        Seg(done, Calm.Accent); Seg(review, Theme.Warning); Seg(work, Theme.Teal);
        var parts = new List<string> { I18n.Format("done {0} of {1}", "готово {0} из {1}", done, live.Count) };
        if (work > 0) parts.Add(I18n.Format("{0} in progress", "в работе {0}", work));
        if (review > 0) parts.Add(I18n.Format("{0} in review", "на ревью {0}", review));
        if (live.Count - done - work - review > 0) parts.Add(I18n.Format("{0} free", "свободно {0}", live.Count - done - work - review));
        _tips.Add((RectangleF.Inflate(bar, 0, 6), string.Join(" · ", parts)));
        return bar.Bottom + 14;
    }

    /// <summary>v3.1: the head of one group: a status dot, «In progress», the count; the finished group can fold.</summary>
    float PaintChecklistHead(Graphics g, float x, float y, float w, RectangleF clip, string col, int count, bool foldable, bool open, string key)
    {
        float h = Math.Max(24f, StrongH(g));
        var hr = new RectangleF(x - 6, y, w + 12, h);
        bool hov = foldable && Hover(hr) && clip.Contains(_mouse);
        if (hov) Theme.FillRound(g, hr, 8, Calm.Veil(Calm.Side, 10));
        Theme.DrawStatusDot(g, new PointF(x + 4, y + h / 2f), 3.2f, TaskStatusColor(col));
        string title = ChecklistTitle(col);
        float tw = (float)Math.Ceiling(Theme.MeasureText(g, title, Theme.SmallStrong).Width) + 2;
        Theme.DrawText(g, title, Theme.SmallStrong, Calm.Text2, new RectangleF(x + 14, y, tw, h));
        Theme.DrawText(g, count.ToString(), Theme.Caption, Calm.Text3, new RectangleF(x + 14 + tw + 6, y, 40, h));
        if (foldable)
        {
            Theme.DrawText(g, open ? I18n.T("hide ▴", "скрыть ▴") : I18n.T("show ▾", "показать ▾"), Theme.Caption, hov ? Calm.Text1 : Calm.Text3,
                new RectangleF(x, y, w, h), StringAlignment.Far);
            var hit = RectangleF.Intersect(hr, clip);
            if (!hit.IsEmpty) _hits.Add((hit, () => { if (!_openedRightItems.Add(key)) _openedRightItems.Remove(key); Invalidate(); }));
        }
        return y + h + 2;
    }

    /// <summary>v3.1: one task is one line — checkbox · title · T* on the right; while it moves, one gray line under it
    /// (@who · what is happening). A blocker adds a red dot and says itself in red; the full text is in the tooltip.</summary>
    float PaintChecklistRow(Graphics g, CollabTable t, CollabTask k, float x, float y, float w, RectangleF clip)
    {
        bool blocked = TaskBlocked(t, k), quiet = TaskOwnerQuiet(t, k);
        bool finished = k.Status is "done" or "dropped";
        string what = blocked && LastTaskPost(t, k.Id) is CollabPost bp0 ? I18n.T("blocker: ", "блокер: ") + FirstLine(bp0.Text)
            : quiet ? I18n.T("has gone quiet", "молчит")
            : k.Progress.Length > 0 ? FirstLine(k.Progress)
            : k.Status == "open" && UnmetDeps(t, k) is { Count: > 0 } un ? I18n.Format("waits for {0}", "ждёт {0}", string.Join(", ", un))
            : "";
        string line2 = finished ? "" : string.Join(" · ", new[] { k.Owner.Length > 0 ? "@" + k.Owner : "", what }.Where(s => s.Length > 0));
        float lh1 = LineH(g, Theme.Small, 7f), lh2 = LineH(g, Theme.Caption, 3f), padY = 4;
        float h = padY + lh1 + (line2.Length > 0 ? lh2 : 0) + padY;
        var row = new RectangleF(x - 8, y, w + 16, h);
        bool hov = Hover(row) && clip.Contains(_mouse);
        if (hov) Theme.FillRound(g, row, 10, Calm.Veil(Calm.Side, 10));

        DrawTaskCircle(g, new PointF(x + 7, y + padY + lh1 / 2f), k.Status);
        float tx = x + 25, right = x + w;
        if (blocked || quiet)
        {
            Theme.DrawStatusDot(g, new PointF(right - 3, y + padY + lh1 / 2f), 3.6f, blocked ? Theme.Danger : Theme.Warning);
            right -= 14;
        }
        float idW = (float)Math.Ceiling(Theme.MeasureText(g, k.Id, Theme.Caption).Width) + 2;
        Theme.DrawText(g, k.Id, Theme.Caption, Calm.Text3, new RectangleF(right - idW, y + padY, idW, lh1), StringAlignment.Far);
        Theme.DrawText(g, k.Title.Length > 0 ? k.Title : k.Id, Theme.Small, finished ? Calm.Text2 : Calm.Text1,
            new RectangleF(tx, y + padY, Math.Max(0, right - idW - 8 - tx), lh1));
        if (line2.Length > 0)
            Theme.DrawText(g, line2, Theme.Caption, blocked ? Theme.DangerText : quiet ? Theme.WarningText : Calm.Text3,
                new RectangleF(tx, y + padY + lh1 - 2, Math.Max(0, x + w - tx), lh2));

        var hit = RectangleF.Intersect(row, clip);
        if (!hit.IsEmpty)
        {
            string id = k.Id;
            var tip = new List<string> { k.Id + " «" + k.Title + "» — " + CollabMode.TaskStatusName(k.Status) + (k.Owner.Length > 0 ? " · @" + k.Owner : "") };
            if (blocked && LastTaskPost(t, k.Id) is CollabPost bp) tip.Add(I18n.T("Blocker: ", "Блокер: ") + FirstLine(bp.Text));
            else if (quiet) tip.Add(I18n.T("The owner has gone quiet", "Исполнитель молчит"));
            if (k.Progress.Length > 0) tip.Add(k.Progress);
            tip.Add(I18n.T("Click: details", "Клик: подробности"));
            _hits.Add((hit, () => SelectItem("task", id)));
            _tips.Add((hit, string.Join(Environment.NewLine, tip)));
            _inspTaskRects[k.Id] = hit;
        }
        return y + h + 4;
    }

    // ---------------------------------------------------------------- overview: footer (decision · summary · board · usage)
    List<(float H, Action<float> Paint)> FooterBlocks(Graphics g, CollabTable t, float x, float w)
    {
        var blocks = new List<(float, Action<float>)>();
        float capH = Math.Max(20f, LineH(g, Theme.Small, 3f)), lineH = LineH(g, Theme.BodyStrong, 4f), capLine = LineH(g, Theme.Small, 3f);
        string allTip = I18n.T("All options and ideas — over the chat", "Все варианты и идеи — поверх чата");

        // A soft card the whole of which opens «All options and ideas» over the chat (again — back to the chat)
        void Card(float y, float h, string caption, Action<RectangleF> draw, string tip)
        {
            var box = new RectangleF(x - 8, y, w + 16, h);
            bool on = _view == CollabView.Decisions, hov = Hover(box);
            Theme.FillRound(g, box, 12, on ? Calm.Raised2 : hov ? Calm.Veil(Calm.Card, 6) : Calm.Card);
            Theme.DrawText(g, caption, Theme.Small, Calm.Text3, new RectangleF(x + 4, y + 10, w - 8, capH));
            draw(new RectangleF(x + 4, y + 10 + capH, w - 8, h - 20 - capH));
            _hits.Add((box, () => SetView(on ? CollabView.Chat : CollabView.Decisions)));
            _tips.Add((box, tip));
        }

        var dec = t.Decisions.Count > 0 ? t.Decisions[^1] : null;
        if (t.PendingOwner || dec != null || t.Options.Count > 0)
        {
            float h = 20 + capH + lineH;
            blocks.Add((h + 8, y => Card(y, h, I18n.T("Decision", "Решение")
                + (t.Decisions.Count > 1 ? " · " + I18n.Format("{0} in total", "всего {0}", t.Decisions.Count) : ""), rr =>
            {
                if (t.PendingOwner)
                {
                    Theme.DrawStatusDot(g, new PointF(rr.X + 4, rr.Y + rr.Height / 2), 3.8f, Theme.Warning, halo: true);
                    Theme.DrawText(g, I18n.T("A tie — pick an option", "Ничья — выберите вариант"), Theme.BodyStrong, Theme.WarningText,
                        new RectangleF(rr.X + 14, rr.Y, rr.Width - 14, rr.Height));
                }
                else if (dec != null)
                {
                    float dw = Theme.MeasureText(g, dec.Id, Theme.BodyStrong).Width + 4;
                    Theme.DrawText(g, dec.Id, Theme.BodyStrong, Calm.Text3, new RectangleF(rr.X, rr.Y, dw, rr.Height));
                    string text = dec.Label.Length > 0 ? dec.Label : FirstLine(dec.Text);
                    Theme.DrawText(g, text, Theme.BodyStrong, Calm.Text1, new RectangleF(rr.X + dw + 6, rr.Y, Math.Max(0, rr.Width - dw - 6), rr.Height));
                }
                else
                    Theme.DrawText(g,
                        I18n.Format(
                            "Options: {0} · voted {1} of {2}",
                            "Вариантов: {0} · проголосовали {1} из {2}",
                            t.Options.Count, t.Voted.Count, t.Active.Count()),
                        Theme.Small, Calm.Text2, rr);
            }, t.PendingOwner ? I18n.T("Agents did not agree: open the options and pick one", "Агенты не договорились: откройте варианты и выберите")
                : dec != null ? dec.Id + " — " + (dec.Text.Length > 300 ? dec.Text[..299] + "…" : dec.Text) + Environment.NewLine + allTip : allTip)));
        }

        bool writing = t.IsOpen && t.Phase == "wrapup" && t.Summary.Length == 0;
        if (t.Summary.Length > 0 || writing)
        {
            var all = writing ? new List<string>() : WrapMultiline(g, t.Summary, Theme.Small, w - 8);
            var lines = writing ? new List<string> { I18n.T("Being written…", "Пишется…") } : all.Take(3).ToList();
            if (!writing && all.Count > 3 && lines.Count > 0) lines[^1] = lines[^1].TrimEnd() + "…";
            float h = 20 + capH + lines.Count * capLine;
            blocks.Add((h + 8, y => Card(y, h, I18n.T("Summary", "Итог"), rr =>
            {
                float ly = rr.Y;
                foreach (var l in lines)
                {
                    Theme.DrawText(g, l, Theme.Small, writing ? Calm.Text3 : Calm.Text2,
                        new RectangleF(rr.X, ly, rr.Width, capLine), ellipsis: false);
                    ly += capLine;
                }
            }, writing
                ? I18n.T("Agents are writing the summary", "Агенты пишут итог")
                : I18n.T("The summary in full — over the chat", "Итог целиком — поверх чата"))));
        }

        // The board, as the reference's wide «Clear history» button
        if (t.Tasks.Count > 0)
        {
            blocks.Add((38 + 10, y =>
            {
                var br = new RectangleF(x - 8, y, w + 16, 38);
                bool on = _view == CollabView.Tasks;
                CalmButton(g, br, on ? I18n.T("Close the board", "Закрыть доску") : I18n.T("Open the board", "Открыть доску"),
                    ButtonKind.Secondary, null, Hover(br), Theme.SmallStrong, on);
                _hits.Add((br, () => SetView(on ? CollabView.Chat : CollabView.Tasks)));
                _tips.Add((br, on ? I18n.T("Close the board", "Закрыть доску") : I18n.T("Open the task board", "Открыть доску задач")));
            }));
        }

        // Usage: one quiet line; the full caveat and the per-agent numbers are in the tooltip
        float uh = Math.Max(20f, LineH(g, Theme.Caption, 4f));
        blocks.Add((uh, y =>
        {
            var ur = new RectangleF(x, y, w, uh);
            Theme.DrawIcon(g, IconKind.Info, new RectangleF(x, y + (uh - 12) / 2, 12, 12), Calm.Text3, 1.5f);
            Theme.DrawText(g, FormatTableUsageBadge(t), Theme.Caption, Calm.Text3, new RectangleF(x + 18, y, w - 18, uh));
            _tips.Add((ur, TableUsageTooltip(t)));
        }));
        return blocks;
    }

    // ---------------------------------------------------------------- task
    float InspTask(Graphics g, CollabTable t, CollabTask k, float x, float y, float w, RectangleF clip)
    {
        Color sc = TaskStatusColor(k.Status);
        float chH = ChipH(g);
        DrawTaskCircle(g, new PointF(x + 7, y + chH / 2), k.Status);
        float idW = Theme.MeasureText(g, k.Id, Theme.SmallStrong).Width + 4;
        Theme.DrawText(g, k.Id, Theme.SmallStrong, Calm.Text1, new RectangleF(x + 22, y, idW, chH));
        string st = CollabMode.TaskStatusName(k.Status);
        float sw = Theme.MeasureText(g, st, Theme.Caption).Width + 4;
        Theme.DrawText(g, st, Theme.Caption, Theme.TextVariant(sc), new RectangleF(x + 28 + idW, y, sw, chH));
        if (k.Owner.Length > 0)
        {
            float ow = Math.Min(Theme.MeasureText(g, k.Owner, Theme.SmallStrong).Width + 30, Math.Max(0, w - idW - sw - 40));
            var ownerRect = new RectangleF(x + w - ow, y, ow, chH);
            PaintBoardAvatar(g, new RectangleF(ownerRect.X, y + (chH - 20) / 2, 20, 20), k.Owner, true);
            Theme.DrawText(g, k.Owner, Theme.SmallStrong, Calm.Text1, new RectangleF(ownerRect.X + 26, y, ow - 26, chH));
            string oh = k.Owner;
            var oHit = RectangleF.Intersect(ownerRect, clip);
            if (!oHit.IsEmpty) { _hits.Add((oHit, () => SelectItem("member", oh))); _tips.Add((oHit, I18n.Format("Open @{0}", "Открыть @{0}", oh))); }
        }
        y += chH + 10;
        y = InspWrapped(g, k.Title.Length > 0 ? k.Title : k.Id, Theme.BodyStrong, Calm.Text1, x, y, w, clip, 4, "insp:title:" + k.Id) + 8;

        bool blocked = TaskBlocked(t, k);
        var flags = new List<(string Text, Color Fg, Color Bg)>();
        if (blocked) flags.Add((I18n.T("blocker", "блокер"), Theme.DangerText, Theme.DangerSubtle));
        // Only a blocker and silence are coloured; the rest are quiet graphite chips
        if (TaskOwnerQuiet(t, k)) flags.Add((I18n.T("owner is quiet", "исполнитель молчит"), Theme.WarningText, Theme.WarningSubtle));
        if (k.Early) flags.Add((I18n.T("early start", "ранний старт"), Calm.Text2, Calm.Raised2));
        if (k.HandoffFrom.Length > 0) flags.Add((I18n.Format("from @{0}", "передана от @{0}", k.HandoffFrom), Calm.Text2, Calm.Raised2));
        if (flags.Count > 0)
        {
            float fx = x;
            foreach (var f in flags)
            {
                float fw = Theme.MeasureChipWidth(g, f.Text, Theme.Caption) + 4;
                if (fx > x && fx + fw > x + w) { fx = x; y += chH + 5; }
                Theme.DrawChip(g, new RectangleF(fx, y, Math.Min(fw, w), chH), f.Text, f.Fg, f.Bg, Theme.Caption);
                fx += fw + 6;
            }
            y += chH + 12;
        }

        if (blocked && LastTaskPost(t, k.Id) is CollabPost bp)
        {
            // Measured first, then painted over a soft Danger fill — no frame
            float textH = InspWrappedHeight(g, bp.Text, Theme.Caption, w - 24, 4, "insp:blk:" + k.Id);
            var box = new RectangleF(x - 4, y, w + 8, textH + 18);
            Theme.FillRound(g, box, 10, Theme.Composite(Theme.DangerSubtle, Calm.Side));
            InspWrapped(g, bp.Text, Theme.Caption, Theme.DangerText, x + 8, y + 9, w - 24, clip, 4, "insp:blk:" + k.Id);
            y = box.Bottom + 16;
        }

        if (k.Detail.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("What to do", "Что сделать"));
            y = InspWrapped(g, k.Detail, Theme.Small, Calm.Text1, x, y, w, clip, 6, "insp:detail:" + k.Id) + 16;
        }

        if (k.Files.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Files", "Файлы"), k.Files.Length.ToString());
            foreach (var f in k.Files)
            {
                string path = f;
                y = InspRow(g, x, y, w, clip, () => { try { Clipboard.SetText(path); Toast(I18n.T("Path copied", "Путь скопирован")); } catch { } },
                    path + Environment.NewLine + I18n.T("Click: copy the path", "Клик: скопировать путь"), rr =>
                    {
                        Theme.DrawIcon(g, IconKind.File, new RectangleF(rr.X, rr.Y + (rr.Height - 14) / 2, 14, 14), Calm.Text3, 1.5f);
                        Theme.DrawText(g, path, Theme.Caption, Calm.Text2, new RectangleF(rr.X + 20, rr.Y, rr.Width - 20, rr.Height));
                    }, 26);
            }
            y += 14;
        }

        var deps = k.Deps.Select(d => t.Tasks.FirstOrDefault(x2 => x2.Id == d)).OfType<CollabTask>().ToList();
        var waiting = t.Tasks.Where(x2 => x2.Deps.Contains(k.Id)).OrderBy(x2 => TaskOrder(x2.Id)).ToList();
        if (deps.Count > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("After", "После"));
            foreach (var d in deps) y = InspTaskRow(g, d, x, y, w, clip);
            y += 14;
        }
        if (waiting.Count > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Waiting for it", "Ждут её"));
            foreach (var d in waiting) y = InspTaskRow(g, d, x, y, w, clip);
            y += 14;
        }

        var posts = t.Posts.Where(p => string.Equals(p.Task, k.Id, StringComparison.Ordinal)).ToList();
        if (posts.Count > 0 || k.Progress.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Progress", "Ход работы"));
            if (k.Progress.Length > 0)
                y = InspWrapped(g, k.Progress, Theme.Small, Calm.Text1, x, y, w, clip, 4, "insp:prog:" + k.Id) + 6;
            foreach (var p in posts.TakeLast(8)) y = InspPostRow(g, p, x, y, w, clip);
            if (posts.Count > 8)
            {
                float eh = CapH(g);
                Theme.DrawText(g, I18n.Format("{0} earlier — «Show in chat»", "ещё {0} раньше — «Показать в чате»", posts.Count - 8),
                    Theme.Caption, Calm.Text3, new RectangleF(x, y, w, eh));
                y += eh + 2;
            }
            y += 14;
        }

        if (k.Notes.Count > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Notes", "Заметки"), k.Notes.Count.ToString());
            int i = 0;
            float nh = Math.Max(18f, StrongH(g));
            foreach (var n in k.Notes)
            {
                Theme.DrawText(g, n.By, Theme.SmallStrong, Calm.Text1, new RectangleF(x, y, w * 0.6f, nh));
                Theme.DrawText(g, Hm(n.At), Theme.Caption, Calm.Text3, new RectangleF(x + w * 0.6f, y, w * 0.4f, nh), StringAlignment.Far);
                y += nh + 2;
                y = InspWrapped(g, n.Text, Theme.Caption, Calm.Text2, x, y, w, clip, 4, "insp:tnote:" + k.Id + ":" + i++) + 8;
            }
            y += 8;
        }

        if (k.Result.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Result", "Результат"));
            y = InspWrapped(g, k.Result, Theme.Small, Calm.Text1, x, y, w, clip, 8, "insp:res:" + k.Id) + 16;
        }

        string id2 = k.Id;
        y = InspButton(g, new RectangleF(x, y, w, 32), I18n.T("Show in chat", "Показать в чате"), ButtonKind.Secondary, IconKind.Search, clip,
            () => ShowTaskInFeed(id2), I18n.Format("Only the messages about {0}", "Только сообщения по {0}", k.Id)) + 8;
        return y;
    }

    /// <summary>The height <see cref="InspWrapped"/> will take, without painting.</summary>
    float InspWrappedHeight(Graphics g, string text, Font f, float w, int maxLines, string key)
    {
        float lh = LineH(g, f, 2f);
        var all = WrapMultiline(g, text, f, w);
        bool open = _openedRightItems.Contains(key);
        int shown = !open && all.Count > maxLines ? maxLines : all.Count;
        return shown * lh + (all.Count > maxLines ? LineH(g, Theme.Caption, 2f) + 6 : 0);
    }

    // ---------------------------------------------------------------- member
    float InspMember(Graphics g, CollabTable t, CollabMember m, float x, float y, float w, RectangleF clip)
    {
        var ar = new RectangleF(x, y, 40, 40);
        PaintRailAvatar(g, ar, m, Calm.Side);
        float hh = Math.Max(20f, LineH(g, Theme.BodyStrong, 3f)), sh = CapH(g);
        Theme.DrawText(g, m.Handle, Theme.BodyStrong, Calm.Text1, new RectangleF(ar.Right + 12, y, w - 52, hh));
        var (stateText, stateColor) = RailState(m);
        string st = stateText + (m.Model.Length > 0 ? " · " + m.Model : "") + (TableWaitsFor(t, m.Handle) ? " · " + I18n.T("table waits", "ждём его") : "");
        Theme.DrawText(g, st, Theme.Caption, StateTextColor(stateColor), new RectangleF(ar.Right + 12, y + hh, w - 52, sh));
        y += Math.Max(52f, hh + sh + 12);

        string handle = m.Handle, tid = t.Id;
        float bw = (w - 8) / 2;
        InspButton(g, new RectangleF(x, y, bw, 32), I18n.T("Write", "Написать"), ButtonKind.Secondary, IconKind.Send, clip,
            () => SetComposerTarget(handle), I18n.Format("Message to @{0}", "Сообщение @{0}", handle));
        if (m.Status == "active")
            InspButton(g, new RectangleF(x + bw + 8, y, bw, 32), I18n.T("Away", "Отошёл"), ButtonKind.Secondary, IconKind.Pause, clip,
                () => Act("member", new { table = tid, member = handle, status = "away" }),
                I18n.T("The table stops waiting for this member", "Стол перестанет ждать этого участника"));
        else if (m.Status == "away")
            InspButton(g, new RectangleF(x + bw + 8, y, bw, 32), I18n.T("Back", "Вернулся"), ButtonKind.Secondary, IconKind.Play, clip,
                () => Act("member", new { table = tid, member = handle, status = "active" }),
                I18n.T("The table waits for this member again", "Стол снова ждёт этого участника"));
        y += 40;
        bool filtered = string.Equals(_memberFilter, handle, StringComparison.OrdinalIgnoreCase);
        y = InspButton(g, new RectangleF(x, y, w, 32), filtered
                ? I18n.T("Show all messages", "Показать все сообщения")
                : I18n.T("Only their messages in chat", "Только его сообщения в чате"),
            ButtonKind.Subtle, IconKind.Search, clip, () => FilterByMember(handle)) + 20;

        var tasks = t.Tasks.Where(k => string.Equals(k.Owner, m.Handle, StringComparison.OrdinalIgnoreCase)).OrderBy(k => TaskOrder(k.Id)).ToList();
        if (tasks.Count > 0)
        {
            y = InspSection(g, x, y, w, t.IsSplit ? I18n.T("Parts", "Части") : I18n.T("Tasks", "Задачи"), tasks.Count.ToString());
            foreach (var k in tasks) y = InspTaskRow(g, k, x, y, w, clip);
            y += 14;
        }

        if (m.Brief.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Came with the task", "Пришёл с задачей"));
            y = InspWrapped(g, m.Brief, Theme.Caption, Calm.Text2, x, y, w, clip, 4, "insp:brief:" + m.Handle) + 16;
        }

        var posts = t.Posts.Where(p => string.Equals(p.From, m.Handle, StringComparison.OrdinalIgnoreCase)).TakeLast(5).ToList();
        if (posts.Count > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Latest messages", "Последние сообщения"));
            foreach (var p in posts) y = InspPostRow(g, p, x, y, w, clip);
            y += 14;
        }

        if (m.Checkpoint.Length > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("Restore point", "Точка восстановления"));
            y = InspWrapped(g, m.Checkpoint, Theme.Caption, Calm.Text2, x, y, w, clip, 3, "insp:cp:" + m.Handle) + 16;
        }

        y = InspSection(g, x, y, w, I18n.T("MCP usage (estimate)", "Расход MCP (оценка)"));
        int part = 0;
        foreach (var line in CollabMode.UsageMetrics(m).Split(" · "))
            y = InspWrapped(g, line, Theme.Caption, Calm.Text2, x, y, w, clip, 2, "insp:use:" + m.Handle + ":" + part++);
        y += 4;
        y = InspWrapped(g, CollabMode.UsageDisclaimer, Theme.Caption, Calm.Text3, x, y, w, clip, 2, "insp:disc:" + m.Handle) + 8;
        return y;
    }

    // ---------------------------------------------------------------- post (with its reply chain)
    float InspPost(Graphics g, CollabTable t, CollabPost post, float x, float y, float w, RectangleF clip)
    {
        var chain = new List<CollabPost>();
        var cur = post;
        for (int guard = 0; cur.ReplyTo > 0 && guard < 5; guard++)
        {
            var parent = t.Posts.FirstOrDefault(p => p.Seq == cur.ReplyTo);
            if (parent == null) break;
            chain.Insert(0, parent);
            cur = parent;
        }
        var replies = t.Posts.Where(p => p.ReplyTo == post.Seq).ToList();

        // A message is a soft surface without a frame: the main one on Surface, the others a shade above the column
        void Card(CollabPost p, bool main)
        {
            string who = p.From == "owner" ? I18n.T("You (owner)", "Вы (владелец)") : p.From is "system" or "" ? I18n.T("Table", "Стол") : "@" + p.From;
            Color wc = p.From == "owner" ? Theme.AccentText : p.From is "system" or "" ? Calm.Text3 : Calm.Text1;
            float wh = Math.Max(18f, StrongH(g)), pch = CapH(g);
            string key = "insp:post:" + p.Seq;
            int maxLines = main ? 40 : 3;
            float textH = InspWrappedHeight(g, p.Text, main ? Theme.Small : Theme.Caption, w - 24, maxLines, key);
            bool typed = p.Type.Length > 0 && p.Type != "owner";
            var box = new RectangleF(x - 4, y, w + 8, 10 + wh + 4 + (typed ? pch + 2 : 0) + textH + 10);
            bool hov = !main && Hover(box) && clip.Contains(_mouse);
            Theme.FillRound(g, box, 10, main ? Calm.Card : RailRowFill(Calm.Text1, hov ? 16 : 8));

            Theme.DrawText(g, who, Theme.SmallStrong, wc, new RectangleF(x + 8, y + 10, w * 0.55f, wh));
            Theme.DrawText(g, "#" + p.Seq + " · " + Hm(p.Ts), Theme.Caption, Calm.Text3,
                new RectangleF(x + w * 0.55f, y + 10, w * 0.45f - 8, wh), StringAlignment.Far);
            float yy = y + 10 + wh + 4;
            if (typed)
            {
                string tn = CollabMode.TypeName(p.Type) + (p.Task.Length > 0 ? " · " + p.Task : "");
                Theme.DrawText(g, tn, Theme.Caption, Theme.TextVariant(CollabMode.TypeColor(p.Type)), new RectangleF(x + 8, yy, w - 16, pch));
                yy += pch + 2;
            }
            InspWrapped(g, p.Text, main ? Theme.Small : Theme.Caption, main ? Calm.Text1 : Calm.Text2, x + 8, yy, w - 24, clip, maxLines, key);
            if (!main)
            {
                int seq = p.Seq;
                var hit = RectangleF.Intersect(box, clip);
                if (!hit.IsEmpty)
                {
                    _hits.Add((hit, () => SelectItem("post", seq.ToString())));
                    _tips.Add((hit, I18n.T("Open this message", "Открыть это сообщение")));
                }
            }
            y = box.Bottom + 8;
        }

        if (chain.Count > 0)
        {
            y = InspSection(g, x, y, w, I18n.T("In reply to", "В ответ на"));
            foreach (var p in chain) Card(p, false);
            y += 8;
        }
        Card(post, true);
        if (replies.Count > 0)
        {
            y = InspSection(g, x, y + 8, w, I18n.T("Replies", "Ответы"), replies.Count.ToString());
            foreach (var p in replies) Card(p, false);
        }
        int s = post.Seq;
        y = InspButton(g, new RectangleF(x, y + 8, w, 32), I18n.T("Show in chat", "Показать в чате"), ButtonKind.Secondary, IconKind.Search, clip,
            () => JumpToPost(s)) + 8;
        return y;
    }

    // ---------------------------------------------------------------- option (I* / P*) with the owner's pick on a tie
    float InspOption(Graphics g, CollabTable t, CollabOption o, float x, float y, float w, RectangleF clip)
    {
        float och = ChipH(g);
        float oidW = Theme.MeasureText(g, o.Id, Theme.SmallStrong).Width + 4;
        Theme.DrawText(g, o.Id, Theme.SmallStrong, Calm.Text2, new RectangleF(x, y, oidW, och));
        PaintBoardAvatar(g, new RectangleF(x + oidW + 8, y + (och - 20) / 2, 20, 20), o.Author, true);
        Theme.DrawText(g, o.Author, Theme.SmallStrong, Calm.Text1, new RectangleF(x + oidW + 34, y, w - oidW - 34, och));
        y += och + 8;
        if (o.Label.Length > 0) y = InspWrapped(g, o.Label, Theme.BodyStrong, Calm.Text1, x, y, w, clip, 4, "insp:optl:" + o.Id) + 8;

        var dec = t.Decisions.FirstOrDefault(d => string.Equals(d.Option, o.Id, StringComparison.OrdinalIgnoreCase));
        if (dec != null)
        {
            string txt = I18n.Format("Accepted as {0}", "Принят как {0}", dec.Id);
            float dw = Theme.MeasureChipWidth(g, txt, Theme.Caption) + 4;
            Theme.DrawChip(g, new RectangleF(x, y, Math.Min(dw, w), och), txt, Theme.SuccessText, Theme.SuccessSubtle, Theme.Caption);
            y += och + 12;
        }
        else if (t.Phase is "decide" or "discuss")
        {
            float vh = CapH(g);
            Theme.DrawText(g, I18n.Format("Voted: {0} of {1}", "Проголосовали: {0} из {1}", t.Voted.Count, t.Active.Count()),
                Theme.Caption, Calm.Text2, new RectangleF(x, y, w, vh));
            y += vh + 8;
        }

        if (t.PendingOwner && t.PendingOptions.Contains(o.Id))
        {
            string tid = t.Id, oid = o.Id;
            y = InspButton(g, new RectangleF(x, y, w, 34), I18n.Format("Pick {0}", "Выбрать {0}", o.Id), ButtonKind.Warning, IconKind.Check, clip,
                () => Act("decide", new { table = tid, option = oid }),
                I18n.T("Agents did not agree: your pick decides", "Агенты не договорились: решает ваш выбор")) + 16;
        }

        y = InspSection(g, x, y, w, I18n.T("Full text", "Полный текст"));
        y = InspWrapped(g, o.Text.Length > 0 ? o.Text : o.Label, Theme.Small, Calm.Text1, x, y, w, clip, 60, "insp:opt:" + o.Id) + 8;
        return y;
    }
}
