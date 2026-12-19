namespace ZeroIDE.Mcp;

// Table window frame (#GPXK T1) — an AI chat as in the browser:
//   [ rail 248 (Bg0, full height) | center (Bg1): header 48 · feed column ≤ 760 · owner banner · composer | right column 300 (Bg0) ]
// The board and «all options and ideas» open over the feed (_view = Tasks / Decisions, with a «← Chat · title · ×» bar on top).
// Below 1180 px the right column slides over the center; below 1000 px the rail shrinks to icons.
// No borders between the columns: three background levels (Bg0 columns, Bg1 center, Surface cards / input), shadows only
// under the composer and the sliding panel.
internal sealed partial class CollabTableWindow
{
    // #GPXK v3 (owner's reference): the chat sits in a rounded panel inset from the window edges, with a tall header
    const float PanelInset = 10;
    const float HeaderH = 60, RailFullW = 248, RailCompactW = 64, InspectorW = 300, FeedMaxW = 760, OverlayBarH = 44;
    const float CenterSide = 24, ComposerBottom = 30, ComposerMinH = 56, ComposerRadius = 14, BannerH = 58, ChipsH = 30, ReplyRowH = 30;
    const int InspectorOverlayBelow = 1180, RailCompactBelow = 1000;
    const int ReviewWaitMinutes = 10;

    // The composer surface: one step above the center background (Bg1 → Surface → InputFill)
    static readonly Color InputFill = Calm.Input;

    int _nowIndex;
    bool _overlayOpen, _searchOpen;
    float _inputH = ComposerMinH, _bottomTop;
    RectangleF _panelRect, _hintRect;
    bool _searchIsField;
    RectangleF _viewBarRect, _centerRect, _bannerRect, _composerRect, _replyRect, _chipsRect, _targetRect, _sendRect;
    RectangleF _hdrLeft, _hdrSearch, _hdrTasks, _hdrPause, _hdrMenu;
    List<NowItem> _bannerItems = new();
    // Text widths measured by TextRenderer follow the screen DPI; a DPI preview (RenderAtDpiForPreview) scales them to its own
    float _measureScale = 1f;
    float MeasureW(string text, Font f) => TextRenderer.MeasureText(text, f).Width * _measureScale;

    float BodyTop => PanelInset + HeaderH;
    bool RailCompactMode => ClientSize.Width < RailCompactBelow;
    bool InspectorOverlayMode => ClientSize.Width < InspectorOverlayBelow;
    float RailWidth => _leftCollapsed ? 0 : RailCompactMode ? RailCompactW : RailFullW;
    bool InspectorDocked => !InspectorOverlayMode && !_rightCollapsed;
    bool InspectorOverlayVisible => InspectorOverlayMode && (_overlayOpen || !_sel.IsNone);
    bool RightColumnShown => InspectorDocked || InspectorOverlayVisible;
    bool ComposerVisible => _t?.IsOpen ?? true;
    float CenterLeft => RailWidth;
    float CenterRight => ClientSize.Width - (InspectorDocked ? InspectorW : 0);
    /// <summary>Width of the feed column: at most 760 px, with air on both sides (v3.1: a little more on a narrow center, so the
    /// message navigator has its gutter on the right).</summary>
    float CenterW => Math.Max(280, Math.Min(FeedMaxW, CenterRight - CenterLeft - 2 * CenterSide - NavGutter));
    /// <summary>Left edge of the feed column, centered in the free middle of the window.</summary>
    float CenterX => CenterLeft + Math.Max(8, (CenterRight - CenterLeft - CenterW) / 2f);

    string TargetLabel => (_to.Length == 0 ? I18n.T("Everyone", "Всем") : "@" + _to) + "  ▾";

    /// <summary>All frame rectangles from the client size, the toggles and the composer state.</summary>
    void ComputeFrame()
    {
        float w = ClientSize.Width, h = ClientSize.Height;
        _railCompact = RailCompactMode;
        _inspectorOverlay = InspectorOverlayMode;
        float rw = RailWidth;
        _railRect = rw > 0 ? new RectangleF(0, 0, rw, h) : RectangleF.Empty;
        _centerRect = new RectangleF(CenterLeft, 0, Math.Max(200, CenterRight - CenterLeft), h);
        if (InspectorDocked) _inspectorRect = new RectangleF(w - InspectorW, 0, InspectorW, h);
        else if (InspectorOverlayVisible)
        {
            float ow = Math.Min(InspectorW, Math.Max(240, _centerRect.Width - 48));
            _inspectorRect = new RectangleF(w - ow, 0, ow, h);
        }
        else _inspectorRect = RectangleF.Empty;

        // The chat panel: rounded, inset from the window; it touches the side columns only through their own padding
        float pl = rw > 0 ? 4 : PanelInset, pr = InspectorDocked ? 4 : PanelInset;
        _panelRect = new RectangleF(_centerRect.X + pl, PanelInset, Math.Max(200, _centerRect.Width - pl - pr), Math.Max(200, h - 2 * PanelInset));

        // Header tiles, right to left: ⋯ · pause · Tasks N/M · search field; the rail toggle on the left
        const float tile = 36;
        float hy = PanelInset + (HeaderH - tile) / 2f, hx = _panelRect.Right - 14;
        _hdrMenu = new RectangleF(hx - tile, hy, tile, tile); hx = _hdrMenu.X - 8;
        if (_t?.IsOpen ?? false) { _hdrPause = new RectangleF(hx - tile, hy, tile, tile); hx = _hdrPause.X - 8; }
        else _hdrPause = RectangleF.Empty;
        float tasksW = MeasureW(TasksButtonLabel(), Theme.SmallStrong) + 46;
        _hdrTasks = new RectangleF(hx - tasksW, hy, tasksW, tile); hx = _hdrTasks.X - 8;
        _hdrLeft = new RectangleF(_panelRect.X + 14, hy, tile, tile);
        bool search = _view == CollabView.Chat && (_searchOpen || _search.Length > 0);
        // As in the reference, the search is a field in the header when there is room; a magnifier otherwise
        float fieldW = Math.Min(210, hx - (_hdrLeft.Right + 380));
        _searchIsField = fieldW >= 150;
        if (_searchIsField)
        {
            _hdrSearch = new RectangleF(hx - fieldW, hy, fieldW, tile);
            _searchRect = search ? _hdrSearch : RectangleF.Empty;
        }
        else
        {
            _hdrSearch = new RectangleF(hx - tile, hy, tile, tile);
            float sw = Math.Min(240, _hdrSearch.X - 8 - (_hdrLeft.Right + 160));
            _searchRect = search && sw >= 120 ? new RectangleF(_hdrSearch.X - 8 - sw, hy, sw, tile) : RectangleF.Empty;
        }

        // Bottom stack, from the panel bottom up: hint line · composer · reply row · quick-phrase chips · owner banner
        float cx = CenterX, cw = CenterW, y = _panelRect.Bottom - ComposerBottom;
        _hintRect = new RectangleF(cx, y + 6, cw, ComposerBottom - 10);
        _bannerItems = _t == null || !_t.IsOpen ? new List<NowItem>() : BuildNowItems(_t).Where(i => i.Level != "calm").ToList();
        if (_nowIndex >= _bannerItems.Count) _nowIndex = 0;
        if (ComposerVisible)
        {
            _composerRect = new RectangleF(cx, y - _inputH, cw, _inputH);
            float pillW = MeasureW(TargetLabel, Theme.SmallStrong) + 30 + (_to.Length > 0 ? 13 : 0);
            _targetRect = new RectangleF(_composerRect.X + 10, _composerRect.Bottom - 10 - 36, pillW, 36);
            _sendRect = new RectangleF(_composerRect.Right - 9 - 38, _composerRect.Bottom - 9 - 38, 38, 38);
            y = _composerRect.Y;
            if (_replyTo > 0) { _replyRect = new RectangleF(cx + 10, y - 6 - ReplyRowH, cw - 20, ReplyRowH); y = _replyRect.Y; }
            else _replyRect = RectangleF.Empty;
            bool chips = _replyTo == 0 && _bannerItems.Count == 0 && (_input?.Text.Length ?? 0) == 0;
            if (chips) { _chipsRect = new RectangleF(cx, y - 8 - ChipsH, cw, ChipsH); y = _chipsRect.Y; }
            else _chipsRect = RectangleF.Empty;
        }
        else
        {
            _composerRect = new RectangleF(cx, y - 52, cw, 52);
            _targetRect = _sendRect = _replyRect = _chipsRect = RectangleF.Empty;
            y = _composerRect.Y;
        }
        if (_bannerItems.Count > 0) { _bannerRect = new RectangleF(cx, y - 10 - BannerH, cw, BannerH); y = _bannerRect.Y; }
        else _bannerRect = RectangleF.Empty;
        _bottomTop = y - 8;

        // Center body: the feed viewport (whole center width, the column is drawn inside it) or the overlay under its bar
        if (_view == CollabView.Chat)
        {
            // v3.1: the filter bar (All · Discussion · Work · Decisions · Mine · Table) under the header, the feed below it
            float fb = FilterBarH;
            _viewBarRect = RectangleF.Empty;
            _filterBarRect = new RectangleF(cx, BodyTop, cw, fb);
            _centerBodyRect = new RectangleF(_panelRect.X, BodyTop + fb, _panelRect.Width, Math.Max(80, _bottomTop - BodyTop - fb));
        }
        else
        {
            _filterBarRect = RectangleF.Empty;
            float ox = _panelRect.X + CenterSide, ow = Math.Max(240, _panelRect.Width - 2 * CenterSide);
            _viewBarRect = new RectangleF(ox, BodyTop, ow, OverlayBarH);
            _centerBodyRect = new RectangleF(ox, BodyTop + OverlayBarH + 4, ow, Math.Max(80, _bottomTop - BodyTop - OverlayBarH - 4));
        }
    }

