namespace ZeroIDE.Mcp;

// Windows of the collaboration table (docs/COLLAB_MODE.md §6): turning the mode on (what it is, two kinds of table,
// the token warning), «New table» (kind of table, task, scenario, ideas, members, budget) and a text box for the
// owner's own decision. Drawn like CreateTokenDialog: graphite + indigo, the table's own colour is teal.

/// <summary>A row of options, one picked; arrows move the pick.</summary>
internal sealed class CollabSegment : Control
{
    readonly string[] _items;
    int _selected, _hover = -1;
    public event EventHandler? Changed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            int v = Math.Clamp(value, 0, _items.Length - 1);
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
    public CollabSegment(params string[] items)
    {
        _items = items;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; Cursor = Cursors.Hand; BackColor = Theme.Bg1;
        AccessibleRole = AccessibleRole.PageTabList;
    }
    RectangleF Cell(int i) { float w = (Width - 6f) / _items.Length; return new RectangleF(3f + i * w, 3f, w, Height - 6f); }
    int HitIndex(Point p) { for (int i = 0; i < _items.Length; i++) if (Cell(i).Contains(p)) return i; return -1; }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = HitIndex(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); int h = HitIndex(e.Location); if (h >= 0) SelectedIndex = h; }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left) SelectedIndex--;
        else if (e.KeyCode == Keys.Right) SelectedIndex++;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        g.Clear(BackColor);
        var r = new RectangleF(.5f, .5f, Width - 1f, Height - 1f);
        Theme.FillRound(g, r, Theme.RadiusControl, Theme.Surface);
        Theme.StrokeRound(g, r, Theme.RadiusControl, Focused ? Theme.WithAlpha(Theme.Teal, 150) : Theme.BorderStrong);
        for (int i = 0; i < _items.Length; i++)
        {
            var c = Cell(i);
            bool sel = i == _selected;
            if (sel)
            {
                Theme.FillRound(g, c, Theme.RadiusControl - 2, Theme.Composite(Theme.WithAlpha(Theme.Teal, 40), Theme.Surface));
                Theme.StrokeRound(g, c, Theme.RadiusControl - 2, Theme.WithAlpha(Theme.Teal, 170));
            }
            else if (i == _hover) Theme.FillRound(g, c, Theme.RadiusControl - 2, Theme.SurfaceRaised);
            Theme.DrawText(g, _items[i], sel ? Theme.SmallStrong : Theme.Small, sel ? Theme.TextPrimary : Theme.TextSecondary,
                RectangleF.Inflate(c, -4, 0), StringAlignment.Center);
        }
    }
}

/// <summary>A text link that behaves like a button (Tab, Enter): «More» in the «New table» window.</summary>
internal sealed class CollabLink : Button
{
    bool _hover;
    readonly IconKind? _icon;
    public CollabLink(IconKind? icon = null)
    {
        _icon = icon;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; BackColor = Theme.Bg1; Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        g.Clear(BackColor);
        if (_icon.HasValue)
            Theme.DrawButton(g, new RectangleF(.5f, .5f, Width - 1f, Height - 1f), Text, ButtonKind.Secondary,
                !Enabled ? ButtonState.Disabled : _hover ? ButtonState.Hover : ButtonState.Normal, Theme.SmallStrong, icon: _icon);
        else Theme.DrawText(g, Text, Theme.SmallStrong, !Enabled ? Theme.TextDisabled : _hover ? Theme.AccentHover : Theme.AccentText,
            new RectangleF(2, 0, Width - 4, Height));
        if (Focused && ShowFocusCues) Theme.StrokeRound(g, new RectangleF(.5f, .5f, Width - 1f, Height - 1f), 5, Theme.AccentText);
    }
}

