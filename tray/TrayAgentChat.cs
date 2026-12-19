namespace ZeroIDE.Mcp;

internal sealed partial class TrayPopupForm
{
    private const int AgentChatMessageLimit = 2000;
    private const int AgentChatDraftLimit = 16_000; // allow editing overlong paste without sending a cut-off message
    private const float AgentChatFeedMaxHeight = 240f;
    private sealed record AgentChatRow(ChatHistoryItem Item, List<string> Lines, bool Expandable, bool Expanded, float Top, float Height);

    private TextBox? _agentChatEditor;
    private RectangleF _agentChatEditorArea;
    private bool _agentChatFocusPending;
    private string _agentChatFeedback = "";
    private bool _agentChatSendFailed;
    private DateTime _agentChatFeedbackUntil;
    private ChatHistoryItem[] _agentChatSnapshot = [];
    private List<AgentChatRow> _agentChatRows = [];
    private readonly HashSet<string> _agentChatUnread = new(StringComparer.Ordinal);
    private bool _agentChatNeedsLayout = true;
    private bool _agentChatFollowsLatest = true;
    private float _agentChatScroll, _agentChatContentHeight, _agentChatTextWidth;
    private float _agentChatThumbOffset;
    private bool _agentChatDragging;
    private RectangleF _agentChatWheelArea, _agentChatTrack, _agentChatThumb;

    private bool AgentChatOpen => _mode == "panel" && !CollabActive && !_recentExpanded && _composerOpen;
    private string AgentChatDraft => _ctx.AgentChatDraft ?? "";
    private string CurrentAgentChatTarget => string.IsNullOrWhiteSpace(_ctx.TaskAgent) ? "*" : _ctx.TaskAgent;
    private string AgentChatTarget => _ctx.AgentChatDraftTarget ?? CurrentAgentChatTarget;
    private bool AgentChatOverLimit => AgentChatDraft.Length > AgentChatMessageLimit;
    private bool AgentChatCanSend => !_ctx.AgentChatSending && !AgentChatOverLimit && !string.IsNullOrWhiteSpace(AgentChatDraft);
    private float AgentChatFeedHeight => Math.Min(AgentChatFeedMaxHeight, _agentChatContentHeight);
    private float AgentChatMaxScroll => Math.Max(0f, _agentChatContentHeight - AgentChatFeedHeight);

    private void InitAgentChatEditor()
    {
        if (_mode != "panel") return;
        var editor = new TextBox
        {
            Multiline = true, AcceptsReturn = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None, MaxLength = AgentChatDraftLimit, Visible = false,
            BackColor = Theme.Bg0, ForeColor = TextPri, Font = PanelTypography.Get(12.5f),
            AccessibleName = I18n.T("Message for the agent", "Сообщение агенту"), Text = AgentChatDraft,
        };
        editor.TextChanged += (_, _) => { StoreAgentChatDraft(editor.Text); Invalidate(); };
        editor.GotFocus += (_, _) => { _keyboardHitIdx = -1; Invalidate(); };
        editor.LostFocus += (_, _) => Invalidate();
        editor.MouseWheel += (_, e) =>
        {
            // Windows can deliver a wheel event to the focused editor even while the mouse is over the feed.
            var p = PointToClient(editor.PointToScreen(e.Location));
            if (AgentChatOpen && _agentChatWheelArea.Contains(p.X / ScaleFactor, p.Y / ScaleFactor)
                && ScrollAgentChatTo(_agentChatScroll - e.Delta / 120f * 54f) && e is HandledMouseEventArgs handled)
                handled.Handled = true;
        };
        editor.KeyDown += (_, e) =>
        {
            if (e.KeyData != Keys.Enter) return;
            e.SuppressKeyPress = true; // Shift+Enter is passed through to the native multiline editor.
            if (AgentChatOpen) _ = SendAgentChatAsync(stopCommand: false);
        };
        _agentChatEditor = editor;
        Controls.Add(editor);
    }