    string TasksButtonLabel()
    {
        var live = _t?.Tasks.Where(k => k.Status != "dropped").ToList() ?? new List<CollabTask>();
        // v3: the panel glyph says «tasks»; the tile carries only the count, so the title and the search field keep their room
        return live.Count > 0 ? $"{live.Count(k => k.Status == "done")}/{live.Count}" : I18n.T("Tasks", "Задачи");
    }

    // ---------------------------------------------------------------- header: ◧ · title · phase pill ········ search · Tasks N/M · pause · ⋯
    void PaintHeader(Graphics g, CollabTable t)
    {
        HeaderButton(g, _hdrLeft, I18n.T("Show or hide the left column (stages and agents)", "Показать или скрыть левую колонку (этапы и агенты)"),
            () => { _leftCollapsed = !_leftCollapsed; PerformLayout(); Invalidate(); }, (gr, box, c) => DrawPanelIcon(gr, box, true, c), plain: true);

        // The title as in the reference: the table's name large, its code small beside it
        float right = (_searchRect.IsEmpty ? _hdrSearch.X : _searchRect.X) - 14;
        float tx = _hdrLeft.Right + 10;
        string code = I18n.Format("Table #{0}", "Стол #{0}", t.Code);
        string main = t.Title.Length > 0 ? t.Title : code;
        string phase = PhasePillText(t);
        // v3.1: the title is the visible switch of tables — a ▾ after it and a soft plate on hover / while the list is open
        var allTables = AllTables();
        bool canSwitch = allTables.Count > 1;
        float chevW = canSwitch ? 24 : 0;
        float pillW = Theme.MeasureChipWidth(g, phase, Theme.SmallStrong) + 24;
        float titleH = LineH(g, Theme.Title, 2f), capH = LineH(g, Theme.Small, 2f);
        string sub = "#" + t.Code;
        float subRoom = t.Title.Length > 0 ? (float)Math.Ceiling(Theme.MeasureText(g, sub, Theme.Small).Width) + 14 : 0;
        // A closed table: «Reopen» right after the pill, so the owner can finish the work with new chats — with its label
        // when the header has room for it next to the whole title, as a ↻ tile otherwise
        string reopenLbl = I18n.T("Reopen", "Открыть заново");
        float reopenW = 0;
        if (!t.IsOpen)
        {
            float full = (float)Math.Ceiling(Theme.MeasureText(g, reopenLbl, Theme.SmallStrong).Width) + 46;
            float titleNeed = (float)Math.Ceiling(Theme.MeasureText(g, main, Theme.Title).Width) + 4;
            reopenW = right - tx - pillW - 16 - subRoom - chevW - titleNeed >= full + 8 ? full : 32;
        }
        float pillRoom = pillW + (reopenW > 0 ? reopenW + 8 : 0);
        float codeW = Math.Min((float)Math.Ceiling(Theme.MeasureText(g, main, Theme.Title).Width) + 4, Math.Max(60, right - tx - pillRoom - 16 - subRoom - chevW));
        var codeR = new RectangleF(tx, PanelInset + (HeaderH - titleH) / 2f, codeW, titleH);
        float nameX = codeR.Right + 8, nameW = 0;
        if (t.Title.Length > 0)
        {
            nameW = Math.Min((float)Math.Ceiling(Theme.MeasureText(g, sub, Theme.Small).Width) + 4, right - nameX - pillRoom - 12 - chevW);
            if (nameW <= 20) nameW = 0;
        }
        float textRight = nameW > 0 ? nameX + nameW : codeR.Right;
        var titleHit = new RectangleF(tx - 8, PanelInset + 10, textRight + chevW - tx + 12, HeaderH - 20);
        _switcherAnchor = titleHit;
        bool titleHot = canSwitch && (Hover(titleHit) || _switcherOpen);
        // Like a dropdown button: a soft plate even at rest, a step lighter on hover and while the list is open
        if (canSwitch) Theme.FillRound(g, titleHit, 10, _switcherOpen ? Calm.Pressed : titleHot ? Calm.Hover : Calm.Card);
        Theme.DrawText(g, main, Theme.Title, Calm.Text1, codeR);
        if (nameW > 0) Theme.DrawText(g, sub, Theme.Small, Calm.Text3, new RectangleF(nameX, PanelInset + (HeaderH - capH) / 2f + 1, nameW, capH));
        if (canSwitch)
            Theme.DrawIcon(g, _switcherOpen ? IconKind.ChevronUp : IconKind.ChevronDown,
                new RectangleF(textRight + 5, PanelInset + (HeaderH - 14) / 2f + 1, 14, 14),
                Calm.Text1, 2f);
        _tips.Add((titleHit, code + (t.Title.Length > 0 ? " — " + t.Title : "") + Environment.NewLine + HeaderSubline(t)
            + (canSwitch ? Environment.NewLine + I18n.Format("Click: all tables ({0})", "Нажмите: все столы ({0})", allTables.Count) : "")));
        if (canSwitch) _hits.Add((titleHit, () => { if (_switcherOpen) CloseTableSwitcher(); else ShowTableSwitcher(allTables); }));

        // Phase pill: a dot and the phase word (round N/M in the discussion); click = jump to that phase in the chat
        var pill = new RectangleF(titleHit.Right + 8, PanelInset + (HeaderH - 28) / 2f, pillW, 28);
        if (pill.Right < right)
        {
            // A neutral pill: only its small dot says the state
            Color pc = !t.IsOpen ? Calm.Text3 : t.Paused ? Theme.Warning : Theme.Teal;
            Theme.FillRound(g, pill, 14, Hover(pill) ? Calm.Hover : Calm.Raised2);
            Theme.DrawStatusDot(g, new PointF(pill.X + 13, pill.Y + 14), 3.5f, pc);
            Theme.DrawText(g, phase, Theme.SmallStrong, Calm.Text1, new RectangleF(pill.X + 21, pill.Y, pill.Width - 25, pill.Height));
            int cur = !t.IsOpen ? t.Phases.Count : Math.Max(0, t.Phases.IndexOf(t.Phase));
            _tips.Add((pill, (t.IsOpen && cur < t.Phases.Count ? PhaseTip(t, cur, cur) : CollabMode.PhaseName("closed"))
                + Environment.NewLine + HeaderSubline(t)
                + (t.IsOpen ? "" : Environment.NewLine + I18n.T("Click — reopen the table", "Нажмите — открыть стол заново"))));
            if (t.IsOpen) { string ph = t.Phase; _hits.Add((pill, () => JumpToPhase(t, ph))); }
            else _hits.Add((pill, () => ConfirmReopen(t)));
        }
        if (reopenW > 0)
        {
            var rb = new RectangleF(pill.Right + 8, pill.Y, reopenW, pill.Height);
            if (rb.Right < right)
                Btn(g, rb, reopenW > 32 ? reopenLbl : "", ButtonKind.Secondary, IconKind.Refresh, ReopenTip, () => ConfirmReopen(t));
        }

        // Search field (opened by the magnifier or Ctrl+F)
        if (!_searchRect.IsEmpty)
        {
            Theme.FillRound(g, _searchRect, 10, Calm.Raised2);
            if (_searchBox.Focused) Theme.StrokeRound(g, _searchRect, 10, Theme.WithAlpha(Color.White, 40));
            Theme.DrawIcon(g, IconKind.Search, new RectangleF(_searchRect.X + 12, _searchRect.Y + (_searchRect.Height - 15) / 2f, 15, 15), Calm.Text3, 1.6f);
            var clr = new RectangleF(_searchRect.Right - 28, _searchRect.Y + (_searchRect.Height - 20) / 2f, 20, 20);
            Theme.DrawText(g, "×", Theme.SmallStrong, Hover(clr) ? Calm.Text1 : Calm.Text3, clr, StringAlignment.Center);
            _hits.Add((clr, CloseSearch));
        }
        if (_searchIsField)
        {
            // A search field, as in the reference: a click (or Ctrl+F) turns it into the live text box
            if (_searchRect.IsEmpty)
            {
                var sf = _hdrSearch;
                bool sh = Hover(sf);
                Theme.FillRound(g, sf, 10, sh ? Calm.Hover : Calm.Raised2);
                Theme.DrawIcon(g, IconKind.Search, new RectangleF(sf.X + 12, sf.Y + (sf.Height - 15) / 2f, 15, 15), sh ? Calm.Text1 : Calm.Text2, 1.6f);
                Theme.DrawText(g, I18n.T("Search", "Поиск"), Theme.Small, sh ? Calm.Text1 : Calm.Text2,
                    new RectangleF(sf.X + 36, sf.Y, sf.Width - 44, sf.Height));
                Theme.DrawText(g, "Ctrl+F", Theme.Caption, Calm.Text3, new RectangleF(sf.X + 36, sf.Y, sf.Width - 48, sf.Height), StringAlignment.Far);
                _hits.Add((sf, OpenSearch));
                _tips.Add((sf, I18n.T("Search the chat (Ctrl+F)", "Поиск по чату (Ctrl+F)")));
            }
        }
        else HeaderButton(g, _hdrSearch, I18n.T("Search the chat (Ctrl+F)", "Поиск по чату (Ctrl+F)"), OpenSearch,
            (gr, box, c) => Theme.DrawIcon(gr, IconKind.Search, RectangleF.Inflate(box, -1, -1), c, 1.6f), active: !_searchRect.IsEmpty);

        // Tasks N/M: shows / hides the right column (slides over the chat on a narrow window)
        HeaderButton(g, _hdrTasks, InspectorOverlayMode
                ? I18n.T("Tasks, decision and summary — slide-over panel", "Задачи, решение и итог — выезжающая панель")
                : I18n.T("Show or hide the right column: tasks, decision, summary", "Показать или скрыть правую колонку: задачи, решение, итог"),
            ToggleRightColumn, (gr, box, c) => DrawPanelIcon(gr, box, false, c), TasksButtonLabel(), RightColumnShown);

        if (!_hdrPause.IsEmpty)
        {
            string id = t.Id; bool paused = t.Paused;
            HeaderButton(g, _hdrPause, paused
                    ? I18n.T("Resume the table", "Снять стол с паузы")
                    : I18n.T("Pause: every action except waiting is refused", "Пауза: все действия, кроме ожидания, отклоняются"),
                () => Act("pause", new { table = id, paused = !paused }),
                (gr, box, c) => Theme.DrawIcon(gr, paused ? IconKind.Play : IconKind.Pause, RectangleF.Inflate(box, -1, -1),
                    paused ? Theme.Warning : c, 1.7f),
                active: paused, tint: Theme.Warning);
        }
        HeaderButton(g, _hdrMenu, I18n.T("More: board, options, filters, export, close the table", "Ещё: доска, варианты, фильтры, экспорт, закрыть стол"),
            () => ShowHeaderMenu(t), (gr, box, c) => DrawDots(gr, box, c));
    }