/// <summary>A big pickable card: icon, title, two or three lines of description and the phases it goes through.</summary>
internal sealed class CollabModeCard : Button
{
    bool _selected, _hover;
    readonly string _desc, _flow;
    readonly IconKind _icon;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }
    public CollabModeCard(string title, string desc, string flow, IconKind icon)
    {
        Text = title; _desc = desc; _flow = flow; _icon = icon;
        AccessibleName = title + ". " + desc; AccessibleRole = AccessibleRole.RadioButton;
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; BackColor = Theme.Bg1; ForeColor = Theme.TextPrimary;
        Cursor = Cursors.Hand; UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        g.Clear(Theme.Bg1);
        var r = new RectangleF(.5f, .5f, Width - 1f, Height - 1f);
        Theme.FillRound(g, r, Theme.RadiusCard, _selected
            ? Theme.Composite(Theme.WithAlpha(Theme.Teal, 26), Theme.Bg1)
            : _hover ? Theme.SurfaceRaised : Theme.Surface);
        Theme.StrokeRound(g, r, Theme.RadiusCard, _selected ? Theme.Teal : _hover ? Theme.BorderStrong : Theme.Border, _selected ? 1.5f : 1f);
        Theme.DrawIconTile(g, new RectangleF(14, 14, 32, 32), _icon, _selected ? Theme.Teal : Theme.TextSecondary, 17);
        Theme.DrawText(g, Text, Theme.BodyStrong, _selected ? Theme.TextPrimary : Theme.TextSecondary, new RectangleF(56, 13, Width - 90, 22));
        Theme.DrawText(g, _flow, Theme.Small, _selected ? Theme.WithAlpha(Theme.Teal, 230) : Theme.TextTertiary, new RectangleF(56, 33, Width - 70, 18));
        Theme.DrawText(g, _desc, Theme.Small, Theme.TextSecondary, new RectangleF(14, 56, Width - 28, Height - 64), vertical: StringAlignment.Near, wrap: true);
        var mark = new RectangleF(Width - 32, 16, 18, 18);
        if (_selected) { Theme.FillRound(g, mark, 9, Theme.Teal); Theme.DrawIcon(g, IconKind.Check, RectangleF.Inflate(mark, -4, -4), Theme.Bg1, 2.2f); }
        else Theme.StrokeRound(g, mark, 9, Theme.BorderStrong, 1.4f);
        if (Focused && ShowFocusCues) Theme.StrokeRound(g, RectangleF.Inflate(r, -3, -3), Theme.RadiusCard - 3, Theme.AccentText);
    }
}

/// <summary>A multi-line text field in the frame AccessInputFrame draws.</summary>
internal sealed class CollabTextArea : UserControl
{
    public TextBox Editor { get; } = new() { Multiline = true, ScrollBars = ScrollBars.None, AcceptsReturn = true, WordWrap = true };
    public CollabTextArea(string placeholder)
    {
        DoubleBuffered = true; BackColor = Theme.Bg1; Cursor = Cursors.IBeam; TabStop = false;
        Editor.BorderStyle = BorderStyle.None; Editor.BackColor = Theme.Surface; Editor.ForeColor = Theme.TextPrimary; Editor.Font = Theme.Body;
        Editor.PlaceholderText = placeholder; Editor.TabIndex = 0;
        Editor.Enter += (_, _) => Invalidate(); Editor.Leave += (_, _) => Invalidate();
        Controls.Add(Editor);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Editor.Focus(); }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Editor.Bounds = new Rectangle(14, 10, Math.Max(20, Width - 24), Math.Max(20, Height - 20));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        g.Clear(BackColor);
        var r = new RectangleF(.5f, .5f, Width - 1f, Height - 1f);
        Theme.FillRound(g, r, Theme.RadiusControl, Theme.Surface);
        Theme.StrokeRound(g, r, Theme.RadiusControl, Editor.Focused ? Theme.Accent : Theme.BorderStrong, Editor.Focused ? 1.5f : 1f);
    }
}

/// <summary>Base of the collaboration windows: borderless, dragged by the header, drawn on a graphite background.</summary>
internal abstract class CollabDialogBase : Form
{
    protected CollabDialogBase(string windowTitle, int width, int height, bool topMost = true)
    {
        Theme.ApplyLogo(this);
        Text = windowTitle + " — " + Theme.ProductName;
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false; MinimizeBox = false;
        ShowInTaskbar = true; TopMost = topMost; KeyPreview = true;
        ClientSize = new Size(width, height); DoubleBuffered = true; AutoScaleMode = AutoScaleMode.None;
        Theme.StyleForm(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        var close = new AccessActionButton(ButtonKind.Subtle, IconKind.Close)
        {
            AccessibleName = I18n.T("Close", "Закрыть"), DialogResult = DialogResult.Cancel, TabIndex = 90
        };
        close.Click += (_, _) => Close();
        Controls.Add(close);
        CloseButton = close;
        Resize += (_, _) => close.Bounds = new Rectangle(ClientSize.Width - 72, 18, 44, 44);
        close.Bounds = new Rectangle(ClientSize.Width - 72, 18, 44, 44);
    }
    protected AccessActionButton CloseButton { get; }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); AccessDialogDrawing.RoundWindow(this); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && e.Y < 88) AccessDialogDrawing.Drag(Handle);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        g.Clear(Theme.Bg1);
        PaintBody(g);
        AccessDialogDrawing.Border(g, ClientRectangle);
    }
    protected abstract void PaintBody(Graphics g);

    /// <summary>The header of AccessDialogDrawing, with the tile in the table's teal.</summary>
    protected void TableHeader(Graphics g, string title, string subtitle)
    {
        Theme.FillRound(g, new RectangleF(28, 24, 40, 40), 10, Theme.WithAlpha(Theme.Teal, 38));
        Theme.DrawIcon(g, IconKind.Table, new RectangleF(37, 33, 22, 22), Theme.Teal, 1.7f);
        Theme.DrawText(g, title, Theme.Display, Theme.TextPrimary, new RectangleF(84, 19, ClientSize.Width - 170, 32));
        Theme.DrawText(g, subtitle, Theme.Small, Theme.TextSecondary, new RectangleF(84, 52, ClientSize.Width - 170, 32),
            vertical: StringAlignment.Near, wrap: true);
        using var p = new Pen(Theme.Divider);
        g.DrawLine(p, 28, 92, ClientSize.Width - 28, 92);
    }

    /// <summary>Renders the window into a bitmap without showing it (UI tests, previews).</summary>
    internal Bitmap RenderForPreview()
    {
        StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); ShowInTaskbar = false; TopMost = false; Opacity = 0;
        if (!Visible) Show();
        Application.DoEvents();
        var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
        DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        return bmp;
    }
}

