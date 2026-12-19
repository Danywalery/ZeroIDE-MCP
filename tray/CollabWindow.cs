namespace ZeroIDE.Mcp;

// Full table window (docs/COLLAB_MODE.md §6.5), redesigned in #GPXK as an AI chat from the browser:
// - Center: one feed column ≤ 760 px with air around it — agents without bubbles (avatar · name · model · type word),
//   the owner in a soft bubble on the right, routine events as one gray line, decisions as calm cards; a big rounded
//   composer at the bottom with the «To» pill and a round ➤, quick phrases as chips above the empty field, and a soft
//   banner above it only while something needs the owner (tie, blocker, a question to him).
// - Sides: stages and agents on the left (Rail.cs), tasks / decision / summary on the right (Inspector.cs); both can be hidden.
//   The board (Board.cs) and all options and ideas (Decisions.cs) open over the feed and close back to it.
// - Thin 48 px header: title, phase pill, search, «Tasks N/M», pause, ⋯. Search (Ctrl+F), type and member filters,
//   quote jumps, Expand/Collapse, hover Reply & Copy, smart auto-scroll with «↓ N new», drafts across tables.
internal sealed partial class CollabTableWindow : Form
{
    readonly TrayContext _ctx;
    string _tableId;
    CollabTable? _t;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly List<(RectangleF Rect, Action Click)> _hits = new();
    readonly List<(RectangleF Rect, string Tip)> _tips = new();
    readonly ToolTip _toolTip = new() { InitialDelay = 250, AutoPopDelay = 12000 };

    // Native controls (preserved across Reload ticks)
    const int OwnerPostLimit = 4000; // COLLAB_POST_MAX on the server. Keep excess text editable.
    readonly TextBox _input;
    readonly TextBox _searchBox;

    // Feed layout & interaction state
    readonly Dictionary<int, (float W, bool Open, List<string> Lines, int TotalLines)> _layout = new();
    readonly Dictionary<int, RectangleF> _postRects = new();
    readonly Dictionary<string, (string Text, string To, int ReplyTo)> _drafts = new(StringComparer.Ordinal);
    readonly HashSet<int> _opened = new();
    readonly HashSet<int> _folded = new();
    readonly HashSet<int> _openedSysGroups = new();
    readonly HashSet<string> _openedTasks = new(StringComparer.Ordinal);
    readonly HashSet<string> _openedRightItems = new(StringComparer.Ordinal);

    PointF _mouse = new(-1, -1);
    string? _lastTip;
    float _scroll, _feedH, _viewH;
    bool _stickToEnd = true;
    int _lastPosts = -1, _unreadNew;
    int _replyTo, _flashSeq;
    DateTime _flashUntil = DateTime.MinValue;
    string _toastText = "";
    DateTime _toastUntil = DateTime.MinValue;

    string _filter = "all", _memberFilter = "", _search = "", _to = "";
    bool _collapseSystem = true, _expandAll, _goalOpen;
    bool _leftCollapsed, _rightCollapsed;
    int _hoveredSeq = -1;
    bool _inputDimmed;

    RectangleF _feedRect, _searchRect;

    // ---------------------------------------------------------------- #W5RY contract (shared by every CollabWindow.*.cs part)
    // Views: Chat (feed) · Tasks (board) · Decisions (ideas, options, votes, decisions, summary).
    // Selection drives the context inspector: "" = Overview, "task" = T*, "member" = handle, "post" = seq, "option" = I*/P*.
    // Rectangles are computed by the frame (CollabWindow.cs) in OnLayout/OnPaint; every part paints only inside its rectangle,
    // registers clicks/tooltips in the shared _hits/_tips lists and owns its own scroll field.
    CollabView _view = CollabView.Chat;
    bool _viewChosenByOwner;
    string _viewAutoPhase = "";
    CollabSel _sel = CollabSel.None;
    string _taskFilter = "";
    RectangleF _railRect, _centerBodyRect, _inspectorRect;
    bool _railCompact, _inspectorOverlay;

    // Implemented in Rail.cs, Inspector.cs, Board.cs and Decisions.cs.
    partial void PaintRail(Graphics g, CollabTable t, RectangleF r, bool compact);
    partial void PaintInspector(Graphics g, CollabTable t, RectangleF r);
    partial void PaintBoard(Graphics g, CollabTable t, RectangleF r);
    partial void PaintDecisions(Graphics g, CollabTable t, RectangleF r);
    partial void WheelRail(float delta, ref bool handled);
    partial void WheelInspector(float delta, ref bool handled);
    partial void WheelBoard(float delta, ref bool handled);
    partial void WheelDecisions(float delta, ref bool handled);
    partial void ResetPartsOnTableSwitch();

