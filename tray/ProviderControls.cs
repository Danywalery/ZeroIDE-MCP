using System.Drawing.Drawing2D;

namespace ZeroIDE.Mcp;

internal static class ProviderUi
{
    // Track sizes: >0 fixed px, 0 = fits its content (AutoSize), <0 = percent of what is left.
    static RowStyle Row(int n) => n < 0 ? new(SizeType.Percent, -n) : n == 0 ? new(SizeType.AutoSize) : new(SizeType.Absolute, n);
    static ColumnStyle Col(int n) => n < 0 ? new(SizeType.Percent, -n) : n == 0 ? new(SizeType.AutoSize) : new(SizeType.Absolute, n);

    internal static TableLayoutPanel Column(params int[] heights)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent,
            ColumnCount = 1,
            RowCount = heights.Length,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        };
        t.ColumnStyles.Add(new(SizeType.Percent, 100));
        foreach (var n in heights)
            t.RowStyles.Add(Row(n));
        return t;
    }

    internal static TableLayoutPanel Line(params int[] widths)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent,
            ColumnCount = widths.Length,
            RowCount = 1,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize
        };
        t.RowStyles.Add(new(SizeType.Percent, 100));
        foreach (var n in widths)
            t.ColumnStyles.Add(Col(n));
        return t;
    }

    internal static Label Label(string text, Font? font = null, Color? ink = null) => new()
    {
        Text = text,
        Font = font ?? Theme.Body,
        ForeColor = ink ?? Theme.TextSecondary,
        BackColor = Color.Transparent,
        AutoSize = false,
        AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft,
        Dock = DockStyle.Fill,
        Margin = Padding.Empty,
        UseMnemonic = false
    };

    internal static void Field(TableLayoutPanel root, int row, string label, TextBox edit, string id)
    {
        var t = Column(20, -100);
        t.Controls.Add(Label(label, Theme.SmallStrong), 0, 0);
        edit.Name = id;
        edit.AccessibleName = label;
        var well = new InputWell(edit) { Margin = new Padding(0, 0, 0, 4) };
        t.Controls.Add(well, 0, 1);
        root.Controls.Add(t, 0, row);
    }

    internal static void Check(CheckBox c, string label)
    {
        c.Text = label;
        c.AccessibleName = label;
        c.Dock = DockStyle.Fill;
        c.Margin = Padding.Empty;
    }

    /// <summary>First opaque surface behind a control. Self-drawn controls clear to it, so no stale back-buffer pixels survive.</summary>
    internal static Color Backdrop(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
        {
            if (p is SurfacePanel s)
                return s.Face;
            if (p.BackColor.A == 255)
                return p.BackColor;
        }
        return Theme.Bg1;
    }
}

internal sealed class SurfacePanel : Panel
{
    internal Color Face { get; }

    internal SurfacePanel(Color? fill = null, int pad = 14)
    {
        Face = fill ?? Theme.Surface;
        BackColor = Theme.Bg1;
        Dock = DockStyle.Fill;
        Padding = new Padding(pad);
        Margin = Padding.Empty;
        DoubleBuffered = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Bg1);
        if (Width < 4 || Height < 4)
            return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawCard(e.Graphics, new RectangleF(1, 1, Width - 2, Height - 2), Face, Theme.RadiusCard * DeviceDpi / 96f);
    }

    internal void Content(Control c)
    {
        c.BackColor = Face;
        c.Dock = DockStyle.Fill;
        Controls.Add(c);
    }
}

/// <summary>Theme button. ButtonBase is Opaque, so OnPaint must cover every pixel; width grows to fit the caption.</summary>
internal sealed class ProviderButton : Button
{
    readonly ButtonKind kind;
    readonly IconKind? symbol;
    readonly ToolTip? hint;
    bool hot, pressed;

    internal ProviderButton(string id, string caption, int minWidth, ButtonKind k = ButtonKind.Secondary, IconKind? icon = null, bool iconOnly = false)
    {
        kind = k;
        symbol = icon;
        Name = id;
        AccessibleName = caption;
        Size = new Size(iconOnly ? 34 : minWidth, 34);
        AutoSize = false;
        Margin = Padding.Empty;
        Padding = Padding.Empty;
        Font = Theme.BodyStrong;
        Anchor = AnchorStyles.Right;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        if (iconOnly)
        {
            Text = "";
            hint = new ToolTip();
            hint.SetToolTip(this, caption);
        }
        else
            Text = caption;
        Fit();
    }

