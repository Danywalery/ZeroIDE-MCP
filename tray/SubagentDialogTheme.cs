using System.Drawing.Drawing2D;

namespace ZeroIDE.Mcp;

// Shared with the main Settings window: palette, type, action states and dark title bar.
internal static class SubagentDialogTheme
{
    internal static void Window(Form f)
    {
        f.BackColor = Theme.Bg1;
        f.ForeColor = Theme.TextPrimary;
        f.Font = Theme.Body;
        Theme.ApplyLogo(f);
        f.HandleCreated += (_, _) => Theme.ApplyDarkTitleBar(f);
    }

    internal static Label Text(string value, bool heading = false) => new()
    {
        Text = value,
        AutoSize = true,
        BackColor = Color.Transparent,
        ForeColor = heading ? Theme.TextPrimary : Theme.TextSecondary,
        Font = heading ? PanelTypography.Get(18, true) : Theme.Body,
        Margin = new Padding(0, heading ? 3 : 6, 0, 5)
    };

    internal static void Inputs(Control par)
    {
        foreach (Control c in par.Controls)
        {
            switch (c)
            {
                case TextBox t:
                    Theme.StyleTextBox(t);
                    break;
                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.Flat;
                    combo.BackColor = Theme.SurfaceRaised;
                    combo.ForeColor = Theme.TextPrimary;
                    combo.Font = Theme.Body;
                    break;
                case CheckBox ck:
                    ck.UseVisualStyleBackColor = false;
                    ck.FlatStyle = FlatStyle.Flat;
                    ck.FlatAppearance.CheckedBackColor = Theme.SurfaceRaised;
                    ck.ForeColor = Theme.TextPrimary;
                    ck.Font = Theme.Body;
                    break;
                case Button b:
                    Theme.StyleButton(b, b.Text == I18n.T("Save", "Сохранить") ? ButtonKind.Primary : ButtonKind.Secondary);
                    b.AutoSize = true;
                    b.Padding = new Padding(10, 2, 10, 2);
                    break;
            }
            if (c.HasChildren)
                Inputs(c);
        }
    }

    internal static Color Tint(Color fg, Color bg, int amount) => Color.FromArgb((fg.R * amount + bg.R * (100 - amount)) / 100, (fg.G * amount + bg.G * (100 - amount)) / 100, (fg.B * amount + bg.B * (100 - amount)) / 100);

    internal static void Focus(Graphics g, Rectangle r)
    {
        r.Inflate(-2, -2);
        ControlPaint.DrawFocusRectangle(g, r, Theme.TextPrimary, Theme.Surface);
    }
}

internal sealed class ModelCheckList : CheckedListBox
{
    internal ModelCheckList()
    {
        BackColor = Theme.Surface;
        ForeColor = Theme.TextPrimary;
        BorderStyle = BorderStyle.None;
        Font = Theme.Body;
        IntegralHeight = false;
        CheckOnClick = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkScroll.Set(Handle);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
            return;
        var r = e.Bounds;
        var g = e.Graphics;
        bool hi = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(hi ? SubagentDialogTheme.Tint(Theme.Accent, Theme.Surface, 18) : Theme.Surface))
            g.FillRectangle(bg, r);
        var scale = DeviceDpi / 96f;
        float side = Math.Min(16 * scale, r.Height - 3);
        var box = new RectangleF(r.Left + 5 * scale, r.Top + (r.Height - side) / 2f, side, side);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool on = GetItemChecked(e.Index);
        Theme.FillRound(g, box, 4 * scale, on ? Theme.Accent : Theme.SurfaceRaised);
        Theme.StrokeRound(g, box, 4 * scale, on ? Theme.Accent : Theme.TextTertiary);
        if (on)
        {
            using var pen = new Pen(Theme.TextOnAccent, 1.8f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new[]{
new PointF(box.X+side*.22f,box.Y+side*.52f),
new PointF(box.X+side*.43f,box.Y+side*.72f),
new PointF(box.X+side*.80f,box.Y+side*.29f)
});
        }
        var tx = new Rectangle((int)box.Right + (int)(9 * scale), r.Y, Math.Max(1, r.Right - (int)box.Right - 12), r.Height);
        TextRenderer.DrawText(g, GetItemText(Items[e.Index]), Font, tx, Theme.TextPrimary, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (Focused && (e.State & DrawItemState.Focus) != 0)
            SubagentDialogTheme.Focus(g, r);
    }
}

internal sealed class PcModeOption : RadioButton
{
    readonly string hint;
    readonly Color accent;

