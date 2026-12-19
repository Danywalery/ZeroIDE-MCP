using System.Drawing.Imaging;

namespace ZeroIDE.Mcp;

// A selected path is a pointer, not a file grant. Copied images and old snapshots have no LocalPath.
internal sealed record CollabAttachment(string Id, string Name, long Size, string Mime,
    string? LocalPath = null, bool IsDirectory = false)
{
    internal bool IsPath => LocalPath != null;
    internal string KindLabel => IsDirectory ? I18n.T("Folder", "Папка") : I18n.T("File", "Файл");
    internal string SizeLabel => Size >= 1024 * 1024 ? I18n.Format("{0:0.#} MB", "{0:0.#} МБ", Size / 1048576d)
        : Size >= 1024 ? I18n.Format("{0:0.#} KB", "{0:0.#} КБ", Size / 1024d) : I18n.Format("{0} B", "{0} Б", Size);
}

/// <summary>An existing reference, or a new private snapshot. Only a draft owns an incoming
/// file. The server moves it on commit, and removes abandoned snapshots after a day.</summary>
internal sealed class CollabDraftFile : IDisposable
{
    internal const int MaxCount = 10, MaxBytes = 20 * 1024 * 1024;
    internal CollabAttachment Info { get; }
    internal Bitmap? Preview { get; }
    readonly string? _incoming, _snapshot;

    CollabDraftFile(CollabAttachment info, string? incoming, string? snapshot)
    {
        Info = info; _incoming = incoming; _snapshot = snapshot;
        if (!info.IsPath && info.Mime.StartsWith("image/", StringComparison.Ordinal)) Preview = ReadPicture(64);
    }

    // Only a byte copy has a payload in the New table draft. Never read from a reference.
    internal void WriteSnapshot(Stream destination)
    {
        if (_incoming == null || _snapshot == null) throw new InvalidOperationException();
        using var source = File.OpenRead(_snapshot);
        if (source.Length != Info.Size) throw new InvalidDataException();
        source.CopyTo(destination);
    }

    internal object ToBody()
    {
        if (Info.Id.Length > 0) return new { id = Info.Id };
        if (Info.IsPath) return new { path = Info.LocalPath };
        return new { incoming = _incoming, name = Info.Name, size = Info.Size, mime = Info.Mime };
    }

    static string Root(string logDir) => Path.Combine(Path.GetDirectoryName(CollabStore.Dir(logDir))!, "collab-files");

    internal static CollabDraftFile Existing(string logDir, string tableId, CollabAttachment info)
    {
        string? snapshot = null;
        // Only the server's two generated IDs can identify an existing image. A display name
        // is never a file-system component. Removing this chip never deletes a saved copy.
        if (!info.IsPath && info.Mime.StartsWith("image/", StringComparison.Ordinal) && tableId.StartsWith("t_", StringComparison.Ordinal)
            && tableId.Length > 2 && tableId[2..].All(char.IsAsciiHexDigit)
            && info.Id.Length > 1 && info.Id[0] == 'A' && info.Id[1..].All(char.IsAsciiDigit))
            snapshot = Path.Combine(Root(logDir), tableId, info.Id + ".blob");
        return new CollabDraftFile(info, null, snapshot);
    }