    /// <summary>Width Theme.DrawButton needs for the whole caption: 2px inset and 12px padding per side, 16px icon + 7px gap, rounding slack.</summary>
    internal int RequiredWidth
    {
        get
        {
            float tw = 0;
            if (!string.IsNullOrEmpty(Text))
            {
                using var g = IsHandleCreated ? CreateGraphics() : Graphics.FromHwnd(IntPtr.Zero);
                tw = Theme.MeasureText(g, Text, Font).Width;
            }
            if (tw <= 0)
                return Height;
            float icon = symbol.HasValue ? Theme.IconSize + 7f : 0f;
            return (int)Math.Ceiling(tw + icon + 2 * Theme.S3 + 4 + 6);
        }
    }

    void Fit()
    {
        int need = RequiredWidth;
        if (Width < need)
            Width = need;
    }

    public override Size GetPreferredSize(Size proposedSize) => new(Math.Max(Width, RequiredWidth), Height);

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Fit();
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Fit();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Fit();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Fit();
    }

    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);
        Fit();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hot = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hot = pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { /* OnPaint covers every pixel. */ }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ProviderUi.Backdrop(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawButton(g, new RectangleF(2, 2, Width - 4, Height - 4), Text, kind, !Enabled ? ButtonState.Disabled : pressed ? ButtonState.Pressed : hot ? ButtonState.Hover : ButtonState.Normal, Font, Theme.RadiusButton * DeviceDpi / 96f, symbol);
        if (Focused && ShowFocusCues)
            SubagentDialogTheme.Focus(g, ClientRectangle);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            hint?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Dark checkbox matching the model list: rounded box, accent when on.</summary>
internal sealed class ProviderCheck : CheckBox
{
    const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
    bool hot;

    internal ProviderCheck()
    {
        AutoSize = false;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Font = Theme.Body;
        ForeColor = Theme.TextPrimary;
        Cursor = Cursors.Hand;
        UseMnemonic = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    float K => DeviceDpi / 96f;

    RectangleF Box
    {
        get
        {
            float k = K, side = 16 * k;
            return new RectangleF(2 * k, (Height - side) / 2f, side, side);
        }
    }

    int TextX => (int)Math.Ceiling(2 * K + 16 * K + 9 * K);
    int TextWidth => TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), Flags).Width;
    internal int TextRequired => TextX + TextWidth + (int)Math.Ceiling(4 * K);
    public override Size GetPreferredSize(Size proposedSize) => new(TextRequired, Math.Max(Height, (int)(22 * K)));

    protected override void OnCheckedChanged(EventArgs e)
    {
        base.OnCheckedChanged(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hot = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hot = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { /* OnPaint covers every pixel. */ }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var back = ProviderUi.Backdrop(this);
        g.Clear(back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = K;
        var box = Box;
        bool on = Checked;
        var fill = !Enabled ? Theme.SurfaceRaised : on ? (hot ? Theme.AccentHover : Theme.Accent) : hot ? Theme.SurfaceHover : Theme.SurfaceRaised;
        var edge = !Enabled ? Theme.BorderStrong : on ? fill : hot ? Theme.AccentText : Theme.TextTertiary;
        Theme.FillRound(g, box, 4 * k, fill);
        Theme.StrokeRound(g, box, 4 * k, edge);
        if (on)
        {
            using var pen = new Pen(Enabled ? Theme.TextOnAccent : Theme.TextDisabled, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float s = box.Width;
            g.DrawLines(pen, new[]{
new PointF(box.X+s*.22f,box.Y+s*.52f),
new PointF(box.X+s*.43f,box.Y+s*.72f),
new PointF(box.X+s*.80f,box.Y+s*.29f)
});
        }
        int x = TextX;
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Math.Max(1, Width - x), Height), Enabled ? ForeColor : Theme.TextDisabled, Flags);
        if (Focused && ShowFocusCues)
        {
            int h = (int)Math.Ceiling(Font.GetHeight(g) + 4 * k);
            ControlPaint.DrawFocusRectangle(g, new Rectangle(x - 3, (Height - h) / 2, Math.Max(1, Math.Min(Width - x + 2, TextWidth + 6)), h), Theme.TextPrimary, back);
        }
    }
}

/// <summary>Dark drop-down: themed field + ZeroIDE menu instead of the white system ComboBox.</summary>
internal sealed class ProviderSelect : Control
{
    const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
    readonly ContextMenuStrip menu = new() { Name = "selectMenu" };
    string[] items = Array.Empty<string>();
    int index = -1;
    bool hot, open;
    long closedAt;
    internal event EventHandler? SelectedIndexChanged;

    internal ProviderSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Font = Theme.Body;
        ForeColor = Theme.TextPrimary;
        BackColor = Theme.SurfaceRaised;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        AccessibleRole = AccessibleRole.ComboBox;
        menu.Closed += (_, _) =>
        {
            open = false;
            closedAt = Environment.TickCount64;
            Invalidate();
        };
    }

    internal IReadOnlyList<string> Items => items;

    internal void SetItems(params string[] values)
    {
        items = values.ToArray();
        if (index >= items.Length)
        {
            index = -1;
            Text = "";
        }
        Invalidate();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get => index; set
        {
            int v = items.Length == 0 ? -1 : Math.Clamp(value, -1, items.Length - 1);
            if (v == index)
                return;
            index = v;
            Text = v >= 0 ? items[v] : "";
            Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    float K => DeviceDpi / 96f;

    RectangleF Chevron
    {
        get
        {
            float k = K, s = 14 * k;
            return new RectangleF(Width - 10 * k - s, (Height - s) / 2f, s, s);
        }
    }

    /// <summary>Width that shows the longest option in full next to the chevron.</summary>
    internal int TextRequired
    {
        get
        {
            float k = K;
            int widest = 0;
            foreach (var v in items)
                widest = Math.Max(widest, TextRenderer.MeasureText(v, Font, new Size(int.MaxValue, int.MaxValue), Flags).Width);
            return (int)Math.Ceiling(10 * k + widest + 6 * k + 14 * k + 10 * k);
        }
    }

    internal void ShowMenu()
    {
        if (items.Length == 0 || !Enabled || open)
            return;
        menu.Items.Clear();
        for (int i = 0; i < items.Length; i++)
        {
            int at = i;
            var item = new ToolStripMenuItem(items[i]) { Checked = i == index };
            item.Click += (_, _) =>
            {
                SelectedIndex = at;
                Focus();
            };
            menu.Items.Add(item);
        }
        Theme.StyleMenu(menu);
        menu.MinimumSize = new Size(Width, 0);
        open = true;
        Invalidate();
        menu.Show(this, new Point(0, Height + (int)(3 * K)));
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var k = keyData & Keys.KeyCode;
        return k is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.F4 || e.Alt && e.KeyCode is Keys.Down or Keys.Up)
        {
            ShowMenu();
            e.Handled = true;
        }
        else if (items.Length > 0 && e.KeyCode == Keys.Down)
        {
            SelectedIndex = Math.Min(items.Length - 1, index + 1);
            e.Handled = true;
        }
        else if (items.Length > 0 && e.KeyCode == Keys.Up)
        {
            SelectedIndex = Math.Max(0, index - 1);
            e.Handled = true;
        }
        else if (items.Length > 0 && e.KeyCode == Keys.Home)
        {
            SelectedIndex = 0;
            e.Handled = true;
        }
        else if (items.Length > 0 && e.KeyCode == Keys.End)
        {
            SelectedIndex = items.Length - 1;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Focus();
        /* A click that just closed the menu must not reopen it. */
        if (Environment.TickCount64 - closedAt > 250)
            ShowMenu();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hot = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hot = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { /* OnPaint covers every pixel. */ }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ProviderUi.Backdrop(this));
        if (Width < 3 || Height < 3)
            return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = K;
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        Theme.FillRound(g, r, Theme.RadiusSmall * k, !Enabled ? Theme.Surface : hot || open ? Theme.SurfaceHover : Theme.SurfaceRaised);
        Theme.StrokeRound(g, r, Theme.RadiusSmall * k, Focused || open ? Theme.Accent : Theme.BorderStrong);
        var c = Chevron;
        Theme.DrawIcon(g, open ? IconKind.ChevronUp : IconKind.ChevronDown, c, Enabled ? Theme.TextSecondary : Theme.TextDisabled);
        int x = (int)(10 * k);
        TextRenderer.DrawText(g, index >= 0 ? items[index] : "", Font, new Rectangle(x, 0, Math.Max(1, (int)c.X - x - (int)(6 * k)), Height), Enabled ? ForeColor : Theme.TextDisabled, Flags);
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SelectAccessible(this);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            menu.Dispose();
        base.Dispose(disposing);
    }

    sealed class SelectAccessible : ControlAccessibleObject
    {
        readonly ProviderSelect owner;

        internal SelectAccessible(ProviderSelect o) : base(o)
        {
            owner = o;
        }

        public override AccessibleRole Role => AccessibleRole.ComboBox;

        public override string? Value
        {
            get => owner.index >= 0 ? owner.items[owner.index] : ""; set
            {
                if (value == null)
                    return;
                int i = Array.IndexOf(owner.items, value);
                if (i >= 0)
                    owner.SelectedIndex = i;
            }
        }

        public override string? DefaultAction => I18n.T("Open list", "Открыть список");
        public override void DoDefaultAction() => owner.ShowMenu();
    }
}

internal sealed class InputWell : Panel
{
    internal readonly TextBox Edit;
    readonly IconKind? icon;

    internal InputWell(TextBox edit, IconKind? glyph = null)
    {
        Edit = edit;
        icon = glyph;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        BackColor = Theme.Surface;
        DoubleBuffered = true;
        edit.BorderStyle = BorderStyle.None;
        edit.Font = Theme.Body;
        edit.ForeColor = Theme.TextPrimary;
        edit.BackColor = Theme.SurfaceRaised;
        Controls.Add(edit);
        edit.GotFocus += (_, _) => Invalidate();
        edit.LostFocus += (_, _) => Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Edit == null)
            return;
        float k = DeviceDpi / 96f;
        int x = (int)((icon.HasValue ? 31 : 10) * k);
        Edit.SetBounds(x, Math.Max(1, (Height - Edit.PreferredHeight) / 2), Math.Max(1, Width - x - (int)(10 * k)), Edit.PreferredHeight);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(ProviderUi.Backdrop(this));

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 3 || Height < 3)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var k = DeviceDpi / 96f;
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        Theme.FillRound(g, r, Theme.RadiusSmall * k, Theme.SurfaceRaised);
        Theme.StrokeRound(g, r, Theme.RadiusSmall * k, Edit.Focused ? Theme.Accent : Theme.BorderStrong);
        if (icon is IconKind v)
            Theme.DrawIcon(g, v, new RectangleF(9 * k, (Height - 15 * k) / 2, 15 * k, 15 * k), Theme.TextSecondary);
    }
}

