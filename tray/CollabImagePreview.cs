namespace ZeroIDE.Mcp;

/// <summary>The chip is a keyboard-accessible preview button. Its separate remove button
/// never opens the image. The hover surface is a transient tooltip, not a pinned window.</summary>
internal sealed class CollabImageChip : Panel
{
    readonly CollabDraftFile _file;
    readonly ToolTip _hover = new() { OwnerDraw = true, InitialDelay = 300, ReshowDelay = 80,
        AutoPopDelay = 20000, UseAnimation = false, UseFading = false };
    Bitmap? _picture;
    static string Hint => I18n.T("Click to open", "Нажмите, чтобы открыть");

    internal CollabImageChip(CollabDraftFile file)
    {
        _file = file;
        SetStyle(ControlStyles.Selectable | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.PushButton;
        AccessibleDescription = Hint;
        _hover.Popup += (_, e) =>
        {
            if (!Enabled || IsDisposed || HoverPicture is not { } image) { e.Cancel = true; return; }
            e.ToolTipSize = new Size(Math.Max(232, image.Width + 20), image.Height + 50);
        };
        _hover.Draw += (_, e) =>
        {
            if (_picture is not { } image) return;
            var g = e.Graphics; Theme.PrepareGraphics(g); g.Clear(Theme.SurfaceRaised);
            var b = e.Bounds;
            using var pen = new Pen(Theme.BorderStrong);
            g.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
            g.DrawImageUnscaled(image, (b.Width - image.Width) / 2, 10);
            Theme.DrawText(g, Hint, Theme.SmallStrong, Theme.TextPrimary, new RectangleF(6, image.Height + 14, b.Width - 12, 30), StringAlignment.Center);
        };
        _hover.SetToolTip(this, Hint);
    }

    // Decode the staged/saved copy, not a stretched 32 px thumbnail. Only allocate on hover.
    internal Bitmap? HoverPicture => _picture ??= _file.ReadPicture(_file.Preview is { } thumb && thumb.Height > thumb.Width ? 324 : 464);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Focused && ShowFocusCues) Theme.StrokeRound(e.Graphics, new RectangleF(1, 1, Width - 2, Height - 2), Theme.RadiusControl, Theme.AccentText);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData is Keys.Enter or Keys.Space) { e.SuppressKeyPress = true; OpenImage(); return; }
        base.OnKeyDown(e);
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left) OpenImage();
    }
    void OpenImage()
    {
        _hover.Hide(this);
        using var image = _file.ReadPicture();
        if (image == null)
        {
            MessageBox.Show(this, I18n.T("This copy is missing or can't be displayed.", "Не удалось открыть копию изображения."),
                _file.Info.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var viewer = new CollabImagePreview(image, _file.Info.Name);
        viewer.ShowDialog(FindForm());
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _hover.Dispose(); _picture?.Dispose(); _picture = null; }
        base.Dispose(disposing);
    }
}

/// <summary>View the detached bitmap in process, without opening or executing any file.</summary>
internal sealed class CollabImagePreview : Form
{
    readonly Panel _viewport = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg1 };
    readonly PictureBox _image;
    readonly AccessActionButton _zoom = new(ButtonKind.Secondary) { TabIndex = 0 };
    internal bool ActualSize => _image.SizeMode == PictureBoxSizeMode.Normal;

    internal CollabImagePreview(Bitmap image, string name)
    {
        Text = $"{name}  ·  {image.Width} × {image.Height}";
        ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None; KeyPreview = true;
        Theme.StyleForm(this); Theme.ApplyLogo(this);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(380, 242);
        Size = new Size(Math.Min(area.Width - 40, Math.Max(640, image.Width + 48)),
            Math.Min(area.Height - 40, Math.Max(340, image.Height + 130)));
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 60 };
        var close = new AccessActionButton(ButtonKind.Secondary) { Text = I18n.T("Close", "Закрыть"), TabIndex = 1, DialogResult = DialogResult.Cancel };
        footer.Controls.AddRange([_zoom, close]);
        footer.Resize += (_, _) =>
        {
            close.Bounds = new Rectangle(footer.Width - 128, 10, 112, 38);
            _zoom.Bounds = new Rectangle(close.Left - 184, 10, 172, 38);
        };
        _image = new PictureBox { Image = image, AccessibleName = name, Cursor = Cursors.Hand, TabStop = false };
        _image.Click += (_, _) => SetScale(!ActualSize);
        _zoom.Click += (_, _) => SetScale(!ActualSize);
        _viewport.Controls.Add(_image); DarkScroll.Apply(_viewport);
        Controls.Add(_viewport); Controls.Add(footer);
        CancelButton = close;
        SetScale(false);
    }

    internal void SetScale(bool actual)
    {
        _viewport.SuspendLayout();
        _viewport.AutoScrollPosition = Point.Empty;
        _viewport.AutoScroll = actual;
        _image.Dock = actual ? DockStyle.None : DockStyle.Fill;
        _image.SizeMode = actual ? PictureBoxSizeMode.Normal : PictureBoxSizeMode.Zoom;
        if (actual) { _image.Location = Point.Empty; _image.Size = _image.Image!.Size; }
        _zoom.Text = actual ? I18n.T("Fit to window", "Вписать в окно") : "100 %";
        _viewport.ResumeLayout(true);
    }
}
