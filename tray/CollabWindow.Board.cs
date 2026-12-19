namespace ZeroIDE.Mcp;

// Tasks view (#W5RY T4): kanban board of subtasks / parts, grouped list on a narrow centre.
// Columns: free · in progress · in review · done (split work: free · in progress · done), dropped folded below.
// A card shows id, title, owner, last progress line with its age, files / deps / notes / early / hand-off chips;
// Danger frame when the latest post about the task is a BLOCKER, Warning frame when its owner has gone quiet.
// Hovering a card highlights the cards it waits for and the ones waiting for it; a click selects the task
// (the inspector shows it). All drawing goes through Theme.* and the shared _hits / _tips lists.
internal sealed partial class CollabTableWindow
{
    float _boardScroll, _boardH, _boardViewH;
    string _boardMember = "";
    bool _boardDroppedOpen;
    RectangleF _boardView;
    readonly Dictionary<string, RectangleF> _boardCardRects = new(StringComparer.Ordinal);

    // Columns narrower than this turn the board into a grouped list (4 columns ≈ 715 px of centre, 3 columns ≈ 540 px)
    const float BoardMinColumnW = 165f;
    bool _boardIsList;
    static readonly string[] SolveColumns = { "open", "claimed", "review", "done" };
    static readonly string[] SplitColumns = { "open", "claimed", "done" };

    sealed record BoardChip(string Text, Color Fg, Color Bg, IconKind? Icon, string Tip, float W);
    sealed record BoardCard(float Height, List<string> Title, string Line, string Ago, bool Blocked, bool Quiet,
        List<string> Unmet, List<(BoardChip Chip, float X, int Row)> Chips, int ChipRows);

    // Other parts reset their own state here on a table switch (Decisions.cs, Inspector.cs / Rail.cs).
    partial void ResetDecisionsPart();
    partial void ResetSideParts();

    partial void ResetPartsOnTableSwitch()
    {
        _boardScroll = 0; _boardMember = ""; _boardDroppedOpen = false; _boardCardRects.Clear();
        ResetDecisionsPart();
        ResetSideParts();
    }

    // ---------------------------------------------------------------- test hooks
    internal bool BoardIsListForTest => _boardIsList;

    static bool BoardUsesList(float viewWidth, int cols) => (viewWidth - 24 - 10 * (cols - 1)) / cols < BoardMinColumnW;
    internal RectangleF GetBoardCardRectForTest(string id) => _boardCardRects.TryGetValue(id, out var r) ? r : RectangleF.Empty;
    internal string BoardMemberForTest => _boardMember;
    internal void SetBoardMemberForTest(string handle) { _boardMember = handle; Invalidate(); }
    internal void SetBoardDroppedOpenForTest(bool open) { _boardDroppedOpen = open; Invalidate(); }
    internal void SetMouseForTest(PointF p) => _mouse = p;
    internal IReadOnlyList<string> PartTipsForTest => _tips.Select(x => x.Tip).ToList();
    internal bool ClickPartForTest(PointF p)
    {
        var hit = _hits.LastOrDefault(h => h.Rect.Contains(p));
        if (hit.Click == null) return false;
        hit.Click();
        return true;
    }

    /// <summary>Paints only one part into a bitmap (tests and previews before the frame shows it).</summary>
    /// <param name="dpi">96 = 100%; 120 / 144 grow the fonts as on a 125% / 150% screen while the layout stays in pixels.</param>
    internal Bitmap RenderPartForTest(string part, int width, int height, float dpi = 96f)
    {
        var bmp = new Bitmap(width, height);
        bmp.SetResolution(dpi, dpi);
        var r = new RectangleF(8, 8, width - 16, height - 16);
        // Twice at a non-default DPI: the first pass measures (wrapped lines, row heights), the second paints with them
        for (int pass = 0; pass < (dpi == 96f ? 1 : 2); pass++)
        {
            using var g = Graphics.FromImage(bmp);
            Theme.PrepareGraphics(g);
            using (var bg = new SolidBrush(Calm.Main)) g.FillRectangle(bg, new RectangleF(0, 0, width, height));
            _hits.Clear(); _tips.Clear();
            if (_t == null) continue;
            switch (part)
            {
                case "board": PaintBoard(g, _t, r); break;
                case "decisions": PaintDecisions(g, _t, r); break;
                case "inspector": PaintInspector(g, _t, r); break;
                case "rail": PaintRail(g, _t, r, false); break;
                case "rail-compact": PaintRail(g, _t, r, true); break;
            }
        }
        return bmp;
    }