internal sealed class ProviderGlyph : Control
{
    readonly IconKind kind;
    readonly Color color;

    internal ProviderGlyph(IconKind icon, Color ink)
    {
        kind = icon;
        color = ink;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        float k = DeviceDpi / 96f, side = Math.Min(37 * k, Math.Min(Width - 2, Height - 2));
        if (side <= 0)
            return;
        var r = new RectangleF(1, (Height - side) / 2, side, side);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(e.Graphics, r, 10 * k, Theme.Composite(Color.FromArgb(36, color), Theme.Surface));
        r.Inflate(-8 * k, -8 * k);
        Theme.DrawIcon(e.Graphics, kind, r, color);
    }
}

internal sealed class ProviderRail : ListBox
{
    internal ProviderRail()
    {
        Name = "providers";
        AccessibleName = I18n.T("Service list", "Список сервисов");
        DrawMode = DrawMode.OwnerDrawFixed;
        Dock = DockStyle.Fill;
        ItemHeight = 54;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Surface;
        ForeColor = Theme.TextPrimary;
        Margin = Padding.Empty;
        Font = Theme.Body;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = (int)Math.Round(54 * DeviceDpi / 96d);
        DarkScroll.Set(Handle);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not ProviderDraft d)
            return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = e.Bounds;
        float k = DeviceDpi / 96f;
        bool active = (e.State & DrawItemState.Selected) != 0;
        /* Paint only visible row bounds. */
        using (var bg = new SolidBrush(Theme.Surface))
            g.FillRectangle(bg, r);
        if (active)
            Theme.FillRound(g, new RectangleF(r.X + 1, r.Y + 2, r.Width - 3, r.Height - 4), 8 * k, Theme.Composite(Theme.AccentSubtle, Theme.Surface));
        float x = r.X + 9 * k, mid = r.Y + r.Height / 2f;
        var ink = active ? Theme.AccentText : Theme.TextSecondary;
        Theme.DrawIcon(g, IconKind.Connection, new RectangleF(x, mid - 8 * k, 16 * k, 16 * k), ink);
        int tx = (int)(x + 25 * k);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, string.IsNullOrWhiteSpace(d.Name) ? I18n.T("New service", "Новый сервис") : d.Name, Theme.BodyStrong, new Rectangle(tx, r.Y + (int)(3 * k), Math.Max(1, r.Right - tx - 5), r.Height / 2 - 1), Theme.TextPrimary, flags);
        TextRenderer.DrawText(g, d.Badge, Theme.Small, new Rectangle(tx, (int)mid, Math.Max(1, r.Right - tx - 5), r.Height / 2 - (int)(2 * k)), d.Phase == CatalogPhase.Error ? Theme.WarningText : Theme.TextSecondary, flags);
        if (Focused && active && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, -2, -2), Theme.AccentText, Theme.Surface);
    }
}

