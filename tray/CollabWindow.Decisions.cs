namespace ZeroIDE.Mcp;

// Decisions view (#W5RY T5): everything the table decided and how it got there, newest first:
// the summary (wrap-up / closed) with «confirmed N of M» and Copy; the tie card when the owner has to pick;
// decisions D* in full; the options I*/P* as a grid with who voted; the ideas by author (the owner sees them
// before they open for the members). Long texts fold with «Show all»; a click on an option opens it in the inspector.
internal sealed partial class CollabTableWindow
{
    float _decScroll, _decH, _decViewH;
    RectangleF _decView;
    readonly Dictionary<string, RectangleF> _decRects = new(StringComparer.Ordinal);

    internal RectangleF GetDecisionsRectForTest(string key) => _decRects.TryGetValue(key, out var r) ? r : RectangleF.Empty;

    partial void ResetDecisionsPart() { _decScroll = 0; _decRects.Clear(); }

    partial void WheelDecisions(float delta, ref bool handled)
    {
        if (handled || _view != CollabView.Decisions || !_decView.Contains(_mouse)) return;
        _decScroll = Math.Clamp(_decScroll - delta, 0, Math.Max(0, _decH - _decViewH));
        handled = true;
        Invalidate();
    }

    float DecSectionHeader(Graphics g, float x, float y, float w, string title, string right = "", Color? rightColor = null)
    {
        float h = Math.Max(22f, StrongH(g));
        Theme.DrawText(g, title, Theme.SmallStrong, Calm.Text3, new RectangleF(x, y, w * 0.6f, h));
        if (right.Length > 0)
            Theme.DrawText(g, right, Theme.Caption, rightColor ?? Calm.Text2,
                new RectangleF(x + w * 0.4f, y, w * 0.6f, h), StringAlignment.Far);
        return y + h + 6;
    }

    partial void PaintDecisions(Graphics g, CollabTable t, RectangleF r)
    {
        _decRects.Clear();
        // Over the chat, under the frame's bar: the centre's own background, no frame (#GPXK)
        using (var bg = new SolidBrush(Calm.Main)) g.FillRectangle(bg, r);

        var view = new RectangleF(r.X + 2, r.Y + 2, r.Width - 4, r.Height - 4);
        _decView = view;
        var save = g.Save();
        g.SetClip(view);
        float x = r.X + 18, w = r.Width - 36;
        float startY = view.Y + 14 - _decScroll, y = startY;

        bool any = false;
        if (t.Summary.Length > 0) { y = PaintDecSummary(g, t, x, y, w, view); any = true; }
        if (t.PendingOwner) { y = PaintDecTie(g, t, x, y, w, view); any = true; }
        if (t.Decisions.Count > 0) { y = PaintDecDecisions(g, t, x, y, w, view); any = true; }
        if (t.Options.Count > 0) { y = PaintDecOptions(g, t, x, y, w, view); any = true; }
        if (t.Ideas.Count > 0) { y = PaintDecIdeas(g, t, x, y, w, view); any = true; }

        if (!any)
        {
            string text = t.IsSplit
                ? I18n.T("Nothing to decide here: in split work each member does their own part. The summary appears at wrap-up.",
                         "Здесь пока пусто: в раздельной работе каждый делает свою часть. Итог появится в конце.")
                : I18n.T("Nothing decided yet: ideas and options appear in the Ideas and Discussion phases.",
                         "Пока нечего решать: идеи и варианты появятся на этапах «Идеи» и «Обсуждение».");
            Theme.DrawIcon(g, IconKind.Lightbulb, new RectangleF(view.X + view.Width / 2 - 14, view.Y + view.Height / 2 - 48, 28, 28), Calm.Text3, 1.6f);
            Theme.DrawText(g, text, Theme.Small, Calm.Text3, new RectangleF(view.X + 30, view.Y + view.Height / 2 - 10, view.Width - 60, 48),
                StringAlignment.Center, StringAlignment.Near, ellipsis: false, wrap: true);
        }

        _decH = y - startY + 16;
        _decViewH = view.Height;
        if (_decScroll > _decH - _decViewH) _decScroll = Math.Max(0, _decH - _decViewH);
        g.Restore(save);
        DrawScrollbar(g, view, _decScroll, _decH, _decViewH);
    }