    // ---------------------------------------------------------------- task facts shared with the rail, inspector and «Now» bar
    internal static Color TaskStatusColor(string s) => s switch
    {
        "done" => Theme.Success,
        "review" => Theme.Warning,
        "claimed" => Theme.Teal,
        "dropped" => Calm.Text3,
        _ => Calm.Text2,
    };

    internal static CollabPost? LastTaskPost(CollabTable t, string taskId)
    {
        for (int i = t.Posts.Count - 1; i >= 0; i--)
            if (string.Equals(t.Posts[i].Task, taskId, StringComparison.Ordinal)) return t.Posts[i];
        return null;
    }

    /// <summary>The latest post about an unfinished task is a BLOCKER.</summary>
    internal static bool TaskBlocked(CollabTable t, CollabTask k) =>
        k.Status is not ("done" or "dropped") && LastTaskPost(t, k.Id) is { Type: "blocker" };

    /// <summary>The task is in progress and its owner has gone quiet (the server's quietAfterSec).</summary>
    internal static bool TaskOwnerQuiet(CollabTable t, CollabTask k)
    {
        if (k.Status != "claimed" || k.Owner.Length == 0) return false;
        var m = t.Members.FirstOrDefault(x => string.Equals(x.Handle, k.Owner, StringComparison.OrdinalIgnoreCase));
        return m is { Status: "active" } && m.DisplayState == "quiet";
    }

    internal static List<string> UnmetDeps(CollabTable t, CollabTask k) =>
        k.Deps.Where(d => t.Tasks.FirstOrDefault(x => x.Id == d) is not { Status: "done" }).ToList();

    static string BoardColumnOf(CollabTable t, CollabTask k) => k.Status switch
    {
        "claimed" or "done" or "dropped" => k.Status,
        "review" => t.IsSplit ? "claimed" : "review",
        _ => "open",
    };

    static string BoardColumnTitle(string col) => col switch
    {
        "claimed" => I18n.T("In progress", "В работе"),
        "review" => I18n.T("In review", "На ревью"),
        "done" => I18n.T("Done", "Готова"),
        "dropped" => I18n.T("Dropped", "Снятые"),
        _ => I18n.T("Free", "Свободна"),
    };

    // Row heights follow the font (125% / 150% text): a rectangle shorter than the line drops the whole line in GDI+
    static float CapH(Graphics g) => LineH(g, Theme.Caption, 4f);
    static float StrongH(Graphics g) => LineH(g, Theme.SmallStrong, 4f);
    static float ChipH(Graphics g) => Math.Max(21f, LineH(g, Theme.Caption, 6f));

    internal static int TaskOrder(string id) => int.TryParse(new string(id.Where(char.IsDigit).ToArray()), out int n) ? n : int.MaxValue;

    internal static string AgoText(string ts)
    {
        if (!DateTimeOffset.TryParse(ts, out var d)) return "";
        var s = DateTimeOffset.UtcNow - d;
        if (s.TotalSeconds < 60) return I18n.T("just now", "только что");
        if (s.TotalMinutes < 60) return I18n.Format("{0} min ago", "{0} мин назад", (int)s.TotalMinutes);
        return Hm(ts);
    }