    internal CollabView View => _view;
    internal CollabSel Selection => _sel;

    /// <summary>Switch the center view. byOwner=true stops the one-time automatic switch on phase change.</summary>
    internal void SetView(CollabView v, bool byOwner = true)
    {
        if (byOwner) _viewChosenByOwner = true;
        if (_view == v) return;
        _view = v;
        PerformLayout();
        Invalidate();
    }

    /// <summary>Show one task / member / post / option in the context inspector (opens the inspector if hidden).</summary>
    internal void SelectItem(string kind, string id)
    {
        _sel = new CollabSel(kind ?? "", id ?? "");
        if (!_sel.IsNone && _rightCollapsed) { _rightCollapsed = false; PerformLayout(); }
        Invalidate();
    }

    internal void ClearSelection() { _sel = CollabSel.None; Invalidate(); }

    /// <summary>#GPXK: the chat is the main view in every phase; the board and «all options» open over it on demand.</summary>
    internal static CollabView DefaultViewFor(CollabTable t) => CollabView.Chat;

    /// <summary>Remembers the phase. Since #GPXK a phase change no longer swaps the center: the side columns show stages and tasks.</summary>
    void AutoSwitchView(CollabTable t)
    {
        string phase = t.IsOpen ? t.Phase : "closed";
        if (_viewAutoPhase == phase) return;
        _viewAutoPhase = phase;
        if (!_viewChosenByOwner) _view = DefaultViewFor(t);
    }

    /// <summary>Open the chat and scroll to one post (clears filters that would hide it).</summary>
    void JumpToPost(int seq)
    {
        if (_view != CollabView.Chat) { _view = CollabView.Chat; PerformLayout(); }
        ScrollToPost(seq);
    }

    /// <summary>Open the chat filtered to the posts of one task (empty id clears the filter).</summary>
    void ShowTaskInFeed(string taskId)
    {
        _taskFilter = taskId ?? "";
        _layout.Clear();
        _stickToEnd = true; _scroll = float.MaxValue; _unreadNew = 0;
        if (_view != CollabView.Chat) { _view = CollabView.Chat; _viewChosenByOwner = true; PerformLayout(); }
        Invalidate();
    }

    /// <summary>Toggle the chat author filter for one member and open the chat.</summary>
    void FilterByMember(string handle)
    {
        _memberFilter = string.Equals(_memberFilter, handle, StringComparison.OrdinalIgnoreCase) ? "" : handle ?? "";
        _layout.Clear();
        if (_view != CollabView.Chat) { _view = CollabView.Chat; _viewChosenByOwner = true; PerformLayout(); }
        Invalidate();
    }

    /// <summary>Address the composer to one member ("" = everyone) and focus it.</summary>
    void SetComposerTarget(string handle)
    {
        _to = handle ?? "";
        UpdateTarget();
        if (_view != CollabView.Chat) { _view = CollabView.Chat; _viewChosenByOwner = true; PerformLayout(); Invalidate(); }
        try { _input.Focus(); } catch { }
    }

    const int CollapsedPostLines = 6;

    // High-contrast distinct palette for AI agents: excludes Theme.Accent (Owner) and Theme.Teal (Table chrome)
    static readonly Color[] AgentPalette =
    {
        Theme.Violet,
        Theme.Warning,
        Theme.Info,
        Color.FromArgb(0xF4, 0x72, 0xB6), // rose
        Theme.Success,
        Color.FromArgb(0xFB, 0x92, 0x3C), // orange
    };

    static readonly (string Key, string En, string Ru)[] Filters =
    {
        ("all", "All", "Все"),
        ("talk", "Discussion", "Обсуждение"),
        ("work", "Work", "Работа"),
        ("decisions", "Decisions", "Решения"),
        ("owner", "Mine", "Мои"),
        ("system", "Table", "Стол"),
    };

    static readonly HashSet<string> TalkTypes = new(StringComparer.Ordinal)
        { "brief", "idea", "critique", "question", "answer", "proposal", "agree", "info", "summary", "decision" };
    static readonly HashSet<string> WorkTypes = new(StringComparer.Ordinal)
        { "task", "progress", "submit", "review", "result", "blocker", "question", "answer", "info" };
    static readonly HashSet<string> DecisionTypes = new(StringComparer.Ordinal)
        { "idea", "proposal", "decision", "summary", "owner" };

