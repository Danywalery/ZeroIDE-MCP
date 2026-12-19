using System.Drawing.Drawing2D;

namespace ZeroIDE.Mcp;

// Table window: the chat feed as in AI chats (#GPXK T1) and the composer.
// One column ≤ 760 px in the middle of the center: the table's goal first; agents without bubbles (avatar · name · model ·
// a small colored type word, the text below at 10.5 pt, line height ~1.5); the owner in a soft bubble on the right; routine
// events as one gray line; phases as a thin divider; decisions as a calm card. Long messages fade out with «Show all»;
// Reply / Copy appear on hover. The composer is one big rounded field: «To» pill inside on the left, round ➤ on the right,
// quick phrases as chips above the empty field.
internal sealed partial class CollabTableWindow
{
    static Font FeedFont => Theme.Font(11f);
    const float CardPadX = 18, CardPadY = 14;
    const float AvatarD = 28, OwnerMaxShare = 0.76f, OwnerPadX = 16, OwnerPadY = 10;
    const int DecisionCollapsedLines = 4, GoalCollapsedLines = 3;

    static float BodyLineH(Graphics g) => LineH(g, FeedFont, 7f);
    static float MetaRowH(Graphics g) => Math.Max(24f, LineH(g, Theme.BodyStrong, 5f));
    static float FilterChipH(Graphics g) => Math.Max(26f, LineH(g, Theme.SmallStrong, 7f));
    static float AgentTextW(float colW) => Math.Max(120, colW - 2 * CardPadX);
    static float OwnerMaxW(float colW) => Math.Max(200, colW * OwnerMaxShare);

    // ---------------------------------------------------------------- the chat view
    void PaintCenter(Graphics g, CollabTable t, RectangleF view)
    {
        _feedRect = view;
        float colX = CenterX, colW = CenterW;
        var filtered = FilteredPosts(t);
        var items = BuildFeedItems(filtered);
        var postLookup = new Dictionary<int, CollabPost>();
        foreach (var p in t.Posts) postLookup[p.Seq] = p;
        var memberModels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in t.Members) memberModels[m.Handle] = m.Model;

        float headH = MeasureFeedHead(g, t, colW);
        var heights = new List<float>(items.Count);
        for (int i = 0; i < items.Count; i++) heights.Add(MeasureItemHeight(g, items, i, colW));
        _feedH = 16 + headH + heights.Sum() + 12;
        _viewH = view.Height;
        if (_scroll > _feedH - _viewH) _scroll = Math.Max(0, _feedH - _viewH);
        if (_scroll < 0) _scroll = 0;