/// <summary>Turning the collaboration mode on: what it is, the two kinds of table, when it pays off, the token warning.</summary>
internal sealed class CollabTurnOnDialog : CollabDialogBase
{
    public CollabTurnOnDialog() : base(I18n.T("Collaboration mode", "Режим совместной работы"), 680, 716)
    {
        var cancel = new AccessActionButton(ButtonKind.Secondary)
        {
            Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel, Bounds = new Rectangle(352, 648, 124, 44), TabIndex = 1
        };
        var ok = new AccessActionButton(ButtonKind.Primary)
        {
            Text = I18n.T("Turn on", "Включить"), DialogResult = DialogResult.OK, Bounds = new Rectangle(488, 648, 164, 44), TabIndex = 0
        };
        Controls.Add(cancel); Controls.Add(ok);
        AcceptButton = ok; CancelButton = cancel;
        Shown += (_, _) => ok.Focus();
    }

    protected override void PaintBody(Graphics g)
    {
        int W = ClientSize.Width;
        TableHeader(g, I18n.T("Collaboration mode (beta)", "Режим совместной работы (бета)"),
            I18n.T("Several AI chats share one task.", "Несколько ИИ-чатов решают одну задачу."));
        var body = Theme.Small;
        AccessDialogDrawing.Label(g, I18n.T("What it is", "Что это"), 28, 106, W - 56);
        Theme.DrawText(g, I18n.T(
            "ZeroIDE guides the discussion. The chats divide the work, share progress and see new messages as they work. No chat is in charge.",
            "ZeroIDE ведёт обсуждение по этапам. Чаты на равных делят работу, обмениваются результатами и видят новые сообщения в ходе работы."),
            body, Theme.TextSecondary, new RectangleF(28, 130, W - 56, 60), vertical: StringAlignment.Near, wrap: true);

        AccessDialogDrawing.Label(g, I18n.T("Two kinds of table, picked when you create one", "Два вида стола — выбираются при создании"), 28, 200, W - 56);
        float cw = (W - 56 - 16) / 2f;
        void Kind(float x, IconKind icon, string title, string flow, string text)
        {
            var r = new RectangleF(x, 228, cw, 132);
            Theme.FillRound(g, r, Theme.RadiusCard, Theme.Surface); Theme.StrokeRound(g, r, Theme.RadiusCard, Theme.Border);
            Theme.DrawIconTile(g, new RectangleF(r.X + 14, r.Y + 14, 30, 30), icon, Theme.Teal, 16);
            Theme.DrawText(g, title, Theme.BodyStrong, Theme.TextPrimary, new RectangleF(r.X + 54, r.Y + 12, r.Width - 64, 20));
            Theme.DrawText(g, flow, Theme.Caption, Theme.WithAlpha(Theme.Teal, 230), new RectangleF(r.X + 54, r.Y + 32, r.Width - 64, 21));
            Theme.DrawText(g, text, body, Theme.TextSecondary, new RectangleF(r.X + 14, r.Y + 56, r.Width - 28, r.Height - 64),
                vertical: StringAlignment.Near, wrap: true);
        }
        Kind(28, IconKind.Lightbulb, I18n.T("Joint solution", "Общее решение"), I18n.T("Ideas → vote → review", "Идеи → выбор → проверка"),
            I18n.T("Compare approaches, vote and review each other’s work.", "Чаты выбирают лучший подход и проверяют работу друг друга."));
        Kind(28 + cw + 16, IconKind.Sliders, I18n.T("Split work", "Раздельная работа"), I18n.T("Split → work → summary", "План → работа → итог"),
            I18n.T("Each chat handles its own part. No voting or peer review.", "Каждый делает свою часть без голосования и взаимной проверки."));

        float hw = (W - 56 - 16) / 2f;
        AccessDialogDrawing.Label(g, I18n.T("When it pays off", "Когда полезно"), 28, 374, hw);
        AccessDialogDrawing.Label(g, I18n.T("When it is not needed", "Когда не нужно"), 28 + hw + 16, 374, hw);
        Theme.DrawText(g, I18n.T("•  comparing approaches\n•  independent review\n•  tasks with several parts",
            "•  сравнить подходы\n•  получить второе мнение\n•  разделить большую задачу"),
            body, Theme.TextSecondary, new RectangleF(28, 398, hw, 64), vertical: StringAlignment.Near, wrap: true);
        Theme.DrawText(g, I18n.T("•  a simple question\n•  a small fix one chat can handle", "•  простой вопрос\n•  небольшая правка для одного чата"),
            body, Theme.TextSecondary, new RectangleF(28 + hw + 16, 398, hw, 64), vertical: StringAlignment.Near, wrap: true);

        var warn = new RectangleF(28, 476, W - 56, 100);
        Theme.FillRound(g, warn, Theme.RadiusCard, Theme.Composite(Theme.WarningSubtle, Theme.Bg1));
        Theme.StrokeRound(g, warn, Theme.RadiusCard, Theme.WithAlpha(Theme.Warning, 110));
        Theme.DrawIcon(g, IconKind.Warning, new RectangleF(warn.X + 16, warn.Y + 16, 20, 20), Theme.Warning, 1.8f);
        Theme.DrawText(g, I18n.T("More tokens and time", "Больше токенов и времени"), Theme.BodyStrong, Theme.WarningText,
            new RectangleF(warn.X + 46, warn.Y + 14, warn.Width - 60, 22));
        Theme.DrawText(g, I18n.T(
            "Joint review can improve results on complex tasks. It uses more tokens and can take 2–3 times as long. The estimate excludes reasoning tokens.",
            "На больших и сложных задачах качество может вырасти. Нужно больше токенов и в 2–3 раза больше времени. Оценка не учитывает токены рассуждения."),
            body, Theme.TextSecondary, new RectangleF(warn.X + 46, warn.Y + 38, warn.Width - 62, 58), vertical: StringAlignment.Near, wrap: true);

        AccessDialogDrawing.Label(g, I18n.T("What changes", "Что изменится"), 28, 588, W - 56);
        Theme.DrawText(g, I18n.T("A tray button appears. The table tool is allowed until you turn the mode off.",
            "В трее появится кнопка стола. Инструмент разрешён, пока режим включён."),
            body, Theme.TextSecondary, new RectangleF(28, 610, 316, 60), vertical: StringAlignment.Near, wrap: true);
    }
}