    string HeaderSubline(CollabTable t)
    {
        int members = t.Members.Count(m => m.Status != "left");
        return CollabMode.ModeName(t.IsSplit)
            + " · " + I18n.Format("{0} member(s)", "участников: {0}", members)
            + (Elapsed(t) is { Length: > 0 } el ? " · " + el : "")
            + (t.Paused ? " · " + I18n.T("paused", "пауза") : "")
            + (!t.IsOpen ? " · " + I18n.T("closed", "закрыт") : "");
    }

    static string PhasePillText(CollabTable t)
    {
        if (!t.IsOpen) return I18n.T("Closed", "Закрыт");
        if (t.Paused) return I18n.T("Paused", "Пауза") + " · " + CollabMode.PhaseName(t.Phase);
        return CollabMode.PhaseName(t.Phase) + (t.Phase == "discuss" && t.MaxRounds > 1 ? $" · {t.Round}/{t.MaxRounds}" : "");
    }

    void HeaderButton(Graphics g, RectangleF r, string tip, Action click, Action<Graphics, RectangleF, Color> icon,
        string label = "", bool active = false, Color? tint = null, bool plain = false)
    {
        // Tiles as in the reference: a graphite square (plain: no fill until hover); active = a shade lighter, a tint only for
        // a state such as pause
        bool hover = Hover(r);
        if (active) Theme.FillRound(g, r, 10, tint is Color tc0 ? Theme.WithAlpha(tc0, hover ? 52 : 34) : hover ? Calm.Pressed : Calm.Hover);
        else if (hover) Theme.FillRound(g, r, 10, Calm.Hover);
        else if (!plain) Theme.FillRound(g, r, 10, Calm.Raised2);
        Color c = active ? (tint is Color tc1 ? Theme.TextVariant(tc1) : Calm.Text1) : hover ? Calm.Text1 : Calm.Text2;
        if (label.Length == 0) icon(g, new RectangleF(r.X + (r.Width - 16) / 2f, r.Y + (r.Height - 16) / 2f, 16, 16), c);
        else
        {
            icon(g, new RectangleF(r.X + 10, r.Y + (r.Height - 16) / 2f, 16, 16), c);
            Theme.DrawText(g, label, Theme.SmallStrong, active || hover ? Calm.Text1 : Calm.Text2, new RectangleF(r.X + 32, r.Y, r.Width - 36, r.Height));
        }
        _hits.Add((r, click));
        if (tip.Length > 0) _tips.Add((r, tip));
    }