    internal PcModeOption(string caption, string detail, Color color)
    {
        Text = caption;
        hint = detail;
        accent = color;
        AccessibleDescription = detail;
        Appearance = Appearance.Button;
        TextAlign = ContentAlignment.MiddleLeft;
        Dock = DockStyle.Fill;
        Height = 52;
        MinimumSize = new Size(100, 52);
        Margin = new Padding(0, 1, 0, 3);
        BackColor = Theme.Surface;
        ForeColor = Theme.TextPrimary;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        CheckedChanged += (_, _) => Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var k = DeviceDpi / 96f;
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        g.Clear(Parent?.BackColor ?? Theme.Bg1);
        Theme.FillRound(g, r, 9 * k, Checked ? SubagentDialogTheme.Tint(accent, Theme.Surface, 11) : Theme.Surface);
        Theme.StrokeRound(g, r, 9 * k, Checked ? accent : Theme.Border);
        float cx = 18 * k, cy = Height / 2f;
        using (var p = new Pen(Checked ? accent : Theme.TextTertiary, 1.7f * k))
            g.DrawEllipse(p, cx - 6 * k, cy - 6 * k, 12 * k, 12 * k);
        if (Checked)
        {
            using var brush = new SolidBrush(accent);
            g.FillEllipse(brush, cx - 3 * k, cy - 3 * k, 6 * k, 6 * k);
        }
        int x = (int)(35 * k);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        TextRenderer.DrawText(g, Text, Theme.BodyStrong, new Rectangle(x, (int)(4 * k), Width - x - 12, Height / 2 - 2), Theme.TextPrimary, flags);
        TextRenderer.DrawText(g, hint, Theme.Body, new Rectangle(x, Height / 2 - 1, Width - x - 12, Height / 2 - 2), Theme.TextSecondary, flags);
        if (Focused && ShowFocusCues)
            SubagentDialogTheme.Focus(g, ClientRectangle);
    }
}

internal sealed class PcPolicyEditor : Form
{
    readonly PcModeOption deny = new(I18n.T("Deny", "Запретить"), I18n.T("Subagents get only the task text.", "Субагенты получают только текст задачи."), Theme.TextTertiary), ask = new(I18n.T("With approval", "С подтверждением"), I18n.T("Show a card with the model and data before each request.", "Показывать карточку с моделью и данными перед каждым запросом."), Theme.Warning), allow = new(I18n.T("Always allow", "Разрешать всегда"), I18n.T("No card, but only for the two read operations below.", "Без карточки, но только для двух операций чтения ниже."), Theme.Success);
    readonly TextBox note = new();
    internal PcPolicy? Choice { get; private set; }

    internal PcPolicyEditor(PcPolicy prior)
    {
        Text = I18n.T("ZeroIDE · Subagent PC access", "ZeroIDE · Доступ субагентов к ПК");
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(650, 560);
        MinimumSize = new Size(620, 555);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        SubagentDialogTheme.Window(this);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 14), ColumnCount = 1, RowCount = 0, BackColor = Theme.Bg1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);
        void row(Control c, SizeType type = SizeType.AutoSize, float h = 0)
        {
            int i = root.RowCount++;
            root.RowStyles.Add(new RowStyle(type, h));
            c.Dock = DockStyle.Fill;
            root.Controls.Add(c, 0, i);
        }
        row(SubagentDialogTheme.Text(I18n.T("Subagent PC access", "Доступ субагентов к ПК"), true));
        var sub = SubagentDialogTheme.Text(I18n.T("What the coordinator may do when calling a model", "Что разрешено координатору при вызове модели"));
        row(sub);
        row(deny, SizeType.Absolute, 56);
        row(ask, SizeType.Absolute, 56);
        row(allow, SizeType.Absolute, 56);
        (prior.Mode == "ask" ? ask : prior.Mode == "allow" ? allow : deny).Checked = true;
        var title = SubagentDialogTheme.Text(I18n.T("Text for the subagent", "Текст для субагента"), true);
        title.Margin = new Padding(0, 12, 0, 1);
        row(title);
        var info = SubagentDialogTheme.Text(I18n.T("Only OS details or this text can be read. This is not a file path.", "Доступно только чтение сведений об ОС или этого текста. Это не путь к файлу."));
        info.MaximumSize = new Size(580, 0);
        row(info);
        note.Multiline = true;
        note.ScrollBars = ScrollBars.Vertical;
        DarkScroll.Apply(note);
        note.AccessibleName = I18n.T("Text for the subagent", "Текст для субагента");
        note.Text = prior.Note;
        note.MaxLength = 6000;
        note.PlaceholderText = I18n.T("Optional. Do not add keys or passwords.", "Необязательно. Не добавляйте ключи или пароли.");
        row(note, SizeType.Percent, 100);
        var bar = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 7, 0, 0) };
        var save = new Button { Text = I18n.T("Save", "Сохранить") };
        var cancel = new Button { Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel };
        bar.Controls.Add(save);
        bar.Controls.Add(cancel);
        row(bar);
        CancelButton = cancel;
        save.Click += (_, _) =>
        {
            Choice = new(ask.Checked ? "ask" : allow.Checked ? "allow" : "deny", note.Text);
            DialogResult = DialogResult.OK;
        };
        SubagentDialogTheme.Inputs(root);
    }
}