/// <summary>«New table»: the kind of table, the task (optional), scenario, ideas, members, rounds and an optional budget.</summary>
internal sealed partial class CollabNewTableDialog : CollabDialogBase
{
    public CollabCreateRequest? Result { get; private set; }

    // Scroll just the form fields on short displays; Close, history and Create stay in reach.
    sealed class FieldsPanel : Panel { internal FieldsPanel() { DoubleBuffered = true; ResizeRedraw = true; } }
    readonly Panel _viewport = new() { AutoScroll = true, TabIndex = 0, BackColor = Theme.Bg1 };
    readonly FieldsPanel _fields = new() { BackColor = Theme.Bg1 };
    readonly TrayContext? _ctx;
    readonly CollabModeCard _solve, _split;
    readonly CollabTaskEditor _task;
    readonly CollabLink _history;
    bool _expanded, _posting, _layingOut;
    internal string JoinPhrase { get; private set; } = "";
    readonly CollabSegment _scenario, _ideas, _members, _rounds;
    readonly AccessInputFrame _maxPosts, _maxMinutes;
    readonly AccessActionButton _cancel, _create;
    readonly CollabLink _more;
    bool _isSplit, _showMore;
    float _layoutY;

    static readonly string[] ScenarioKeys = { "discuss", "full", "work" };
    static readonly string[] IdeaKeys = { "brief", "full", "lead", "skip" };

