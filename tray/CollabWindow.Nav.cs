using System.Drawing.Drawing2D;

namespace ZeroIDE.Mcp;

// Table window v3.1 (the owner's notes on v3, 15.12): quick navigation in the chat.
// - A filter bar under the header, as in the first version: All · Discussion · Work · Decisions · Mine · Table, with counts.
// - A message navigator in the gutter right of the feed column, as in browser AI chats: one tick per message; the ticks of
//   the messages on screen are brighter, the one being read is white and longer; the owner's messages are violet, decisions
//   green. Hover shows the message (number · author · time · two lines of text), a click scrolls to it.
// - The list of tables as a dropdown of its own under the title (the title carries a ▾): open tables first, then the closed
//   ones, newest first; each row — status dot · #CODE · title, under it the stage · members · when; the current one marked.
internal sealed partial class CollabTableWindow
{
    /// <summary>Room the feed column leaves on its right for the navigator (split evenly so the column stays centered).</summary>
    const float NavGutter = 24;
    RectangleF _filterBarRect, _navBand;
    readonly List<(int Seq, float Top, float H, CollabPost Post)> _navEntries = new();

    float FilterBarH => Math.Max(42f, TextRenderer.MeasureText("Ag", Theme.SmallStrong).Height * _measureScale + 24f);

    internal RectangleF FilterBarRectForTest => _filterBarRect;
    internal string FilterForTest => _filter;
    internal List<int> NavigatorSeqsForTest => _navEntries.Select(e => e.Seq).ToList();
    internal RectangleF NavigatorBandForTest => _navBand;
    internal bool TableSwitcherOpenForTest => _switcherOpen;
    /// <summary>Previews: the tables the header and the list show instead of the ones on disk.</summary>
    internal void OpenTableSwitcherForTest(List<CollabTable> tables) { _tablesForTest = tables; ShowTableSwitcher(tables); }
    List<CollabTable>? _tablesForTest;
    List<CollabTable> AllTables() => _tablesForTest ?? CollabStore.All(_ctx.Config.LogDir);

    static string FilterTip(string key) => key switch
    {
        "talk" => I18n.T("The discussion: ideas, proposals, critique, questions and answers", "Обсуждение: идеи, предложения, критика, вопросы и ответы"),
        "work" => I18n.T("The work: tasks, progress, hand-ins, reviews and blockers", "Работа: задачи, ход работы, сдача, ревью и блокеры"),
        "decisions" => I18n.T("Ideas, options, decisions and summaries", "Идеи, варианты, решения и итоги"),
        "owner" => I18n.T("Only your own messages", "Только ваши сообщения"),
        "system" => I18n.T("Only the table's own messages: phases, decisions, service events", "Только сообщения стола: фазы, решения, служебные события"),
        _ => I18n.T("Every message", "Все сообщения"),
    };

    void SetChatFilter(string key)
    {
        _filter = key;
        _layout.Clear();
        _stickToEnd = true; _scroll = float.MaxValue; _unreadNew = 0;
        if (_view != CollabView.Chat) SetView(CollabView.Chat, true);
        Invalidate();
    }