    private void StoreAgentChatDraft(string text)
    {
        if (text == AgentChatDraft) return;
        _ctx.AgentChatDraft = text;
        if (text.Length == 0) _ctx.AgentChatDraftTarget = null;
        else _ctx.AgentChatDraftTarget ??= CurrentAgentChatTarget;
        _ctx.AgentChatDraftRevision++;
    }

    private void ToggleAgentChatTarget()
    {
        string target = AgentChatTarget == "*" ? CurrentAgentChatTarget : "*";
        if (target == AgentChatTarget) return;
        _ctx.AgentChatDraftTarget = target;
        _ctx.AgentChatDraftRevision++;
        Invalidate();
    }

    private void OpenAgentChat()
    {
        ChangeView(() => { _composerOpen = true; _agentChatFocusPending = true; });
        // If the popup is screen-height limited, expose the editor and action row instead of opening above them.
        float tail = TaskBlockVisible ? 132f : 0f;
        _scrollY = Math.Max(0f, BodyHeight() - Math.Max(1f, LogicalHeight - 132f) - tail);
        Invalidate();
    }

    private void PlaceAgentChatEditor(RectangleF bodyClip)
    {
        if (_agentChatEditor is not { } editor) return;
        RectangleF area = _agentChatEditorArea;
        area.Offset(0, -_scrollY);
        bool show = AgentChatOpen && !_previewLogicalHeight.HasValue && !area.IsEmpty && bodyClip.Contains(area);
        if (!show) { if (editor.Visible) editor.Hide(); return; }
        if (editor.Text != AgentChatDraft) editor.Text = AgentChatDraft;
        var bounds = Rectangle.Round(new RectangleF(area.X * ScaleFactor, area.Y * ScaleFactor, area.Width * ScaleFactor, area.Height * ScaleFactor));
        if (editor.Bounds != bounds) editor.Bounds = bounds;
        if (!editor.Visible) editor.Show();
        if (_agentChatFocusPending && Visible)
        {
            _agentChatFocusPending = false;
            if (editor.Focus()) editor.Select(editor.TextLength, 0);
        }
    }

    private RectangleF DrawAgentChatInput(Graphics g, RectangleF card, float y)
    {
        var box = new RectangleF(card.X + 12f, y + 8f, card.Width - 24f, 62f);
        Theme.FillRound(g, box, 10f, Theme.Bg0);
        Theme.StrokeRound(g, box, 10f, _agentChatEditor?.Focused == true ? Theme.Accent : Theme.BorderStrong, 1.3f);
        _agentChatEditorArea = RectangleF.Inflate(box, -9f, -7f);
        var screen = _agentChatEditorArea;
        screen.Offset(0, -_scrollY);
        if (_previewLogicalHeight.HasValue || screen.Top < 52f || screen.Bottom > LogicalHeight - 80f)
        {
            float lineY = _agentChatEditorArea.Y;
            string preview = AgentChatDraft.Length <= 800 ? AgentChatDraft : AgentChatDraft[..800] + "…";
            foreach (string line in WrapLinesWithTruncation(g, preview, PanelTypography.Get(12.5f),
                _agentChatEditorArea.Width, 3, out _, preserveNewlines: true))
            {
                Theme.DrawText(g, line, PanelTypography.Get(12.5f), TextPri,
                    new RectangleF(_agentChatEditorArea.X, lineY, _agentChatEditorArea.Width, 16f));
                lineY += 16f;
            }
        }
        bool feedback = DateTime.Now < _agentChatFeedbackUntil;
        string hint = AgentChatOverLimit ? I18n.T("Shorten the message before sending", "Сократите сообщение перед отправкой")
            : feedback ? _agentChatFeedback : I18n.T("Enter to send · Shift+Enter for a new line", "Enter — отправить · Shift+Enter — новая строка");
        Color hintColor = AgentChatOverLimit || (feedback && _agentChatSendFailed) ? Theme.WarningText : TextSec;
        DrawFitted(g, hint, PanelTypography.Get(10.5f), hintColor,
            new RectangleF(box.X, box.Bottom + 3f, box.Width - 91f, 17f));
        Theme.DrawText(g, $"{AgentChatDraft.Length} / {AgentChatMessageLimit}", PanelTypography.Get(10.5f), AgentChatOverLimit ? Theme.WarningText : TextSec,
            new RectangleF(box.Right - 86f, box.Bottom + 3f, 86f, 17f), StringAlignment.Far);
        return box;
    }