    internal static string LocalName(string path)
    {
        // Reject network, device, drive-relative and invalid paths before any file-system lookup.
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':'
            || path[2] is not ('\\' or '/') || path.AsSpan(2).IndexOfAny("<>:\"|?*") >= 0 || path.Any(char.IsControl))
            throw new IOException(I18n.T("Choose a file or folder on a local drive.", "Выберите файл или папку на локальном диске."));
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (full.Length > 2048) throw new IOException(I18n.T("The path is longer than 2048 characters.", "Путь длиннее 2048 знаков."));
        return full;
    }

    static CollabDraftFile Pointer(string path, bool directory, long size)
    {
        string name = Path.GetFileName(path);
        return new CollabDraftFile(new CollabAttachment("", name.Length > 0 ? name : path, size, "", path, directory), null, null);
    }

    internal static CollabDraftFile FromPath(string source)
    {
        string path = LocalName(source);
        bool directory = (File.GetAttributes(path) & FileAttributes.Directory) != 0;
        return Pointer(path, directory, directory ? 0 : new FileInfo(path).Length);
    }

    // A draft must remain editable even after a file moves. Do not walk, open or resolve a saved path.
    internal static CollabDraftFile RestorePath(CollabAttachment info) =>
        Pointer(LocalName(info.LocalPath!), info.IsDirectory, info.Size);

    internal static CollabDraftFile FromImage(string logDir, Image image)
    {
        if ((long)image.Width * image.Height > 48_000_000)
            throw new IOException(I18n.T("The image is too large. Paste a smaller image.", "Слишком большое изображение. Вставьте снимок поменьше."));
        using var png = new MemoryStream();
        image.Save(png, ImageFormat.Png);
        png.Position = 0;
        return Copy(logDir, png, $"Clipboard-{DateTime.Now:yyyyMMdd-HHmmss}.png", "image/png");
    }

    internal static CollabDraftFile Copy(string logDir, Stream input, string name, string mime, long? storedSize = null)
    {
        long size = storedSize ?? input.Length;
        if (size > MaxBytes) throw new IOException(I18n.T("Choose a file up to 20 MB.", "Выберите файл не больше 20 МБ."));
        if (size <= 0) throw new IOException(I18n.T("The file is empty.", "Файл пуст."));
        var dir = Directory.CreateDirectory(Path.Combine(Root(logDir), "incoming"));
        string token = Guid.NewGuid().ToString("N"), path = Path.Combine(dir.FullName, token + ".blob");
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output)
            {
                // A restored entry is not seekable. Enforce its size while reading, not just in metadata.
                long left = size;
                byte[] buffer = new byte[Math.Min(81920L, left)];
                while (left > 0)
                {
                    int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                    if (n == 0) throw new EndOfStreamException();
                    output.Write(buffer, 0, n); left -= n;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException();
            }
            if (name.Length > 120)
            {
                // Retain the extension and never split a UTF-16 pair at either end of the ellipsis.
                int head = char.IsHighSurrogate(name[95]) ? 95 : 96;
                int tail = char.IsLowSurrogate(name[^23]) ? 22 : 23;
                name = name[..head] + "…" + name[^tail..];
            }
            var info = new CollabAttachment("", name, (int)size, mime);
            return new CollabDraftFile(info, token, path);
        }
        catch { RemoveSnapshot(path); throw; }
    }

    internal Bitmap? ReadPicture(int maxSide = 0)
    {
        if (_snapshot == null || !Info.Mime.StartsWith("image/", StringComparison.Ordinal)) return null;
        try
        {
            using var file = File.OpenRead(_snapshot);
            if (file.Length > MaxBytes) return null;
            using var image = Image.FromStream(file, false, false);
            if ((long)image.Width * image.Height > 48_000_000) return null;
            if (maxSide <= 0) return new Bitmap(image); // detach from the stream before returning
            double scale = (double)maxSide / Math.Max(image.Width, image.Height);
            return new Bitmap(image, Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)));
        }
        catch { return null; } // A missing or unsupported preview does not prevent removing the attachment.
    }

    static void RemoveSnapshot(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { } // Server cleanup also covers an interrupted or locked draft.
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        Preview?.Dispose();
        if (_incoming != null && _snapshot != null) RemoveSnapshot(_snapshot);
    }
}

