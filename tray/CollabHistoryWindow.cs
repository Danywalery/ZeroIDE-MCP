namespace ZeroIDE.Mcp;

/// <summary>A local index of finished tables, with offline view/export and authenticated retention actions.</summary>
internal sealed class CollabHistoryWindow : Form
{
    // Matches COLLAB_KEEP_CLOSED_MS, including when viewing snapshots with MCP off.
    internal const int KeepDays = 30;
    readonly TrayContext _ctx;
    readonly AccessInputFrame _search = new("Ctrl+F") { TabIndex = 0 };
    readonly ListBox _list = new()
    {
        TabIndex = 2, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed,
        BorderStyle = BorderStyle.None, BackColor = Theme.Bg1, ForeColor = Theme.TextPrimary,
        AccessibleName = I18n.T("Closed tables", "Завершённые столы"),
    };
    readonly TextBox _details = new()
    {
        TabIndex = 3, ReadOnly = true, Multiline = true, WordWrap = true, ScrollBars = ScrollBars.Vertical,
        BorderStyle = BorderStyle.None, BackColor = Theme.Bg1, ForeColor = Theme.TextPrimary, Font = Theme.Body,
        AccessibleName = I18n.T("Summary, task and members", "Итог, задача и участники"),
    };
    readonly AccessActionButton _refresh = new(ButtonKind.Secondary) { Text = I18n.T("Refresh", "Обновить"), TabIndex = 1 };
    readonly AccessActionButton _open = new(ButtonKind.Primary) { Text = I18n.T("View", "Открыть"), TabIndex = 4 };
    readonly AccessActionButton _reopen = new(ButtonKind.Secondary) { Text = I18n.T("Reopen…", "Открыть заново…"), TabIndex = 5 };
    readonly AccessActionButton _export = new(ButtonKind.Secondary) { Text = I18n.T("Export .md", "Экспорт .md"), TabIndex = 6 };
    readonly AccessActionButton _close = new(ButtonKind.Subtle) { Text = I18n.T("Close", "Закрыть"), TabIndex = 7, DialogResult = DialogResult.Cancel };
    readonly Label _retention = new() { Font = Theme.SmallStrong, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly AccessActionButton _keep = new(ButtonKind.Success) { Text = I18n.T("Keep forever", "Не удалять"), TabIndex = 8 };
    readonly AccessActionButton _delete = new(ButtonKind.DangerSolid) { Text = I18n.T("Delete now", "Удалить сейчас"), TabIndex = 9 };
    readonly ToolTip _tip = new();
    List<CollabTable> _tables = new();
    bool _refreshing, _mutating;
    int _right;
    CollabTable? Selected => (_list.SelectedItem as Row)?.Table;
    internal string ChosenId { get; private set; } = "";

    sealed record Row(CollabTable Table)
    {
        // Also read by screen readers for this owner-drawn list.
        public override string ToString() => $"#{Table.Code} · {Caption(Table)} · {ClosedLabel(Table)}";
    }

    internal static void ShowFor(TrayContext ctx)
    {
        var existing = Application.OpenForms.OfType<CollabHistoryWindow>()
            .FirstOrDefault(w => !w.IsDisposed && ReferenceEquals(w._ctx, ctx));
        if (existing != null)
        {
            if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
            existing.Reload(); existing.Activate();
            return;
        }
        // A standalone window: do not inherit topmost from the tray popup or block other windows.
        var window = new CollabHistoryWindow(ctx);
        window.FormClosed += (_, _) => { if (window.ChosenId.Length > 0) ctx.OpenCollabWindow(window.ChosenId); };
        window.Show();
    }

    internal CollabHistoryWindow(TrayContext ctx)
    {
        _ctx = ctx;
        Text = I18n.T("Past tables", "Прошлые столы") + " — " + Theme.ProductName;
        Theme.ApplyLogo(this); Theme.StyleForm(this);
        AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; KeyPreview = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        StartPosition = FormStartPosition.CenterScreen; TopMost = false;
        MinimumSize = new Size(690, 485);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(974, wa.Width - 28), Math.Min(694, wa.Height - 28));
        _search.Editor.AccessibleName = I18n.T("Search past tables", "Поиск по прошлым столам");
        _search.Editor.PlaceholderText = I18n.T("Code, title, task, result or member", "Код, название, задача, итог или участник");
        _search.Editor.TextChanged += (_, _) => ApplyFilter();
        _search.Editor.KeyDown += (_, e) =>
        {
            if (_list.Items.Count == 0 || e.KeyCode is not (Keys.Up or Keys.Down)) return;
            _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1), 0, _list.Items.Count - 1);
            e.SuppressKeyPress = true;
        };
        _list.ItemHeight = Math.Max(86, Theme.BodyStrong.Height + 2 * Theme.Small.Height + 34);
        _list.DrawItem += DrawRow;
        _list.SelectedIndexChanged += (_, _) => { if (!_refreshing) PresentSelection(); };
        _list.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left && _list.IndexFromPoint(e.Location) >= 0) Choose(false); };
        _refresh.Click += (_, _) => Reload();
        _open.Click += (_, _) => Choose(false);
        _reopen.Click += (_, _) => Choose(true);
        _export.Click += (_, _) => Export();
        _close.Click += (_, _) => Close();
        _keep.Click += async (_, _) => await ChangeRetentionAsync(delete: false);
        _delete.Click += async (_, _) => await ChangeRetentionAsync(delete: true);
        _tip.SetToolTip(_keep, I18n.T("Keep this table and its attachments until you delete it yourself", "Хранить этот стол и его вложения до ручного удаления"));
        _tip.SetToolTip(_delete, I18n.T("Permanently delete this table and its attachments", "Навсегда удалить этот стол и его вложения"));
        _tip.SetToolTip(_open, I18n.T("Read the full feed without starting a new round", "Посмотреть всю ленту без запуска нового раунда"));
        _tip.SetToolTip(_reopen, I18n.T("Review or change the task before resuming this table", "Проверить или изменить задачу перед продолжением стола"));
        _tip.SetToolTip(_export, I18n.T("Export the text, not the attached files", "Сохранить текст без самих файлов вложений"));
        DarkScroll.Apply(_list); DarkScroll.Apply(_details);
        Controls.AddRange(new Control[] { _search, _refresh, _list, _details, _retention, _keep, _delete, _close, _export, _reopen, _open });
        AcceptButton = _open; CancelButton = _close;
        Resize += (_, _) => Arrange();
        Shown += (_, _) => _search.Editor.Focus();
        Arrange(); Reload();
    }

    static DateTimeOffset? Stamp(string value) => DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.AssumeUniversal, out var date) ? date : null;
    static string ClosingRevision(CollabTable t) => Stamp(t.ClosedAt) != null ? t.ClosedAt : Stamp(t.UpdatedAt) != null ? t.UpdatedAt : "";
    static DateTimeOffset? ClosedStamp(CollabTable t) => Stamp(ClosingRevision(t));
    internal static DateTimeOffset? DeleteAfter(CollabTable t) => !t.IsOpen && !t.KeepForever && ClosedStamp(t)?.ToUniversalTime() is { } date
        && date <= DateTimeOffset.MaxValue.AddDays(-KeepDays) ? date.AddDays(KeepDays) : null;
    static string ClosedLabel(CollabTable t) => ClosedStamp(t)?.ToLocalTime().ToString("g") ?? I18n.T("No date", "Без даты");
    static string Caption(CollabTable t)
    {
        var label = string.IsNullOrWhiteSpace(t.Title) ? t.Task : t.Title;
        if (string.IsNullOrWhiteSpace(label)) return I18n.T("Shared task", "Общая задача");
        return label.ReplaceLineEndings(" ").Trim();
    }

    static bool Matches(CollabTable t, string query)
    {
        if (query.Length == 0) return true;
        if (query.StartsWith('#')) return t.Code.StartsWith(query[1..], StringComparison.OrdinalIgnoreCase);
        bool Has(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
        return Has(t.Code) || Has(t.Title) || Has(t.Task) || Has(t.Summary)
            || t.Members.Any(m => Has("@" + m.Handle) || Has(m.Name)) || t.Attachments.Any(a => Has(a.Name));
    }

    internal void Reload()
    {
        // Use the same cached snapshots as the panel. The server may be off, and /status
        // only lists the most recent 20. Ignore files no longer in the directory.
        _tables = CollabStore.All(_ctx.Config.LogDir).Where(t => !t.IsOpen)
            .OrderByDescending(t => Stamp(t.UpdatedAt) ?? ClosedStamp(t) ?? Stamp(t.CreatedAt))
            .ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
        ApplyFilter();
    }

    void ApplyFilter()
    {
        string? previous = Selected?.Id;
        string q = _search.Editor.Text.Trim();
        _refreshing = true;
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            int selection = 0;
            foreach (var table in _tables)
            {
                if (!Matches(table, q)) continue;
                if (table.Id == previous) selection = _list.Items.Count;
                _list.Items.Add(new Row(table));
            }
            if (_list.Items.Count > 0) _list.SelectedIndex = selection;
        }
        finally { _list.EndUpdate(); _refreshing = false; }
        PresentSelection();
    }

    void PresentSelection()
    {
        var t = Selected;
        _list.Visible = _details.Visible = _retention.Visible = _delete.Visible = t != null;
        _keep.Visible = t is { KeepForever: false };
        _open.Enabled = _reopen.Enabled = _export.Enabled = _delete.Enabled = t != null && !_mutating;
        _keep.Enabled = t is { KeepForever: false } && !_mutating;
        if (t != null)
        {
            _retention.Text = t.KeepForever ? I18n.T("Stored indefinitely", "Хранится бессрочно")
                : DeleteAfter(t) is { } end ? I18n.Format("Automatically deletes on {0:g}", "Автоматически удалится {0:g}", end.ToLocalTime())
                : I18n.T("No automatic deletion date for this table", "У этого стола нет даты автоудаления");
            _retention.ForeColor = t.KeepForever ? Theme.Success : DeleteAfter(t).HasValue ? Theme.Danger : Theme.TextSecondary;
            _tip.SetToolTip(_retention, _retention.Text);
        }
        var text = new List<string>();
        if (t != null)
        {
            text.Add(I18n.T("Summary", "Итог"));
            text.Add(string.IsNullOrWhiteSpace(t.Summary) ? I18n.T("No final summary. Open the feed to see the discussion.",
                "Итог не записан. Откройте ленту, чтобы прочитать обсуждение.") : t.Summary.Trim());
            if (t.TaskDisplay.Length > 0)
            {
                text.Add(""); text.Add(I18n.Format("Table task · v{0}", "Задача стола · v{0}", t.TaskRev)); text.Add(t.TaskDisplay);
            }
            if (t.Members.Count > 0)
            {
                text.Add(""); text.Add(I18n.T("Participants", "Участники"));
                text.Add(string.Join(", ", t.Members.Select(m => "@" + m.Handle)));
            }
        }
        _details.Text = string.Join("\n", text).ReplaceLineEndings("\r\n");
        _details.Select(0, 0); _details.ScrollToCaret();
        Invalidate();
    }

    void Arrange()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        _search.Bounds = new Rectangle(22, 64, w - 176, 42);
        _refresh.Bounds = new Rectangle(w - 144, 64, 122, 42);
        _list.Bounds = new Rectangle(18, 128, Math.Clamp((int)(w * .42), 272, 478), h - 220);
        _right = _list.Right + 34;
        int width = w - _right - 22, retentionY = h - 152;
        _details.Bounds = new Rectangle(_right, 190, width, Math.Max(0, retentionY - 196));
        _retention.Bounds = new Rectangle(_right, retentionY, width, 24);
        int actionWidth = Math.Min(154, (width - 10) / 2);
        _keep.Bounds = new Rectangle(_right, h - 123, actionWidth, 36);
        _delete.Bounds = new Rectangle(_keep.Right + 10, _keep.Top, actionWidth, _keep.Height);
        _close.Bounds = new Rectangle(18, h - 62, 94, 42);
        _export.Bounds = new Rectangle(120, h - 62, 144, 42);
        _open.Bounds = new Rectangle(w - 154, h - 62, 132, 42);
        _reopen.Bounds = new Rectangle(_open.Left - 198, h - 62, 186, 42);
        _list.Invalidate();
    }

    void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _list.Items.Count || _list.Items[e.Index] is not Row row) return;
        var t = row.Table;
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        using (var brush = new SolidBrush(Theme.Bg1)) g.FillRectangle(brush, e.Bounds);
        var r = RectangleF.Inflate(e.Bounds, -4, -3);
        bool selected = (e.State & DrawItemState.Selected) != 0;
        if (selected)
        {
            Theme.FillRound(g, r, 10, Theme.Composite(Theme.WithAlpha(Theme.Teal, 24), Theme.Bg1));
            Theme.StrokeRound(g, r, 10, Theme.WithAlpha(Theme.Teal, _list.Focused ? 180 : 85));
        }
        float x = r.X + 12, y = r.Y + 6, w = r.Width - 24, rowH = (r.Height - 12) / 3;
        Theme.DrawText(g, "#" + t.Code, Theme.SmallStrong, Theme.Teal, new RectangleF(x, y, 86, rowH));
        Theme.DrawText(g, ClosedLabel(t), Theme.Caption, Theme.TextSecondary, new RectangleF(x + 88, y, w - 88, rowH), StringAlignment.Far);
        Theme.DrawText(g, Caption(t), Theme.BodyStrong, Theme.TextPrimary, new RectangleF(x, y + rowH, w, rowH));
        Theme.DrawText(g, CollabMode.ModeName(t.IsSplit) + "  ·  " + I18n.Format("Chats: {0}", "Чатов: {0}", t.Members.Count),
            Theme.Small, Theme.TextSecondary, new RectangleF(x, y + 2 * rowH, w, rowH));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; Theme.PrepareGraphics(g);
        int w = ClientSize.Width, h = ClientSize.Height;
        Theme.DrawIcon(g, IconKind.History, new RectangleF(23, 19, 24, 24), Theme.Teal, 1.8f);
        Theme.DrawText(g, I18n.T("Past tables", "Прошлые столы"), Theme.Display, Theme.TextPrimary, new RectangleF(58, 11, w - 238, 40));
        Theme.DrawText(g, I18n.Format("{0} of {1}", "{0} из {1}", _list.Items.Count, _tables.Count), Theme.Small, Theme.TextSecondary,
            new RectangleF(w - 180, 15, 158, 32), StringAlignment.Far);
        using var rule = new Pen(Theme.Divider);
        g.DrawLine(rule, 22, h - 81, w - 22, h - 81);
        if (Selected is not { } t)
        {
            string message = _tables.Count == 0
                ? I18n.Format("No closed tables yet. They stay here for {0} days after closing.", "Закрытых столов пока нет. Они будут храниться здесь {0} дней после завершения.", KeepDays)
                : I18n.T("No matches. Change the search or press Esc to clear it.", "Ничего не найдено. Измените запрос или нажмите Esc, чтобы очистить его.");
            Theme.DrawText(g, message, Theme.Body, Theme.TextSecondary, new RectangleF(50, 124, w - 100, h - 220), StringAlignment.Center, wrap: true);
            return;
        }
        g.DrawLine(rule, _right - 17, 128, _right - 17, h - 100);
        float width = w - _right - 22;
        Theme.DrawText(g, "#" + t.Code + "  " + Caption(t), Theme.Title, Theme.TextPrimary, new RectangleF(_right, 127, width, 30));
        string meta = I18n.Format("Feed: {0}  ·  Files: {1}  ·  Reopened: {2}", "В ленте: {0}  ·  Файлов: {1}  ·  Возобновлений: {2}", t.Posts.Count, t.Attachments.Count, t.ReopenCount);
        Theme.DrawText(g, meta, Theme.Small, Theme.TextSecondary, new RectangleF(_right, 158, width, 24));

    }

    internal async Task ChangeRetentionAsync(bool delete, Func<CollabTable, bool>? confirmDelete = null)
    {
        if (_mutating || Selected is not { } row || (!delete && row.KeepForever)) return;
        var current = CollabStore.Find(_ctx.Config.LogDir, row.Id);
        if (current == null || current.Id != row.Id || current.IsOpen || ClosingRevision(row) != ClosingRevision(current)
            || row.ReopenCount != current.ReopenCount)
        {
            Reload();
            MessageBox.Show(this, CollabMode.ErrorText("HISTORY_CONFLICT", 409), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (delete)
        {
            bool confirmed = confirmDelete?.Invoke(current) ?? MessageBox.Show(this,
                I18n.Format("Permanently delete table #{0} ({1}) and its attachments? This cannot be undone.",
                    "Навсегда удалить стол #{0} ({1}) и его вложения? Отменить это действие нельзя.", current.Code, Caption(current)),
                _delete.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            if (!confirmed) return;
        }
        _mutating = true;
        PresentSelection();
        var (ok, error, _) = await _ctx.CollabCallAsync(delete ? "delete" : "keep",
            new { table = current.Id, expectedClosedAt = ClosingRevision(current), expectedReopenCount = current.ReopenCount });
        _mutating = false;
        if (IsDisposed) return;
        Reload();
        if (!ok) MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    void Choose(bool reopen)
    {
        if (_mutating || Selected is not { } row) return;
        // Short codes can be reused; address the exact saved table and recheck just before acting.
        var current = CollabStore.Find(_ctx.Config.LogDir, row.Id);
        if (current == null || current.IsOpen)
        {
            Reload();
            MessageBox.Show(this, I18n.T("This table is no longer in history. The list has been refreshed.",
                "Этого стола больше нет в истории. Список обновлён."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (reopen && !_ctx.ReopenWithTask(current, this)) return;
        ChosenId = current.Id;
        DialogResult = DialogResult.OK;
        Close();
    }

    void Export()
    {
        if (_mutating || Selected is not { } t) return;
        using var save = new SaveFileDialog { FileName = $"table-{t.Code}.md", Filter = "Markdown (*.md)|*.md", RestoreDirectory = true };
        if (save.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(save.FileName, t.ToMarkdown(), System.Text.Encoding.UTF8); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F)) { _search.Editor.Focus(); _search.Editor.SelectAll(); return true; }
        if (keyData == Keys.F5) { Reload(); return true; }
        if (keyData == Keys.Escape)
        {
            if (_search.Editor.TextLength > 0) { _search.Editor.Clear(); _search.Editor.Focus(); }
            else Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