internal sealed class CatalogPane : Panel
{
    readonly Label badge = ProviderUi.Label("", Theme.SmallStrong, Theme.AccentText), status = ProviderUi.Label("", Theme.Small);

    internal readonly TextBox Query = new()
    {
        Name = "modelSearch",
        AccessibleName = I18n.T("Search or type a model ID", "Найти или вписать ID модели"),
        PlaceholderText = I18n.T("Find or type a model", "Найти или вписать модель")
    };

    internal readonly ProviderCheck Only = new() { Name = "selectedOnly" };

    internal readonly ModelCheckList Choices = new()
    {
        Name = "modelChoices",
        AccessibleName = I18n.T("Available models", "Доступные модели"),
        Dock = DockStyle.Fill,
        Margin = Padding.Empty,
        HorizontalScrollbar = true
    };

    internal readonly ProviderButton Retry = new("refreshCatalog", I18n.T("Refresh", "Обновить"), 104, ButtonKind.Secondary, IconKind.Refresh) { Margin = new Padding(8, 0, 0, 0) };
    internal readonly ProviderButton Add = new("addModel", I18n.T("Add the typed model by hand (Enter)", "Добавить вписанную модель вручную (Enter)"), 34, ButtonKind.Secondary, IconKind.Plus, true) { Margin = new Padding(8, 0, 0, 0) };