    // ---------------------------------------------------------------- summary
    float PaintDecSummary(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        var active = t.Members.Where(m => m.Status == "active").ToList();
        int confirmed = active.Count(m => m.Ready == "wrapup");
        y = DecSectionHeader(g, x, y, w, I18n.T("Summary", "Итог"),
            t.IsOpen ? I18n.Format("confirmed {0} of {1}", "подтвердили {0} из {1}", confirmed, active.Count) : I18n.T("table closed", "стол закрыт"),
            t.IsOpen && confirmed < active.Count ? Theme.WarningText : Theme.SuccessText);
        float top = y;
        float ty = InspWrapped(g, t.Summary, Theme.Body, Calm.Text1, x + 16, y + 14, w - 32, clip, 12, "dec:summary");
        // confirmations as avatars
        float ax = x + 16, ay = ty + 8;
        foreach (var m in active)
        {
            var ar = new RectangleF(ax, ay, 22, 22);
            bool ok = m.Ready == "wrapup";
            PaintBoardAvatar(g, ar, m.Handle, ok);
            if (ok) Theme.DrawIcon(g, IconKind.Check, new RectangleF(ar.Right - 8, ar.Bottom - 8, 10, 10), Theme.Success, 2.2f);
            var hit = RectangleF.Intersect(ar, clip);
            if (!hit.IsEmpty)
                _tips.Add((hit, "@" + m.Handle + " — "
                    + (ok ? I18n.T("confirmed the summary", "подтвердил итог") : I18n.T("has not confirmed yet", "ещё не подтвердил"))));
            ax += 28;
        }
        string copyLbl = I18n.T("Copy summary", "Скопировать итог");
        float cw = Theme.MeasureText(g, copyLbl, Theme.Caption).Width + 44;
        var copy = new RectangleF(x + w - 16 - cw, ay - 4, cw, 30);
        string summary = t.Summary;
        InspButton(g, copy, copyLbl, ButtonKind.Secondary, IconKind.Copy, clip,
            () => { try { Clipboard.SetText(summary); Toast(I18n.T("Summary copied", "Итог скопирован")); } catch { } },
            I18n.T("Copy the summary to the clipboard", "Скопировать итог в буфер обмена"));
        var box = new RectangleF(x, top, w, ay + 30 - top + 10);
        Theme.FillRound(g, box, 12, Theme.WithAlpha(Theme.Teal, 16));   // a soft tint, no frame
        _decRects["summary"] = box;
        return box.Bottom + 22;
    }