    public CollabNewTableDialog(TrayContext? ctx = null) : base(I18n.T("New table", "Новый стол"), 750, 872, topMost: false)
    {
        _ctx = ctx;
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(656, 492);
        ClientSize = new Size(Math.Min(750, screen.Width - 32), Math.Min(872, screen.Height - 32));
        _history = new CollabLink(IconKind.History) { Text = I18n.T("Past tables", "Прошлые столы"), TabIndex = 12 };
        _solve = new CollabModeCard(I18n.T("Joint solution", "Общее решение"),
            I18n.T("Each chat offers its approach; the table argues, votes for the best and then works on it together, with reviews.",
                "Каждый чат предлагает свой подход; стол спорит, голосует за лучший и затем вместе работает над ним, с ревью."),
            I18n.T("ideas → argument → vote → work", "идеи → спор → голосование → работа"), IconKind.Lightbulb) { TabIndex = 0 };
        _split = new CollabModeCard(I18n.T("Split work", "Раздельная работа"),
            I18n.T("The chats split the task into parts and agree who does what. Each does its part its own way — no votes, no reviews.",
                "Чаты делят задачу на части и договариваются, кто что делает. Каждый делает свою часть по-своему — без голосований и ревью."),
            I18n.T("split → everyone does a part → summary", "делёж → каждый свою часть → итог"), IconKind.Sliders) { TabIndex = 1 };
        _solve.Click += (_, _) => SetMode(false);
        _split.Click += (_, _) => SetMode(true);
        _task = new CollabTaskEditor(ctx?.Config.LogDir ?? "") { TabIndex = 2 };
        _task.ExpandRequested += ToggleEditor;
        _scenario = new CollabSegment(I18n.T("Discussion only", "Только обсуждение"), I18n.T("Discussion + work", "Обсуждение + работа"),
            I18n.T("Straight to work", "Сразу к работе")) { TabIndex = 3, SelectedIndex = 1 };
        _ideas = new CollabSegment(I18n.T("Short theses", "Тезисы"), I18n.T("Full solutions", "Полные решения"),
            I18n.T("One draft", "Черновик одного"), I18n.T("No ideas", "Без идей")) { TabIndex = 4 };
        _members = new CollabSegment(I18n.T("don't know", "не знаю"), "2", "3", "4", "5") { TabIndex = 5 };
        _rounds = new CollabSegment("1", "2", "3") { TabIndex = 6, SelectedIndex = 1 };
        _ideas.Changed += (_, _) => _fields.Invalidate();
        _members.Changed += (_, _) => _fields.Invalidate();
        _scenario.Changed += (_, _) => Relayout();
        _maxPosts = new AccessInputFrame(I18n.T("posts", "сообщ.")) { TabIndex = 8 };
        _maxMinutes = new AccessInputFrame(I18n.T("min", "мин")) { TabIndex = 9 };
        _more = new CollabLink { TabIndex = 7 };
        _more.Click += (_, _) =>
        {
            _showMore = !_showMore; Relayout();
            if (_showMore) _viewport.AutoScrollPosition = new Point(0, _fields.Height);
        };
        _cancel = new AccessActionButton(ButtonKind.Secondary) { Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel, TabIndex = 11 };
        _create = new AccessActionButton(ButtonKind.Primary) { Text = I18n.T("Create and copy the phrase", "Создать и скопировать фразу"), TabIndex = 10 };
        _create.Click += (_, _) => Submit();
        _history.Click += (_, _) => { if (!_posting && !_task.Busy) DialogResult = DialogResult.Retry; };
        _task.HeightChanged += () => { if (!_expanded) Relayout(); };
        _fields.Controls.AddRange(new Control[] { _solve, _split, _task, _scenario, _ideas, _members, _rounds, _more, _maxPosts, _maxMinutes });
        _fields.Paint += (_, e) => PaintFields(e.Graphics);
        _viewport.Controls.Add(_fields);
        DarkScroll.Apply(_viewport);
        Controls.AddRange(new Control[] { _viewport, _history, _draftBar, _cancel, _create });
        Resize += (_, _) => Relayout();
        AcceptButton = null; // Enter writes new lines in the task
        CancelButton = _cancel;
        SetMode(false);
        InitDraft();
        Shown += (_, _) => _task.Editor.Focus();
    }