/// <summary>The task field shared by Create, Edit and Reopen. The draft lives here, not in
/// the clipboard or the table: a layout change, failed POST or an expanded view keeps it intact.</summary>
internal sealed class CollabTaskEditor : UserControl
{
    internal const int TextLimit = 8000;
    readonly string _logDir, _initialText;
    readonly string[] _originalIds;
    readonly List<CollabDraftFile> _files = new();
    readonly CollabTextArea _area;
    readonly Label _problem = new() { Visible = false, Font = Theme.Small, ForeColor = Theme.DangerText,
        UseMnemonic = false, AutoEllipsis = true, AccessibleRole = AccessibleRole.Alert, TextAlign = ContentAlignment.MiddleLeft };
    int ProblemHeight => _problem.Text.Length == 0 ? 0 : 46;
    readonly FlowLayoutPanel _strip = new() { AutoScroll = true, WrapContents = true, TabIndex = 5 };
    readonly CollabLink _attach, _folder, _paste, _expand;
    readonly ToolTip _tip = new();
    readonly bool _creating;
    bool _expanded;
    internal event Action? HeightChanged, ExpandRequested;
    internal TextBox Editor => _area.Editor;
    internal bool Busy { get; private set; }
    internal string TaskText => Normalize(Editor.Text);
    internal bool WordingChanged => TaskText != _initialText;
    internal bool FilesChanged => !_originalIds.SequenceEqual(_files.Select(f => f.Info.Id));
    internal bool Changed => WordingChanged || FilesChanged;
    internal object[] Attachments() => _files.Select(f => f.ToBody()).ToArray();
    internal CollabDraftFile[] DraftFiles() => _files.ToArray();

    // Swap only once every saved file has been staged successfully.
    internal void RestoreDraft(string text, CollabDraftFile[] files)
    {
        foreach (var file in _files) file.Dispose();
        _files.Clear(); _files.AddRange(files);
        Editor.Text = text; Editor.Select(Editor.TextLength, 0);
        ReportProblem(""); RefreshFiles();
    }
    static string Normalize(string text) => text.ReplaceLineEndings("\n").Trim();