    // ---------------------------------------------------------------- tie
    float PaintDecTie(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        var opts = t.PendingOptions.Select(id => t.Options.FirstOrDefault(o => o.Id == id)).OfType<CollabOption>().ToList();
        float top = y;
        Theme.DrawIcon(g, IconKind.Warning, new RectangleF(x + 14, y + 14, 18, 18), Theme.Warning, 1.8f);
        float th = Math.Max(24f, LineH(g, Theme.BodyStrong, 4f)), sh = CapH(g), chH = ChipH(g);
        Theme.DrawText(g, I18n.T("The agents did not agree — your decision is needed", "Агенты не договорились — нужно ваше решение"),
            Theme.BodyStrong, Theme.WarningText, new RectangleF(x + 40, y + 10, w - 54, th));
        Theme.DrawText(g,
            I18n.T(
                "Pick one of the tied options or write your own decision.",
                "Выберите один из вариантов с равным числом голосов или напишите своё решение."),
            Theme.Caption, Calm.Text2, new RectangleF(x + 40, y + 10 + th, w - 54, sh));
        y += 10 + th + sh + 12;
        string tid = t.Id;
        float rowH = Math.Max(36f, Math.Max(StrongH(g), chH) + 12);
        foreach (var o in opts)
        {
            var row = new RectangleF(x + 14, y, w - 28, rowH);
            bool hov = Hover(row) && clip.Contains(_mouse);
            Theme.FillRound(g, row, 8, hov ? Theme.Composite(Theme.WithAlpha(Theme.Warning, 36), Calm.Raised2) : Calm.Raised2);
            float oidW = Theme.MeasureChipWidth(g, o.Id, Theme.Caption) + 4;
            Theme.DrawChip(g, new RectangleF(row.X + 8, row.Y + (rowH - chH) / 2, oidW, chH), o.Id, Theme.WarningText, Theme.WarningSubtle, Theme.Caption);
            string pick = I18n.Format("Pick {0}", "Выбрать {0}", o.Id);
            float pw = Theme.MeasureText(g, pick, Theme.SmallStrong).Width + 12;
            Theme.DrawText(g, "@" + o.Author + " · " + (o.Label.Length > 0 ? o.Label : FirstLine(o.Text)), Theme.Small, Calm.Text1,
                new RectangleF(row.X + oidW + 16, row.Y, Math.Max(40, row.Width - oidW - pw - 28), row.Height));
            Theme.DrawText(g, pick, Theme.SmallStrong, Theme.WarningText, new RectangleF(row.Right - pw - 8, row.Y, pw, row.Height), StringAlignment.Far);
            var hit = RectangleF.Intersect(row, clip);
            string oid = o.Id;
            if (!hit.IsEmpty)
            {
                _hits.Add((hit, () => Act("decide", new { table = tid, option = oid })));
                _tips.Add((hit, (o.Text.Length > 0 ? o.Text : o.Label) + Environment.NewLine + I18n.Format("Click: decide {0}", "Клик: принять {0}", o.Id)));
            }
            _decRects["tie:" + o.Id] = row;
            y += rowH + 6;
        }
        var own = new RectangleF(x + 14, y + 2, Math.Min(260, w - 28), 32);
        InspButton(g, own, I18n.T("Your own decision…", "Своё решение…"), ButtonKind.Outline, IconKind.Edit, clip,
            () => _ctx.CollabDecideOwn(tid), I18n.T("Write a decision of your own instead of the options", "Написать своё решение вместо вариантов"));
        var box = new RectangleF(x, top, w, own.Bottom + 14 - top);
        Theme.FillRound(g, box, 12, Theme.WithAlpha(Theme.Warning, 18));
        _decRects["tie"] = box;
        return box.Bottom + 22;
    }

    // ---------------------------------------------------------------- decisions
    float PaintDecDecisions(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        y = DecSectionHeader(g, x, y, w, I18n.Format("Decisions · {0}", "Решения · {0}", t.Decisions.Count));
        foreach (var d in Enumerable.Reverse(t.Decisions))
        {
            float top = y, dch = ChipH(g);
            float dw = Theme.MeasureChipWidth(g, d.Id, Theme.Caption) + 4;
            Theme.DrawChip(g, new RectangleF(x + 14, y + 12, dw, dch), d.Id, Theme.SuccessText, Theme.SuccessSubtle, Theme.Caption);
            string by = d.By == "owner" ? I18n.T("decided by the owner", "решил владелец") : I18n.T("decided by vote", "решено голосованием");
            float cx = x + 14 + dw + 8;
            if (d.Option.Length > 0)
            {
                string op = I18n.Format("option {0}", "вариант {0}", d.Option);
                float ow = Theme.MeasureChipWidth(g, op, Theme.Caption) + 4;
                var orc = new RectangleF(cx, y + 12, ow, dch);
                Theme.DrawChip(g, orc, op, Theme.Violet, Theme.WithAlpha(Theme.Violet, 36), Theme.Caption);
                string oid = d.Option;
                var oh = RectangleF.Intersect(orc, clip);
                if (!oh.IsEmpty && t.Options.Any(o => o.Id == oid))
                {
                    _hits.Add((oh, () => SelectItem("option", oid)));
                    _tips.Add((oh, I18n.Format("Open option {0}", "Открыть вариант {0}", oid)));
                }
                cx += ow + 8;
            }
            Theme.DrawText(g, by, Theme.Caption, Calm.Text3, new RectangleF(cx, y + 12, Math.Max(0, x + w - 14 - cx), dch));
            float ty = InspWrapped(g, d.Text.Length > 0 ? d.Text : d.Label, Theme.Small, Calm.Text1,
                x + 14, y + 12 + dch + 8, w - 28, clip, 6, "dec:d:" + d.Id);
            var box = new RectangleF(x, top, w, ty - top + 10);
            Theme.FillRound(g, box, 10, Theme.WithAlpha(Theme.Success, 12));
            _decRects["decision:" + d.Id] = box;
            y = box.Bottom + 10;
        }
        return y + 12;
    }