    private async Task SendAgentChatAsync(bool stopCommand)
    {
        if (!AgentChatOpen || !AgentChatCanSend) return;
        string draft = AgentChatDraft;
        string target = AgentChatTarget;
        int revision = _ctx.AgentChatDraftRevision;
        _ctx.AgentChatSending = true;
        _agentChatSendFailed = false;
        _agentChatFeedback = stopCommand ? I18n.T("Stopping command & sending…", "Остановка команды и отправка…")
            : I18n.T("Sending…", "Отправка…");
        _agentChatFeedbackUntil = DateTime.Now.AddSeconds(10);
        Invalidate();
        bool ok;
        try { ok = await _ctx.SendOwnerMessageAsync(target, draft.Trim(), stopCommand); }
        finally { _ctx.AgentChatSending = false; }
        // The draft belongs to the tray context, not the transient popup. Do not erase newer typing.
        if (ok && _ctx.AgentChatDraftRevision == revision) StoreAgentChatDraft("");
        if (IsDisposed) return;
        _agentChatSendFailed = !ok;
        _agentChatFeedback = ok ? I18n.T("Accepted by MCP", "Принято сервером MCP")
            : I18n.T("Not confirmed · draft kept", "Отправка не подтверждена · черновик сохранён");
        _agentChatFeedbackUntil = DateTime.Now.AddSeconds(7);
        Invalidate();
    }

    private float MeasureChatFeedHeight()
    {
        if (!_composerOpen || _ctx.ChatHistory.Count == 0) return 0f;
        float textWidth = PanelWidth - 28f - 100f;
        if (!_agentChatNeedsLayout && _agentChatTextWidth == textWidth && _agentChatSnapshot.SequenceEqual(_ctx.ChatHistory))
            return AgentChatFeedHeight;

        var oldRows = _agentChatRows;
        float previous = _agentChatScroll;
        int anchorIndex = oldRows.FindIndex(row => row.Top + row.Height > previous);
        var ids = _ctx.ChatHistory.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        _expandedChatIds.RemoveWhere(id => !ids.Contains(id));
        if (!_agentChatFollowsLatest)
            foreach (var item in _ctx.ChatHistory)
                if (!_agentChatSnapshot.Any(old => old.Id == item.Id)) _agentChatUnread.Add(item.Id);
        _agentChatUnread.RemoveWhere(id => !ids.Contains(id));
        _agentChatRows = new List<AgentChatRow>(_ctx.ChatHistory.Count);
        _agentChatSnapshot = _ctx.ChatHistory.ToArray();
        _agentChatTextWidth = textWidth;
        _agentChatNeedsLayout = false;
        using var bmp = new Bitmap(1, 1);
        bmp.SetResolution(96, 96);
        using var g = Graphics.FromImage(bmp);
        Theme.PrepareGraphics(g, layered: true);
        float y = 10f;
        foreach (var item in _agentChatSnapshot)
        {
            var (lines, expandable, expanded) = LayoutChatBubble(g, item, PanelTypography.Get(12f), textWidth);
            float height = lines.Count * 17f + (item.Role == "owner" ? 28f : 29f + (expandable ? 16f : 0f));
            _agentChatRows.Add(new AgentChatRow(item, lines, expandable, expanded, y, height));
            y += height + 7f;
        }
        _agentChatContentHeight = y + 3f;
        if (_agentChatFollowsLatest) _agentChatScroll = AgentChatMaxScroll;
        else
        {
            float top = 0f;
            // Keep the visible message, not a pixel offset from the start of the rolling buffer.
            for (int i = Math.Max(0, anchorIndex); i < oldRows.Count; i++)
            {
                var row = _agentChatRows.Find(r => r.Item.Id == oldRows[i].Item.Id);
                if (row == null) continue;
                top = row.Top + (i == anchorIndex ? Math.Clamp(previous - oldRows[i].Top, -10f, Math.Max(0f, row.Height - 1f)) : 0f);
                break;
            }
            _agentChatScroll = Math.Clamp(top, 0f, AgentChatMaxScroll);
            if (_agentChatScroll >= AgentChatMaxScroll - 1f) FollowAgentChat();
        }
        return AgentChatFeedHeight;
    }