    /// <summary>A panel glyph: a rounded frame with the left (or right) column marked.</summary>
    static void DrawPanelIcon(Graphics g, RectangleF box, bool left, Color c)
    {
        var r = new RectangleF(box.X + 1, box.Y + 2, box.Width - 2, box.Height - 4);
        Theme.StrokeRound(g, r, 3.5f, c, 1.5f);
        float x = left ? r.X + r.Width * 0.38f : r.Right - r.Width * 0.38f;
        using var pen = new Pen(c, 1.5f);
        g.DrawLine(pen, x, r.Y + 1.5f, x, r.Bottom - 1.5f);
    }

    static void DrawDots(Graphics g, RectangleF box, Color c)
    {
        using var br = new SolidBrush(c);
        float cy = box.Y + box.Height / 2f, cx = box.X + box.Width / 2f;
        for (int i = -1; i <= 1; i++) g.FillEllipse(br, cx + i * 5.5f - 1.7f, cy - 1.7f, 3.4f, 3.4f);
    }

    void ToggleRightColumn()
    {
        if (InspectorOverlayMode) { _overlayOpen = !InspectorOverlayVisible; if (!_overlayOpen) _sel = CollabSel.None; }
        else _rightCollapsed = !_rightCollapsed;
        PerformLayout(); Invalidate();
    }

    void OpenSearch()
    {
        if (!_searchRect.IsEmpty && _search.Length == 0) { CloseSearch(); return; }
        if (_view != CollabView.Chat) SetView(CollabView.Chat, true);
        _searchOpen = true;
        PerformLayout(); Invalidate();
        if (_searchBox.Visible) { _searchBox.Focus(); _searchBox.SelectAll(); }
    }

    void CloseSearch()
    {
        _searchOpen = false;
        _searchBox.Text = ""; _search = "";
        PerformLayout(); Invalidate();
        try { _input.Focus(); } catch { }
    }

    static string Elapsed(CollabTable t)
    {
        // A reopened table counts its current round
        if (!DateTimeOffset.TryParse(t.ReopenedAt.Length > 0 ? t.ReopenedAt : t.CreatedAt, out var start)) return "";
        var end = !t.IsOpen && DateTimeOffset.TryParse(t.UpdatedAt, out var u) ? u : DateTimeOffset.UtcNow;
        var span = end - start;
        if (span.TotalMinutes < 1) return I18n.T("just started", "только начался");
        int h = (int)span.TotalHours, m = span.Minutes;
        return h > 0 ? I18n.Format("{0} h {1:00} min", "{0} ч {1:00} мин", h, m) : I18n.Format("{0} min", "{0} мин", (int)span.TotalMinutes);
    }

    // ---------------------------------------------------------------- phases (the stepper itself lives in the rail, Rail.cs)
    static readonly Dictionary<string, string[]> PhaseWords = new(StringComparer.Ordinal)
    {
        ["gather"] = new[] { "Gathering", "Сбор" },
        ["ideas"] = new[] { "Ideas", "Идеи" },
        ["discuss"] = new[] { "Discussion", "Обсуждение" },
        ["decide"] = new[] { "Decision", "Решение" },
        ["plan"] = new[] { "Plan", "План" },
        ["split"] = new[] { "Split", "Распределение" },
        ["work"] = new[] { "Work", "Работа" },
        ["wrapup"] = new[] { "Wrap-up", "Итог" },
    };

    /// <summary>The system post that opened a phase («Фаза: Идеи…» / «Phase: Ideas…»), or null.</summary>
    static CollabPost? PhasePost(CollabTable t, string phase)
    {
        if (!PhaseWords.TryGetValue(phase, out var words)) return null;
        bool Opens(CollabPost p)
        {
            if (p.From != "system" || p.Type != "phase") return false;
            string head = p.Text.Length > 60 ? p.Text[..60] : p.Text;
            int colon = head.IndexOf(':');
            if (colon < 0) return false;
            string rest = head[(colon + 1)..].TrimStart();
            return words.Any(w => rest.StartsWith(w, StringComparison.OrdinalIgnoreCase));
        }
        // A reopened table goes through some phases again: the current round's divider wins
        if (t.ReopenedAt.Length > 0)
            foreach (var p in t.Posts)
                if (string.CompareOrdinal(p.Ts, t.ReopenedAt) >= 0 && Opens(p)) return p;
        foreach (var p in t.Posts)
            if (Opens(p)) return p;
        return null;
    }

    void JumpToPhase(CollabTable t, string phase)
    {
        var p = PhasePost(t, phase);
        if (p != null) { JumpToPost(p.Seq); return; }
        // The first phase has no divider: scroll the chat to the very top
        if (_view != CollabView.Chat) { _view = CollabView.Chat; _viewChosenByOwner = true; PerformLayout(); }
        _stickToEnd = false; _scroll = 0;
        Invalidate();
    }

    string PhaseTip(CollabTable t, int i, int cur)
    {
        string phase = t.Phases[i];
        var lines = new List<string> { CollabMode.PhaseName(phase) };
        var post = PhasePost(t, phase);
        string startTs = post?.Ts ?? (i == 0 ? t.CreatedAt : "");
        if (startTs.Length > 0) lines.Add(I18n.Format("started {0}", "началась в {0}", Hm(startTs)));
        if (i < cur && startTs.Length > 0 && i + 1 < t.Phases.Count)
        {
            var next = PhasePost(t, t.Phases[i + 1]);
            if (next != null && DateTimeOffset.TryParse(startTs, out var a) && DateTimeOffset.TryParse(next.Ts, out var b) && b > a)
                lines.Add(I18n.Format("took {0} min", "длилась {0} мин", Math.Max(1, (int)Math.Round((b - a).TotalMinutes))));
        }
        if (i == cur && t.IsOpen && t.WaitingFor.Count > 0) lines.Add(I18n.T("Waiting: ", "Ждём: ") + string.Join(", ", t.WaitingFor));
        lines.Add(i <= cur || !t.IsOpen ? I18n.T("Click — show in chat", "Клик — показать в чате") : I18n.T("Not started yet", "Ещё не началась"));
        return string.Join(Environment.NewLine, lines);
    }