    // ---------------------------------------------------------------- options (grid)
    float PaintDecOptions(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        var active = t.Members.Where(m => m.Status == "active").ToList();
        string votes = t.Phase is "decide" || t.Voted.Count > 0
            ? I18n.Format("voted {0} of {1}", "проголосовали {0} из {1}", t.Voted.Count, active.Count) : "";
        y = DecSectionHeader(g, x, y, w, I18n.Format("Options · {0}", "Варианты · {0}", t.Options.Count), votes);
        if (t.Phase == "decide" && active.Count > 0)
        {
            // who has voted (votes stay hidden until everyone has)
            float ax = x;
            foreach (var m in active)
            {
                var ar = new RectangleF(ax, y - 4, 22, 22);
                bool voted = t.Voted.Contains(m.Handle);
                PaintBoardAvatar(g, ar, m.Handle, voted);
                if (voted) Theme.DrawIcon(g, IconKind.Check, new RectangleF(ar.Right - 8, ar.Bottom - 8, 10, 10), Theme.Success, 2.2f);
                var hit = RectangleF.Intersect(ar, clip);
                if (!hit.IsEmpty)
                    _tips.Add((hit, "@" + m.Handle + " — "
                        + (voted ? I18n.T("voted", "проголосовал") : I18n.T("has not voted yet", "ещё не голосовал"))));
                ax += 28;
            }
            y += 28;
        }

        int cols = w >= 640 ? 2 : 1;
        float gap = 12, cw = (w - gap * (cols - 1)) / cols;
        // Pass 1: heights per row so cards in one row line up
        var cards = t.Options.Select(o =>
        {
            var label = WrapMultiline(g, o.Label.Length > 0 ? o.Label : FirstLine(o.Text), Theme.SmallStrong, cw - 28);
            if (label.Count > 2) { label = label.Take(2).ToList(); label[1] = label[1].TrimEnd() + "…"; }
            var body = o.Text.Length > 0 && o.Text != o.Label ? WrapMultiline(g, o.Text, Theme.Caption, cw - 28) : new List<string>();
            return (O: o, Label: label, Body: body);
        }).ToList();
        float lhS = LineH(g, Theme.SmallStrong, 2f), lhC = LineH(g, Theme.Caption, 2f), och = ChipH(g);
        float CardH((CollabOption O, List<string> Label, List<string> Body) c) =>
            12 + och + 8 + c.Label.Count * lhS + (c.Body.Count > 0 ? 4 + Math.Min(4, c.Body.Count) * lhC : 0) + 12 + och + 10;

        for (int i = 0; i < cards.Count; i += cols)
        {
            var row = cards.Skip(i).Take(cols).ToList();
            float rh = row.Max(CardH);
            for (int c = 0; c < row.Count; c++)
            {
                var (o, label, body) = row[c];
                var cr = new RectangleF(x + c * (cw + gap), y, cw, rh);
                bool sel = _sel.Is("option", o.Id);
                bool hov = Hover(cr) && clip.Contains(_mouse);
                var dec = t.Decisions.FirstOrDefault(d => string.Equals(d.Option, o.Id, StringComparison.OrdinalIgnoreCase));
                bool tied = t.PendingOwner && t.PendingOptions.Contains(o.Id);
                Theme.FillRound(g, cr, 10, sel ? Theme.Composite(Theme.WithAlpha(Theme.Teal, 28), Calm.Raised2) : hov ? Calm.Hover : Calm.Card);
                Color frame = dec != null ? Theme.Success : tied ? Theme.Warning : sel ? Theme.Teal : Theme.Border;
                if (frame != Theme.Border) Theme.StrokeRound(g, cr, 10, Theme.WithAlpha(frame, 180), 1.4f);   // only a state draws a frame
                Color av = AgentColor(o.Author);
                Theme.FillRound(g, new RectangleF(cr.X + 1, cr.Y + 8, 3, cr.Height - 16), 1.5f, av);

                float ix = cr.X + 14, iw = cr.Width - 28, iy = cr.Y + 12;
                float oidW = Theme.MeasureChipWidth(g, o.Id, Theme.Caption) + 4;
                Theme.DrawChip(g, new RectangleF(ix, iy, oidW, och), o.Id, Theme.Violet, Theme.WithAlpha(Theme.Violet, 40), Theme.Caption);
                Theme.DrawText(g, "@" + o.Author, Theme.SmallStrong, av, new RectangleF(ix + oidW + 8, iy, iw - oidW - 8, och));
                iy += och + 8;
                foreach (var l in label) { Theme.DrawText(g, l, Theme.SmallStrong, Calm.Text1, new RectangleF(ix, iy, iw, lhS)); iy += lhS; }
                if (body.Count > 0)
                {
                    iy += 4;
                    foreach (var l in body.Take(4))
                    {
                        Theme.DrawText(g, l, Theme.Caption, Calm.Text2, new RectangleF(ix, iy, iw, lhC), ellipsis: false);
                        iy += lhC;
                    }
                }
                string state = dec != null ? I18n.Format("accepted as {0}", "принят как {0}", dec.Id)
                    : tied ? I18n.T("tie — your pick", "ничья — выбирайте")
                    : body.Count > 4 ? I18n.Format("+{0} lines — open", "ещё {0} строк — открыть", body.Count - 4) : "";
                if (state.Length > 0)
                {
                    float sw = Theme.MeasureChipWidth(g, state, Theme.Caption) + 4;
                    Theme.DrawChip(g, new RectangleF(ix, cr.Bottom - 10 - och, Math.Min(sw, iw), och), state,
                        dec != null ? Theme.SuccessText : tied ? Theme.WarningText : Theme.AccentText,
                        dec != null ? Theme.SuccessSubtle : tied ? Theme.WarningSubtle : Theme.AccentSubtle, Theme.Caption);
                }
                var hit = RectangleF.Intersect(cr, clip);
                string oid = o.Id;
                if (!hit.IsEmpty)
                {
                    _hits.Add((hit, () => SelectItem("option", oid)));
                    _tips.Add((hit, o.Id + " @" + o.Author + Environment.NewLine
                        + I18n.T("Click: the full text in the inspector", "Клик: полный текст в инспекторе")));
                }
                _decRects["option:" + o.Id] = cr;
            }
            y += rh + gap;
        }
        return y + 12;
    }