    internal CollabTaskEditor(string logDir, string text = "", string tableId = "", IEnumerable<CollabAttachment>? attached = null)
    {
        _logDir = logDir; _initialText = Normalize(text); _creating = tableId.Length == 0;
        DoubleBuffered = true; TabStop = false; BackColor = Theme.Bg1; AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.ResizeRedraw, true);
        _area = new CollabTextArea(I18n.T("Describe the goal, details and expected result…", "Опишите цель, детали и ожидаемый результат…")) { TabIndex = 0 };
        Editor.AccessibleName = I18n.T("Table task", "Задача стола");
        Editor.ScrollBars = ScrollBars.Vertical;
        Editor.MaxLength = 0; // Validate the actual submitted length; never silently clip text on paste.
        Editor.Text = text.ReplaceLineEndings("\r\n");
        Editor.Select(0, 0);
        DarkScroll.Apply(Editor); DarkScroll.Apply(_strip);
        _attach = new CollabLink(IconKind.File) { Text = I18n.T("Files…", "Файлы…"), TabIndex = 1 };
        _folder = new CollabLink(IconKind.Folder) { Text = I18n.T("Folder…", "Папка…"), TabIndex = 2 };
        _paste = new CollabLink { Text = I18n.T("Paste", "Вставить"), TabIndex = 3 };
        _expand = new CollabLink { Visible = _creating, TabIndex = 4 };
        _attach.Click += (_, _) => PickFiles();
        _folder.Click += (_, _) => PickFolder();
        _paste.Click += (_, _) => Paste(false);
        _expand.Click += (_, _) => ExpandRequested?.Invoke();
        _tip.SetToolTip(_attach, I18n.T("Share file paths only. Access permissions stay the same.",
            "Участники увидят только пути к файлам. Права доступа не изменятся."));
        _tip.SetToolTip(_folder, I18n.T("Share a single folder path. Contents are not copied or listed.",
            "Передать один путь к папке. Содержимое не копируется и не перечисляется."));
        _tip.SetToolTip(_paste, I18n.T("Paste text, an image, files or folders (Ctrl+V)", "Вставить текст, снимок, файлы или папки (Ctrl+V)"));
        Editor.TextChanged += (_, _) => { Invalidate(); HeightChanged?.Invoke(); };
        Editor.KeyDown += (_, e) =>
        {
            if (e.KeyData == (Keys.Control | Keys.V) || e.KeyData == (Keys.Shift | Keys.Insert))
                e.SuppressKeyPress = Paste(true);
        };
        Controls.AddRange(new Control[] { _area, _attach, _folder, _paste, _expand, _strip, _problem });
        foreach (var c in new Control[] { this, _area, Editor, _strip })
        {
            c.AllowDrop = true;
            c.DragEnter += (_, e) => e.Effect = !Busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true
                ? DragDropEffects.Copy & e.AllowedEffect : DragDropEffects.None;
            c.DragDrop += (_, e) =>
            {
                if (!Busy && e.Data?.GetData(DataFormats.FileDrop) is string[] paths) Import(paths);
            };
        }
        if (attached != null)
            foreach (var meta in attached) _files.Add(CollabDraftFile.Existing(logDir, tableId, meta));
        _originalIds = _files.Select(f => f.Info.Id).ToArray();
        SetExpanded(!_creating);
        RefreshFiles();
    }

    internal void SetExpanded(bool expanded)
    {
        _expanded = expanded;
        _expand.Text = expanded ? I18n.T("Show settings", "К параметрам") : I18n.T("Expand", "Развернуть");
        PerformLayout(); Invalidate();
    }

    internal int InlineHeight(int width)
    {
        int chrome = 71 + ProblemHeight + (_files.Count > 0 ? 60 : 0);
        if (Editor.TextLength > 2048) return chrome + 256;
        int textHeight = TextRenderer.MeasureText(Editor.Text, Editor.Font, new Size(Math.Max(100, width - 52), 256),
            TextFormatFlags.TextBoxControl | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        return chrome + Math.Clamp(textHeight + 32, 105, 256);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_expand == null) return;
        int w = ClientSize.Width, h = ClientSize.Height;
        int stripHeight = _files.Count == 0 ? 0 : _expanded && h > 340 && _files.Count > 2 ? 116 : 60;
        _problem.Bounds = new Rectangle(0, 30, w, ProblemHeight);
        _area.Bounds = new Rectangle(0, 30 + ProblemHeight, w, Math.Max(54, h - 71 - stripHeight - ProblemHeight));
        int top = _area.Bottom + 4;
        _attach.Bounds = new Rectangle(0, top, 110, 32);
        _folder.Bounds = new Rectangle(118, top, 110, 32);
        _paste.Bounds = new Rectangle(244, top, 86, 32);
        _expand.Bounds = new Rectangle(w - 120, 0, 120, 28);
        _strip.Bounds = new Rectangle(0, top + 37, w, stripHeight);
        int cols = Math.Clamp(w / 270, 1, 4), width = Math.Max(140, (w - SystemInformation.VerticalScrollBarWidth - 4) / cols - 6);
        foreach (Control chip in _strip.Controls) chip.Width = width;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        AccessDialogDrawing.Label(g, _creating ? I18n.T("Task (optional)", "Задача (необязательно)") : Editor.AccessibleName!, 0, 3, Width - 248);
        int count = TaskText.Length;
        Theme.DrawText(g, $"{count} / {TextLimit}", Theme.Small, count > TextLimit ? Theme.DangerText : Theme.TextTertiary,
            new RectangleF(Width - (_creating ? 246 : 114), 0, 112, 28), StringAlignment.Far);
        string hint = Busy ? I18n.T("Adding…", "Добавление…")
            : Width < 628 ? I18n.T("Ctrl+V · Up to 10 items", "Ctrl+V · До 10 вложений")
            : I18n.T("Drop or Ctrl+V · Up to 10 items", "Перетащите или Ctrl+V · До 10 вложений");
        Theme.DrawText(g, hint, Theme.Small, Theme.TextSecondary, new RectangleF(332, _attach.Top, Math.Max(0, Width - 334), 32), StringAlignment.Far);
    }

    internal void ReportProblem(string text)
    {
        if (_problem.Text == text) return;
        _problem.Text = text;
        _problem.Visible = text.Length > 0;
        _tip.SetToolTip(_problem, text);
        PerformLayout(); HeightChanged?.Invoke(); Invalidate();
        if (text.Length > 0) Editor.Focus();
    }

    internal bool ValidForSave()
    {
        if (Busy) return false;
        if (TaskText.Length > TextLimit)
        {
            ReportProblem(I18n.T("Shorten the task to 8000 characters. The draft is still here.", "Сократите задачу до 8000 знаков. Черновик сохранён в окне."));
            return false;
        }
        if (!_creating && WordingChanged && TaskText.Length == 0)
        {
            ReportProblem(I18n.T("Enter a task before saving.", "Введите задачу перед сохранением."));
            return false;
        }
        ReportProblem("");
        return true;
    }

    internal bool MayClose(FormClosingEventArgs e, DialogResult result)
    {
        if (e.CloseReason is not (CloseReason.UserClosing or CloseReason.None) || result == DialogResult.OK) return true;
        if (Busy) return false;
        return !Changed || MessageBox.Show(this, I18n.T("Discard the changes to this task and its attachments?", "Отменить изменения задачи и вложений?"),
            I18n.T("Unsaved changes", "Несохранённые изменения"), MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    void Warn(string message) => MessageBox.Show(this, message, I18n.T("Table task", "Задача стола"), MessageBoxButtons.OK, MessageBoxIcon.Warning);

    void PickFiles()
    {
        if (Busy) return;
        using var picker = new OpenFileDialog { Multiselect = true, RestoreDirectory = true, Title = I18n.T("Attach files", "Прикрепить файлы"),
            Filter = I18n.T("All files|*.*|Pictures|*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp", "Все файлы|*.*|Изображения|*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp") };
        if (picker.ShowDialog(this) == DialogResult.OK) Import(picker.FileNames);
    }

    void PickFolder()
    {
        if (Busy) return;
        using var picker = new FolderBrowserDialog { Description = I18n.T("Attach a folder", "Прикрепить папку"),
            UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (picker.ShowDialog(this) == DialogResult.OK) Import([picker.SelectedPath]);
    }

    // A text shortcut stays native (caret, selection and Ctrl+Z). File drops take precedence
    // over Explorer's additional text representation, screenshots over their HTML alternative.
    bool Paste(bool shortcut)
    {
        try
        {
            if (Clipboard.ContainsFileDropList()) { Import(Clipboard.GetFileDropList().Cast<string>().ToArray()); return true; }
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image) { Import(Array.Empty<string>(), image); return true; }
            if (shortcut) return false;
            if (Clipboard.ContainsText()) { Editor.Focus(); Editor.Paste(); }
            else Warn(I18n.T("Copy a picture, files or text first.", "Сначала скопируйте изображение, файлы или текст."));
        }
        catch (Exception) { Warn(I18n.T("The clipboard is unavailable. Try again.", "Буфер обмена недоступен. Повторите попытку.")); }
        return true;
    }

    void Import(string[] paths, Image? image = null) => _ = ImportAsync(paths, image);

    internal async Task ImportAsync(string[] paths, Image? image = null)
    {
        using (image)
        {
            if (Busy) return;
            // The server accepts each path once. A second drop must not consume slots or block a later save.
            var seen = _files.Where(f => f.Info.IsPath).Select(f => f.Info.LocalPath!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unique = new List<string>();
            var errors = new List<string>();
            int free = CollabDraftFile.MaxCount - _files.Count - (image == null ? 0 : 1);
            foreach (string source in paths)
            {
                try
                {
                    string full = CollabDraftFile.LocalName(source);
                    if (seen.Add(full)) unique.Add(full);
                }
                catch (Exception ex) { errors.Add(ex.Message); }
                if (unique.Count > free) break;
            }
            if (unique.Count > free)
            {
                Warn(I18n.T("Up to 10 attachments. Remove one or choose fewer.", "До 10 вложений. Уберите одно или выберите меньше.")); return;
            }
            Busy = true;
            _attach.Enabled = _folder.Enabled = _paste.Enabled = _strip.Enabled = false;
            Invalidate();
            try
            {
                if (image != null) Add(await Task.Run(() => CollabDraftFile.FromImage(_logDir, image)));
                foreach (string path in unique)
                {
                    if (IsDisposed) break;
                    try { Add(await Task.Run(() => CollabDraftFile.FromPath(path))); }
                    catch (Exception ex) { errors.Add(Path.GetFileName(path) + ": " + ex.Message); }
                }
            }
            catch (Exception ex) { errors.Add(ex.Message); }
            finally
            {
                Busy = false;
                if (!IsDisposed)
                {
                    _attach.Enabled = _folder.Enabled = _paste.Enabled = _strip.Enabled = true;
                    RefreshFiles(); Editor.Focus();
                    if (errors.Count > 0) Warn(I18n.T("Not attached:", "Не удалось прикрепить:") + "\n" + string.Join("\n", errors));
                }
            }
        }
    }

    // Only staged copies are owned by the editor; removing a path never touches its target.
    internal void Add(CollabDraftFile file)
    {
        if (IsDisposed) { file.Dispose(); return; }
        if (_files.Count >= CollabDraftFile.MaxCount)
        {
            file.Dispose();
            throw new InvalidOperationException(I18n.T("Up to 10 attachments.", "До 10 вложений."));
        }
        _files.Add(file);
        if (!Busy) RefreshFiles();
    }

    void RefreshFiles()
    {
        _strip.SuspendLayout();
        while (_strip.Controls.Count > 0) _strip.Controls[0].Dispose();
        foreach (var f in _files)
        {
            Panel chip = f.Preview == null ? new Panel() : new CollabImageChip(f);
            chip.Height = 50; chip.Margin = new Padding(0, 2, 6, 4); chip.AccessibleName = f.Info.LocalPath ?? f.Info.Name;
            var remove = new AccessActionButton(ButtonKind.Subtle, IconKind.Close)
            {
                Size = new Size(32, 32), AccessibleName = I18n.Format("Remove {0}", "Убрать {0}", f.Info.Name), BackColor = Theme.Surface,
            };
            remove.Click += (_, _) =>
            {
                if (!_files.Remove(f)) return;
                f.Dispose(); RefreshFiles(); Editor.Focus();
            };
            chip.Controls.Add(remove);
            chip.Resize += (_, _) => { remove.Location = new Point(chip.Width - 39, 9); chip.Invalidate(); };
            chip.Paint += (_, e) => PaintChip(e.Graphics, chip.Width, f);
            if (f.Info.IsPath) _tip.SetToolTip(chip, f.Info.KindLabel + " · " + f.Info.LocalPath);
            else if (f.Preview == null) _tip.SetToolTip(chip, f.Info.Name + " · " + f.Info.SizeLabel);
            _tip.SetToolTip(remove, remove.AccessibleName);
            _strip.Controls.Add(chip);
        }
        _strip.Visible = _files.Count > 0;
        _strip.ResumeLayout();
        PerformLayout(); Invalidate(); HeightChanged?.Invoke();
        if (_strip.Controls.Count > 0) _strip.ScrollControlIntoView(_strip.Controls[_strip.Controls.Count - 1]);
    }

    static void PaintChip(Graphics g, int width, CollabDraftFile file)
    {
        Theme.PrepareGraphics(g);
        Theme.FillRound(g, new RectangleF(0, 0, width, 50), Theme.RadiusControl, Theme.Surface);
        if (file.Preview is { } img)
        {
            float w = img.Width / 2f, h = img.Height / 2f;
            g.DrawImage(img, new RectangleF(25 - w / 2, 25 - h / 2, w, h));
        }
        else Theme.DrawIcon(g, file.Info.IsDirectory ? IconKind.Folder : IconKind.File, new RectangleF(14, 14, 22, 22), Theme.Teal);
        Theme.DrawText(g, file.Info.Name, Theme.SmallStrong, Theme.TextPrimary, new RectangleF(50, 4, width - 94, 22));
        string caption = file.Info.IsPath ? file.Info.KindLabel + " · " + file.Info.LocalPath
            : file.Info.SizeLabel + (file.Preview != null ? I18n.T(" · Open", " · Открыть") : "");
        Theme.DrawText(g, caption, Theme.Caption, file.Preview != null ? Theme.AccentText : Theme.TextSecondary, new RectangleF(50, 25, width - 94, 20));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
            foreach (var f in _files) f.Dispose();
            _files.Clear();
        }
        base.Dispose(disposing);
    }
}

/// <summary>One owner action per submission. In particular, never open a closed table
/// and then try to change its task in a second request.</summary>
internal sealed class CollabTaskDialog : Form
{
    readonly TrayContext _ctx;
    readonly CollabTable _table;
    readonly bool _reopen;
    readonly AccessActionButton _save, _cancel;
    readonly CollabLink _versions;
    bool _posting;
    internal CollabTaskEditor Field { get; }
    internal string JoinPhrase { get; private set; } = "";

    internal CollabTaskDialog(TrayContext ctx, CollabTable table, bool reopen)
    {
        _ctx = ctx; _table = table; _reopen = reopen;
        Text = (reopen ? I18n.T("Reopen table", "Открыть стол заново") : I18n.T("Edit table task", "Изменить задачу стола")) + " #" + table.Code;
        StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
        KeyPreview = true; AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        Theme.ApplyLogo(this); Theme.StyleForm(this);
        MinimumSize = new Size(612, 448);
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(830, wa.Width - 36), Math.Min(680, wa.Height - 36));
        Field = new CollabTaskEditor(ctx.Config.LogDir, table.Task, table.Id, table.Attachments) { TabIndex = 0 };
        _cancel = new AccessActionButton(ButtonKind.Secondary) { Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel, TabIndex = 2 };
        _save = new AccessActionButton(ButtonKind.Primary) { Text = reopen ? I18n.T("Reopen and copy phrase", "Открыть и скопировать фразу")
            : I18n.T("Save task", "Сохранить задачу"), TabIndex = 1 };
        _versions = new CollabLink { Visible = table.TaskHistory.Count > 0, Text = I18n.T("Past versions", "Прошлые версии"), TabIndex = 3 };
        _versions.Click += (_, _) => ShowVersions(this, table);
        _save.Enabled = reopen || Field.Changed;
        Field.HeightChanged += () => _save.Enabled = !_posting && (_reopen || Field.Changed);
        _save.Click += (_, _) => Submit();
        Controls.AddRange(new Control[] { Field, _cancel, _save, _versions });
        CancelButton = _cancel;
        Shown += (_, _) => Field.Editor.Focus();
        Resize += (_, _) => Arrange();
        Arrange();
    }

    void Arrange()
    {
        int w = ClientSize.Width, h = ClientSize.Height;
        _versions.Bounds = new Rectangle(w - 172, 12, 150, 32);
        Field.Bounds = new Rectangle(24, 92, w - 48, h - 172);
        _cancel.Bounds = new Rectangle(w - 412, h - 62, 112, 42);
        _save.Bounds = new Rectangle(w - 288, h - 62, 264, 42);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; Theme.PrepareGraphics(g);
        int w = ClientSize.Width;
        Theme.DrawText(g, I18n.Format("Table #{0}  ·  Version {1}", "Стол #{0}  ·  Версия {1}", _table.Code, _table.TaskRev),
            Theme.Title, Theme.TextPrimary, new RectangleF(24, 12, w - 212, 32));
        string hint = _reopen
            ? I18n.T("New chats will join. The feed, decisions and completed work stay. Unfinished parts will be available again.",
                "За стол сядут новые чаты. Лента, решения и готовые части сохранятся. Незавершённые части снова можно будет взять.")
            : I18n.T("Members will see the new task. The current phase, votes and work stay in place.",
                "Участники увидят новую задачу. Текущая фаза, голоса и ход работы сохранятся.");
        Theme.DrawText(g, hint, Theme.Small, Theme.TextSecondary, new RectangleF(24, 46, w - 48, 42), vertical: StringAlignment.Near, wrap: true);
        Theme.DrawText(g, _posting ? I18n.T("Saving…", "Сохранение…") : "Ctrl+Enter", Theme.Small, Theme.TextTertiary,
            new RectangleF(24, _save.Top, w - 448, _save.Height));
    }

    internal object RequestBody()
    {
        // Omission means keep, not clear. In particular, a table with no owner text
        // can accept a file-only revision, and removing the last file sends an explicit [].
        var body = new Dictionary<string, object> { ["table"] = _table.Id, ["expectedTaskRev"] = _table.TaskRev };
        if (!_reopen) body["phase"] = "keep";
        if (Field.WordingChanged) body["task"] = Field.TaskText;
        if (Field.FilesChanged) body["attachments"] = Field.Attachments();
        return body;
    }

    async void Submit()
    {
        if (_posting || !Field.ValidForSave()) return;
        if (!_reopen && !Field.Changed) { Field.Editor.Focus(); return; }
        _posting = true;
        _save.Enabled = _cancel.Enabled = Field.Enabled = _versions.Enabled = false;
        UseWaitCursor = true; Invalidate();
        var (ok, error, body) = await _ctx.CollabCallAsync(_reopen ? "reopen" : "task", RequestBody());
        _posting = false;
        if (IsDisposed) return;
        UseWaitCursor = false;
        _save.Enabled = _cancel.Enabled = Field.Enabled = _versions.Enabled = true;
        Invalidate();
        if (!ok) { Field.ReportProblem(error); return; }
        if (_reopen)
        {
            // A different table might now own the old short code. Only copy the committed code.
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(body);
                if (json.RootElement.TryGetProperty("table", out var row) && row.TryGetProperty("code", out var code)
                    && code.ValueKind == System.Text.Json.JsonValueKind.String && code.GetString() is { Length: > 0 } value)
                    JoinPhrase = CollabTable.JoinPromptFor(new CollabTable { Code = value, Scenario = _table.Scenario });
            }
            catch (System.Text.Json.JsonException) { }
            if (JoinPhrase.Length == 0 && CollabStore.Find(_ctx.Config.LogDir, _table.Id) is { IsOpen: true } saved)
                JoinPhrase = saved.JoinPrompt;
        }
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == (Keys.Control | Keys.Enter)) { e.SuppressKeyPress = true; Submit(); return; }
        base.OnKeyDown(e);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_posting || !Field.MayClose(e, DialogResult)) e.Cancel = true;
        base.OnFormClosing(e);
    }

    internal static void ShowVersions(IWin32Window owner, CollabTable table)
    {
        using var window = new Form { Text = I18n.Format("Task versions · #{0}", "Версии задачи · #{0}", table.Code),
            StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false, MinimizeBox = false,
            Size = new Size(700, 500), MinimumSize = new Size(450, 320), Padding = new Padding(16), KeyPreview = true };
        Theme.StyleForm(window); Theme.ApplyLogo(window);
        var parts = new List<string> { I18n.Format("Version {0} · current", "Версия {0} · текущая", table.TaskRev) + "\n" + table.TaskDisplay };
        foreach (var version in table.TaskHistory.OrderByDescending(v => v.Rev))
        {
            string date = DateTimeOffset.TryParse(version.At, out var when) ? " · " + when.ToLocalTime().ToString("g") : "";
            parts.Add(I18n.Format("Version {0}", "Версия {0}", version.Rev) + date + "\n" + version.Text);
        }
        var text = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = true, Font = Theme.Body,
            BackColor = Theme.Bg1, ForeColor = Theme.TextPrimary, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
            Text = string.Join("\n\n", parts).ReplaceLineEndings("\r\n"), AccessibleName = window.Text };
        DarkScroll.Apply(text); window.Controls.Add(text);
        window.Shown += (_, _) => text.Select(0, 0);
        window.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) window.Close(); };
        window.ShowDialog(owner);
    }
}

