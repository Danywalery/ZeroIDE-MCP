using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ZeroIDE.Mcp;

/// <summary>ZeroIDE-styled dark dialog showing a wallet's embedded QR code and copyable full address.</summary>
internal sealed class SupportQrDialog : Form
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
    private const int WM_NCLBUTTONDOWN = 0xA1, HT_CAPTION = 0x2;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;

    private const float HeaderH = 54f;
    private const float FooterH = 64f;

    private sealed record HitZone(RectangleF Rect, string Id, Action OnClick);

    private readonly SupportWay _way;
    private readonly Bitmap? _qr;
    private readonly List<HitZone> _hits = new();
    private Point _mousePos = new(-1, -1);
    private string _hoveredId = "";
    private bool _copied;

    internal Action<string>? CopyTextForTests = null;

    public SupportQrDialog(SupportWay way)
    {
        _way = way;
        _qr = Support.LoadQrImage(way);

        Text = I18n.T("QR code", "QR-код") + " — " + way.Title;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(420, 520);
        BackColor = Theme.Bg1;
        ForeColor = Theme.TextPrimary;
        Font = Theme.Body;
        DoubleBuffered = true;
        KeyPreview = true;
        ShowInTaskbar = false;
        Theme.ApplyLogo(this);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        Shown += (_, _) => { Activate(); BringToFront(); };
        ApplyRoundedRegion();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int pref = DWMWCP_ROUND;
            DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _qr?.Dispose();
        base.Dispose(disposing);
    }

    private void ApplyRoundedRegion()
    {
        if (Width <= 0 || Height <= 0) return;
        using var path = Theme.RoundRect(new RectangleF(0, 0, Width, Height), 16f);
        var prev = Region;
        Region = new Region(path);
        prev?.Dispose();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyRoundedRegion();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _mousePos = e.Location;
        var hit = _hits.FirstOrDefault(h => h.Rect.Contains(e.Location));
        string nid = hit?.Id ?? "";
        Cursor = !string.IsNullOrEmpty(nid) ? Cursors.Hand : Cursors.Default;
        if (nid != _hoveredId) { _hoveredId = nid; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _mousePos = new Point(-1, -1);
        Cursor = Cursors.Default;
        if (!string.IsNullOrEmpty(_hoveredId)) { _hoveredId = ""; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        foreach (var hit in _hits.ToList())
        {
            if (hit.Rect.Contains(e.Location)) { hit.OnClick(); return; }
        }
        if (e.Y <= HeaderH)
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
        }
    }

    private void CopyAddress()
    {
        try
        {
            if (CopyTextForTests != null) CopyTextForTests(_way.Value);
            else Clipboard.SetText(_way.Value);
        }
        catch { return; }
        _copied = true;
        Invalidate();
        var timer = new System.Windows.Forms.Timer { Interval = 2600 };
        timer.Tick += (_, _) => { timer.Stop(); timer.Dispose(); if (!IsDisposed) { _copied = false; Invalidate(); } };
        timer.Start();
    }

    internal void RenderPreviewToFile(string filePath)
    {
        using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) PaintDialog(g);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        bmp.Save(filePath, System.Drawing.Imaging.ImageFormat.Png);
    }

    protected override void OnPaint(PaintEventArgs e) => PaintDialog(e.Graphics);

    private void PaintDialog(Graphics g)
    {
        _hits.Clear();
        Theme.PrepareGraphics(g);
        var saved = g.Save();
        using var winPath = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 16f);
        g.SetClip(winPath);

        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)), Theme.BgGradTop, Theme.BgGradBottom, 90f))
            g.FillRectangle(bg, 0, 0, Width, Height);

        // ---- Header
        Theme.DrawLogo(g, new RectangleF(18, 13, 28, 28));
        var tFont = PanelTypography.Get(14f, true);
        Theme.DrawText(g, _way.Title, tFont, Theme.TextPrimary, new RectangleF(56, 15, Width - 110, 24), StringAlignment.Near, StringAlignment.Center);

        var closeRect = new RectangleF(Width - 46, 6, 40, 40);
        bool closeHov = closeRect.Contains(_mousePos);
        if (closeHov) Theme.FillRound(g, closeRect, 10f, Theme.Danger);
        Theme.DrawIcon(g, IconKind.Close, new RectangleF(closeRect.X + 13, closeRect.Y + 13, 14, 14), closeHov ? Color.White : Theme.TextSecondary, 1.8f);
        _hits.Add(new HitZone(closeRect, "qr_close_x", () => { DialogResult = DialogResult.Cancel; Close(); }));
        Theme.DrawDivider(g, 0, Width, HeaderH);

        // ---- QR card
        float boxSize = 304f;
        float qrRadius = 32f;
        var qrCard = new RectangleF((Width - boxSize) / 2f, HeaderH + 22f, boxSize, boxSize);
        Theme.FillRound(g, qrCard, qrRadius, Color.White);
        if (_qr != null)
        {
            using var qrClip = Theme.RoundRect(qrCard, qrRadius);
            var st = g.Save();
            g.SetClip(qrClip, CombineMode.Intersect);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(_qr, qrCard);
            g.Restore(st);
        }
        else
        {
            Theme.DrawText(g, I18n.T("QR code unavailable", "QR-код недоступен"), PanelTypography.Get(12f), Theme.TextSecondary, qrCard, StringAlignment.Center, StringAlignment.Center);
        }
        Theme.StrokeRound(g, qrCard, qrRadius, Theme.Border);

        // ---- Address
        float addrY = qrCard.Bottom + 16f;
        Theme.DrawText(g, I18n.T("Wallet address", "Адрес кошелька"), PanelTypography.Get(11f, true), Theme.TextSecondary,
            new RectangleF(24, addrY, Width - 48, 18), StringAlignment.Center, StringAlignment.Center);
        Theme.DrawText(g, _way.Value, Theme.FontMono(9.2f), Theme.TextPrimary,
            new RectangleF(24, addrY + 20f, Width - 48, 42f), StringAlignment.Center, StringAlignment.Near, ellipsis: false, wrap: true);

        // ---- Footer
        float footerY = Height - FooterH;
        Theme.DrawDivider(g, 0, Width, footerY);
        float btnY = footerY + 14f;
        var btnFont = PanelTypography.Get(12f, true);

        string closeLbl = I18n.T("Close", "Закрыть");
        float closeW = Math.Max(98f, Theme.MeasureText(g, closeLbl, btnFont).Width + 32f);
        var closeBtn = new RectangleF(Width - 20f - closeW, btnY, closeW, 36f);
        Theme.DrawButton(g, closeBtn, closeLbl, ButtonKind.Subtle, closeBtn.Contains(_mousePos) ? ButtonState.Hover : ButtonState.Normal, btnFont, 9f);
        _hits.Add(new HitZone(closeBtn, "qr_close", () => { DialogResult = DialogResult.Cancel; Close(); }));

        string copyLbl = _copied ? I18n.T("Copied ✓", "Скопировано ✓") : I18n.T("Copy address", "Копировать адрес");
        float copyW = Math.Max(156f, Theme.MeasureText(g, copyLbl, btnFont).Width + 36f);
        var copyBtn = new RectangleF(closeBtn.Left - 10f - copyW, btnY, copyW, 36f);
        Theme.DrawButton(g, copyBtn, copyLbl, ButtonKind.Primary, copyBtn.Contains(_mousePos) ? ButtonState.Hover : ButtonState.Normal, btnFont, 9f);
        _hits.Add(new HitZone(copyBtn, "qr_copy", CopyAddress));

        using (var border = new Pen(Theme.BorderStrong)) g.DrawPath(border, winPath);
        g.Restore(saved);
    }
}