    public CollabTableWindow(TrayContext ctx, string tableId)
    {
        _ctx = ctx; _tableId = tableId;
        Theme.ApplyLogo(this);
        Text = I18n.T("Table", "Стол") + " — " + Theme.ProductName;
        StartPosition = FormStartPosition.CenterScreen;
        var workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Max(980, Math.Min(1320, workArea.Width - 48)), Math.Max(620, Math.Min(860, workArea.Height - 72)));
        MinimumSize = new Size(980, 620);
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        Theme.StyleForm(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _input = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = InputFill,
            ForeColor = Calm.Text1,
            Font = FeedFont,
            Multiline = true,
            AcceptsReturn = true,
            WordWrap = true,
            MaxLength = 0,
            PlaceholderText = I18n.T("Write to the table…", "Написать столу…"),
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; Send(); }
            else if (e.KeyCode == Keys.Escape && _replyTo > 0) { e.SuppressKeyPress = true; _replyTo = 0; PerformLayout(); Invalidate(); }
        };
        _input.GotFocus += (_, _) => Invalidate();
        _input.LostFocus += (_, _) => Invalidate();

        _searchBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = Calm.Raised2,
            ForeColor = Calm.Text1,
            Font = Theme.Small,
            PlaceholderText = I18n.T("Search feed… (Ctrl+F)", "Поиск по ленте… (Ctrl+F)"),
        };
        _searchBox.TextChanged += (_, _) =>
        {
            _search = _searchBox.Text.Trim();
            _layout.Clear();
            Invalidate();
        };
        _searchBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseSearch(); }
        };
        _searchBox.GotFocus += (_, _) => Invalidate();
        _searchBox.LostFocus += (_, _) => Invalidate();

        bool wasEmpty = true;
        _input.TextChanged += (_, _) =>
        {
            UpdateInputHeight();
            bool empty = _input.Text.Length == 0;
            // The quick-phrase chips come and go with the text. Also repaint the live limit hint.
            if (empty != wasEmpty) { wasEmpty = empty; PerformLayout(); Invalidate(); }
            else
            {
                Invalidate(Rectangle.Ceiling(RectangleF.Inflate(_sendRect, 3, 3)));
                Invalidate(Rectangle.Ceiling(_hintRect));
            }
        };

        Controls.AddRange(new Control[] { _input, _searchBox });
        UpdateTarget();

        _timer.Tick += (_, _) =>
        {
            Reload();
            if ((_flashSeq > 0 && DateTime.UtcNow > _flashUntil) || (_toastText.Length > 0 && DateTime.UtcNow > _toastUntil))
            {
                if (DateTime.UtcNow > _flashUntil) _flashSeq = 0;
                if (DateTime.UtcNow > _toastUntil) _toastText = "";
                Invalidate();
            }
        };
        _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); _timer.Dispose(); _toolTip.Dispose(); };
        Reload();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { Theme.ApplyDarkTitleBar(this); } catch { }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_switcherOpen && e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseTableSwitcher(); return; }
        if (e.KeyData == (Keys.Control | Keys.E) && _t is { IsOpen: true } taskTable)
        {
            e.SuppressKeyPress = true; EditOwnerTask(taskTable); return;
        }
        if (e.Control && e.KeyCode == Keys.F)
        {
            e.SuppressKeyPress = true;
            if (_view != CollabView.Chat) SetView(CollabView.Chat, true);
            _searchOpen = true; PerformLayout(); Invalidate();
            if (_searchBox.Visible) { _searchBox.Focus(); _searchBox.SelectAll(); }
        }
        else if (e.Control && e.KeyCode is Keys.D1 or Keys.D2 or Keys.D3 or Keys.NumPad1 or Keys.NumPad2 or Keys.NumPad3)
        {
            e.SuppressKeyPress = true;
            SetView(e.KeyCode is Keys.D1 or Keys.NumPad1 ? CollabView.Chat
                : e.KeyCode is Keys.D2 or Keys.NumPad2 ? CollabView.Tasks
                : CollabView.Decisions, true);
        }
        else if (e.KeyCode == Keys.Escape && !_searchBox.Focused)
        {
            if (_replyTo > 0) { _replyTo = 0; PerformLayout(); Invalidate(); }
            else if (_view != CollabView.Chat) SetView(CollabView.Chat, true);
            else if (!_sel.IsNone || _overlayOpen) { _overlayOpen = false; ClearSelection(); PerformLayout(); }
            else if (_taskFilter.Length > 0) ShowTaskInFeed("");
            else if (_memberFilter.Length > 0) { _memberFilter = ""; _layout.Clear(); Invalidate(); }
        }
    }

    internal void ShowTable(string id)
    {
        if (!string.IsNullOrEmpty(_tableId))
            _drafts[_tableId] = (_input.Text, _to, _replyTo);

        _tableId = id;
        _t = null;
        _lastPosts = -1;
        _hits.Clear(); _tips.Clear(); _postRects.Clear();
        _layout.Clear(); _opened.Clear(); _folded.Clear(); _openedSysGroups.Clear();
        _openedTasks.Clear(); _openedRightItems.Clear();
        _memberFilter = ""; _searchBox.Text = ""; _search = "";
        _unreadNew = 0; _hoveredSeq = -1; _flashSeq = 0;
        _stickToEnd = true; _scroll = float.MaxValue;
        _sel = CollabSel.None; _taskFilter = ""; _viewChosenByOwner = false; _viewAutoPhase = "";
        _nowIndex = 0; _overlayOpen = false; _searchOpen = false; _switcherOpen = false;
        ResetPartsOnTableSwitch();

        if (_drafts.TryGetValue(id, out var d))
        {
            _input.Text = d.Text; _to = d.To; _replyTo = d.ReplyTo;
        }
        else
        {
            _input.Text = ""; _to = ""; _replyTo = 0;
        }
        UpdateTarget();
        Reload();
        PerformLayout();
        Invalidate();
    }

    internal void SetTableForPreview(CollabTable t)
    {
        _timer.Stop();
        if (!string.IsNullOrEmpty(_tableId) && _tableId != t.Id)
            _drafts[_tableId] = (_input.Text, _to, _replyTo);
        bool switched = _tableId != t.Id;
        _t = t; _tableId = t.Id;
        _layout.Clear(); _hits.Clear(); _tips.Clear(); _postRects.Clear();
        if (switched)
        {
            _opened.Clear(); _folded.Clear(); _openedSysGroups.Clear();
            _openedTasks.Clear(); _openedRightItems.Clear();
            _memberFilter = ""; _searchBox.Text = ""; _search = "";
            _sel = CollabSel.None; _taskFilter = ""; _viewChosenByOwner = false; _viewAutoPhase = "";
            _nowIndex = 0; _overlayOpen = false; _searchOpen = false;
            ResetPartsOnTableSwitch();
            if (_drafts.TryGetValue(t.Id, out var d)) { _input.Text = d.Text; _to = d.To; _replyTo = d.ReplyTo; }
            else { _input.Text = ""; _to = ""; _replyTo = 0; }
            UpdateTarget();
        }
        _stickToEnd = true; _scroll = float.MaxValue;
        _lastPosts = t.Posts.Count;
        AutoSwitchView(t);
        Text = I18n.Format("Table #{0}", "Стол #{0}", t.Code) + " — " + Theme.ProductName;
        PerformLayout();
        Invalidate();
    }

    // Test hooks for UI verification (CollabTests.cs)
    internal void SetFilterForTest(string filter) { _filter = filter; Invalidate(); }
    internal void SetMemberFilterForTest(string handle) { _memberFilter = handle; Invalidate(); }
    internal void SetSearchForTest(string q) { _searchBox.Text = q; _search = q.Trim(); Invalidate(); }
    // #W5RY adapters: the old inspector «Tasks» tab is now the Tasks view; an expanded task is the selected task
    internal void SetInspectorTabForTest(string tab) { if (tab == "tasks") SetView(CollabView.Tasks, true); else ClearSelection(); Invalidate(); }
    internal void SetSidebarsForTest(bool leftCollapsed, bool rightCollapsed)
    {
        _leftCollapsed = leftCollapsed;
        _rightCollapsed = rightCollapsed;
        PerformLayout();
        Invalidate();
    }
    internal void SetGoalOpenForTest(bool open) { _goalOpen = open; PerformLayout(); Invalidate(); }
    internal void SetCollapseSystemForTest(bool collapse) { _collapseSystem = collapse; Invalidate(); }
    internal void SetExpandAllForTest(bool expand) { _expandAll = expand; _opened.Clear(); _folded.Clear(); _layout.Clear(); Invalidate(); }
    internal void SetReplyToForTest(int seq, string to = "") { _replyTo = seq; if (to.Length > 0) { _to = to; UpdateTarget(); } PerformLayout(); Invalidate(); }
    internal void SetDraftForTest(string text, string to = "", int replyTo = 0)
    {
        _input.Text = text;
        _to = to;
        _replyTo = replyTo;
        UpdateTarget();
        PerformLayout();
    }
    internal (string Text, string To, int ReplyTo, string TableId) GetDraftStateForTest() => (_input.Text, _to, _replyTo, _tableId);
    internal void HandleSendFailureForTest(string sentTableId, string savedText, string savedTo, int savedReply) =>
        RestoreFailedSend(sentTableId, savedText, savedTo, savedReply);
    internal void TogglePostFoldForTest(int seq) => TogglePostFold(seq);
    internal bool IsPostOpenForTest(int seq) => _expandAll ? !_folded.Contains(seq) : _opened.Contains(seq);
    internal void ScrollToPostForTest(int seq) => ScrollToPost(seq);
    internal bool IsSysGroupOpenForTest(int startSeq) => _openedSysGroups.Contains(startSeq);
    internal void ExpandTaskForTest(string taskId) { _openedTasks.Add(taskId); SelectItem("task", taskId); }
    internal List<NowItem> NowItemsForTest => _t == null ? new() : BuildNowItems(_t);
    internal RectangleF ViewBarRectForTest => _viewBarRect;
    internal float InputHeightForTest => _inputH;
    internal int VisibleFeedPostCountForTest => _t == null ? 0 : FilteredPosts(_t).Count;
    internal bool HasLoadedTableForTest => _t != null;
    internal RectangleF GetPostRectForTest(int seq) => _postRects.TryGetValue(seq, out var r) ? r : RectangleF.Empty;
    internal RectangleF FeedRectForTest => _feedRect;
    internal Color GetAgentColorForTest(string handle) => AgentColor(handle);
    internal void SetViewForTest(CollabView v, bool byOwner = true) => SetView(v, byOwner);
    internal void SelectForTest(string kind, string id) => SelectItem(kind, id);
    internal void ShowTaskInFeedForTest(string taskId) => ShowTaskInFeed(taskId);
    internal string TaskFilterForTest => _taskFilter;
    internal bool ViewChosenByOwnerForTest => _viewChosenByOwner;
    internal (RectangleF Rail, RectangleF CenterBody, RectangleF Inspector, bool RailCompact, bool InspectorOverlay) LayoutForTest
        => (_railRect, _centerBodyRect, _inspectorRect, _railCompact, _inspectorOverlay);
    // #GPXK: the feed column, the composer and what sits above it
    internal (float X, float W) FeedColumnForTest => (CenterX, CenterW);
    internal RectangleF ComposerRectForTest => _composerRect;
    internal RectangleF BannerRectForTest => _bannerRect;
    internal RectangleF ChipsRectForTest => _chipsRect;
    internal RectangleF SearchRectForTest => _searchRect;
    internal void OpenSearchForTest() { if (_view != CollabView.Chat) SetView(CollabView.Chat, true); _searchOpen = true; PerformLayout(); Invalidate(); }


    void Toast(string text)
    {
        _toastText = text;
        _toastUntil = DateTime.UtcNow.AddSeconds(2.5);
        Invalidate();
    }

    /// <summary>The «To» pill is painted inside the composer; its width follows the label, so re-layout the text box.</summary>
    void UpdateTarget() { PerformLayout(); Invalidate(); }

    void Reload()
    {
        var t = CollabStore.Find(_ctx.Config.LogDir, _tableId)
            ?? (string.IsNullOrEmpty(_tableId) ? CollabStore.LatestOpen(_ctx.Config.LogDir) : null);
        if (t == null)
        {
            if (_t != null) { _t = null; _lastPosts = -1; _hits.Clear(); _tips.Clear(); _postRects.Clear(); Invalidate(); }
            return;
        }
        bool switched = _t == null || t.Id != _t.Id;
        if (switched || t.UpdatedAt != _t!.UpdatedAt || t.Posts.Count != _t.Posts.Count || t.TaskRev != _t.TaskRev || t.IsOpen != _t.IsOpen)
        {
            int added = !switched && _lastPosts >= 0 ? Math.Max(0, t.Posts.Count - _lastPosts) : 0;
            _t = t; _tableId = t.Id;
            if (switched) _layout.Clear();
            AutoSwitchView(t);
            Text = I18n.Format("Table #{0}", "Стол #{0}", t.Code) + " — " + Theme.ProductName;
            if (added > 0)
            {
                if (_stickToEnd) { _scroll = float.MaxValue; _unreadNew = 0; }
                else _unreadNew += added;
            }
            else if (switched || _lastPosts < 0) _scroll = float.MaxValue;
            _lastPosts = t.Posts.Count;
            PerformLayout();
            Invalidate();
        }
    }

    void RestoreFailedSend(string sentTableId, string savedText, string savedTo, int savedReply)
    {
        if (string.Equals(_tableId, sentTableId, StringComparison.Ordinal))
        {
            // Never clobber new text the owner started typing while the request was in flight
            if (string.IsNullOrWhiteSpace(_input.Text))
            {
                _input.Text = savedText;
                if (_replyTo == 0) _replyTo = savedReply;
                if (string.IsNullOrEmpty(_to)) { _to = savedTo; UpdateTarget(); }
                PerformLayout();
                Invalidate();
            }
        }
        else if (!string.IsNullOrEmpty(sentTableId))
        {
            // Owner switched to another table: save the unsent text back to the original table's draft if empty
            if (!_drafts.TryGetValue(sentTableId, out var existing) || string.IsNullOrWhiteSpace(existing.Text))
                _drafts[sentTableId] = (savedText, savedTo, savedReply);
        }
    }

    async void Send()
    {
        var currentTable = _t;
        string text = _input.Text.Trim();
        if (text.Length == 0 || currentTable == null || !currentTable.IsOpen || currentTable.Id != _tableId) return;
        if (text.Length > OwnerPostLimit)
        {
            Toast(I18n.Format("Shorten the message to {0} characters", "Сократите сообщение до {0} знаков", OwnerPostLimit));
            _input.Focus(); return; // Never clear the draft, recipient or quoted post on a rejected send.
        }
        string sentTableId = currentTable.Id;
        string savedText = text;
        int savedReply = _replyTo;
        string savedTo = _to;
        _input.Text = "";
        _replyTo = 0;
        _drafts[sentTableId] = ("", _to, 0);
        PerformLayout();

        var payload = new Dictionary<string, object> { ["table"] = sentTableId, ["text"] = savedText };
        if (savedTo.Length > 0) payload["to"] = savedTo;
        if (savedReply > 0) payload["replyTo"] = savedReply;

        var (ok, err, _) = await _ctx.CollabCallAsync("post", payload);
        if (!ok)
        {
            RestoreFailedSend(sentTableId, savedText, savedTo, savedReply);
            MessageBox.Show(this, err, I18n.T("Message", "Сообщение"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        if (string.Equals(_tableId, sentTableId, StringComparison.Ordinal))
        {
            _stickToEnd = true;
            _unreadNew = 0;
            Reload();
        }
    }

    async void Act(string route, object body)
    {
        var (ok, err, _) = await _ctx.CollabCallAsync(route, body);
        if (!ok) MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Reload();
    }

    static string ReopenTip => I18n.T(
        "Open the table again: the earlier agents are marked retired, new chats take their seats and finish the work",
        "Открыть стол заново: прежние агенты отмечаются выбывшими, новые чаты занимают их места и доделывают работу");

    void EditOwnerTask(CollabTable t)
    {
        if (t.Id != _tableId || !_ctx.EditCollabTask(t, this)) return;
        Reload();
        Toast(I18n.T("Task updated", "Задача обновлена"));
    }

    // The prefilled editor is the confirmation step; it also allows keeping the task as is.
    void ConfirmReopen(CollabTable t)
    {
        if (t.Id != _tableId || !_ctx.ReopenWithTask(t, this)) return;
        Reload();
        Toast(I18n.T("The table is open again", "Стол открыт заново"));
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_input == null || _searchBox == null) return;
        ComputeFrame();
        bool open = ComposerVisible;
        if (_input.Visible != open) _input.Visible = open;
        if (open)
        {
            // The native text box sits inside the painted rounded field, between the «To» pill and the round ➤
            int lh1 = TextRenderer.MeasureText("Ag", _input.Font).Height;
            int pad = (int)Math.Max(8, (ComposerMinH - lh1) / 2f);
            int ix = (int)Math.Ceiling(_targetRect.Right + 10), right = (int)_sendRect.X - 8;
            // A native control is drawn above the painted frame: under the slide-over column keep it out of the panel and dimmed
            bool dim = InspectorOverlayVisible && !_inspectorRect.IsEmpty;
            _inputDimmed = dim;
            if (dim) right = Math.Min(right, (int)_inspectorRect.X - 4);
            var back = dim ? Theme.Composite(Color.FromArgb(110, Calm.Side), InputFill) : InputFill;
            var fore = dim ? Theme.Composite(Color.FromArgb(110, Calm.Side), Calm.Text1) : Calm.Text1;
            if (_input.BackColor != back) _input.BackColor = back;
            if (_input.ForeColor != fore) _input.ForeColor = fore;
            _input.Bounds = new Rectangle(ix, (int)_composerRect.Y + pad, Math.Max(20, right - ix), Math.Max(lh1, (int)_composerRect.Height - 2 * pad));
        }

        bool search = !_searchRect.IsEmpty && _t != null && !(InspectorOverlayVisible && _searchRect.IntersectsWith(_inspectorRect));
        if (_searchBox.Visible != search) _searchBox.Visible = search;
        if (search)
            _searchBox.Bounds = new Rectangle((int)_searchRect.X + 32, (int)(_searchRect.Y + (_searchRect.Height - 17) / 2f),
                Math.Max(40, (int)_searchRect.Width - 62), 17);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_input != null) UpdateInputHeight();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _mouse = e.Location;
        Cursor = _hits.Any(h => h.Rect.Contains(_mouse)) ? Cursors.Hand : Cursors.Default;
        string? tip = _tips.LastOrDefault(t => t.Rect.Contains(_mouse)).Tip;
        if (tip != _lastTip) { _lastTip = tip; _toolTip.SetToolTip(this, tip); }
        int prevHover = _hoveredSeq;
        _hoveredSeq = -1;
        if (_feedRect.Contains(_mouse))
        {
            foreach (var kv in _postRects)
                if (kv.Value.Contains(_mouse)) { _hoveredSeq = kv.Key; break; }
        }
        if (prevHover != _hoveredSeq || _hits.Count > 0) Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = new(-1, -1);
        _hoveredSeq = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var hit = _hits.LastOrDefault(h => h.Rect.Contains(e.Location));
        hit.Click?.Invoke();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        float delta = e.Delta / 120f * 64f;
        var at = e.Location;
        bool handled = false;
        if (WheelTableSwitcher(at, delta)) return;
        if (!_inspectorRect.IsEmpty && _inspectorRect.Contains(at)) WheelInspector(delta, ref handled);
        else if (!_railRect.IsEmpty && _railRect.Contains(at)) WheelRail(delta, ref handled);
        else if (_view == CollabView.Chat && _feedRect.Contains(at))
        {
            _scroll = Math.Clamp(_scroll - delta, 0, Math.Max(0, _feedH - _viewH));
            _stickToEnd = _scroll >= _feedH - _viewH - 8;
            if (_stickToEnd) _unreadNew = 0;
            handled = true;
        }
        else if (_centerBodyRect.Contains(at))
        {
            if (_view == CollabView.Tasks) WheelBoard(delta, ref handled);
            else if (_view == CollabView.Decisions) WheelDecisions(delta, ref handled);
        }
        if (handled) Invalidate();
    }


    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        _hits.Clear(); _tips.Clear(); _postRects.Clear();
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        var whole = new RectangleF(0, 0, ClientSize.Width, ClientSize.Height);
        using (var bg = new SolidBrush(Calm.Side)) g.FillRectangle(bg, whole);

        var t = _t;
        if (t == null)
        {
            Theme.DrawText(g,
                I18n.T(
                    "Table not found. Its retention period may have ended. Check Past tables.",
                    "Стол не найден. Проверьте раздел «Прошлые столы»: срок хранения мог истечь."),
                Theme.Body, Calm.Text2, whole, StringAlignment.Center);
            return;
        }

        // #GPXK frame: [rail | header · feed (or the board / all options over it) · banner · composer | right column]
        ComputeFrame();
        // The slide-over column opened or closed since the last layout (a selection does not re-layout): re-place the text box
        bool dimInput = InspectorOverlayVisible && !_inspectorRect.IsEmpty;
        if (dimInput != _inputDimmed && IsHandleCreated) { _inputDimmed = dimInput; BeginInvoke(new Action(PerformLayout)); }
        // #GPXK v3: the chat lives in one rounded panel, a tone lighter than the window and the side columns
        Theme.FillRound(g, _panelRect, 20, Calm.Main);
        using (var col = new SolidBrush(Calm.Side))
        {
            if (!_railRect.IsEmpty) g.FillRectangle(col, _railRect);
            if (InspectorDocked && !_inspectorRect.IsEmpty) g.FillRectangle(col, _inspectorRect);
        }
        PaintHeader(g, t);

        _feedRect = RectangleF.Empty;
        switch (_view)
        {
            case CollabView.Tasks:
                PaintOverlayBar(g, t, _viewBarRect);
                PaintBoard(g, t, _centerBodyRect);
                break;
            case CollabView.Decisions:
                PaintOverlayBar(g, t, _viewBarRect);
                PaintDecisions(g, t, _centerBodyRect);
                break;
            default:
                PaintCenter(g, t, _centerBodyRect);
                PaintFilterBar(g, t, _filterBarRect);
                break;
        }
        PaintOwnerBanner(g, _bannerRect);
        PaintComposer(g, t);

        if (!_railRect.IsEmpty) PaintRail(g, t, _railRect, _railCompact);
        if (InspectorDocked && !_inspectorRect.IsEmpty) PaintInspector(g, t, _inspectorRect);
        else if (InspectorOverlayVisible && !_inspectorRect.IsEmpty)
        {
            // The right column slides over the center: dim the rest (a click there closes it), then the column itself
            using (var dim = new SolidBrush(Color.FromArgb(110, Calm.Side))) g.FillRectangle(dim, _centerRect);
            _hits.Add((_centerRect, () => { _overlayOpen = false; ClearSelection(); PerformLayout(); Invalidate(); }));
            Theme.DrawShadow(g, _inspectorRect, 0, 10, 110, 0f);
            using (var col = new SolidBrush(Calm.Side)) g.FillRectangle(col, _inspectorRect);
            _hits.Add((_inspectorRect, () => { }));
            PaintInspector(g, t, _inspectorRect);
        }
        PaintTableSwitcher(g);
        PaintToast(g);
    }

    void PaintToast(Graphics g)
    {
        if (_toastText.Length == 0 || DateTime.UtcNow > _toastUntil) return;
        float tw = Theme.MeasureChipWidth(g, _toastText, Theme.SmallStrong) + 22;
        var area = _centerBodyRect.IsEmpty ? new RectangleF(0, BodyTop, ClientSize.Width, 40) : _centerBodyRect;
        var tr = new RectangleF(CenterX + (CenterW - tw) / 2f, area.Y + 12, tw, 28);
        Theme.FillRound(g, tr, 14, Theme.Composite(Theme.WithAlpha(Theme.Success, 210), Calm.Main));
        Theme.DrawText(g, _toastText, Theme.SmallStrong, Calm.Side, tr, StringAlignment.Center);
    }


    void Export(CollabTable t)
    {
        using var dlg = new SaveFileDialog
        {
            FileName = $"table-{t.Code}.md",
            Filter = "Markdown (*.md)|*.md|" + I18n.T("All files", "Все файлы") + " (*.*)|*.*",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dlg.FileName, t.ToMarkdown(), System.Text.Encoding.UTF8); Toast(I18n.T("Exported to Markdown", "Сохранено в Markdown")); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }


    /// <summary>Renders the window into a bitmap without showing it (UI tests, previews).</summary>
    internal Bitmap RenderForPreview() => RenderForPreview(1320, 860);

    /// <summary>Paints the window into a bitmap whose DPI is <paramref name="dpi"/>: fonts (in points) grow as on a 125%/150% screen
    /// while the layout (in pixels, AutoScaleMode.None) stays — the case where text used to be clipped. Native text boxes are not drawn.</summary>
    internal Bitmap RenderAtDpiForPreview(int width, int height, float dpi)
    {
        RenderForPreview(width, height).Dispose();
        var bmp = new Bitmap(width, height);
        bmp.SetResolution(dpi, dpi);
        _measureScale = dpi / 96f;
        // Twice: the first pass measures at this DPI (tab widths, wrapped lines), the second paints with those measures
        for (int pass = 0; pass < 2; pass++)
        {
            _layout.Clear();
            ComputeFrame();
            using var g = Graphics.FromImage(bmp);
            g.Clear(Calm.Side);
            OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, width, height)));
        }
        _measureScale = 1f;
        _layout.Clear();
        return bmp;
    }

    internal Bitmap RenderForPreview(int width, int height)
    {
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(width, height);
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-4000, -4000);
        ShowInTaskbar = false;
        Opacity = 0;
        if (!Visible) Show();
        PerformLayout();
        Application.DoEvents();
        var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
        DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        return bmp;
    }
}

/// <summary>Center view of the table window (#W5RY): chat feed, task board, ideas/decisions/summary.</summary>
internal enum CollabView { Chat, Tasks, Decisions }

/// <summary>What the context inspector shows: Kind "" (Overview) | task | member | post | option, with its id.</summary>
internal readonly record struct CollabSel(string Kind, string Id)
{
    public static readonly CollabSel None = new("", "");
    public bool IsNone => string.IsNullOrEmpty(Kind);
    public bool Is(string kind, string id) => Kind == kind && string.Equals(Id, id, StringComparison.OrdinalIgnoreCase);
}