    // ---------------------------------------------------------------- what needs the owner (the banner above the composer)
    internal sealed record NowAction(string Label, ButtonKind Kind, IconKind? Icon, string Tip, Action Click);
    internal sealed record NowItem(string Level, IconKind Icon, string Title, string Detail, string Tip, List<NowAction> Actions);

    static bool IsMemberPost(CollabPost p) => p.From != "owner" && p.From != "system";

    /// <summary>What needs the owner, most important first; when nothing does, one calm status line (level «calm»,
    /// not shown as a banner — the chat stays clean).</summary>
    internal List<NowItem> BuildNowItems(CollabTable t)
    {
        var list = new List<NowItem>();
        string id = t.Id;
        if (!t.IsOpen)
        {
            list.Add(new NowItem("calm", IconKind.Check, I18n.T("The table is closed", "Стол закрыт"),
                t.Summary.Length > 0 ? I18n.T("the summary is in the right column", "итог — в правой колонке") : "", "",
                new List<NowAction>
                {
                    new(I18n.T("Reopen", "Открыть заново"), ButtonKind.Primary, IconKind.Refresh, ReopenTip, () => ConfirmReopen(t)),
                    new(I18n.T("Summary", "Итог"), ButtonKind.Secondary, null, "", () => SetView(CollabView.Decisions)),
                    new(I18n.T("Export", "Экспорт"), ButtonKind.Subtle, IconKind.File,
                        I18n.T("Export the whole table to Markdown", "Сохранить весь стол в файл Markdown"), () => Export(t)),
                }));
            return list;
        }

        int lastOwner = t.Posts.Where(p => p.From == "owner").Select(p => p.Seq).DefaultIfEmpty(0).Max();

        // 1. A tie: only the owner can decide
        if (t.PendingOwner && t.PendingOptions.Count > 0)
        {
            var opts = t.PendingOptions.Select(o => t.Options.FirstOrDefault(x => x.Id == o)).OfType<CollabOption>().ToList();
            var acts = opts.Select(o => new NowAction(o.Id + " · @" + o.Author, ButtonKind.Warning, null,
                o.Label + (o.Text.Length > 0 ? Environment.NewLine + Environment.NewLine + Clip(o.Text, 700) : ""), () => ConfirmDecide(t, o))).ToList();
            acts.Add(new NowAction(I18n.T("Your own…", "Своё…"), ButtonKind.Outline, IconKind.Edit,
                I18n.T("Write your own decision", "Написать своё решение"), () => _ctx.CollabDecideOwn(id)));
            if (_view != CollabView.Decisions)
                acts.Add(new NowAction(I18n.T("Compare", "Сравнить"), ButtonKind.Subtle, null,
                    I18n.T("Open the options side by side", "Открыть варианты целиком"), () => SetView(CollabView.Decisions)));
            list.Add(new NowItem("warning", IconKind.Warning, I18n.T("Tie — your decision is needed", "Ничья — нужно ваше решение"),
                I18n.Format("the agents did not agree between {0}", "агенты не договорились: {0}", string.Join(" / ", t.PendingOptions)), "", acts));
        }

        // 2. Paused / budget
        if (t.Paused)
            list.Add(new NowItem("warning", IconKind.Pause, I18n.T("The table is paused", "Стол на паузе"),
                I18n.T("every action except waiting is refused", "все действия, кроме ожидания, отклоняются"), "",
                new List<NowAction>
                {
                    new(I18n.T("Resume", "Продолжить"), ButtonKind.Warning, IconKind.Play, "",
                        () => Act("pause", new { table = id, paused = false }))
                }));
        if (t.BudgetHit)
            list.Add(new NowItem("warning", IconKind.Gauge, I18n.T("The table budget is used up", "Бюджет стола исчерпан"),
                I18n.T("the members wrap up; the summary appears on the right", "участники подводят итог; он появится справа"), "", new List<NowAction>()));

        // 3. Members that hit their client's step limit (shown only if the server reports it)
        foreach (var m in t.Members.Where(m => m.Status == "active" && m.State == "step_limit"))
        {
            string h = m.Handle;
            list.Add(new NowItem("danger", IconKind.Warning, I18n.Format("@{0} hit the step limit", "@{0} упёрся в лимит шагов", h),
                I18n.T("restart that member's chat — the table brings it back to work", "перезапустите чат участника — стол вернёт его в работу"), "",
                new List<NowAction> { new(I18n.Format("Write @{0}", "Написать @{0}", h), ButtonKind.Secondary, null, "", () => SetComposerTarget(h)) }));
        }

        // 4. Blockers nobody answered since (the owner has not written after them, their task is not finished)
        foreach (var p in t.Posts.Where(p => p.Type == "blocker" && p.Seq > lastOwner).Reverse().Take(3))
        {
            var task = p.Task.Length > 0 ? t.Tasks.FirstOrDefault(k => k.Id == p.Task) : null;
            if (task != null && task.Status is "done" or "dropped") continue;
            var post = p;
            list.Add(new NowItem("danger", IconKind.Warning,
                (IsMemberPost(p) ? "@" + p.From : I18n.T("Table", "Стол")) + " · " + I18n.T("blocker", "блокер") + (p.Task.Length > 0 ? " · " + p.Task : ""),
                FirstLine(p.Text), Clip(p.Text, 900),
                new List<NowAction>
                {
                    new(I18n.T("Reply", "Ответить"), ButtonKind.Secondary, null, "", () => ReplyToPost(post)),
                    new(I18n.T("Show", "Показать"), ButtonKind.Subtle, null,
                        I18n.Format("Open #{0} in the chat", "Открыть #{0} в чате", post.Seq), () => JumpToPost(post.Seq)),
                }));
        }

        // 5. Messages addressed to the owner after the owner's last message
        foreach (var p in t.Posts.Where(p => IsMemberPost(p) && p.Type != "blocker" && p.Seq > lastOwner
                     && string.Equals(p.To, "owner", StringComparison.OrdinalIgnoreCase)).Reverse().Take(3))
        {
            var post = p;
            list.Add(new NowItem("owner", IconKind.User,
                p.Type == "question"
                    ? I18n.Format("@{0} asks you", "@{0} спрашивает вас", p.From)
                    : I18n.Format("@{0} writes to you", "@{0} пишет вам", p.From),
                FirstLine(p.Text), Clip(p.Text, 900),
                new List<NowAction>
                {
                    new(I18n.T("Reply", "Ответить"), ButtonKind.Primary, null, "", () => ReplyToPost(post)),
                    new(I18n.T("Show", "Показать"), ButtonKind.Subtle, null,
                        I18n.Format("Open #{0} in the chat", "Открыть #{0} в чате", post.Seq), () => JumpToPost(post.Seq)),
                }));
        }

        // 6. Quiet members (silent longer than the table's quiet threshold while the table waits for them or they hold a task)
        foreach (var m in t.Members.Where(m => m.Status == "active" && m.DisplayState == "quiet"))
        {
            var task = t.Tasks.FirstOrDefault(k => k.Owner == m.Handle && k.Status == "claimed");
            var mm = m;
            list.Add(new NowItem("warning", IconKind.Clock, "@" + m.Handle + " " + CollabMode.MemberStateName(m),
                task != null ? task.Id + " «" + task.Title + "»" : I18n.T("the table is waiting for this member", "стол ждёт этого участника"), "",
                new List<NowAction>
                {
                    new(I18n.T("Nudge", "Напомнить"), ButtonKind.Secondary, null,
                        I18n.T("Prepare a short status request", "Подготовить короткий запрос статуса"), () => Nudge(mm, task))
                }));
        }

        // 7. Tasks waiting for review for a while
        foreach (var k in t.Tasks.Where(k => k.Status == "review"))
        {
            var submit = t.Posts.LastOrDefault(p => p.Task == k.Id && p.Type == "submit");
            if (submit == null || !DateTimeOffset.TryParse(submit.Ts, out var at)) continue;
            int min = (int)(DateTimeOffset.UtcNow - at).TotalMinutes;
            if (min < ReviewWaitMinutes) continue;
            string tid = k.Id;
            list.Add(new NowItem("info", IconKind.Eye, I18n.Format("{0} waits for review for {1} min", "{0} ждёт ревью {1} мин", k.Id, min), k.Title, "",
                new List<NowAction> { new(I18n.T("Open", "Открыть"), ButtonKind.Secondary, null, "", () => SelectItem("task", tid)) }));
        }

        if (list.Count > 0) return list;
        list.Add(CalmItem(t));
        return list;
    }

