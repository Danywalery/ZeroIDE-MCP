using System.IO.Compression;
using System.Text.Json;

namespace ZeroIDE.Mcp;

// The editable fields, not a create request. Preserve even text that needs shortening, the
// inactive mode's choices and the raw budget inputs. References keep the path; copied images never keep an incoming ID.
internal sealed record CollabDraftSettings(string Text, bool Split, int Scenario, int Ideas,
    int Members, int Rounds, bool More, string Posts, string Minutes);

/// <summary>One private slot outside both the table list and the server's 24 h incoming cleanup.
/// The archive is just a container. Entry names come from indexes, never from the manifest.</summary>
internal static class CollabTaskDraft
{
    const int ManifestLimit = 1024 * 1024;
    sealed record Manifest(int Version, Guid Id, CollabDraftSettings Settings, CollabAttachment[] Files);
    internal static string Location(string logDir) =>
        Path.Combine(Path.GetDirectoryName(CollabStore.Dir(logDir))!, "collab-new-table.draft");

    internal static void Save(string logDir, CollabDraftSettings settings, CollabDraftFile[] files)
    {
        if (files.Length > CollabDraftFile.MaxCount) throw new InvalidDataException();
        // V1 stores only copies. V2 keeps the same entry indexes, with no entry for a path.
        var manifest = new Manifest(files.Any(f => f.Info.IsPath) ? 2 : 1, Guid.NewGuid(), settings, files.Select(f => f.Info).ToArray());
        var json = JsonSerializer.SerializeToUtf8Bytes(manifest);
        if (json.Length > ManifestLimit) throw new IOException(I18n.T("Too much text for a draft.", "В черновике слишком много текста."));
        string slot = Location(logDir), staging = slot + "." + manifest.Id.ToString("N") + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(slot)!);
        try
        {
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    using (var meta = zip.CreateEntry("draft.json", CompressionLevel.NoCompression).Open()) meta.Write(json);
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (files[i].Info.IsPath) continue;
                        using var blob = zip.CreateEntry($"{i}.blob", CompressionLevel.NoCompression).Open();
                        files[i].WriteSnapshot(blob);
                    }
                }
                output.Flush(flushToDisk: true);
            }
            File.Move(staging, slot, overwrite: true); // replace only after all copies and the directory are complete
        }
        finally
        {
            try { File.Delete(staging); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static Manifest ReadManifest(ZipArchive zip)
    {
        var entry = zip.GetEntry("draft.json");
        if (entry == null || entry.Length is <= 0 or > ManifestLimit) throw new InvalidDataException();
        using var stream = entry.Open();
        byte[] json = new byte[entry.Length];
        stream.ReadExactly(json);
        if (stream.ReadByte() != -1) throw new InvalidDataException();
        var m = JsonSerializer.Deserialize<Manifest>(json);
        if (m == null || m.Version is not (1 or 2) || m.Id == Guid.Empty || m.Settings is not { Text: not null, Posts: not null, Minutes: not null }
            || m.Files == null || m.Files.Length > CollabDraftFile.MaxCount || m.Files.Any(f => f == null || f.Id != "" || (m.Version == 1 && f.IsPath))
            || zip.Entries.Count != m.Files.Count(f => !f.IsPath) + 1)
            throw new InvalidDataException();
        return m;
    }

    internal static (Guid Id, CollabDraftSettings Settings, CollabDraftFile[] Files) Load(string logDir)
    {
        using var zip = ZipFile.OpenRead(Location(logDir));
        var m = ReadManifest(zip);
        var files = new List<CollabDraftFile>();
        try
        {
            for (int i = 0; i < m.Files.Length; i++)
            {
                var info = m.Files[i];
                var entry = zip.GetEntry($"{i}.blob");
                if (info.IsPath)
                {
                    if (entry != null) throw new InvalidDataException();
                    files.Add(CollabDraftFile.RestorePath(info));
                    continue;
                }
                if (string.IsNullOrWhiteSpace(info.Name) || info.Name.Length > 120
                    || info.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || string.IsNullOrEmpty(info.Mime)
                    || info.Size is <= 0 or > CollabDraftFile.MaxBytes || entry == null || entry.Length != info.Size)
                    throw new InvalidDataException();
                using var input = entry.Open();
                files.Add(CollabDraftFile.Copy(logDir, input, info.Name, info.Mime, info.Size));
            }
            return (m.Id, m.Settings, files.ToArray());
        }
        catch
        {
            foreach (var file in files) file.Dispose();
            throw;
        }
    }

    // A successful submission consumes only the draft that was actually restored. A separate
    // blank table or a more recent draft must not be cleared by an earlier dialog.
    internal static void Remove(string logDir, Guid? expected = null)
    {
        string slot = Location(logDir);
        if (expected.HasValue)
        {
            if (!File.Exists(slot)) return;
            using var zip = ZipFile.OpenRead(slot);
            if (ReadManifest(zip).Id != expected) return;
        }
        File.Delete(slot);
    }
}

internal sealed partial class CollabNewTableDialog
{
    readonly Panel _draftBar = new() { Visible = false, BackColor = Theme.Surface, TabIndex = 13 };
    readonly Label _draftLabel = new() { Font = Theme.SmallStrong, ForeColor = Theme.TextPrimary,
        TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    readonly AccessActionButton _restore = new(ButtonKind.Secondary) { Text = I18n.T("Restore", "Восстановить"), BackColor = Theme.Surface };
    readonly AccessActionButton _forget = new(ButtonKind.Danger) { Text = I18n.T("Delete", "Удалить"), BackColor = Theme.Surface, TabIndex = 1 };
    Guid? _restored;
    CollabDraftSettings? _baseline, _blank;
    CollabDraftFile[] _baselineFiles = [];
    bool _offerDraft;
    string _busyText = "";

    internal CollabDraftSettings CaptureSettings() => new(_task.Editor.Text, _isSplit, _scenario.SelectedIndex,
        _ideas.SelectedIndex, _members.SelectedIndex, _rounds.SelectedIndex, _showMore, _maxPosts.Editor.Text, _maxMinutes.Editor.Text);
    internal bool HasUnsavedDraft => _baseline != CaptureSettings() || !_baselineFiles.SequenceEqual(_task.DraftFiles());

    void InitDraft()
    {
        _baseline = _blank = CaptureSettings();
        _draftBar.Controls.AddRange([_draftLabel, _restore, _forget]);
        _restore.Click += async (_, _) =>
        {
            if (_posting || _task.Busy) return;
            if (HasUnsavedDraft && MessageBox.Show(this,
                I18n.T("Replace the current fields and attachments with the saved draft?", "Заменить введённые данные и вложения сохранённым черновиком?"),
                _restore.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            await RestoreDraftAsync();
        };
        _forget.Click += (_, _) =>
        {
            if (_ctx == null || _posting || _task.Busy) return;
            if (MessageBox.Show(this, I18n.T("Delete the saved copy and its attachments? The form won't change.",
                "Удалить сохранённый черновик с вложениями? Данные в окне останутся."), I18n.T("Delete draft", "Удалить черновик"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                CollabTaskDraft.Remove(_ctx.Config.LogDir);
                _restored = null; _baselineFiles = [];
                _baseline = _blank;
                RefreshDraftBar();
            }
            catch (Exception ex) { DraftError(I18n.T("Could not delete the draft.", "Не удалось удалить черновик."), ex); }
        };
        RefreshDraftBar();
    }

    void RefreshDraftBar()
    {
        var file = _ctx == null ? null : new FileInfo(CollabTaskDraft.Location(_ctx.Config.LogDir));
        _draftBar.Visible = _offerDraft = file?.Exists == true;
        _restore.Visible = !_restored.HasValue;
        if (_offerDraft) _draftLabel.Text = _restored.HasValue ? I18n.T("Draft restored", "Черновик восстановлен")
            : I18n.Format("Local draft · {0:g}", "Черновик на этом ПК · {0:g}", file!.LastWriteTime);
        Relayout();
    }

    int PlaceDraftBar(int width)
    {
        if (!_offerDraft) return 0;
        _draftBar.Bounds = new Rectangle(28, 100, width - 56, 48);
        _forget.Bounds = new Rectangle(_draftBar.Width - 110, 6, 104, 36);
        _restore.Bounds = new Rectangle(_forget.Left - 152, 6, 144, 36);
        _draftLabel.Bounds = new Rectangle(14, 0, _restore.Left - 22, 48);
        return 58;
    }

    void SetBusy(string message)
    {
        _busyText = message; _posting = message.Length != 0; UseWaitCursor = _posting;
        _viewport.Enabled = _create.Enabled = _cancel.Enabled = _history.Enabled = CloseButton.Enabled = _draftBar.Enabled = !_posting;
        Invalidate();
    }

    void DraftError(string message, Exception error)
    {
        _task.ReportProblem(message + " " + error.Message);
        _viewport.AutoScrollPosition = new Point(0, _task.Top);
    }

    internal async Task RestoreDraftAsync()
    {
        if (_ctx == null || _posting || _task.Busy) return;
        string logs = _ctx.Config.LogDir;
        SetBusy(I18n.T("Restoring…", "Восстановление…"));
        try
        {
            var (id, data, files) = await Task.Run(() => CollabTaskDraft.Load(logs));
            if (IsDisposed) { foreach (var file in files) file.Dispose(); return; }
            _task.RestoreDraft(data.Text, files);
            _scenario.SelectedIndex = data.Scenario; _ideas.SelectedIndex = data.Ideas;
            _members.SelectedIndex = data.Members; _rounds.SelectedIndex = data.Rounds;
            _showMore = data.More; _maxPosts.Editor.Text = data.Posts; _maxMinutes.Editor.Text = data.Minutes;
            SetMode(data.Split);
            _baseline = CaptureSettings(); _baselineFiles = files; _restored = id;
            RefreshDraftBar();
            _viewport.AutoScrollPosition = new Point(0, _task.Top);
        }
        catch (Exception ex) { if (!IsDisposed) DraftError(I18n.T("Can't restore this draft. The current form has not been replaced.",
            "Не удалось восстановить черновик. Проверьте сохранённую копию."), ex); }
        finally { if (!IsDisposed) { SetBusy(""); _task.Editor.Focus(); } }
    }

    internal async Task SaveDraftAndCloseAsync(DialogResult destination)
    {
        if (_ctx == null || _posting || _task.Busy) return;
        string logs = _ctx.Config.LogDir;
        var data = CaptureSettings(); var files = _task.DraftFiles();
        SetBusy(I18n.T("Saving draft…", "Сохраняю черновик…"));
        try
        {
            await Task.Run(() => CollabTaskDraft.Save(logs, data, files));
        }
        catch (Exception ex)
        {
            if (!IsDisposed) DraftError(I18n.T("Draft not saved. The window stays open.", "Черновик не сохранён. Окно остаётся открытым."), ex);
            return;
        }
        finally { if (!IsDisposed) SetBusy(""); }
        if (IsDisposed) return;
        _baseline = data; _baselineFiles = files;
        DialogResult = destination;
        Close();
    }

    void ConsumeRestoredDraft()
    {
        if (_ctx == null || !_restored.HasValue) return;
        try { CollabTaskDraft.Remove(_ctx.Config.LogDir, _restored); }
        catch (Exception) { MessageBox.Show(this, I18n.T("Table created. The local draft could not be removed.",
            "Стол создан. Удалить локальный черновик не удалось."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
    }

    bool MayLeaveCreate(FormClosingEventArgs e)
    {
        if (_posting || _task.Busy) return false;
        if (_ctx == null || DialogResult == DialogResult.OK || e.CloseReason is not (CloseReason.UserClosing or CloseReason.None)
            || !HasUnsavedDraft) return true;
        DialogResult destination = DialogResult == DialogResult.Retry ? DialogResult.Retry : DialogResult.Cancel;
        using var ask = DraftPrompt(_offerDraft);
        switch (ask.ShowDialog(this))
        {
            case DialogResult.No: return true;
            case DialogResult.Yes:
                // Finish the current close event before any fast (text-only) save can close again.
                BeginInvoke(new Action(async () => await SaveDraftAndCloseAsync(destination)));
                break;
        }
        return false;
    }

    internal static Form DraftPrompt(bool replace)
    {
        var window = new Form { Text = I18n.T("Save draft?", "Сохранить черновик?"), FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.None, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            ShowInTaskbar = false, ClientSize = new Size(568, 158) };
        Theme.StyleForm(window); Theme.ApplyLogo(window);
        var body = new Label { Text = I18n.T("Save the task, settings, paths and pasted screenshots on this PC?",
            "Сохранить задачу, настройки, пути и вставленные снимки на этом ПК?") + "\n" + (replace
            ? I18n.T("Saving replaces the previous draft. Don't save keeps it.", "При сохранении прежний черновик будет заменён. Иначе он останется.")
            : I18n.T("You can restore them at the top of New table.", "Вернуть их можно будет вверху окна «Новый стол».")),
            ForeColor = Theme.TextPrimary, Bounds = new Rectangle(22, 16, 524, 74), TextAlign = ContentAlignment.MiddleLeft };
        var back = new AccessActionButton(ButtonKind.Subtle) { Text = I18n.T("Back", "Назад"), DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(18, 98, 108, 40), TabIndex = 2 };
        var discard = new AccessActionButton(ButtonKind.Secondary) { Text = I18n.T("Don't save", "Не сохранять"), DialogResult = DialogResult.No,
            Bounds = new Rectangle(174, 98, 150, 40), TabIndex = 1 };
        var save = new AccessActionButton(ButtonKind.Primary) { Text = I18n.T("Save draft", "Сохранить черновик"), DialogResult = DialogResult.Yes,
            Bounds = new Rectangle(334, 98, 212, 40), TabIndex = 0 };
        window.Controls.AddRange([body, back, discard, save]);
        window.CancelButton = back; window.AcceptButton = save;
        return window;
    }
}