    readonly LinkLabel clear = new()
    {
        Name = "clearModels",
        AutoSize = true,
        Text = I18n.T("Clear selection", "Снять отметки"),
        AccessibleName = I18n.T("Clear selection and go back to auto-pick", "Снять отметки и вернуть автовыбор"),
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleRight,
        Margin = Padding.Empty,
        BackColor = Color.Transparent,
        LinkColor = Theme.AccentText,
        ActiveLinkColor = Theme.AccentHover,
        VisitedLinkColor = Theme.AccentText,
        LinkBehavior = LinkBehavior.HoverUnderline,
        Font = Theme.SmallStrong
    };

    readonly EmptyCatalog empty = new();
    bool painting;
    ProviderDraft? current;

    internal CatalogPane()
    {
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        var card = new SurfacePanel();
        Controls.Add(card);
        var root = ProviderUi.Column(30, 34, 31, -100, 35);
        card.Content(root);
        var title = ProviderUi.Line(-54, -46);
        title.Controls.Add(ProviderUi.Label(I18n.T("Models", "Модели"), Theme.Title, Theme.TextPrimary), 0, 0);
        badge.TextAlign = ContentAlignment.MiddleRight;
        title.Controls.Add(badge, 1, 0);
        root.Controls.Add(title, 0, 0);
        var find = ProviderUi.Line(-100, 0, 0);
        find.Controls.Add(new InputWell(Query, IconKind.Search), 0, 0);
        find.Controls.Add(Add, 1, 0);
        find.Controls.Add(Retry, 2, 0);
        root.Controls.Add(find, 0, 1);
        ProviderUi.Check(Only, I18n.T("Selected only", "Только отмеченные"));
        var opts = ProviderUi.Line(-100, 0);
        opts.Controls.Add(Only, 0, 0);
        opts.Controls.Add(clear, 1, 0);
        root.Controls.Add(opts, 0, 2);
        clear.LinkClicked += (_, _) => ClearSelection();
        var stack = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Theme.Surface };
        stack.Controls.Add(Choices);
        stack.Controls.Add(empty);
        root.Controls.Add(stack, 0, 3);
        root.Controls.Add(status, 0, 4);
        Query.TextChanged += (_, _) =>
        {
            if (!painting && current != null)
            {
                current.Search = Query.Text;
                Render(current);
            }
        };
        Only.CheckedChanged += (_, _) =>
        {
            if (!painting && current != null)
            {
                current.SelectedOnly = Only.Checked;
                Render(current);
            }
        };
        Retry.Click += (_, _) => current?.Refresh();
        Add.Click += (_, _) => { if (!painting) current?.AddTyped(true); };
        Query.PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) e.IsInputKey = true; };
        Query.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (!painting)
                current?.AddTyped(false);
        };
        Choices.ItemCheck += (_, e) =>
        {
            if (painting || current == null)
                return;
            var d = current;
            string id = (string)Choices.Items[e.Index];
            if (e.NewValue == CheckState.Checked)
            {
                if (d.Selected.Count >= 256)
                {
                    e.NewValue = CheckState.Unchecked;
                    return;
                }
                d.Selected.Add(id);
            }
            else
                d.Selected.Remove(id);
            if (IsHandleCreated)
                BeginInvoke(new Action(() => { if (!IsDisposed) d.Notify(); }));
        };
    }

    static string Short(string s) => s.Length <= 32 ? s : s[..31] + "…";

    internal void ClearSelection()
    {
        if (current == null)
            return;
        current.Selected.Clear();
        current.SelectedOnly = false;
        current.Search = "";
        current.Notify();
    }

    internal void Render(ProviderDraft d)
    {
        if (IsDisposed)
            return;
        current = d;
        painting = true;
        try
        {
            if (Query.Text != d.Search)
                Query.Text = d.Search;
            if (Only.Checked != d.SelectedOnly)
                Only.Checked = d.SelectedOnly;
            badge.Text = d.Selected.Count == 0 ? I18n.T("Auto-pick", "Автовыбор") : I18n.T($"Selected: {d.Selected.Count}", $"Отмечено: {d.Selected.Count}");
            clear.Visible = d.Selected.Count > 0;
            Retry.Enabled = d.ReadyToRead && d.Phase != CatalogPhase.Loading;
            var typed = d.Addable();
            Add.Enabled = typed != null;
            var ids = d.VisibleIds().ToArray();
            int top = Choices.Items.Count == 0 ? 0 : Choices.TopIndex;
            string? focus = Choices.SelectedItem as string;
            Choices.BeginUpdate();
            try
            {
                Choices.Items.Clear();
                foreach (var id in ids)
                    Choices.Items.Add(id, d.Selected.Contains(id));
                if (focus != null && Choices.Items.Contains(focus))
                    Choices.SelectedItem = focus;
                if (ids.Length > 0)
                    Choices.TopIndex = Math.Clamp(top, 0, ids.Length - 1);
            }
            finally { Choices.EndUpdate(); }
            bool none = ids.Length == 0;
            Choices.Visible = !none;
            empty.Visible = none;
            var (head, detail) = d.HostUnconfirmed ? (I18n.T("The address changed", "Адрес изменился"), I18n.T($"The key is kept but not sent yet. Press Refresh to check it on {ProviderDraft.Host(d.Url)}.", $"Ключ сохранён, но ещё не отправлен. Нажмите «Обновить», чтобы проверить его на {ProviderDraft.Host(d.Url)}.")) : typed != null ? (I18n.T($"Add «{Short(typed)}»?", $"Добавить «{Short(typed)}»?"), I18n.T("Press Enter or + and the model is checked by hand.", "Нажмите Enter или +, и модель будет отмечена вручную.")) : d.Phase switch
            {
                CatalogPhase.Incomplete => (I18n.T("Models will appear here", "Здесь появятся модели"), I18n.T("Enter the Base URL and paste the service key.", "Укажите Base URL и вставьте ключ сервиса.")),
                CatalogPhase.Pending or CatalogPhase.Loading => (I18n.T("Fetching models…", "Получаем модели…"), ProviderDraft.Host(d.Url)),
                CatalogPhase.Error => (I18n.T("Could not fetch the catalog", "Не удалось получить каталог"), d.KeyProblem ? d.Problem : d.Problem + " " + I18n.T("You can also type a model ID in the search.", "ID модели можно вписать в поиск вручную.")),
                CatalogPhase.Empty => (I18n.T("No text models", "Нет текстовых моделей"), I18n.T("The service returned no list. Type a model ID in the search and press Enter.", "Сервис не отдал список. Впишите ID модели в поиск и нажмите Enter.")),
                _ when d.SelectedOnly && d.Selected.Count == 0 => (I18n.T("Nothing selected yet", "Пока ничего не отмечено"), I18n.T("Clear the filter to see the whole catalog.", "Снимите фильтр, чтобы увидеть весь каталог.")),
                _ => (I18n.T("No matches", "Нет совпадений"), I18n.T("Try another search or clear the filter.", "Попробуйте другой запрос или снимите фильтр."))
            };
            empty.Set(head, detail, d.Phase);
            status.ForeColor = d.Phase == CatalogPhase.Error ? Theme.WarningText : Theme.TextSecondary;
            int missing = d.Phase == CatalogPhase.Ready ? d.Selected.Except(d.Catalog, StringComparer.Ordinal).Count() : 0;
            status.Text = d.HostUnconfirmed ? (none ? "" : I18n.T("New address: press Refresh", "Новый адрес: нажмите «Обновить»")) : typed != null && !none ? (d.Catalog.Contains(typed, StringComparer.Ordinal) ? I18n.T("Enter or +: check this model", "Enter или +: отметить модель") : I18n.T("No exact match: + adds it by hand", "Нет совпадения: + добавит вручную")) : d.Phase == CatalogPhase.Error && !none ? d.Problem : missing > 0 ? I18n.T($"Selected models outside the current catalog: {missing}. The selection is kept.", $"Отметок вне текущего каталога: {missing}. Выбор сохранён.") : d.Selected.Count > 0 ? I18n.T($"The coordinator picks only from the selected models: {d.Selected.Count}.", $"Координатор выбирает только из отмеченных: {d.Selected.Count}.") : d.Phase == CatalogPhase.Ready ? I18n.T($"Models: {d.Catalog.Length}. With nothing selected, the pick is automatic.", $"Моделей: {d.Catalog.Length}. Без отметок выбор автоматический.") : d.Phase is CatalogPhase.Empty or CatalogPhase.Error ? I18n.T("Without a model the service is skipped.", "Без модели сервис не используется.") : I18n.T("With nothing selected, the orchestrator picks a model itself.", "Без отметок оркестратор выберет модель сам.");
        }
        finally { painting = false; }
    }

    sealed class EmptyCatalog : Control
    {
        string head = "", detail = "";
        CatalogPhase phase;

        internal EmptyCatalog()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Surface;
            DoubleBuffered = true;
            AccessibleRole = AccessibleRole.StaticText;
        }

        internal void Set(string a, string b, CatalogPhase p)
        {
            head = a;
            detail = b;
            phase = p;
            AccessibleName = a + ". " + b;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f;
            bool icon = Height >= 96 * k;
            int top = Math.Max(1, (Height - (int)((icon ? 80 : 45) * k)) / 2);
            if (icon)
            {
                var t = phase == CatalogPhase.Error ? Theme.WarningText : Theme.AccentText;
                Theme.DrawIcon(g, phase == CatalogPhase.Error ? IconKind.Info : phase is CatalogPhase.Loading or CatalogPhase.Pending ? IconKind.Refresh : IconKind.Search, new RectangleF((Width - 22 * k) / 2, top, 22 * k, 22 * k), t);
                top += (int)(29 * k);
            }
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak;
            TextRenderer.DrawText(g, head, Theme.BodyStrong, new Rectangle(4, top, Width - 8, (int)(21 * k)), Theme.TextPrimary, flags);
            top += (int)(22 * k);
            TextRenderer.DrawText(g, detail, Theme.Small, new Rectangle(4, top, Width - 8, Math.Max(0, Height - top)), Theme.TextSecondary, flags);
        }
    }
}