    NowItem CalmItem(CollabTable t)
    {
        string waiting = t.WaitingFor.Count > 0 ? I18n.T("waiting: ", "ждём: ") + string.Join(", ", t.WaitingFor) : "";
        var acts = new List<NowAction>();
        if (t.Phase is "plan" or "split" or "work")
        {
            var parts = t.WaitingFor.Select(w => w.StartsWith("T", StringComparison.Ordinal) && w.Contains(' ') ? w[..w.IndexOf(' ')] : w).ToList();
            waiting = parts.Count > 0 ? I18n.T("waiting: ", "ждём: ") + string.Join(", ", parts) : "";
            var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
            int working = live.Count(k => k.Status == "claimed"), review = live.Count(k => k.Status == "review"), done = live.Count(k => k.Status == "done");
            string counts = live.Count == 0 ? I18n.T("no subtasks yet", "подзадач пока нет")
                : I18n.Format(
                    "in progress {0} · in review {1} · done {2} of {3}",
                    "в работе {0} · на ревью {1} · готово {2} из {3}",
                    working, review, done, live.Count);
            return new NowItem("calm", IconKind.Gauge, t.Phase == "plan" ? I18n.T("Planning", "Составляют план") : I18n.T("Work is going", "Работа идёт"),
                counts + (waiting.Length > 0 ? " · " + waiting : ""), "", acts);
        }
        if (t.Phase == "ideas")
        {
            int active = t.Active.Count();
            return new NowItem("calm", IconKind.Lightbulb, I18n.T("Ideas are written blind", "Идеи пишутся вслепую"),
                I18n.Format("handed in {0} of {1}", "сдали {0} из {1}", t.Ideas.Count, active) + (waiting.Length > 0 ? " · " + waiting : ""), "", acts);
        }
        return new NowItem("calm", IconKind.Clock, t.PhaseLabel,
            waiting.Length > 0 ? waiting : I18n.T("nothing needs you right now", "от вас сейчас ничего не нужно"), "", acts);
    }

    static string Clip(string s, int max) => s.Length > max ? s[..(max - 1)] + "…" : s;

    void ReplyToPost(CollabPost p)
    {
        _replyTo = p.Seq;
        if (IsMemberPost(p)) { _to = p.From; UpdateTarget(); }
        if (_view != CollabView.Chat) { _view = CollabView.Chat; PerformLayout(); }
        PerformLayout();
        try { _input.Focus(); } catch { }
        Invalidate();
    }

    void Nudge(CollabMember m, CollabTask? task)
    {
        SetComposerTarget(m.Handle);
        if (string.IsNullOrWhiteSpace(_input.Text))
        {
            _input.Text = task != null
                ? I18n.Format(
                    "@{0}, how is {1} going? Post a short status: what is done and what is next.",
                    "@{0}, как продвигается {1}? Напиши коротко: что сделано и что дальше.",
                    m.Handle, task.Id)
                : I18n.Format("@{0}, the table is waiting for you. Post a short status.", "@{0}, стол ждёт тебя. Напиши короткий статус.", m.Handle);
            _input.SelectionStart = _input.Text.Length;
        }
    }

    void ConfirmDecide(CollabTable t, CollabOption o)
    {
        string body = I18n.Format("Pick {0} (@{1}) as the table's decision?", "Выбрать {0} (@{1}) решением стола?", o.Id, o.Author)
            + Environment.NewLine + Environment.NewLine + o.Label;
        if (MessageBox.Show(this, body, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) == DialogResult.OK)
            Act("decide", new { table = t.Id, option = o.Id });
    }

    static (Color Accent, Color Text, Color Fill) NowColors(string level) => level switch
    {
        "danger" => (Theme.Danger, Theme.DangerText, Theme.Composite(Theme.WithAlpha(Theme.Danger, 26), Calm.Card)),
        "warning" => (Theme.Warning, Theme.WarningText, Theme.Composite(Theme.WithAlpha(Theme.Warning, 24), Calm.Card)),
        "owner" => (Theme.Accent, Theme.AccentText, Theme.Composite(Theme.WithAlpha(Theme.Accent, 30), Calm.Card)),
        "info" => (Theme.Info, Theme.InfoText, Theme.Composite(Theme.WithAlpha(Theme.Info, 22), Calm.Card)),
        _ => (Theme.Teal, Calm.Text1, Calm.Card),
    };