    // ---------------------------------------------------------------- entry point
    partial void PaintBoard(Graphics g, CollabTable t, RectangleF r)
    {
        _boardCardRects.Clear();
        // Over the chat, under the frame's «← Chat · Board · ×» bar: the centre's own background, no frame (#GPXK)
        using (var bg = new SolidBrush(Calm.Main)) g.FillRectangle(bg, r);

        var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
        var dropped = t.Tasks.Where(k => k.Status == "dropped").OrderBy(k => TaskOrder(k.Id)).ToList();

        float y = PaintBoardHeader(g, t, live, r.X + 14, r.Y + 12, r.Width - 28);
        var view = new RectangleF(r.X + 2, y, r.Width - 4, Math.Max(40, r.Bottom - y - 2));
        _boardView = view;

        if (t.Tasks.Count == 0)
        {
            string empty = t.IsSplit
                ? I18n.T("No parts yet: members split the task in the Split phase.", "Частей пока нет: участники договорятся о них на этапе «Распределение».")
                : I18n.T("No subtasks yet: members add them in the Plan phase.", "Подзадач пока нет: участники добавят их на этапе «План».");
            Theme.DrawIcon(g, IconKind.Table, new RectangleF(view.X + view.Width / 2 - 14, view.Y + view.Height / 2 - 44, 28, 28), Calm.Text3, 1.6f);
            Theme.DrawText(g, empty, Theme.Small, Calm.Text3, new RectangleF(view.X + 24, view.Y + view.Height / 2 - 8, view.Width - 48, 48),
                StringAlignment.Center, StringAlignment.Near, ellipsis: false, wrap: true);
            _boardH = 0; _boardViewH = view.Height; _boardScroll = 0; _boardIsList = false;
            return;
        }

        var shown = live.Where(k => _boardMember.Length == 0 || string.Equals(k.Owner, _boardMember, StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => TaskOrder(k.Id)).ToList();
        string[] cols = t.IsSplit ? SplitColumns : SolveColumns;

        var save = g.Save();
        g.SetClip(view);
        float startY = view.Y + 6 - _boardScroll;
        _boardIsList = BoardUsesList(view.Width, cols.Length);
        float bottom = _boardIsList
            ? PaintBoardList(g, t, shown, cols, view, startY)
            : PaintBoardColumns(g, t, shown, cols, view, startY);
        if (dropped.Count > 0 && _boardMember.Length == 0) bottom = PaintBoardDropped(g, dropped, view, bottom + 4);
        _boardH = bottom - startY + 12;
        _boardViewH = view.Height;
        if (_boardScroll > _boardH - _boardViewH) _boardScroll = Math.Max(0, _boardH - _boardViewH);
        g.Restore(save);
        DrawScrollbar(g, view, _boardScroll, _boardH, _boardViewH);
    }

    partial void WheelBoard(float delta, ref bool handled)
    {
        if (handled || _view != CollabView.Tasks || !_boardView.Contains(_mouse)) return;
        _boardScroll = Math.Clamp(_boardScroll - delta, 0, Math.Max(0, _boardH - _boardViewH));
        handled = true;
        Invalidate();
    }

    // ---------------------------------------------------------------- header: progress + member filter
    float PaintBoardHeader(Graphics g, CollabTable t, List<CollabTask> live, float x, float y, float w)
    {
        int done = live.Count(k => k.Status == "done");
        int work = live.Count(k => k.Status == "claimed" || (t.IsSplit && k.Status == "review"));
        int review = t.IsSplit ? 0 : live.Count(k => k.Status == "review");
        int free = live.Count(k => k.Status is not ("claimed" or "review" or "done"));
        int blocked = live.Count(k => TaskBlocked(t, k));

        // «Done N of M» is in the frame's bar above the board (#GPXK): here the counts by status, the member filter, the bar
        float headH = Math.Max(22f, StrongH(g));

        // Member filter: avatars on the right, «All» to clear
        float ax = x + w;
        foreach (var m in t.Members.Where(m => m.Status != "left").Reverse())
        {
            ax -= 26;
            var ar = new RectangleF(ax, y, 22, 22);
            bool on = string.Equals(_boardMember, m.Handle, StringComparison.OrdinalIgnoreCase);
            PaintBoardAvatar(g, ar, m.Handle, on || _boardMember.Length == 0);
            if (on) Theme.StrokeRound(g, RectangleF.Inflate(ar, 2, 2), 13, Calm.Text1, 1.6f);
            string h = m.Handle;
            _hits.Add((ar, () => { _boardMember = on ? "" : h; _boardScroll = 0; Invalidate(); }));
            _tips.Add((ar, on ? I18n.T("Show every member's tasks", "Показать задачи всех")
                              : I18n.Format("Only @{0}'s tasks", "Только задачи @{0}", m.Handle)));
        }
        if (_boardMember.Length > 0)
        {
            string allLbl = I18n.T("All", "Все");
            float aw = Theme.MeasureChipWidth(g, allLbl, Theme.Caption) + 4;
            ax -= aw + 6;
            var cr = new RectangleF(ax, y, aw, 22);
            Theme.DrawChip(g, cr, allLbl, Calm.Text2, Hover(cr) ? Calm.Hover : Calm.Raised2, Theme.Caption);
            _hits.Add((cr, () => { _boardMember = ""; Invalidate(); }));
            _tips.Add((cr, I18n.T("Show every member's tasks", "Показать задачи всех")));
        }

        if (live.Count > 0)
        {
            var parts = new List<string>();
            if (work > 0) parts.Add(I18n.Format("{0} in progress", "в работе {0}", work));
            if (review > 0) parts.Add(I18n.Format("{0} in review", "на ревью {0}", review));
            if (free > 0) parts.Add(I18n.Format("{0} free", "свободно {0}", free));
            if (done > 0) parts.Add(I18n.Format("{0} done", "готово {0}", done));
            if (_boardMember.Length > 0) parts.Add(I18n.Format("shown: @{0}", "показаны: @{0}", _boardMember));
            string summary = string.Join(" · ", parts);
            float room = Math.Max(0, ax - 10 - x);
            float sw2 = summary.Length > 0 ? Math.Min(room, Theme.MeasureText(g, summary, Theme.Caption).Width) : 0;
            Theme.DrawText(g, summary, Theme.Caption, Calm.Text2, new RectangleF(x, y, sw2 + 2, headH));
            if (blocked > 0)
            {
                // Only the blocker count is loud
                string bl = (summary.Length > 0 ? " · " : "") + I18n.Format("{0} blocked", "блокер {0}", blocked);
                Theme.DrawText(g, bl, Theme.Caption, Theme.DangerText, new RectangleF(x + sw2, y, Math.Max(0, room - sw2), headH));
            }
        }
        y += headH + 8;
        if (live.Count > 0)
        {
            // Stacked progress: done · review · in progress (free stays the track colour)
            var bar = new RectangleF(x, y, w, 6);
            Theme.FillRound(g, bar, 3, Calm.Raised2);
            float bx = bar.X;
            void Seg(int n, Color c)
            {
                if (n <= 0) return;
                float sw = bar.Width * n / live.Count;
                Theme.FillRound(g, new RectangleF(bx, bar.Y, Math.Max(3, sw - 2), bar.Height), 3, c);
                bx += sw;
            }
            Seg(done, Calm.Accent); Seg(review, Theme.WithAlpha(Theme.Warning, 200)); Seg(work, Theme.WithAlpha(Theme.Teal, 200));
            y += 6 + 14;
        }
        return y;
    }

    void PaintBoardAvatar(Graphics g, RectangleF ar, string handle, bool bright)
    {
        Color c = handle.Length > 0 ? AgentColor(handle) : Calm.Text3;
        float rad = ar.Width / 2;
        Theme.FillRound(g, ar, rad, Theme.WithAlpha(c, bright ? 52 : 18));
        Theme.StrokeRound(g, ar, rad, Theme.WithAlpha(c, bright ? 170 : 60));
        Theme.DrawText(g, handle.Length > 0 ? AvatarText(handle) : "·", Theme.Caption, bright ? c : Calm.Text3, ar, StringAlignment.Center);
    }

    // ---------------------------------------------------------------- columns
    float PaintBoardColumns(Graphics g, CollabTable t, List<CollabTask> tasks, string[] cols, RectangleF view, float startY)
    {
        const float pad = 12, gap = 10;
        float headH = Math.Max(26f, StrongH(g) + 4);
        float colW = (view.Width - pad * 2 - gap * (cols.Length - 1)) / cols.Length;

        // Pass 1: lay every card out, so the hovered one can highlight related cards before anything is drawn
        var layout = new List<(CollabTask K, RectangleF R, BoardCard C)>();
        float maxBottom = startY + headH + 60;
        for (int c = 0; c < cols.Length; c++)
        {
            float cx = view.X + pad + c * (colW + gap), cy = startY + headH + 6;
            foreach (var k in tasks.Where(k => BoardColumnOf(t, k) == cols[c]))
            {
                var info = MeasureTaskCard(g, t, k, colW - 12);
                var cr = new RectangleF(cx + 6, cy, colW - 12, info.Height);
                layout.Add((k, cr, info));
                cy += info.Height + 8;
            }
            maxBottom = Math.Max(maxBottom, cy + 4);
        }
        string hovered = view.Contains(_mouse) ? layout.FirstOrDefault(l => l.R.Contains(_mouse)).K?.Id ?? "" : "";

        for (int c = 0; c < cols.Length; c++)
        {
            float cx = view.X + pad + c * (colW + gap);
            int n = tasks.Count(k => BoardColumnOf(t, k) == cols[c]);
            var lane = new RectangleF(cx, startY, colW, maxBottom - startY);
            Theme.FillRound(g, lane, 12, Theme.Composite(Theme.WithAlpha(Calm.Text1, 5), Calm.Main));
            Theme.DrawStatusDot(g, new PointF(cx + 14, startY + headH / 2 + 1), 4f, TaskStatusColor(cols[c]));
            Theme.DrawText(g, BoardColumnTitle(cols[c]), Theme.SmallStrong, Calm.Text1, new RectangleF(cx + 24, startY + 1, colW - 60, headH));
            Theme.DrawText(g, n.ToString(), Theme.Caption, Calm.Text3, new RectangleF(cx + colW - 40, startY + 1, 30, headH), StringAlignment.Far);
            if (n == 0)
                Theme.DrawText(g, I18n.T("empty", "пусто"), Theme.Caption, Calm.Text3,
                    new RectangleF(cx, startY + headH + 14, colW, CapH(g)), StringAlignment.Center);
        }
        foreach (var (k, cr, info) in layout) PaintTaskCard(g, t, k, cr, info, hovered, view);
        return maxBottom;
    }

    // ---------------------------------------------------------------- narrow centre: grouped list
    float PaintBoardList(Graphics g, CollabTable t, List<CollabTask> tasks, string[] cols, RectangleF view, float y)
    {
        float x = view.X + 12, w = view.Width - 24, lh = Math.Max(22f, StrongH(g));
        var layout = new List<(CollabTask K, RectangleF R, BoardCard C)>();
        var heads = new List<(string Col, float Y, int N)>();
        foreach (var col in cols)
        {
            var group = tasks.Where(k => BoardColumnOf(t, k) == col).ToList();
            heads.Add((col, y, group.Count));
            y += lh + 4;
            foreach (var k in group)
            {
                var info = MeasureTaskCard(g, t, k, w);
                layout.Add((k, new RectangleF(x, y, w, info.Height), info));
                y += info.Height + 8;
            }
            y += group.Count == 0 ? 4 : 6;
        }
        string hovered = view.Contains(_mouse) ? layout.FirstOrDefault(l => l.R.Contains(_mouse)).K?.Id ?? "" : "";
        foreach (var (col, hy, n) in heads)
        {
            Theme.DrawStatusDot(g, new PointF(x + 5, hy + lh / 2), 4f, TaskStatusColor(col));
            Theme.DrawText(g, BoardColumnTitle(col) + " · " + n, Theme.SmallStrong, n > 0 ? Calm.Text1 : Calm.Text3, new RectangleF(x + 16, hy, w - 16, lh));
        }
        foreach (var (k, cr, info) in layout) PaintTaskCard(g, t, k, cr, info, hovered, view);
        return y;
    }

    float PaintBoardDropped(Graphics g, List<CollabTask> dropped, RectangleF view, float y)
    {
        float x = view.X + 12, w = view.Width - 24;
        var hr = new RectangleF(x, y, w, Math.Max(24f, StrongH(g)));
        Theme.DrawText(g, (_boardDroppedOpen ? "▾  " : "▸  ") + BoardColumnTitle("dropped") + " · " + dropped.Count, Theme.SmallStrong, Calm.Text3, hr);
        var hit = RectangleF.Intersect(hr, view);
        if (!hit.IsEmpty) _hits.Add((hit, () => { _boardDroppedOpen = !_boardDroppedOpen; Invalidate(); }));
        y += hr.Height + 4;
        if (!_boardDroppedOpen) return y;
        float chipH = ChipH(g);
        foreach (var k in dropped)
        {
            var row = new RectangleF(x, y, w, chipH + 10);
            Theme.FillRound(g, row, 8, Hover(row) && view.Contains(_mouse) ? Calm.Hover : Calm.Card);
            float iw = Theme.MeasureChipWidth(g, k.Id, Theme.Caption) + 4;
            Theme.DrawChip(g, new RectangleF(row.X + 8, row.Y + 5, iw, chipH), k.Id, Calm.Text3, Calm.Raised2, Theme.Caption);
            Theme.DrawText(g, k.Title, Theme.Small, Calm.Text3, new RectangleF(row.X + iw + 16, row.Y, row.Width - iw - 24, row.Height));
            var rh = RectangleF.Intersect(row, view);
            string id = k.Id;
            if (!rh.IsEmpty) _hits.Add((rh, () => SelectItem("task", id)));
            _boardCardRects[k.Id] = row;
            y += row.Height + 6;
        }
        return y;
    }

    // ---------------------------------------------------------------- card
    List<BoardChip> TaskChips(Graphics g, CollabTask k, List<string> unmet)
    {
        var chips = new List<BoardChip>();
        void Add(string text, Color fg, Color bg, IconKind? icon, string tip) =>
            chips.Add(new BoardChip(text, fg, bg, icon, tip, Theme.MeasureChipWidth(g, text, Theme.Caption) + 4 + (icon != null ? 14 : 0)));

        if (k.Deps.Length > 0)
        {
            bool waiting = unmet.Count > 0 && k.Status is not ("done" or "dropped");
            Add(I18n.T("after ", "после ") + string.Join(", ", k.Deps), Calm.Text2,
                Calm.Pressed, waiting ? IconKind.Lock : IconKind.Check,
                waiting ? I18n.Format("Waits for {0}", "Ждёт {0}", string.Join(", ", unmet)) : I18n.T("Dependencies are done", "Зависимости готовы"));
        }
        if (k.Files.Length > 0)
            Add(k.Files.Length.ToString(), Calm.Text2, Calm.Pressed, IconKind.File,
                I18n.T("Files:", "Файлы:") + Environment.NewLine + string.Join(Environment.NewLine, k.Files));
        if (k.Notes.Count > 0)
            Add(k.Notes.Count.ToString(), Calm.Text2, Calm.Pressed, IconKind.Edit,
                I18n.T("Notes:", "Заметки:") + Environment.NewLine
                + string.Join(Environment.NewLine, k.Notes.Select(n => "@" + n.By + ": " + FirstLine(n.Text))));
        if (k.Early)
            Add(I18n.T("early start", "ранний старт"), Calm.Text2, Calm.Pressed, null,
                I18n.T("Claimed before its dependencies finished: submit unlocks after them", "Взята до готовности зависимостей: сдать можно после них"));
        if (k.HandoffFrom.Length > 0)
            Add(I18n.Format("from @{0}", "от @{0}", k.HandoffFrom), Calm.Text2, Calm.Pressed, null,
                I18n.Format("Handed off from @{0}", "Передана от @{0}", k.HandoffFrom));
        return chips;
    }

    BoardCard MeasureTaskCard(Graphics g, CollabTable t, CollabTask k, float w)
    {
        float inner = w - 26;
        var title = WrapMultiline(g, k.Title.Length > 0 ? k.Title : k.Id, Theme.SmallStrong, inner);
        if (title.Count > 2) { title = title.Take(2).ToList(); title[1] = title[1].TrimEnd() + "…"; }

        var last = LastTaskPost(t, k.Id);
        bool blocked = TaskBlocked(t, k);
        string line = blocked ? FirstLine(last!.Text)
            : k.Status == "done" && k.Result.Length > 0 ? FirstLine(k.Result)
            : k.Progress.Length > 0 ? FirstLine(k.Progress)
            : "";
        var unmet = UnmetDeps(t, k);

        var placed = new List<(BoardChip, float, int)>();
        int rows = 0;
        float cx = 0;
        foreach (var chip in TaskChips(g, k, unmet))
        {
            if (rows == 0) rows = 1;
            if (cx > 0 && cx + chip.W > inner) { rows++; cx = 0; }
            placed.Add((chip, cx, rows - 1));
            cx += chip.W + 6;
        }

        float lhT = LineH(g, Theme.SmallStrong, 2f), lhC = LineH(g, Theme.Caption, 2f), chipH = ChipH(g);
        float h = 10 + chipH + 6 + title.Count * lhT
            + (line.Length > 0 ? 2 + lhC : 0)
            + (rows > 0 ? 6 + rows * (chipH + 4) : 0)
            + 8 + Math.Max(22f, StrongH(g)) + 10;
        return new BoardCard(h, title, line, last != null ? AgoText(last.Ts) : "", blocked, TaskOwnerQuiet(t, k), unmet, placed, rows);
    }

    void PaintTaskCard(Graphics g, CollabTable t, CollabTask k, RectangleF cr, BoardCard c, string hovered, RectangleF view)
    {
        _boardCardRects[k.Id] = cr;
        if (cr.Bottom < view.Y || cr.Y > view.Bottom) return;

        bool selected = _sel.Is("task", k.Id);
        bool hov = hovered == k.Id;
        var hk = hovered.Length > 0 && !hov ? t.Tasks.FirstOrDefault(x => x.Id == hovered) : null;
        bool related = hk != null && (hk.Deps.Contains(k.Id) || k.Deps.Contains(hk.Id));
        Color sc = TaskStatusColor(k.Status);

        Theme.FillRound(g, cr, 10, selected ? Calm.Veil(Calm.Raised2, 12)
            : hov ? Calm.Hover
            : related ? Theme.Composite(Theme.WithAlpha(Theme.Accent, 22), Calm.Raised2)
            : Calm.Raised2);
        Color frame = c.Blocked ? Theme.Danger : c.Quiet ? Theme.Warning : selected ? Color.White : related ? Theme.Accent : Theme.Border;
        bool loud = frame != Theme.Border;
        if (loud) Theme.StrokeRound(g, cr, 10, Theme.WithAlpha(frame, 200), 1.4f);   // only a state draws a frame: blocker, quiet, selected, related
        Theme.FillRound(g, new RectangleF(cr.X + 1, cr.Y + 8, 3, cr.Height - 16), 1.5f, sc);

        float x = cr.X + 13, w = cr.Width - 26, y = cr.Y + 10;

        // Row 1: id chip, state chip, age of the latest post about the task
        float chipH = ChipH(g), footH = Math.Max(22f, StrongH(g));
        float idW = Theme.MeasureChipWidth(g, k.Id, Theme.Caption) + 4;
        Theme.DrawChip(g, new RectangleF(x, y, idW, chipH), k.Id, Calm.Text1, Calm.Pressed, Theme.Caption);
        float rx = x + idW + 6;
        var owner = c.Quiet ? t.Members.FirstOrDefault(m => string.Equals(m.Handle, k.Owner, StringComparison.OrdinalIgnoreCase)) : null;
        string flag = c.Blocked ? I18n.T("BLOCKER", "БЛОКЕР") : owner != null ? CollabMode.MemberStateName(owner) : "";
        if (flag.Length > 0)
        {
            float fw = Math.Min(Theme.MeasureChipWidth(g, flag, Theme.Caption) + 4, Math.Max(40, w - idW - 6));
            Theme.DrawChip(g, new RectangleF(rx, y, fw, chipH), flag, c.Blocked ? Theme.DangerText : Theme.WarningText,
                c.Blocked ? Theme.DangerSubtle : Theme.WarningSubtle, Theme.Caption);
            rx += fw + 6;
        }
        if (c.Ago.Length > 0 && x + w - rx > 40)
            Theme.DrawText(g, c.Ago, Theme.Caption, Calm.Text3, new RectangleF(rx, y, x + w - rx, chipH), StringAlignment.Far);
        y += chipH + 6;

        // Title (≤ 2 lines)
        float lhT = LineH(g, Theme.SmallStrong, 2f), lhC = LineH(g, Theme.Caption, 2f);
        foreach (var l in c.Title)
        {
            Theme.DrawText(g, l, Theme.SmallStrong, k.Status == "done" ? Calm.Text2 : Calm.Text1, new RectangleF(x, y, w, lhT));
            y += lhT;
        }

        // Latest progress / result / blocker line
        if (c.Line.Length > 0)
        {
            y += 2;
            Theme.DrawText(g, c.Line, Theme.Caption, c.Blocked ? Theme.DangerText : Calm.Text2, new RectangleF(x, y, w, lhC));
            y += lhC;
        }

        // Chips
        if (c.ChipRows > 0)
        {
            y += 6;
            foreach (var (chip, ox, row) in c.Chips)
            {
                var r = new RectangleF(x + ox, y + row * (chipH + 4), Math.Min(chip.W, w - ox), chipH);
                Theme.FillRound(g, r, chipH / 2, chip.Bg);
                float tx = r.X + 8;
                if (chip.Icon is IconKind ic)
                {
                    Theme.DrawIcon(g, ic, new RectangleF(r.X + 6, r.Y + (chipH - 12) / 2, 12, 12), chip.Fg, 1.6f);
                    tx += 12;
                }
                Theme.DrawText(g, chip.Text, Theme.Caption, chip.Fg, new RectangleF(tx, r.Y, Math.Max(0, r.Right - tx - 6), r.Height));
                var ch = RectangleF.Intersect(r, view);
                if (!ch.IsEmpty && chip.Tip.Length > 0) _tips.Add((ch, chip.Tip));
            }
            y += c.ChipRows * (chipH + 4);
        }

        // Footer: owner, or who may take a free task
        y += 8;
        var ar = new RectangleF(x, y + (footH - 22) / 2, 22, 22);
        if (k.Owner.Length > 0)
        {
            PaintBoardAvatar(g, ar, k.Owner, k.Status != "done");
            Theme.DrawText(g, k.Owner, Theme.SmallStrong, Calm.Text2, new RectangleF(ar.Right + 8, y, w - 30, footH));
        }
        else
        {
            Theme.StrokeRound(g, ar, 11, Theme.BorderStrong, 1.2f);
            string who = c.Unmet.Count > 0
                ? I18n.Format("free · waits for {0}", "свободна · ждёт {0}", string.Join(", ", c.Unmet))
                : I18n.T("free · anyone can take it", "свободна · можно брать");
            Theme.DrawText(g, who, Theme.Caption, Calm.Text3, new RectangleF(ar.Right + 8, y, w - 30, footH));
        }

        var hit = RectangleF.Intersect(cr, view);
        if (!hit.IsEmpty)
        {
            string id = k.Id;
            _hits.Add((hit, () => SelectItem("task", id)));
            string tip = k.Id + " «" + k.Title + "» — " + CollabMode.TaskStatusName(k.Status)
                + (k.Detail.Length > 0 ? Environment.NewLine + (k.Detail.Length > 280 ? k.Detail[..279] + "…" : k.Detail) : "")
                + Environment.NewLine + I18n.T("Click: details in the inspector", "Клик: подробности в инспекторе");
            _tips.Add((hit, tip));
        }
    }
}