    internal bool IsSplitForTest => _isSplit;
    internal CollabTaskEditor TaskFieldForTest => _task;
    internal void SetForTest(bool split, string task, int members, int scenario = 1, int ideas = 0)
    {
        SetMode(split); _task.Editor.Text = task; _members.SelectedIndex = members; _scenario.SelectedIndex = scenario; _ideas.SelectedIndex = ideas;
    }
    internal CollabCreateRequest BuildForTest() => Build();

    void SetMode(bool split) { _isSplit = split; _solve.Selected = !split; _split.Selected = split; Relayout(); }

    bool ShowIdeas => !_isSplit && ScenarioKeys[_scenario.SelectedIndex] != "work";
    bool ShowRounds => !_isSplit && ScenarioKeys[_scenario.SelectedIndex] != "work";

    // Keep the very same editor (selection, undo, staged files) when moving between the
    // overview and the full window. A short screen needs only the inner scrollbar.
    internal void ToggleEditor()
    {
        var box = _task.Editor;
        int start = box.SelectionStart, length = box.SelectionLength;
        _expanded = !_expanded;
        _task.SetExpanded(_expanded);
        _viewport.AutoScrollPosition = Point.Empty;
        Relayout();
        // Focus can select all when a native edit control is reached from a button.
        box.Focus();
        box.Select(start, length);
        box.ScrollToCaret();
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x84 || m.Result != (IntPtr)1 || WindowState != FormWindowState.Normal) return; // WM_NCHITTEST, HTCLIENT
        var p = PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
        bool left = p.X < 7, right = p.X >= ClientSize.Width - 7;
        bool top = p.Y < 7, bottom = p.Y >= ClientSize.Height - 7;
        // The outer 7 px of the frameless window use the native Windows resize loop.
        m.Result = (IntPtr)(top ? (left ? 13 : right ? 14 : 12) : bottom ? (left ? 16 : right ? 17 : 15) : left ? 10 : right ? 11 : 1);
    }

    void Relayout()
    {
        if (_layingOut) return;
        _layingOut = true;
        _viewport.SuspendLayout(); _fields.SuspendLayout();
        try { PositionFields(); }
        finally
        {
            _fields.ResumeLayout(); _viewport.ResumeLayout();
            _layingOut = false; _fields.Invalidate(); Invalidate();
        }
    }

    void PositionFields()
    {
        int W = ClientSize.Width, h = ClientSize.Height;
        _history.Bounds = new Rectangle(W - 260, 12, 178, 38);
        int bar = PlaceDraftBar(W);
        _viewport.Bounds = new Rectangle(8, 96 + bar, W - 16, h - 186 - bar);
        _cancel.Bounds = new Rectangle(W - 28 - 268 - 12 - 114, h - 68, 114, 44);
        _create.Bounds = new Rectangle(W - 28 - 268, h - 68, 268, 44);
        int x = 20, width = _viewport.Width - (_expanded ? 0 : SystemInformation.VerticalScrollBarWidth + 1), w = width - 2 * x;
        _solve.Visible = _split.Visible = _members.Visible = _more.Visible = !_expanded;
        _maxPosts.Visible = _maxMinutes.Visible = !_expanded && _showMore;
        _scenario.Visible = !_expanded && !_isSplit;
        _ideas.Visible = !_expanded && ShowIdeas;
        _rounds.Visible = !_expanded && ShowRounds;
        if (_expanded)
        {
            _fields.Size = new Size(width, _viewport.Height);
            _task.Bounds = new Rectangle(x, 4, w, _fields.Height - 10);
            return;
        }
        _solve.Bounds = new Rectangle(x, 34, (w - 16) / 2, 120);
        _split.Bounds = new Rectangle(x + (w - 16) / 2 + 16, 34, (w - 16) / 2, 120);
        _task.Bounds = new Rectangle(x, 166, w, _task.InlineHeight(w));
        int y = _task.Bottom + 8;
        if (!_isSplit)
        {
            _scenario.Bounds = new Rectangle(x, y + 28, w, 38); y += 80;
            if (ShowIdeas) { _ideas.Bounds = new Rectangle(x, y + 28, w, 38); y += 98; }
        }
        else y += 132; // the card that explains split work
        _members.Bounds = new Rectangle(x, y + 28, ShowRounds ? 360 : w, 38);
        _rounds.Bounds = new Rectangle(x + 380, y + 28, w - 380, 38);
        y += 104;
        _more.Text = (_showMore ? "▾  " : "▸  ") + I18n.T("More: table budget (empty — no budget)", "Дополнительно: бюджет стола (пусто — без бюджета)");
        _more.Bounds = new Rectangle(x, y, w, 28);
        y += 38;
        if (_showMore)
        {
            _maxPosts.Bounds = new Rectangle(x, y + 26, (w - 16) / 2, 44);
            _maxMinutes.Bounds = new Rectangle(x + (w - 16) / 2 + 16, y + 26, (w - 16) / 2, 44);
            y += 82;
        }
        _layoutY = y;
        _fields.Size = new Size(width, y);
    }

    static int? Number(AccessInputFrame f) => int.TryParse(f.Editor.Text.Trim(), out int n) && n > 0 ? n : null;

    CollabCreateRequest Build() => new(
        _isSplit ? "split" : "solve",
        _task.TaskText,
        _isSplit ? "split" : ScenarioKeys[_scenario.SelectedIndex],
        _isSplit || !ShowIdeas ? "brief" : IdeaKeys[_ideas.SelectedIndex],
        _members.SelectedIndex == 0 ? null : _members.SelectedIndex + 1,
        _rounds.SelectedIndex + 1,
        _showMore ? Number(_maxPosts) : null,
        _showMore ? Number(_maxMinutes) : null,
        _task.Attachments());

    async void Submit()
    {
        if (_posting || _task.Busy) return;
        if (!_task.ValidForSave()) { _viewport.AutoScrollPosition = new Point(0, _task.Top); return; }
        Result = Build();
        if (_ctx != null)
        {
            SetBusy(I18n.T("Creating…", "Создание…"));
            var (_, prompt, error) = await _ctx.CollabCreateAsync(Result);
            if (IsDisposed) return;
            SetBusy("");
            if (error.Length > 0)
            {
                _task.ReportProblem(error);
                _viewport.AutoScrollPosition = new Point(0, _task.Top);
                return;
            }
            JoinPhrase = prompt;
            ConsumeRestoredDraft();
        }
        DialogResult = DialogResult.OK; Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.Enter)) { e.SuppressKeyPress = true; Submit(); return; }
        base.OnKeyDown(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_expanded && keyData == Keys.Escape) { if (!_posting) ToggleEditor(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!MayLeaveCreate(e)) { e.Cancel = true; DialogResult = DialogResult.None; }
        base.OnFormClosing(e);
    }

    string IdeaHint => IdeaKeys[_ideas.SelectedIndex] switch
    {
        "full" => I18n.T("Everyone writes a full solution blind — the best quality, the highest cost.",
            "Каждый пишет полное решение вслепую — лучшее качество, самый высокий расход."),
        "lead" => I18n.T("The first chat writes a draft, the others take it apart — the cheapest.",
            "Первый чат пишет черновик, остальные его разбирают — дешевле всего."),
        "skip" => I18n.T("No ideas phase: straight to the discussion of proposals.", "Без фазы идей: сразу обсуждение предложений."),
        _ => I18n.T("Recommended. Up to 1500 characters each: approach, key decision, main risk, size of work.",
            "Рекомендуется. До 1500 знаков: подход, ключевое решение, главный риск, объём работы."),
    };

    protected override void PaintBody(Graphics g)
    {
        TableHeader(g, I18n.T("New table", "Новый стол"), _expanded
            ? I18n.T("Esc — back to settings. Text and attachments stay in the draft.", "Esc — к параметрам. Текст и вложения останутся в черновике.")
            : I18n.T("File and folder paths, pasted images as copies. Access stays the same.", "Файлы и папки — по пути, снимки из буфера — копиями. Права не меняются."));
        using var p = new Pen(Theme.Divider);
        g.DrawLine(p, 28, ClientSize.Height - 88, ClientSize.Width - 28, ClientSize.Height - 88);
        Theme.DrawText(g, _posting ? _busyText : I18n.T("Ctrl+Enter · Only the code goes into the join phrase.", "Ctrl+Enter · В фразе подключения только код стола."),
            Theme.Small, Theme.TextSecondary, new RectangleF(28, ClientSize.Height - 68, _cancel.Left - 40, 44), wrap: true);
        for (int i = 0; i < 3; i++) g.DrawLine(p, Width - 6, Height - 10 - i * 4, Width - 10 - i * 4, Height - 6);
    }

    void PaintFields(Graphics g)
    {
        if (_expanded) return;
        Theme.PrepareGraphics(g);
        int x = 20, w = _fields.Width - 2 * x;
        AccessDialogDrawing.Label(g, I18n.T("Kind of table", "Вид стола"), x, 6, w);
        int y = _task.Bottom + 8;
        if (!_isSplit)
        {
            AccessDialogDrawing.Label(g, I18n.T("Scenario", "Сценарий"), x, y, w); y += 80;
            if (ShowIdeas)
            {
                AccessDialogDrawing.Label(g, I18n.T("Ideas", "Идеи"), x, y, w);
                AccessDialogDrawing.Hint(g, IdeaHint, x, y + 70, w);
                y += 98;
            }
        }
        else
        {
            var card = new RectangleF(x, y, w, 116);
            Theme.FillRound(g, card, Theme.RadiusCard, Theme.Composite(Theme.WithAlpha(Theme.Teal, 18), Theme.Bg1));
            Theme.StrokeRound(g, card, Theme.RadiusCard, Theme.WithAlpha(Theme.Teal, 90));
            float sx = card.X + 16;
            string[] steps = { I18n.T("Gathering", "Сбор"), I18n.T("Split", "Распределение"), I18n.T("Work", "Работа"), I18n.T("Wrap-up", "Итог") };
            for (int i = 0; i < steps.Length; i++)
            {
                float tw = Theme.MeasureText(g, steps[i], Theme.SmallStrong).Width + 22;
                var chip = new RectangleF(sx, card.Y + 14, tw, 24);
                Theme.DrawChip(g, chip, steps[i], Theme.TextPrimary, Theme.WithAlpha(Theme.Teal, 46));
                sx += tw + 6;
                if (i < steps.Length - 1)
                {
                    Theme.DrawText(g, "→", Theme.Small, Theme.WithAlpha(Theme.Teal, 220), new RectangleF(sx, card.Y + 14, 16, 24));
                    sx += 20;
                }
            }
            Theme.DrawText(g, I18n.T(
                "The chats agree who takes which part, each does its part its own way and hands it in without review. The point is being in touch: questions, progress and agreements on the joints reach every member right inside the answers of its tools.",
                "Чаты договариваются, кто какую часть берёт, каждый делает её по-своему и сдаёт без ревью. Главное — связь: вопросы, ход работы и договорённости о стыках приходят каждому прямо в ответах его инструментов."),
                Theme.Small, Theme.TextSecondary, new RectangleF(card.X + 16, card.Y + 46, card.Width - 32, 66), vertical: StringAlignment.Near, wrap: true);
            y += 132;
        }
        AccessDialogDrawing.Label(g, I18n.T("Members", "Участников"), x, y, 360);
        if (ShowRounds) AccessDialogDrawing.Label(g, I18n.T("Discussion rounds", "Раундов обсуждения"), x + 380, y, w - 380);
        AccessDialogDrawing.Hint(g, _members.SelectedIndex == 0
            ? I18n.T("The table starts with two, the others catch up.", "Стол начнёт с двух, остальные догонят.")
            : I18n.T("The table waits for everyone, with no timer.", "Стол ждёт всех, без таймера."), x, y + 72, 360);
        if (_showMore)
        {
            AccessDialogDrawing.Hint(g, I18n.T("Post limit", "Лимит сообщений"), x, _layoutY - 82, (w - 16) / 2f);
            AccessDialogDrawing.Hint(g, I18n.T("Minutes limit", "Лимит минут"), x + (w - 16) / 2f + 16, _layoutY - 82, (w - 16) / 2f);
        }
    }
}