    private void ToggleAgentChatBubble(string id)
    {
        if (!_expandedChatIds.Add(id)) _expandedChatIds.Remove(id);
        _agentChatNeedsLayout = true;
        ReflowPanel(); Invalidate();
    }

    private void FollowAgentChat()
    {
        _agentChatFollowsLatest = true;
        _agentChatScroll = AgentChatMaxScroll;
        _agentChatUnread.Clear();
    }

    private bool ScrollAgentChatTo(float next)
    {
        float clamped = Math.Clamp(next, 0f, AgentChatMaxScroll);
        if (Math.Abs(clamped - _agentChatScroll) < .1f) return false;
        _agentChatScroll = clamped;
        _agentChatFollowsLatest = clamped >= AgentChatMaxScroll - 1f;
        if (_agentChatFollowsLatest) FollowAgentChat();
        _keyboardHitIdx = -1;
        Invalidate();
        return true;
    }

    private void DrawAgentChatScroll(Graphics g, RectangleF view, int hitStart, int tipStart)
    {
        _agentChatWheelArea = view;
        _agentChatWheelArea.Offset(0f, -_scrollY);
        _agentChatWheelArea = RectangleF.Intersect(_agentChatWheelArea, new RectangleF(10f, 52f, PanelWidth - 20f, Math.Max(1f, LogicalHeight - 132f)));
        if (AgentChatMaxScroll <= 0f) return;
        var track = new RectangleF(view.Right - 9f, view.Top + 5f, 7f, view.Height - 10f);
        float thumbHeight = Math.Max(21f, track.Height * view.Height / _agentChatContentHeight);
        var thumb = new RectangleF(track.X + 1f, track.Top + (track.Height - thumbHeight) * _agentChatScroll / AgentChatMaxScroll, 5f, thumbHeight);
        Theme.FillRound(g, track, 3.5f, Theme.SurfaceRaised);
        Theme.FillRound(g, thumb, 2.5f, Theme.BorderStrong);
        _agentChatTrack = track; _agentChatTrack.Inflate(4f, 0f); _agentChatTrack.Offset(0f, -_scrollY);
        _agentChatThumb = thumb; _agentChatThumb.Offset(0f, -_scrollY);
        if (_agentChatFollowsLatest) return;
        string label = _agentChatUnread.Count == 0 ? I18n.T("↓ Latest", "↓ К новым")
            : I18n.Format("↓ New: {0}", "↓ Новых: {0}", _agentChatUnread.Count);
        var jump = new RectangleF(view.X + (view.Width - 100f) / 2f, view.Bottom - 29f, 100f, 24f);
        Theme.FillRound(g, jump, 12f, Theme.SurfaceRaised);
        Theme.StrokeRound(g, jump, 12f, Theme.Accent);
        Theme.DrawText(g, label, PanelTypography.Get(11f, true), Theme.AccentText, jump, StringAlignment.Center);
        _hits.Insert(hitStart, (jump, () => { FollowAgentChat(); Invalidate(); }));
        _tips.Insert(tipStart, (jump, I18n.T("Jump to the latest messages", "К последним сообщениям")));
    }

    private bool BeginAgentChatDrag(PointF p)
    {
        if (!AgentChatOpen || !_agentChatWheelArea.Contains(p) || !_agentChatTrack.Contains(p)) return false;
        _agentChatThumbOffset = _agentChatThumb.Contains(p) ? p.Y - _agentChatThumb.Top : _agentChatThumb.Height / 2f;
        _agentChatDragging = true;
        Capture = true;
        DragAgentChat(p.Y);
        return true;
    }

    private void DragAgentChat(float y)
    {
        float travel = Math.Max(1f, _agentChatTrack.Height - _agentChatThumb.Height);
        ScrollAgentChatTo((y - _agentChatTrack.Top - _agentChatThumbOffset) / travel * AgentChatMaxScroll);
    }
}