internal sealed partial class TrayContext
{
    internal bool EditCollabTask(CollabTable table, IWin32Window? owner = null)
    {
        if (!table.IsOpen) return false;
        using var dialog = new CollabTaskDialog(this, table, reopen: false);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    internal bool ReopenWithTask(CollabTable table, IWin32Window? owner = null)
    {
        if (table.IsOpen) return false;
        using var dialog = new CollabTaskDialog(this, table, reopen: true);
        if (dialog.ShowDialog(owner) != DialogResult.OK) return false;
        CopyCollabPhrase(dialog.JoinPhrase);
        return true;
    }

    internal void CopyCollabPhrase(string prompt)
    {
        TrayPopupForm.CollabShowNormal = false;
        if (prompt.Length > 0)
        {
            try
            {
                Clipboard.SetText(prompt);
                Balloon(I18n.T("Join phrase copied", "Фраза подключения скопирована"),
                    I18n.T("Paste it into each chat you want to join the table.", "Вставьте её в каждый чат, который сядет за стол."));
                return;
            }
            catch (System.Runtime.InteropServices.ExternalException) { }
        }
        Balloon(I18n.T("The table is open", "Стол открыт"),
            I18n.T("Couldn't copy automatically. Click Phrase in the table panel.", "Не удалось скопировать автоматически. Нажмите «Фраза» в панели стола."));
    }
}