    // ---------------------------------------------------------------- the filter bar
    void PaintFilterBar(Graphics g, CollabTable t, RectangleF r)
    {
        if (r.IsEmpty) return;
        float chipH = Math.Max(28f, LineH(g, Theme.SmallStrong, 10f));
        float y = r.Y + (r.Height - chipH) / 2f - 2;
        var items = Filters.Select(f => (f.Key, Label: I18n.T(f.En, f.Ru), Count: CountForFilter(t, f.Key))).ToList();
        float LabelW(string s) => (float)Math.Ceiling(Theme.MeasureText(g, s, Theme.SmallStrong).Width) + 2;
        float CountW(int n) => (float)Math.Ceiling(Theme.MeasureText(g, n.ToString(), Theme.Caption).Width) + 2;
        float ChipW(string s, int n, bool withCount) => 13 + LabelW(s) + (withCount ? 5 + CountW(n) : 0) + 13;
        // When the chips do not fit with their counts, the counts go (they stay in the tooltips)
        bool counts = items.Sum(i => ChipW(i.Label, i.Count, true)) + 6 * (items.Count - 1) <= r.Width;
        float x = r.X;
        foreach (var (key, label, count) in items)
        {
            float cw = ChipW(label, count, counts);
            if (x + cw > r.Right + 0.5f) break;
            var cr = new RectangleF(x, y, cw, chipH);
            bool on = _filter == key, hov = Hover(cr);
            // The chosen one is a light pill (as the selected chip of a browser AI chat), the others are quiet graphite
            Theme.FillRound(g, cr, chipH / 2f, on ? Calm.Text1 : hov ? Calm.Hover : Calm.Card);
            float lw = LabelW(label), lx = cr.X + 13;
            Theme.DrawText(g, label, Theme.SmallStrong, on ? Calm.OnLight : hov ? Calm.Text1 : Calm.Text2, new RectangleF(lx, cr.Y, lw, cr.Height));
            if (counts)
                Theme.DrawText(g, count.ToString(), Theme.Caption, on ? Theme.Composite(Theme.WithAlpha(Calm.OnLight, 150), Calm.Text1) : Calm.Text3,
                    new RectangleF(lx + lw + 5, cr.Y, CountW(count), cr.Height));
            string k = key;
            _hits.Add((cr, () => SetChatFilter(k)));
            _tips.Add((cr, FilterTip(key) + (counts ? "" : " · " + count)));
            x += cw + 6;
        }
    }

    // ---------------------------------------------------------------- the message navigator
    /// <summary>What the navigator marks: the agents' and the owner's messages and the decisions (not phases or service lines).</summary>
    static bool IsNavPost(CollabPost p) => p.Type == "decision" || p.From != "system";