/// <summary>A title, one line of explanation and a multi-line text field: the owner's own decision.</summary>
internal sealed class CollabInputDialog : CollabDialogBase
{
    readonly CollabTextArea _text;
    readonly string _title, _subtitle;
    public string Value => _text.Editor.Text.Trim();
    public CollabInputDialog(string title, string subtitle, string okText) : base(title, 600, 340)
    {
        _title = title; _subtitle = subtitle;
        _text = new CollabTextArea(I18n.T("Write the decision in a few lines", "Опишите решение в нескольких строках"))
        {
            Bounds = new Rectangle(28, 112, 544, 132), TabIndex = 0
        };
        var cancel = new AccessActionButton(ButtonKind.Secondary)
        {
            Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel, Bounds = new Rectangle(280, 272, 120, 44), TabIndex = 2
        };
        var ok = new AccessActionButton(ButtonKind.Primary) { Text = okText, Bounds = new Rectangle(412, 272, 160, 44), TabIndex = 1 };
        ok.Click += (_, _) => { if (Value.Length == 0) { _text.Editor.Focus(); return; } DialogResult = DialogResult.OK; Close(); };
        Controls.AddRange(new Control[] { _text, cancel, ok });
        CancelButton = cancel;
        Shown += (_, _) => _text.Editor.Focus();
    }
    protected override void PaintBody(Graphics g) => TableHeader(g, _title, _subtitle);
}