    /// <summary>The soft banner above the composer: only while something needs the owner (tie, blocker, a question to him…).</summary>
    void PaintOwnerBanner(Graphics g, RectangleF r)
    {
        var items = _bannerItems;
        if (items.Count == 0 || r.IsEmpty) return;
        if (_nowIndex >= items.Count || _nowIndex < 0) _nowIndex = 0;
        var it = items[_nowIndex];
        // A calm card: graphite, no frame; the colour of the matter is only in its round icon
        var (accent, _, _) = NowColors(it.Level);
        Color text = Calm.Text1;
        Theme.DrawShadow(g, r, 18, 6, 50, 2f);
        Theme.FillRound(g, r, 18, Calm.Card);

        var ic = new RectangleF(r.X + 12, r.Y + (r.Height - 30) / 2f, 30, 30);
        Theme.FillRound(g, ic, 15, Theme.WithAlpha(accent, 40));
        Theme.DrawIcon(g, it.Icon, RectangleF.Inflate(ic, -7, -7), accent, 1.7f);

        // Room is shared in this order: the title (up to 45% of the banner), the counter ‹ 1/3 ›, then the actions in their
        // own order — the first ones (the options of a tie, «Reply») stay, the trailing extras drop when it gets narrow
        float rx = r.Right - 10, bh = 30, by = r.Y + (r.Height - bh) / 2f;
        float tx = ic.Right + 12;
        string cnt = $"{_nowIndex + 1}/{items.Count}";
        float cntW = items.Count > 1 ? (float)Math.Ceiling(Theme.MeasureText(g, cnt, Theme.Caption).Width) + 6 : 0;
        float counterW = items.Count > 1 ? 24 + cntW + 24 + 10 : 0;
        float titleNeed = Math.Min((float)Math.Ceiling(Theme.MeasureText(g, it.Title, Theme.SmallStrong).Width) + 6, r.Width * 0.45f);
        float room = rx - (tx + titleNeed + 12) - counterW;
        var keep = new List<(NowAction A, float W)>();
        float used = 0;
        foreach (var a in it.Actions)
        {
            float w = (float)Math.Ceiling(Theme.MeasureText(g, a.Label, Theme.SmallStrong).Width) + (a.Icon != null ? 62 : 28);
            float add = w + (keep.Count > 0 ? 6 : 0);
            if (used + add > room) break;
            keep.Add((a, w));
            used += add;
        }
        float ax = rx - used;
        foreach (var (a, w) in keep)
        {
            Btn(g, new RectangleF(ax, by, w, bh), a.Label, a.Kind, a.Icon, a.Tip, a.Click);
            ax += w + 6;
        }
        rx -= used + (keep.Count > 0 ? 10 : 0);
        if (items.Count > 1)
        {
            var nextR = new RectangleF(rx - 24, by, 24, bh);
            Btn(g, nextR, "", ButtonKind.Subtle, IconKind.ChevronRight, I18n.T("Next", "Следующее"),
                () => { _nowIndex = (_nowIndex + 1) % items.Count; Invalidate(); });
            Theme.DrawText(g, cnt, Theme.Caption, Calm.Text2, new RectangleF(nextR.X - cntW, by, cntW, bh), StringAlignment.Center);
            var prevR = new RectangleF(nextR.X - cntW - 24, by, 24, bh);
            Btn(g, prevR, "", ButtonKind.Subtle, IconKind.ChevronLeft, I18n.T("Previous", "Предыдущее"),
                () => { _nowIndex = (_nowIndex - 1 + items.Count) % items.Count; Invalidate(); });
            rx = prevR.X - 10;
        }

        // Two lines: the title, the detail under it
        float avail = Math.Max(40, rx - tx);
        float lh1 = LineH(g, Theme.SmallStrong, 1f), lh2 = LineH(g, Theme.Small, 1f);
        float ty = r.Y + (r.Height - lh1 - (it.Detail.Length > 0 ? lh2 : 0)) / 2f;
        Theme.DrawText(g, it.Title, Theme.SmallStrong, text, new RectangleF(tx, ty, avail, lh1));
        if (it.Detail.Length > 0) Theme.DrawText(g, it.Detail, Theme.Small, Calm.Text2, new RectangleF(tx, ty + lh1, avail, lh2));
        string tip = it.Tip.Length > 0 ? it.Title + Environment.NewLine + it.Tip : it.Title + (it.Detail.Length > 0 ? Environment.NewLine + it.Detail : "");
        _tips.Add((new RectangleF(tx, r.Y, avail, r.Height), tip));
    }

    // ---------------------------------------------------------------- overlay bar over the board / all options
    void PaintOverlayBar(Graphics g, CollabTable t, RectangleF r)
    {
        string back = I18n.T("Chat", "Чат");
        float bw = (float)Math.Ceiling(Theme.MeasureText(g, back, Theme.SmallStrong).Width) + 40;
        var br = new RectangleF(r.X, r.Y + 6, bw, 32);
        if (Hover(br)) Theme.FillRound(g, br, 9, Calm.Hover);
        Theme.DrawIcon(g, IconKind.ChevronLeft, new RectangleF(br.X + 8, br.Y + 8, 16, 16), Calm.Text2, 1.7f);
        Theme.DrawText(g, back, Theme.SmallStrong, Hover(br) ? Calm.Text1 : Calm.Text2, new RectangleF(br.X + 28, br.Y, bw - 30, br.Height));
        _hits.Add((br, () => SetView(CollabView.Chat, true)));
        _tips.Add((br, I18n.T("Back to the chat (Esc)", "Назад к чату (Esc)")));

        var live = t.Tasks.Where(k => k.Status != "dropped").ToList();
        string title = _view == CollabView.Tasks ? I18n.T("Task board", "Доска задач") : I18n.T("All options and ideas", "Все варианты и идеи");
        string sub = _view == CollabView.Tasks
            ? (live.Count > 0
                ? I18n.Format("done {0} of {1}", "готово {0} из {1}", live.Count(k => k.Status == "done"), live.Count)
                : I18n.T("no subtasks yet", "подзадач пока нет"))
            : I18n.Format("ideas {0} · options {1} · decisions {2}", "идей {0} · вариантов {1} · решений {2}",
                t.Ideas.Count, t.Options.Count, t.Decisions.Count);
        float lh = LineH(g, Theme.Subtitle, 2f);
        float tw = (float)Math.Ceiling(Theme.MeasureText(g, title, Theme.Subtitle).Width) + 4;
        Theme.DrawText(g, title, Theme.Subtitle, Calm.Text1, new RectangleF(br.Right + 10, r.Y + (r.Height - lh) / 2f, tw, lh));
        Theme.DrawText(g, sub, Theme.Small, Calm.Text3,
            new RectangleF(br.Right + 10 + tw + 10, r.Y, Math.Max(10, r.Right - 48 - (br.Right + 10 + tw + 10)), r.Height));

        var close = new RectangleF(r.Right - 32, r.Y + 6, 32, 32);
        if (Hover(close)) Theme.FillRound(g, close, 9, Calm.Hover);
        Theme.DrawIcon(g, IconKind.Close, new RectangleF(close.X + 9, close.Y + 9, 14, 14), Hover(close) ? Calm.Text1 : Calm.Text2, 1.7f);
        _hits.Add((close, () => SetView(CollabView.Chat, true)));
        _tips.Add((close, I18n.T("Close (Esc)", "Закрыть (Esc)")));
    }

    int CountForFilter(CollabTable t, string key) => key switch
    {
        "talk" => t.Posts.Count(p => TalkTypes.Contains(p.Type) && p.From != "system"),
        "work" => t.Posts.Count(p => WorkTypes.Contains(p.Type) && p.From != "system"),
        "decisions" => t.Posts.Count(p => DecisionTypes.Contains(p.Type)),
        "owner" => t.Posts.Count(p => p.From == "owner"),
        "system" => t.Posts.Count(p => p.From == "system"),
        _ => t.Posts.Count,
    };

    bool AnyChatFilter => _filter != "all" || AnyExtraFilter;
    /// <summary>Filters beyond the bar's chips: an author, a task, a search — shown as removable chips at the head of the feed.</summary>
    bool AnyExtraFilter => _memberFilter.Length > 0 || _taskFilter.Length > 0 || _search.Length > 0;

    void ClearChatFilters()
    {
        _filter = "all"; _memberFilter = ""; _taskFilter = "";
        _searchBox.Text = ""; _search = ""; _searchOpen = false;
        _layout.Clear(); _stickToEnd = true; _scroll = float.MaxValue;
        PerformLayout();
        Invalidate();
    }