    void PaintNavigator(Graphics g, RectangleF view)
    {
        _navBand = RectangleF.Empty;
        var nav = _navEntries;
        if (nav.Count < 2 || _feedH <= _viewH + 20) return;
        float colRight = CenterX + CenterW;
        float right = Math.Min(view.Right - 12, colRight + NavGutter + 6), left = colRight + 5;
        if (right - left < 10) return;
        var area = new RectangleF(left, view.Y + 24, right - left, Math.Max(40, view.Height - 64));
        int n = nav.Count;
        // One tick per message while there is room (4 px at least); a long chat shares a tick between neighbours
        int ticks = Math.Min(n, Math.Max(2, (int)(area.Height / 4f)));
        float step = Math.Min(9f, area.Height / Math.Max(1, ticks - 1));
        float total = step * (ticks - 1), y0 = area.Y + (area.Height - total) / 2f;
        _navBand = new RectangleF(left - 4, y0 - step / 2f - 3, right - left + 8, total + step + 6);
        int hov = _navBand.Contains(_mouse) ? Math.Clamp((int)Math.Round((_mouse.Y - y0) / Math.Max(1f, step)), 0, ticks - 1) : -1;

        // The message being read: the last one whose top is above the upper third of the viewport
        float top = _scroll, bottom = _scroll + _viewH, readLine = _scroll + Math.Min(_viewH * 0.35f, 220f);
        int cur = 0;
        for (int i = 0; i < n; i++) { if (nav[i].Top <= readLine) cur = i; else break; }

        for (int i = 0; i < ticks; i++)
        {
            int a = (int)((long)i * n / ticks), b = Math.Max(a + 1, (int)((long)(i + 1) * n / ticks));
            bool onScreen = false, owner = false, decision = false;
            for (int j = a; j < b && j < n; j++)
            {
                var e = nav[j];
                if (e.Top < bottom && e.Top + e.H > top) onScreen = true;
                if (e.Post.From == "owner") owner = true;
                if (e.Post.Type == "decision") decision = true;
            }
            bool isCur = cur >= a && cur < b, isHov = i == hov;
            float cy = y0 + i * step;
            float len = isHov ? 18 : isCur ? 15 : owner || decision ? 11 : 8;
            Color tint = owner ? Calm.AccentHover : decision ? Theme.Success : Calm.Text2;
            Color c = isHov || isCur ? Calm.Text1 : Theme.Composite(Theme.WithAlpha(tint, onScreen ? 220 : 105), Calm.Main);
            using (var pen = new Pen(c, isHov || isCur ? 2.4f : 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, right - len, cy, right, cy);
            int seq = nav[a].Seq;
            _hits.Add((new RectangleF(left - 4, cy - Math.Max(step, 4f) / 2f, right - left + 8, Math.Max(step, 4f)), () => ScrollToPost(seq)));
        }
        if (hov >= 0)
        {
            int a = (int)((long)hov * n / ticks);
            PaintNavPreview(g, view, nav[Math.Clamp(a, 0, n - 1)].Post, y0 + hov * step, left - 10);
        }
    }

    /// <summary>The card the navigator shows on hover: «#47 · agent0 · 15.12 13:24» and the first two lines of the message.</summary>
    void PaintNavPreview(Graphics g, RectangleF view, CollabPost p, float cy, float rightX)
    {
        float w = Math.Min(330f, Math.Max(180f, rightX - view.X - 16));
        string who = p.From == "owner" ? I18n.T("You", "Вы") : p.From is "system" or "" ? I18n.T("Table", "Стол") : p.From;
        string when = DateTimeOffset.TryParse(p.Ts, out var d) ? d.ToLocalTime().ToString("dd.MM HH:mm") : "";
        string head = "#" + p.Seq + "  ·  " + (p.Type == "decision" ? I18n.T("Decision", "Решение") : who) + (when.Length > 0 ? "  ·  " + when : "");
        string flat = string.Join(" ", (p.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var lines = WrapPara(g, flat, Theme.Small, w - 30).Take(3).ToList();
        bool more = lines.Count > 2;
        if (more) lines = lines.Take(2).ToList();
        float capH = LineH(g, Theme.Caption, 3f), lh = LineH(g, Theme.Small, 4f);
        float h = 11 + capH + 3 + Math.Max(1, lines.Count) * lh + 11;
        float y = Math.Clamp(cy - h / 2f, view.Y + 6, Math.Max(view.Y + 6, view.Bottom - h - 6));
        var card = new RectangleF(rightX - w, y, w, h);
        Theme.DrawShadow(g, card, 12, 6, 90, 2f);
        Theme.FillRound(g, card, 12, Calm.Side);
        Theme.StrokeRound(g, card, 12, Theme.WithAlpha(Color.White, 28));
        Theme.DrawText(g, head, Theme.Caption, Calm.Text3, new RectangleF(card.X + 14, card.Y + 11, w - 28, capH));
        float ly = card.Y + 11 + capH + 3;
        for (int i = 0; i < lines.Count; i++)
        {
            string l = lines[i] + (more && i == lines.Count - 1 ? "…" : "");
            Theme.DrawText(g, l, Theme.Small, Calm.Text2, new RectangleF(card.X + 14, ly, w - 24, lh));
            ly += lh;
        }
    }

    // ---------------------------------------------------------------- the list of tables
    bool _switcherOpen;
    float _switcherScroll, _switcherH, _switcherViewH;
    RectangleF _switcherView, _switcherAnchor;
    List<CollabTable> _switcherTables = new();

    void ShowTableSwitcher(List<CollabTable> tables)
    {
        _switcherTables = tables;
        _switcherOpen = true;
        _switcherScroll = 0;
        Invalidate();
    }

    void CloseTableSwitcher()
    {
        if (!_switcherOpen) return;
        _switcherOpen = false;
        Invalidate();
    }

    static string TableWhen(string ts)
    {
        if (!DateTimeOffset.TryParse(ts, out var d)) return "";
        var local = d.ToLocalTime().DateTime;
        if (local.Date == DateTime.Now.Date) return I18n.T("today ", "сегодня ") + local.ToString("HH:mm");
        if (local.Date == DateTime.Now.Date.AddDays(-1)) return I18n.T("yesterday ", "вчера ") + local.ToString("HH:mm");
        return local.ToString("dd.MM HH:mm");
    }

    void PaintTableSwitcher(Graphics g)
    {
        if (!_switcherOpen) return;
        // A click anywhere else closes the list (the hits added after this one win)
        _hits.Add((new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), CloseTableSwitcher));
        var open = _switcherTables.Where(x => x.IsOpen).OrderByDescending(x => x.UpdatedAt, StringComparer.Ordinal).ToList();
        var closed = _switcherTables.Where(x => !x.IsOpen).OrderByDescending(x => x.UpdatedAt, StringComparer.Ordinal).ToList();

        float w = Math.Min(460f, Math.Max(300f, ClientSize.Width - _switcherAnchor.X - 16));
        float x = Math.Max(8, Math.Min(_switcherAnchor.X, ClientSize.Width - w - 8));
        float y = _switcherAnchor.Bottom + 6;
        float secH = Math.Max(26f, LineH(g, Theme.Caption, 10f));
        float lh1 = LineH(g, Theme.SmallStrong, 3f), lh2 = LineH(g, Theme.Caption, 3f);
        float rowH = 10 + lh1 + 2 + lh2 + 10;
        float contentH = 4 + (open.Count > 0 ? secH + open.Count * (rowH + 2) : 0)
            + (closed.Count > 0 ? (open.Count > 0 ? 6 : 0) + secH + closed.Count * (rowH + 2) : 0) + 6;
        if (open.Count + closed.Count == 0) contentH = 4 + rowH;
        float headH = Math.Max(42f, LineH(g, Theme.SmallStrong, 20f));
        // Never over the composer: its native text box would show through the list
        float floor = !_composerRect.IsEmpty && _composerRect.Y > y + 200 ? _composerRect.Y - 10 : ClientSize.Height - 12;
        float boxH = Math.Min(headH + contentH + 6, Math.Max(160, floor - y));
        var box = new RectangleF(x, y, w, boxH);
        Theme.DrawShadow(g, box, 14, 8, 110, 3f);
        Theme.FillRound(g, box, 14, Calm.Card);
        Theme.StrokeRound(g, box, 14, Theme.WithAlpha(Color.White, 26));
        _hits.Add((box, () => { }));   // a click on the list itself keeps it open

        Theme.DrawText(g, I18n.T("Tables", "Столы") + "  ·  " + (open.Count + closed.Count), Theme.SmallStrong, Calm.Text1,
            new RectangleF(box.X + 16, box.Y, w - 32, headH));
        Theme.DrawText(g, I18n.T("Esc — close", "Esc — закрыть"), Theme.Caption, Calm.Text3,
            new RectangleF(box.X + 16, box.Y, w - 32, headH), StringAlignment.Far);
        using (var pen = new Pen(Calm.Line)) g.DrawLine(pen, box.X + 12, box.Y + headH, box.Right - 12, box.Y + headH);

        var view = new RectangleF(box.X, box.Y + headH + 1, w, Math.Max(20, box.Height - headH - 5));
        _switcherView = view; _switcherViewH = view.Height; _switcherH = contentH;
        if (_switcherScroll > _switcherH - _switcherViewH) _switcherScroll = Math.Max(0, _switcherH - _switcherViewH);
        var save = g.Save();
        g.SetClip(view);
        float cy = view.Y + 4 - _switcherScroll;

        void Section(string title, int count)
        {
            Theme.DrawText(g, title + "  ·  " + count, Theme.Caption, Calm.Text3, new RectangleF(box.X + 18, cy, w - 36, secH));
            cy += secH;
        }
        void Row(CollabTable item)
        {
            var rr = new RectangleF(box.X + 6, cy, w - 12, rowH);
            bool cur = item.Id == _tableId, hov = Hover(rr) && view.Contains(_mouse);
            if (cur || hov) Theme.FillRound(g, rr, 10, hov ? Calm.Hover : Calm.Raised2);
            Color dot = !item.IsOpen ? Calm.Text3 : item.Paused ? Theme.Warning : Theme.Teal;
            float lx = rr.X + 12;
            Theme.DrawStatusDot(g, new PointF(lx + 4, rr.Y + 10 + lh1 / 2f), 3.6f, dot, halo: item.IsOpen && !item.Paused);
            float tx = lx + 18, rightPad = cur ? 34 : 12;
            string code = "#" + item.Code;
            float cw = (float)Math.Ceiling(Theme.MeasureText(g, code, Theme.SmallStrong).Width) + 4;
            Theme.DrawText(g, code, Theme.SmallStrong, Calm.Text2, new RectangleF(tx, rr.Y + 10, cw, lh1));
            string title = item.Title.Length > 0 ? item.Title : I18n.T("(no title)", "(без названия)");
            Theme.DrawText(g, title, Theme.SmallStrong, Calm.Text1,
                new RectangleF(tx + cw + 6, rr.Y + 10, Math.Max(0, rr.Right - rightPad - (tx + cw + 6)), lh1));
            int members = item.Members.Count(m => m.Status != "left");
            string stage = item.IsOpen
                ? (item.Paused ? I18n.T("paused", "на паузе") + " · " : "") + CollabMode.PhaseName(item.Phase)
                : I18n.T("closed", "закрыт");
            string sub = stage + "  ·  " + I18n.Format("{0} member(s)", "участников: {0}", members)
                + (TableWhen(item.UpdatedAt) is { Length: > 0 } wh ? "  ·  " + wh : "");
            Theme.DrawText(g, sub, Theme.Caption, Calm.Text3, new RectangleF(tx, rr.Y + 10 + lh1 + 2, Math.Max(0, rr.Right - rightPad - tx), lh2));
            if (cur) Theme.DrawIcon(g, IconKind.Check, new RectangleF(rr.Right - 26, rr.Y + (rr.Height - 14) / 2f, 14, 14), Calm.AccentHover, 2f);
            var hit = RectangleF.Intersect(rr, view);
            string id = item.Id;
            if (!hit.IsEmpty)
            {
                _hits.Add((hit, () => { CloseTableSwitcher(); if (id != _tableId) ShowTable(id); }));
                _tips.Add((hit, "#" + item.Code + (item.Title.Length > 0 ? " — " + item.Title : "")
                    + (cur ? Environment.NewLine + I18n.T("Open now", "Открыт сейчас") : "")));
            }
            cy += rowH + 2;
        }

        if (open.Count + closed.Count == 0)
            Theme.DrawText(g, I18n.T("No tables yet", "Столов пока нет"), Theme.Small, Calm.Text3, new RectangleF(box.X + 18, cy, w - 36, rowH));
        if (open.Count > 0) { Section(I18n.T("Open", "Открытые"), open.Count); foreach (var it in open) Row(it); }
        if (closed.Count > 0) { if (open.Count > 0) cy += 6; Section(I18n.T("Closed", "Закрытые"), closed.Count); foreach (var it in closed) Row(it); }
        g.Restore(save);
        DrawScrollbar(g, view, _switcherScroll, _switcherH, _switcherViewH);
    }

    bool WheelTableSwitcher(PointF at, float delta)
    {
        if (!_switcherOpen) return false;
        if (_switcherView.Contains(at)) _switcherScroll = Math.Clamp(_switcherScroll - delta, 0, Math.Max(0, _switcherH - _switcherViewH));
        Invalidate();
        return true;
    }
}