        var save = g.Save();
        g.SetClip(view);
        float py = view.Y + 16 - _scroll;
        PaintFeedHead(g, t, colX, py, colW, filtered.Count, view);
        py += headH;
        _navEntries.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            float h = heights[i];
            var it = items[i];
            // v3.1: where every message sits in the feed, for the navigator in the gutter on the right
            if (it.SystemGroup == null && it.Post is CollabPost np && IsNavPost(np)) _navEntries.Add((np.Seq, py - view.Y + _scroll, h, np));
            if (py + h >= view.Y - 20 && py <= view.Bottom + 20)
            {
                if (it.SystemGroup != null) PaintSystemGroupLine(g, it.SystemGroup, it.GroupId, new RectangleF(colX, py, colW, h), view);
                else
                {
                    var p = it.Post!;
                    if (p.From == "system" && p.Type == "phase") PaintPhaseDivider(g, p, new RectangleF(colX, py, colW, h));
                    else if (p.Type == "decision") PaintDecisionCard(g, p, new RectangleF(colX, py + 6, colW, DecisionCardHeight(g, p, colW)), view);
                    else if (p.From == "system") PaintSystemLine(g, p, new RectangleF(colX, py, colW, h), view);
                    else if (p.From == "owner") PaintOwnerMessage(g, p, colX, py, colW, postLookup, view);
                    else PaintAgentMessage(g, p, it.Grouped, colX, py, colW, postLookup, memberModels, view);
                }
            }
            py += h;
        }
        if (items.Count == 0)
        {
            string empty = AnyChatFilter
                ? I18n.T("No messages match the current filter.", "Нет сообщений по выбранному фильтру.")
                : I18n.T("Nothing here yet — the agents will write here.", "Здесь пока пусто — сюда будут писать агенты.");
            float top = view.Y + 16 - _scroll + headH;
            Theme.DrawText(g, empty, Theme.Body, Calm.Text3, new RectangleF(colX, top, colW, Math.Max(60, view.Bottom - top - 40)), StringAlignment.Center);
        }
        g.Restore(save);

        // Soft edges: the feed fades under the header and above the composer
        FadeEdge(g, new RectangleF(view.X, view.Y, view.Width, 14), fromTop: true);
        FadeEdge(g, new RectangleF(view.X, view.Bottom - 12, view.Width, 12), fromTop: false);

        // Round «↓» (with the count of new messages) when scrolled up
        if (!_stickToEnd && _feedH > _viewH + 20)
        {
            string jt = _unreadNew > 0 ? I18n.Format("{0} new", "Новых: {0}", _unreadNew) : "";
            float jw = jt.Length > 0 ? (float)Math.Ceiling(Theme.MeasureText(g, jt, Theme.SmallStrong).Width) + 46 : 36;
            var jr = new RectangleF(colX + (colW - jw) / 2f, view.Bottom - 50, jw, 36);
            Theme.DrawShadow(g, jr, 18, 6, 70, 2f);
            Theme.FillRound(g, jr, 18, Hover(jr) ? Calm.Hover : Calm.Raised2);
            Theme.DrawIcon(g, IconKind.ChevronDown, new RectangleF(jr.X + (jt.Length > 0 ? 12 : 10), jr.Y + 10, 16, 16), Calm.Text1, 1.8f);
            if (jt.Length > 0) Theme.DrawText(g, jt, Theme.SmallStrong, Calm.Text1, new RectangleF(jr.X + 32, jr.Y, jw - 40, jr.Height));
            _hits.Add((jr, () => { _stickToEnd = true; _unreadNew = 0; _scroll = float.MaxValue; Invalidate(); }));
            _tips.Add((jr, I18n.T("To the latest messages", "К последним сообщениям")));
        }
        DrawScrollbar(g, view, _scroll, _feedH, _viewH);
        PaintNavigator(g, view);
    }

    static void FadeEdge(Graphics g, RectangleF r, bool fromTop)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        var gr = new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2);
        using var lg = new LinearGradientBrush(gr, fromTop ? Calm.Main : Color.FromArgb(0, Calm.Main),
            fromTop ? Color.FromArgb(0, Calm.Main) : Calm.Main, LinearGradientMode.Vertical);
        g.FillRectangle(lg, r);
    }

    // ---------------------------------------------------------------- the head of the feed: active filters + the table's goal
    float MeasureFeedHead(Graphics g, CollabTable t, float colW)
    {
        float h = 0;
        if (AnyExtraFilter) h += FilterChipH(g) + 14;
        if (t.TaskDisplay.Length > 0)
        {
            var lines = WrapMultiline(g, t.TaskDisplay, Theme.Body, colW - 36);
            int shown = _goalOpen ? lines.Count : Math.Min(lines.Count, GoalCollapsedLines);
            h += GoalCardHeight(g, shown, lines.Count > GoalCollapsedLines) + 24;
        }
        return h;
    }

    static float GoalCardHeight(Graphics g, int shownLines, bool foldable) =>
        14 + LineH(g, Theme.Caption, 3f) + 6 + shownLines * LineH(g, Theme.Body, 4f) + (foldable ? 24 : 0) + 14;

    void PaintFeedHead(Graphics g, CollabTable t, float x, float y, float w, int shownCount, RectangleF view)
    {
        if (AnyExtraFilter)
        {
            float fx = x, chipH = FilterChipH(g);
            string rm = I18n.T("Click to remove this filter", "Нажмите, чтобы убрать этот фильтр");
            void Chip(string label, Action remove)
            {
                float cw = Theme.MeasureChipWidth(g, label, Theme.SmallStrong) + 14;
                var cr = new RectangleF(fx, y, cw, chipH);
                Theme.FillRound(g, cr, chipH / 2f, Hover(cr) ? Calm.Hover : Calm.Raised2);
                Theme.DrawText(g, label, Theme.SmallStrong, Calm.Text1, cr, StringAlignment.Center);
                var hit = RectangleF.Intersect(cr, view);
                if (!hit.IsEmpty) { _hits.Add((hit, remove)); _tips.Add((hit, rm)); }
                fx += cw + 6;
            }
            // The kind of messages is chosen in the filter bar above; here only an author, a task and a search
            if (_memberFilter.Length > 0)
                Chip("@" + _memberFilter + "   ×", () => { _memberFilter = ""; _layout.Clear(); Invalidate(); });
            if (_taskFilter.Length > 0) Chip(_taskFilter + "   ×", () => ShowTaskInFeed(""));
            if (_search.Length > 0) Chip("«" + Clip(_search, 24) + "»   ×", CloseSearch);
            string reset = I18n.T("Reset all", "Сбросить всё");
            float rw = (float)Math.Ceiling(Theme.MeasureText(g, reset, Theme.SmallStrong).Width) + 8;
            var rr = new RectangleF(x + w - rw, y, rw, chipH);
            if (fx + 60 < rr.X)
                Theme.DrawText(g, I18n.Format("{0} of {1}", "{0} из {1}", shownCount, t.Posts.Count), Theme.Caption, Calm.Text3,
                    new RectangleF(fx + 4, y, rr.X - fx - 8, chipH));
            Theme.DrawText(g, reset, Theme.SmallStrong, Hover(rr) ? Calm.Text1 : Calm.Text2, rr, StringAlignment.Far);
            var rhit = RectangleF.Intersect(rr, view);
            if (!rhit.IsEmpty) _hits.Add((rhit, ClearChatFilters));
            y += chipH + 14;
        }

        if (t.TaskDisplay.Length == 0) return;
        var lines = WrapMultiline(g, t.TaskDisplay, Theme.Body, w - 36);
        bool foldable = lines.Count > GoalCollapsedLines;
        var shown = _goalOpen ? lines : lines.Take(GoalCollapsedLines).ToList();
        var card = new RectangleF(x, y, w, GoalCardHeight(g, shown.Count, foldable));
        Theme.FillRound(g, card, 16, Calm.Card);
        float capH = LineH(g, Theme.Caption, 3f), lh = LineH(g, Theme.Body, 4f);
        string cap = I18n.T("Table task", "Задача стола") + "  ·  " + CollabMode.ModeName(t.IsSplit)
            + (Hm(t.CreatedAt) is { Length: > 0 } hm ? "  ·  " + hm : "");
        if (t.TaskRev > 1) cap = I18n.Format("Table task v{0}", "Задача стола v{0}", t.TaskRev) + "  ·  " + CollabMode.ModeName(t.IsSplit);
        float editW = t.IsOpen ? 104 : 0;
        Theme.DrawText(g, cap, Theme.Caption, Calm.Text3, new RectangleF(card.X + 18, card.Y + 14, card.Width - 36 - editW, capH));
        if (t.IsOpen)
        {
            var edit = new RectangleF(card.Right - editW - 18, card.Top + 10, editW, capH + 8);
            Theme.DrawText(g, I18n.T("Edit", "Изменить"), Theme.SmallStrong, Hover(edit) ? Calm.Text1 : Theme.AccentText, edit, StringAlignment.Far);
            var editHit = RectangleF.Intersect(edit, view);
            if (!editHit.IsEmpty)
            {
                _hits.Add((editHit, () => EditOwnerTask(t)));
                _tips.Add((editHit, I18n.T("Edit table task · Ctrl+E", "Изменить задачу стола · Ctrl+E")));
            }
        }
        float ly = card.Y + 14 + capH + 6;
        foreach (var l in shown)
        {
            Theme.DrawText(g, l, Theme.Body, Calm.Text1, new RectangleF(card.X + 18, ly, card.Width - 34, lh), ellipsis: false);
            ly += lh;
        }
        if (foldable)
        {
            string more = _goalOpen ? I18n.T("Collapse ▴", "Свернуть ▴") : I18n.T("Show all ▾", "Показать всё ▾");
            Theme.DrawText(g, more, Theme.Caption, Calm.Text2, new RectangleF(card.X + 18, ly + 2, card.Width - 36, 20));
            var fold = new RectangleF(card.X, card.Y + 16 + capH + 6, card.Width, card.Height - 22 - capH);
            var hit = RectangleF.Intersect(fold, view);
            if (!hit.IsEmpty) _hits.Add((hit, () => { _goalOpen = !_goalOpen; Invalidate(); }));
        }
    }

    // ---------------------------------------------------------------- filtering & grouping
    sealed record FeedItem(CollabPost? Post, bool Grouped, List<CollabPost>? SystemGroup, int GroupId);

    List<CollabPost> FilteredPosts(CollabTable t)
    {
        IEnumerable<CollabPost> q = t.Posts;
        q = _filter switch
        {
            "talk" => q.Where(p => TalkTypes.Contains(p.Type) && p.From != "system"),
            "work" => q.Where(p => WorkTypes.Contains(p.Type) && p.From != "system"),
            "decisions" => q.Where(p => DecisionTypes.Contains(p.Type)),
            "owner" => q.Where(p => p.From == "owner"),
            "system" => q.Where(p => p.From == "system"),
            _ => q,
        };
        if (_memberFilter.Length > 0)
            q = q.Where(p => string.Equals(p.From, _memberFilter, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.To, _memberFilter, StringComparison.OrdinalIgnoreCase));
        if (_taskFilter.Length > 0)
            q = q.Where(p => string.Equals(p.Task, _taskFilter, StringComparison.OrdinalIgnoreCase));
        if (_search.Length > 0)
            q = q.Where(p => p.Text.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || p.From.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || p.Task.Contains(_search, StringComparison.OrdinalIgnoreCase)
                || ("#" + p.Seq).Equals(_search, StringComparison.OrdinalIgnoreCase));
        return q.ToList();
    }

    static bool IsCollapsibleRoutine(CollabPost p) =>
        p.Type != "blocker" && (p.Type is "progress" or "task" || (p.From == "system" && p.Type != "phase" && p.Type != "decision"));

    List<FeedItem> BuildFeedItems(List<CollabPost> posts)
    {
        var items = new List<FeedItem>(posts.Count);
        int i = 0;
        while (i < posts.Count)
        {
            var p = posts[i];
            // Under the «Table» filter the service events are what the owner asked for: never fold them
            if (_collapseSystem && _search.Length == 0 && _filter != "system" && IsCollapsibleRoutine(p))
            {
                int startSeq = p.Seq;
                var grp = new List<CollabPost>();
                while (i < posts.Count && IsCollapsibleRoutine(posts[i])) { grp.Add(posts[i]); i++; }
                if (!_openedSysGroups.Contains(startSeq))
                {
                    items.Add(new(null, false, grp, startSeq));
                    continue;
                }
                foreach (var gp in grp) items.Add(new(gp, false, null, 0));
                continue;
            }
            // v3.1: every message keeps its own header with its number #N (the owner refers to messages by number),
            // so a run from one author is no longer merged under one header
            items.Add(new(p, false, null, 0));
            i++;
        }
        return items;
    }

    void TogglePostFold(int seq)
    {
        if (_expandAll)
        {
            if (!_folded.Add(seq)) _folded.Remove(seq);
        }
        else
        {
            if (!_opened.Add(seq)) _opened.Remove(seq);
        }
        _layout.Remove(seq);
        _stickToEnd = false;
        Invalidate();
    }

    (float W, bool Open, List<string> Lines, int TotalLines) LayoutPost(Graphics g, CollabPost p, float textMaxW, Font font, int collapsedLines)
    {
        bool open = _expandAll ? !_folded.Contains(p.Seq) : _opened.Contains(p.Seq);
        if (_layout.TryGetValue(p.Seq, out var cached) && Math.Abs(cached.W - textMaxW) < 1f && cached.Open == open)
            return cached;
        var all = WrapMultiline(g, p.Text.TrimEnd(), font, textMaxW);
        int total = all.Count;
        var shown = (!open && total > collapsedLines) ? all.Take(collapsedLines).ToList() : all;
        cached = (textMaxW, open, shown, total);
        _layout[p.Seq] = cached;
        return cached;
    }

    // ---------------------------------------------------------------- heights (mirror the painters below)
    float MeasureItemHeight(Graphics g, List<FeedItem> items, int i, float colW)
    {
        var it = items[i];
        if (it.SystemGroup != null) return 30f;
        var p = it.Post!;
        if (p.From == "system" && p.Type == "phase") return 46f;
        if (p.Type == "decision") return 6 + DecisionCardHeight(g, p, colW) + 18;
        if (p.From == "system") return 28f;
        float gap = i + 1 < items.Count && items[i + 1].Grouped ? 8f : 16f;
        if (p.From == "owner") return OwnerMessageHeight(g, p, colW) + gap;
        return AgentMessageHeight(g, p, it.Grouped, colW) + gap;
    }

    float AgentMessageHeight(Graphics g, CollabPost p, bool grouped, float colW)
    {
        var lay = LayoutPost(g, p, AgentTextW(colW), FeedFont, CollapsedPostLines);
        float h = CardPadY + (grouped ? 0 : MetaRowH(g) + 8);
        if (p.ReplyTo > 0) h += 32;
        h += lay.Lines.Count * BodyLineH(g);
        if (lay.TotalLines > CollapsedPostLines) h += 26;
        return h + CardPadY - 4;
    }

    float OwnerMessageHeight(Graphics g, CollabPost p, float colW)
    {
        var lay = LayoutPost(g, p, OwnerMaxW(colW) - 2 * OwnerPadX, FeedFont, CollapsedPostLines);
        return OwnerPadY + (p.ReplyTo > 0 ? 32 : 0) + lay.Lines.Count * BodyLineH(g) + (lay.TotalLines > CollapsedPostLines ? 26 : 0) + OwnerPadY;
    }

    float DecisionCardHeight(Graphics g, CollabPost p, float colW)
    {
        var lay = LayoutPost(g, p, colW - 36, FeedFont, DecisionCollapsedLines);
        return 14 + MetaRowH(g) + 4 + lay.Lines.Count * BodyLineH(g) + (lay.TotalLines > DecisionCollapsedLines ? 26 : 0) + 12;
    }

    // ---------------------------------------------------------------- painters
    /// <summary>An agent's message (#GPXK v3, owner's reference): a soft rounded card. Inside: avatar · name · type word · → you ·
    /// task · time on one line, the text below at full card width. A thin strip on the card's left edge marks a blocker
    /// (Warning) or a message to the owner (accent). Reply / Copy replace the time on hover.</summary>
    void PaintAgentMessage(Graphics g, CollabPost p, bool grouped, float x, float y, float w,
        Dictionary<int, CollabPost> postLookup, Dictionary<string, string> memberModels, RectangleF view)
    {
        float h = AgentMessageHeight(g, p, grouped, w);
        var rect = new RectangleF(x, y, w, h);
        _postRects[p.Seq] = rect;
        bool hovered = _hoveredSeq == p.Seq, flashed = _flashSeq == p.Seq && DateTime.UtcNow <= _flashUntil;
        bool isBlocker = p.Type == "blocker";
        bool toOwner = string.Equals(p.To, "owner", StringComparison.OrdinalIgnoreCase);
        Color av = AgentColor(p.From);
        Color bg = flashed ? Calm.Veil(Calm.Card, 14) : hovered ? Calm.Veil(Calm.Card, 5) : Calm.Card;
        Theme.FillRound(g, rect, 18, bg);
        if (toOwner || isBlocker)
            Theme.FillRound(g, new RectangleF(rect.X, rect.Y + 14, 3f, Math.Max(6, rect.Height - 28)), 1.5f, isBlocker ? Theme.Warning : Calm.Accent);

        float tx = x + CardPadX, tw = AgentTextW(w), hy = y + CardPadY, cy = hy;
        float mh = MetaRowH(g);
        string handle = p.From;
        if (!grouped)
        {
            var ar = new RectangleF(tx, hy + (mh - AvatarD) / 2f, AvatarD, AvatarD);
            Theme.FillRound(g, ar, AvatarD / 2f, Theme.Composite(Theme.WithAlpha(av, 60), bg));
            Theme.DrawText(g, AvatarText(p.From), Theme.SmallStrong, av, ar, StringAlignment.Center);

            // The name in plain white; the model is in the tooltip, the agent's colour is in the avatar
            float hx = ar.Right + 10;
            float nw = (float)Math.Ceiling(Theme.MeasureText(g, p.From, Theme.BodyStrong).Width) + 2;
            var nameR = new RectangleF(hx, hy, nw, mh);
            Theme.DrawText(g, p.From, Theme.BodyStrong, Calm.Text1, nameR);
            // v3.1: the message number right after the name, as the agents and the owner refer to it (#47)
            string num = "#" + p.Seq;
            float numW = (float)Math.Ceiling(Theme.MeasureText(g, num, Theme.Caption).Width) + 2;
            var numR = new RectangleF(nameR.Right + 6, hy, numW, mh);
            Theme.DrawText(g, num, Theme.Caption, Calm.Text3, numR);
            var who = RectangleF.Intersect(RectangleF.Union(ar, nameR), view);
            if (!who.IsEmpty)
            {
                string model = memberModels.TryGetValue(p.From, out var md) && md.Length > 0 ? " · " + md : "";
                _hits.Add((who, () => SelectItem("member", handle)));
                _tips.Add((who, "@" + handle + model + Environment.NewLine + I18n.T("Click: details on the right", "Клик: подробности справа")));
            }
            hx = numR.Right + 10;

            // The right end is kept for the time / hover actions, so the meta line never jumps on hover
            float metaRight = rect.Right - CardPadX - 170;
            void Meta(string s, Color c, Font? f = null)
            {
                if (s.Length == 0) return;
                var font = f ?? Theme.Small;
                float sw = (float)Math.Ceiling(Theme.MeasureText(g, s, font).Width) + 2;
                if (hx + sw > metaRight) return;
                Theme.DrawText(g, s, font, c, new RectangleF(hx, hy, sw, mh));
                hx += sw + 10;
            }
            // The kind of message is a quiet gray word; only a blocker and a question keep a colour
            Meta(CollabMode.TypeName(p.Type).ToLowerInvariant(), isBlocker ? Theme.WarningText : p.Type == "question" ? Theme.InfoText : Calm.Text3);
            if (toOwner) Meta(I18n.T("→ you", "→ вам"), Theme.AccentText, Theme.SmallStrong);
            else if (p.To.Length > 0) Meta("→ @" + p.To, Calm.Text3);
            if (p.Task.Length > 0)
            {
                float sw = Theme.MeasureChipWidth(g, p.Task, Theme.Caption) + 2;
                if (hx + sw <= metaRight)
                {
                    float chH = Math.Max(20f, LineH(g, Theme.Caption, 4f));
                    var tcr = new RectangleF(hx, hy + (mh - chH) / 2f, sw, chH);
                    Theme.DrawChip(g, tcr, p.Task, Hover(tcr) ? Calm.Text1 : Calm.Text2, Hover(tcr) ? Calm.Hover : Calm.Raised2, Theme.Caption);
                    var hit = RectangleF.Intersect(tcr, view);
                    string taskId = p.Task;
                    if (!hit.IsEmpty)
                    {
                        _hits.Add((hit, () => SelectItem("task", taskId)));
                        _tips.Add((hit, I18n.Format("{0}: details on the right", "{0}: подробности справа", taskId)));
                    }
                    hx += sw + 10;
                }
            }
            if (p.Option.Length > 0) Meta("{" + p.Option + "}", Calm.Text3);
            if (!hovered)
            {
                var timeR = new RectangleF(rect.Right - CardPadX - 50, hy, 50, mh);
                Theme.DrawText(g, Hm(p.Ts), Theme.Caption, Calm.Text3, timeR, StringAlignment.Far);
                _tips.Add((timeR, "#" + p.Seq + " · " + (DateTimeOffset.TryParse(p.Ts, out var at) ? at.ToLocalTime().ToString("dd.MM HH:mm:ss") : p.Ts)));
            }
            cy += mh + 8;
        }
        if (hovered)
            PaintHoverActions(g, p, new RectangleF(rect.Right - CardPadX - 170, grouped ? y + 8 : hy + (mh - 24) / 2f, 170, 24), view,
                reply: true, showTime: false);

        if (p.ReplyTo > 0) { PaintQuote(g, p, postLookup, new RectangleF(tx, cy, tw, 26), view); cy += 32; }

        var lay = LayoutPost(g, p, tw, FeedFont, CollapsedPostLines);
        float bl = BodyLineH(g);
        foreach (var l in lay.Lines)
        {
            Theme.DrawText(g, l, FeedFont, Calm.Text1, new RectangleF(tx, cy, tw + 2, bl), ellipsis: false);
            cy += bl;
        }
        PaintFoldLink(g, p, lay, CollapsedPostLines, tx, ref cy, tw, bg, view);
    }

    void PaintFoldLink(Graphics g, CollabPost p, (float W, bool Open, List<string> Lines, int TotalLines) lay, int collapsed,
        float x, ref float cy, float w, Color bg, RectangleF view)
    {
        if (lay.TotalLines <= collapsed) return;
        float bl = BodyLineH(g);
        if (!lay.Open)
        {
            var fade = new RectangleF(x, cy - bl * 1.6f, w, bl * 1.6f);
            using var lg = new LinearGradientBrush(
                new RectangleF(fade.X, fade.Y - 1, fade.Width, fade.Height + 2), Color.FromArgb(0, bg), bg, LinearGradientMode.Vertical);
            g.FillRectangle(lg, fade);
        }
        string txt = lay.Open
            ? I18n.T("Collapse ▴", "Свернуть ▴")
            : I18n.Format("Show all ▾  (+{0} lines)", "Показать всё ▾  (+{0} строк)", lay.TotalLines - collapsed);
        float tw = (float)Math.Ceiling(Theme.MeasureText(g, txt, Theme.SmallStrong).Width) + 4;
        var lr = new RectangleF(x, cy + 3, tw, 20);
        Theme.DrawText(g, txt, Theme.SmallStrong, Hover(lr) ? Calm.Text1 : Calm.Text2, lr);
        var hit = RectangleF.Intersect(lr, view);
        int seq = p.Seq;
        if (!hit.IsEmpty) _hits.Add((hit, () => TogglePostFold(seq)));
        cy += 26;
    }

    void PaintHoverActions(Graphics g, CollabPost p, RectangleF r, RectangleF view, bool reply, bool showTime)
    {
        float x = r.Right;
        void Act2(string label, string tip, Action click)
        {
            float bw = (float)Math.Ceiling(Theme.MeasureText(g, label, Theme.Caption).Width) + 18;
            var br = new RectangleF(x - bw, r.Y, bw, r.Height);
            Theme.FillRound(g, br, 7, Hover(br) ? Calm.Hover : Calm.Raised2);
            Theme.DrawText(g, label, Theme.Caption, Hover(br) ? Calm.Text1 : Calm.Text2, br, StringAlignment.Center);
            var hit = RectangleF.Intersect(br, view);
            if (!hit.IsEmpty) { _hits.Add((hit, click)); _tips.Add((hit, tip)); }
            x = br.X - 6;
        }
        string full = p.Text; int seq = p.Seq;
        Act2(I18n.T("Copy", "Копировать"), I18n.Format("Copy #{0}", "Скопировать #{0}", seq),
            () => { try { Clipboard.SetText(full); Toast(I18n.Format("Copied #{0}", "Скопировано #{0}", seq)); } catch { } });
        if (reply) Act2(I18n.T("Reply", "Ответить"), I18n.Format("Reply to #{0}", "Ответить на #{0}", seq), () => ReplyToPost(p));
        if (showTime) Theme.DrawText(g, Hm(p.Ts), Theme.Caption, Calm.Text3, new RectangleF(x - 60, r.Y, 56, r.Height), StringAlignment.Far);
    }

    void PaintQuote(Graphics g, CollabPost p, Dictionary<int, CollabPost> postLookup, RectangleF qr, RectangleF view, bool onAccent = false)
    {
        bool hasOrig = postLookup.TryGetValue(p.ReplyTo, out var orig);
        Color qc = Theme.WithAlpha(Color.White, onAccent ? 120 : 46);
        if (Hover(qr)) Theme.FillRound(g, qr, 7, Theme.WithAlpha(Color.White, 8));
        Theme.FillRound(g, new RectangleF(qr.X, qr.Y + 4, 2.5f, qr.Height - 8), 1.25f, qc);
        string qText = hasOrig
            ? $"↩ {(orig!.From == "owner" ? I18n.T("you", "вы") : orig.From == "system" ? I18n.T("table", "стол") : orig.From)}: {FirstLine(orig.Text)}"
            : $"↩ #{p.ReplyTo}";
        Theme.DrawText(g, qText, Theme.Caption, onAccent ? Theme.WithAlpha(Color.White, 200) : Calm.Text3,
            new RectangleF(qr.X + 10, qr.Y, qr.Width - 14, qr.Height));
        var hit = RectangleF.Intersect(qr, view);
        int target = p.ReplyTo;
        if (!hit.IsEmpty)
        {
            _hits.Add((hit, () => ScrollToPost(target)));
            _tips.Add((hit, I18n.Format("Jump to message #{0}", "Перейти к сообщению #{0}", target)));
        }
    }

    /// <summary>The owner's message: a soft bubble on the right, no name (it is you); «→ @who» and the time beside it.</summary>
    void PaintOwnerMessage(Graphics g, CollabPost p, float x, float y, float w, Dictionary<int, CollabPost> postLookup, RectangleF view)
    {
        float maxW = OwnerMaxW(w);
        var lay = LayoutPost(g, p, maxW - 2 * OwnerPadX, FeedFont, CollapsedPostLines);
        float lineW = lay.Lines.Count > 0 ? lay.Lines.Max(l => Theme.MeasureText(g, l, FeedFont).Width) : 40f;
        float bw = Math.Clamp(lineW + 2 * OwnerPadX + 4, p.ReplyTo > 0 ? Math.Min(maxW, 280) : 72, maxW);
        float bh = OwnerMessageHeight(g, p, w);
        var bubble = new RectangleF(x + w - bw, y, bw, bh);
        _postRects[p.Seq] = bubble;
        bool hovered = _hoveredSeq == p.Seq, flashed = _flashSeq == p.Seq && DateTime.UtcNow <= _flashUntil;
        // The owner's own messages carry the one accent of the window (as the reference's main buttons do)
        Color fill = Theme.Composite(Theme.WithAlpha(Calm.Accent, hovered ? 240 : 215), Calm.Main);
        Theme.FillRound(g, bubble, 20, fill);
        if (flashed) Theme.StrokeRound(g, bubble, 20, Theme.WithAlpha(Color.White, 90), 1.6f);

        float cy = bubble.Y + OwnerPadY, tx = bubble.X + OwnerPadX, tw = bubble.Width - 2 * OwnerPadX;
        if (p.ReplyTo > 0) { PaintQuote(g, p, postLookup, new RectangleF(tx - 4, cy, tw + 4, 26), view, onAccent: true); cy += 32; }
        float bl = BodyLineH(g);
        foreach (var l in lay.Lines) { Theme.DrawText(g, l, FeedFont, Color.White, new RectangleF(tx, cy, tw + 4, bl), ellipsis: false); cy += bl; }
        PaintFoldLink(g, p, lay, CollapsedPostLines, tx, ref cy, tw, fill, view);

        // Beside the bubble: whom it went to (always), the time and Copy (on hover)
        float mh = MetaRowH(g);
        string side = "#" + p.Seq + (p.To.Length > 0 ? "  ·  → @" + p.To : "");
        if (hovered) PaintHoverActions(g, p, new RectangleF(bubble.X - 8 - 186, bubble.Y + 4, 186, 22), view, reply: false, showTime: true);
        else Theme.DrawText(g, side, Theme.Caption, Calm.Text3, new RectangleF(bubble.X - 8 - 200, bubble.Y + 4, 200, mh), StringAlignment.Far);
    }

    void PaintSystemLine(Graphics g, CollabPost p, RectangleF r, RectangleF view)
    {
        string text = FirstLine(p.Text);
        string s = text + "  ·  " + Hm(p.Ts);
        Theme.DrawText(g, s, Theme.Caption, Calm.Text3, new RectangleF(r.X + 20, r.Y, r.Width - 40, r.Height), StringAlignment.Center);
        var hit = RectangleF.Intersect(r, view);
        if (!hit.IsEmpty && p.Text.Length > text.Length) _tips.Add((hit, Clip(p.Text, 900)));
    }

    void PaintSystemGroupLine(Graphics g, List<CollabPost> grp, int groupId, RectangleF r, RectangleF view)
    {
        var types = grp.Select(p => CollabMode.TypeName(p.Type).ToLowerInvariant()).Distinct().Take(3);
        string label = I18n.Format("{0} service event(s): {1}  ·  show", "Служебных событий: {0} ({1})  ·  показать", grp.Count, string.Join(", ", types));
        float lw = Math.Min(r.Width - 40, (float)Math.Ceiling(Theme.MeasureText(g, label, Theme.Caption).Width) + 20);
        var lr = new RectangleF(r.X + (r.Width - lw) / 2f, r.Y + 3, lw, r.Height - 6);
        if (Hover(lr)) Theme.FillRound(g, lr, lr.Height / 2f, Theme.WithAlpha(Color.White, 8));
        Theme.DrawText(g, label, Theme.Caption, Hover(lr) ? Calm.Text2 : Calm.Text3, lr, StringAlignment.Center);
        var hit = RectangleF.Intersect(lr, view);
        if (!hit.IsEmpty)
        {
            _hits.Add((hit, () => { _openedSysGroups.Add(groupId); Invalidate(); }));
            _tips.Add((hit, string.Join(Environment.NewLine,
                grp.TakeLast(6).Select(p => Hm(p.Ts) + "  " + (p.From == "system" ? "" : "@" + p.From + ": ") + FirstLine(p.Text)))));
        }
    }

    /// <summary>«Фаза: Идеи. Каждый пишет…» → «Фаза: Идеи».</summary>
    static string PhaseTitle(string text)
    {
        string first = FirstLine(text);
        int dot = first.IndexOf(". ", StringComparison.Ordinal);
        return dot > 0 && dot < 60 ? first[..dot] : first;
    }

    void PaintPhaseDivider(Graphics g, CollabPost p, RectangleF r)
    {
        string text = PhaseTitle(p.Text) + "  ·  " + Hm(p.Ts);
        float tw = Math.Min(r.Width - 80, (float)Math.Ceiling(Theme.MeasureText(g, text, Theme.Caption).Width) + 8);
        float midY = r.Y + r.Height / 2f;
        var tr = new RectangleF(r.X + (r.Width - tw) / 2f, midY - 10, tw, 20);
        using (var pen = new Pen(Calm.Line))
        {
            if (tr.X > r.X + 20) g.DrawLine(pen, r.X + 8, midY, tr.X - 12, midY);
            if (tr.Right < r.Right - 20) g.DrawLine(pen, tr.Right + 12, midY, r.Right - 8, midY);
        }
        Theme.DrawText(g, text, Theme.Caption, Calm.Text3, tr, StringAlignment.Center);
        if (p.Text.Length > text.Length) _tips.Add((tr, Clip(p.Text, 900)));
    }

    void PaintDecisionCard(Graphics g, CollabPost p, RectangleF r, RectangleF view)
    {
        _postRects[p.Seq] = r;
        bool flashed = _flashSeq == p.Seq && DateTime.UtcNow <= _flashUntil;
        Color fill = Calm.Card;
        Theme.FillRound(g, r, 18, fill);
        Theme.FillRound(g, new RectangleF(r.X, r.Y + 14, 3f, Math.Max(6, r.Height - 28)), 1.5f, Theme.Success);
        if (flashed) Theme.StrokeRound(g, r, 16, Theme.WithAlpha(Color.White, 90), 1.6f);
        float mh = MetaRowH(g);
        var ic = new RectangleF(r.X + 18, r.Y + 14 + (mh - 16) / 2f, 16, 16);
        Theme.DrawIcon(g, IconKind.Check, ic, Theme.Success, 2f);
        string dl = I18n.T("Decision", "Решение");
        float dlw = (float)Math.Ceiling(Theme.MeasureText(g, dl, Theme.BodyStrong).Width) + 2;
        Theme.DrawText(g, dl, Theme.BodyStrong, Calm.Text1, new RectangleF(ic.Right + 8, r.Y + 14, dlw, mh));
        Theme.DrawText(g, "#" + p.Seq, Theme.Caption, Calm.Text3, new RectangleF(ic.Right + 8 + dlw + 6, r.Y + 14, 60, mh));
        Theme.DrawText(g, Hm(p.Ts), Theme.Caption, Calm.Text3, new RectangleF(r.Right - 70, r.Y + 14, 52, mh), StringAlignment.Far);
        var lay = LayoutPost(g, p, r.Width - 36, FeedFont, DecisionCollapsedLines);
        float cy = r.Y + 14 + mh + 4, bl = BodyLineH(g);
        foreach (var l in lay.Lines) { Theme.DrawText(g, l, FeedFont, Calm.Text1, new RectangleF(r.X + 18, cy, r.Width - 34, bl), ellipsis: false); cy += bl; }
        PaintFoldLink(g, p, lay, DecisionCollapsedLines, r.X + 18, ref cy, r.Width - 36, fill, view);
    }

    void ScrollToPost(int seq)
    {
        if (_t == null) return;
        // Make sure no filter hides the target post
        if (!FilteredPosts(_t).Any(p => p.Seq == seq))
        {
            _filter = "all"; _memberFilter = ""; _taskFilter = ""; _searchBox.Text = ""; _search = ""; _searchOpen = false;
        }
        // If the target post is inside a folded routine group, open that group first
        foreach (var it in BuildFeedItems(FilteredPosts(_t)))
        {
            if (it.SystemGroup != null && it.SystemGroup.Any(gp => gp.Seq == seq)) { _openedSysGroups.Add(it.GroupId); break; }
        }
        _flashSeq = seq;
        _flashUntil = DateTime.UtcNow.AddSeconds(2.2);

        var items = BuildFeedItems(FilteredPosts(_t));
        float colW = CenterW;
        using var bmp = new Bitmap(1, 1);
        using var mg = Graphics.FromImage(bmp);
        Theme.PrepareGraphics(mg);
        float yAcc = 16 + MeasureFeedHead(mg, _t, colW), targetY = -1;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Post?.Seq == seq) targetY = yAcc;
            yAcc += MeasureItemHeight(mg, items, i, colW);
        }
        _feedH = yAcc + 12;
        if (targetY >= 0)
        {
            _scroll = Math.Clamp(targetY - 40f, 0, Math.Max(0, _feedH - Math.Max(1, _viewH)));
            _stickToEnd = _scroll >= _feedH - _viewH - 8;
        }
        Invalidate();
    }

    // ---------------------------------------------------------------- composer
    void PaintComposer(Graphics g, CollabTable t)
    {
        if (!ComposerVisible) { PaintClosedBar(g, t, _composerRect); return; }
        if (!_chipsRect.IsEmpty) PaintQuickChips(g, _chipsRect);
        if (!_replyRect.IsEmpty) PaintReplyRow(g, t, _replyRect);

        // The input as in the reference: a graphite field without a frame (a thin accent line while typing)
        var box = _composerRect;
        Theme.FillRound(g, box, ComposerRadius, InputFill);
        if (_input.Focused) Theme.StrokeRound(g, box, ComposerRadius, Theme.WithAlpha(Calm.Accent, 150), 1.4f);
        _hits.Add((box, () => { try { _input.Focus(); } catch { } }));

        // «To» pill inside the field, on the left
        var tr = _targetRect;
        bool toAll = _to.Length == 0;
        Theme.FillRound(g, tr, 10, Hover(tr) ? Calm.Pressed : Calm.Hover);
        float lx = tr.X + 13;
        if (!toAll) { Theme.DrawStatusDot(g, new PointF(lx + 3, tr.Y + tr.Height / 2f), 3.5f, AgentColor(_to)); lx += 13; }
        Theme.DrawText(g, TargetLabel, Theme.SmallStrong, toAll ? Calm.Text2 : Calm.Text1,
            new RectangleF(lx, tr.Y, Math.Max(10, tr.Right - lx - 6), tr.Height));
        _hits.Add((tr, ShowTargetMenu));
        _tips.Add((tr, I18n.T("Who gets the message: everyone or one member", "Кому сообщение: всем или одному участнику")));

        // Round send button on the right
        int length = _input.Text.Trim().Length;
        bool over = length > OwnerPostLimit, can = length > 0 && !over;
        var sr = _sendRect;
        // The violet square ➤ of the reference when there is something to send, a dim tile otherwise
        Theme.FillRound(g, sr, 10, can ? (Hover(sr) ? Calm.AccentHover : Calm.Accent) : Calm.Hover);
        Theme.DrawIcon(g, IconKind.Send, RectangleF.Inflate(sr, -10, -10), can ? Color.White : Calm.Text3, 1.9f);
        _hits.Add((sr, Send));
        string limit = $"{length} / {OwnerPostLimit}";
        string problem = limit + I18n.T(" · Shorten the message", " · Сократите сообщение");
        _tips.Add((sr, over ? problem : I18n.T("Send (Enter). Shift+Enter — new line", "Отправить (Enter). Shift+Enter — новая строка")));

        if (!_hintRect.IsEmpty && _hintRect.Height >= 12)
        {
            string hint = over ? problem : length > 0
                ? limit + I18n.T(" · Enter — send · Shift+Enter — new line", " · Enter — отправить · Shift+Enter — новая строка")
                : I18n.T("Enter — send · Shift+Enter — new line · agents can be wrong: check what matters",
                    "Enter — отправить · Shift+Enter — новая строка · агенты могут ошибаться: важное проверяйте");
            Theme.DrawText(g, hint, Theme.Caption, over ? Theme.WarningText : Calm.Text3, _hintRect, StringAlignment.Center);
        }
    }

    void PaintQuickChips(Graphics g, RectangleF r)
    {
        float x = r.X + 2, h = 30, y = r.Y + (r.Height - h) / 2f;
        foreach (var q in QuickPhrases)
        {
            string lbl = I18n.T(q.ShortEn, q.ShortRu);
            float w = (float)Math.Ceiling(Theme.MeasureText(g, lbl, Theme.Small).Width) + 26;
            if (x + w > r.Right) break;
            var cr = new RectangleF(x, y, w, h);
            Theme.FillRound(g, cr, 10, Hover(cr) ? Calm.Hover : Calm.Card);
            Theme.DrawText(g, lbl, Theme.Small, Hover(cr) ? Calm.Text1 : Calm.Text2, cr, StringAlignment.Center);
            string full = I18n.T(q.En, q.Ru);
            _hits.Add((cr, () => InsertQuickPhrase(full)));
            _tips.Add((cr, full));
            x += w + 8;
        }
    }

    void PaintReplyRow(Graphics g, CollabTable t, RectangleF r)
    {
        Theme.FillRound(g, r, 10, Calm.Card);
        Theme.FillRound(g, new RectangleF(r.X + 8, r.Y + 7, 2.5f, r.Height - 14), 1.25f, Calm.Text3);
        var orig = t.Posts.FirstOrDefault(p => p.Seq == _replyTo);
        string label = orig != null
            ? I18n.Format("Reply to {0}: {1}", "Ответ {0}: {1}", orig.From == "owner" ? I18n.T("yourself", "себе") : "@" + orig.From, FirstLine(orig.Text))
            : I18n.Format("Reply to #{0}", "Ответ на #{0}", _replyTo);
        Theme.DrawText(g, label, Theme.Caption, Calm.Text1, new RectangleF(r.X + 18, r.Y, r.Width - 48, r.Height));
        var cancel = new RectangleF(r.Right - 28, r.Y + 4, 22, r.Height - 8);
        Theme.DrawText(g, "×", Theme.SmallStrong, Hover(cancel) ? Calm.Text1 : Calm.Text2, cancel, StringAlignment.Center);
        _hits.Add((cancel, () => { _replyTo = 0; PerformLayout(); Invalidate(); }));
        _tips.Add((cancel, I18n.T("Cancel the reply (Esc)", "Отменить ответ (Esc)")));
    }

    void PaintClosedBar(Graphics g, CollabTable t, RectangleF r)
    {
        Theme.FillRound(g, r, 18, Calm.Card);
        Theme.DrawIcon(g, IconKind.Lock, new RectangleF(r.X + 18, r.Y + (r.Height - 16) / 2f, 16, 16), Calm.Text3, 1.6f);
        string exp = I18n.T("Export", "Экспорт"), sum = I18n.T("Summary", "Итог"), reo = I18n.T("Reopen", "Открыть заново");
        float ew = (float)Math.Ceiling(Theme.MeasureText(g, exp, Theme.SmallStrong).Width) + 54f;
        float sw = (float)Math.Ceiling(Theme.MeasureText(g, sum, Theme.SmallStrong).Width) + 30f;
        float rw = (float)Math.Ceiling(Theme.MeasureText(g, reo, Theme.SmallStrong).Width) + 54f;
        var er = new RectangleF(r.Right - 10 - ew, r.Y + (r.Height - 32) / 2f, ew, 32);
        var srr = new RectangleF(er.X - 6 - sw, er.Y, sw, 32);
        // The main action of a closed table: open it again for new chats (a narrow bar keeps it in the «⋯» menu only)
        var rr = new RectangleF(srr.X - 6 - rw, er.Y, rw, 32);
        bool reopenFits = rr.X >= r.X + 44;
        float textRight = reopenFits ? rr.X : srr.X;
        if (textRight - r.X - 54 >= 60)
            Theme.DrawText(g, I18n.T("The table is closed — messages are off.", "Стол закрыт — писать нельзя."),
                Theme.Small, Calm.Text2, new RectangleF(r.X + 44, r.Y, textRight - r.X - 54, r.Height));
        if (reopenFits) Btn(g, rr, reo, ButtonKind.Primary, IconKind.Refresh, ReopenTip, () => ConfirmReopen(t));
        Btn(g, srr, sum, ButtonKind.Secondary, null, I18n.T("The summary, decisions and options", "Итог, решения и варианты"),
            () => SetView(CollabView.Decisions, true));
        Btn(g, er, exp, ButtonKind.Subtle, IconKind.File, I18n.T("Export the whole table to Markdown", "Сохранить весь стол в файл Markdown"), () => Export(t));
    }
}