    // ---------------------------------------------------------------- ideas by author
    float PaintDecIdeas(Graphics g, CollabTable t, float x, float y, float w, RectangleF clip)
    {
        var active = t.Members.Where(m => m.Status == "active").ToList();
        string right = t.Revealed ? ""
            : I18n.Format("{0} of {1} · members do not see them yet", "{0} из {1} · агенты пока не видят", t.Ideas.Count, active.Count);
        y = DecSectionHeader(g, x, y, w, I18n.Format("Ideas · {0}", "Идеи · {0}", t.Ideas.Count), right, t.Revealed ? null : Theme.WarningText);
        foreach (var idea in t.Ideas)
        {
            float top = y;
            Color av = AgentColor(idea.Author);
            float ah = Math.Max(20f, StrongH(g));
            Theme.DrawText(g, "@" + idea.Author, Theme.SmallStrong, av, new RectangleF(x + 16, y + 10, w * 0.5f, ah));
            string meta = Hm(idea.At) + (idea.Late ? " · " + I18n.T("late", "после срока") : "");
            Theme.DrawText(g, meta, Theme.Caption, idea.Late ? Theme.WarningText : Calm.Text3,
                new RectangleF(x + w * 0.5f, y + 10, w * 0.5f - 16, ah), StringAlignment.Far);
            float ty = InspWrapped(g, idea.Text, Theme.Small, Calm.Text1, x + 16, y + 16 + ah, w - 32, clip, 6, "dec:idea:" + idea.Author);
            var box = new RectangleF(x, top, w, ty - top + 10);
            Theme.FillRound(g, box, 10, Theme.WithAlpha(Calm.Text1, 6));
            Theme.FillRound(g, new RectangleF(box.X + 1, box.Y + 8, 3, box.Height - 16), 1.5f, av);
            _decRects["idea:" + idea.Author] = box;
            y = box.Bottom + 10;
        }
        return y + 12;
    }
}