    // ---------------------------------------------------------------- menus
    void ShowMenu(ContextMenuStrip menu)
    {
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(menu.Dispose)); } catch { menu.Dispose(); } };
        menu.Show(Cursor.Position);
    }

    void ShowHeaderMenu(CollabTable t)
    {
        var menu = new ContextMenuStrip();
        Theme.StyleMenu(menu);
        string id = t.Id;
        if (t.IsOpen)
            menu.Items.Add(I18n.T("Edit table task…", "Изменить задачу стола…") + "   Ctrl+E", null, (_, _) => EditOwnerTask(t));
        if (t.TaskHistory.Count > 0)
            menu.Items.Add(I18n.T("Task versions…", "Версии задачи…"), null, (_, _) => CollabTaskDialog.ShowVersions(this, t));
        menu.Items.Add(I18n.T("Task board", "Доска задач") + "   Ctrl+2", null, (_, _) => SetView(CollabView.Tasks, true));
        menu.Items.Add(I18n.T("All options and ideas", "Все варианты и идеи") + "   Ctrl+3", null, (_, _) => SetView(CollabView.Decisions, true));
        menu.Items.Add(new ToolStripSeparator());

        var show = new ToolStripMenuItem(I18n.T("Show in the chat", "Показывать в чате"));
        foreach (var f in Filters)
        {
            string key = f.Key;
            var mi = new ToolStripMenuItem(I18n.T(f.En, f.Ru) + "  ·  " + CountForFilter(t, key)) { Checked = _filter == key };
            mi.Click += (_, _) =>
            {
                _filter = key;
                _layout.Clear();
                _stickToEnd = true;
                _scroll = float.MaxValue;
                if (_view != CollabView.Chat) SetView(CollabView.Chat, true);
                Invalidate();
            };
            show.DropDownItems.Add(mi);
        }
        show.DropDown.Renderer = menu.Renderer;
        show.DropDown.BackColor = Theme.MenuBg;
        show.DropDown.ForeColor = Calm.Text1;
        show.DropDown.Font = Theme.Body;
        menu.Items.Add(show);
        var sys = new ToolStripMenuItem(I18n.T("Fold routine system events", "Сворачивать служебные события")) { Checked = _collapseSystem };
        sys.Click += (_, _) => { _collapseSystem = !_collapseSystem; _openedSysGroups.Clear(); _layout.Clear(); Invalidate(); };
        menu.Items.Add(sys);
        var exp = new ToolStripMenuItem(I18n.T("Expand all long messages", "Разворачивать длинные сообщения")) { Checked = _expandAll };
        exp.Click += (_, _) => { _expandAll = !_expandAll; _opened.Clear(); _folded.Clear(); _layout.Clear(); Invalidate(); };
        menu.Items.Add(exp);
        var reset = new ToolStripMenuItem(I18n.T("Reset filters and search", "Сбросить фильтры и поиск")) { Enabled = AnyChatFilter };
        reset.Click += (_, _) => ClearChatFilters();
        menu.Items.Add(reset);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(I18n.T("Copy the join phrase for another chat", "Скопировать фразу подключения для чата"), null, (_, _) =>
        {
            try { Clipboard.SetText(t.JoinPrompt); Toast(I18n.T("Join phrase copied", "Фраза скопирована")); } catch { }
        });
        if (t.IsOpen)
            menu.Items.Add(I18n.T("Next phase now…", "Следующая фаза сейчас…"), null, (_, _) =>
            {
                if (MessageBox.Show(this,
                    I18n.Format(
                        "Move the table to the next phase now, without waiting for everyone? Now: {0}.",
                        "Перевести стол в следующую фазу, не дожидаясь всех? Сейчас: {0}.",
                        CollabMode.PhaseName(t.Phase)),
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    Act("advance", new { table = id });
            });
        menu.Items.Add(I18n.T("Export to Markdown…", "Экспорт в Markdown…"), null, (_, _) => Export(t));
        var all = CollabStore.All(_ctx.Config.LogDir);
        if (all.Count > 1) menu.Items.Add(I18n.T("Other tables…", "Другие столы…"), null, (_, _) => ShowTableSwitcher(all));
        if (t.IsOpen)
        {
            menu.Items.Add(new ToolStripSeparator());
            var close = new ToolStripMenuItem(I18n.T("Close the table…", "Закрыть стол…")) { ForeColor = Theme.DangerText };
            close.Click += (_, _) =>
            {
                if (MessageBox.Show(this,
                    I18n.Format(
                        "Close table #{0}? The members stop on their next call.",
                        "Закрыть стол #{0}? Участники остановятся при следующем вызове.",
                        t.Code),
                    Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    Act("close", new { table = id });
            };
            menu.Items.Add(close);
        }
        else
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(I18n.T("Reopen the table…", "Открыть стол заново…"), null, (_, _) => ConfirmReopen(t));
        }
        ShowMenu(menu);
    }

    void ShowTargetMenu()
    {
        var menu = new ContextMenuStrip();
        Theme.StyleMenu(menu);
        var all = new ToolStripMenuItem(I18n.T("Everyone", "Всем")) { Checked = _to.Length == 0 };
        all.Click += (_, _) => { _to = ""; UpdateTarget(); };
        menu.Items.Add(all);
        foreach (var m in _t?.Members.Where(m => m.Status != "left") ?? Enumerable.Empty<CollabMember>())
        {
            string h = m.Handle;
            var mi = new ToolStripMenuItem("@" + h + "  ·  " + CollabMode.MemberStateName(m))
            {
                Checked = string.Equals(_to, h, StringComparison.OrdinalIgnoreCase)
            };
            mi.Click += (_, _) => { _to = h; UpdateTarget(); try { _input.Focus(); } catch { } };
            menu.Items.Add(mi);
        }
        menu.Closed += (_, _) => { try { BeginInvoke(new Action(menu.Dispose)); } catch { menu.Dispose(); } };
        menu.Show(this, new Point((int)_targetRect.X, (int)_targetRect.Y - 4), ToolStripDropDownDirection.AboveRight);
    }

    // Quick phrases: short chip label → the full text put into the composer
    static readonly (string En, string Ru, string ShortEn, string ShortRu)[] QuickPhrases =
    {
        ("Status? Briefly: what is done and what is next.", "Статус? Коротко: что сделано и что дальше.", "Status?", "Статус?"),
        ("Carry on, all good.", "Продолжайте, всё ок.", "Carry on", "Продолжайте"),
        ("Stop, wait — I will take a look first.", "Стоп, подождите — я сначала посмотрю.", "Stop, wait", "Стоп, подождите"),
        ("Review each other's work before handing it in.", "Проверьте работу друг друга перед сдачей.", "Review each other", "Проверьте друг друга"),
        ("Keep it simple: do not widen the task.", "Не расширяйте задачу: делаем только оговорённое.", "Don't widen the task", "Не расширяйте задачу"),
    };

    void InsertQuickPhrase(string text)
    {
        _input.Text = string.IsNullOrWhiteSpace(_input.Text) ? text : _input.Text.TrimEnd() + " " + text;
        _input.SelectionStart = _input.Text.Length;
        try { _input.Focus(); } catch { }
    }

    /// <summary>Grow the composer with its text: 1 line … ~6 lines.</summary>
    void UpdateInputHeight()
    {
        int w = Math.Max(60, _input.Width);
        string probe = _input.Text.Length == 0 ? "Ag" : _input.Text + (_input.Text.EndsWith("\n") ? "Ag" : "");
        var size = TextRenderer.MeasureText(probe, _input.Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        float one = TextRenderer.MeasureText("Ag", _input.Font).Height;
        float h = Math.Clamp(size.Height + ComposerMinH - one, ComposerMinH, 172);
        if (Math.Abs(h - _inputH) > 0.5f) { _inputH = h; PerformLayout(); Invalidate(); }
    }
}
