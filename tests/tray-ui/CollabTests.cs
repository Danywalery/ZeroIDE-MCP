using System.Drawing;
using System.Net.Http;
using System.Text.Json;
using ZeroIDE.Mcp;

// Collaboration table in the tray (docs/COLLAB_MODE.md §6): the switch and the mode of the tool, the table read from the
// server's file and from the owner route, the «New table» window with both kinds of table, the table button in the
// header, the panel in table mode for every phase and the table window. Previews go to the captures folder.
internal static partial class TrayUiTests
{
    static void Collab(string temp)
    {
        bool wasOn = CollabSwitch.Enabled;
        try { CollabChecks(temp); }
        finally { CollabSwitch.SetForTest(wasOn); TrayPopupForm.CollabShowNormal = false; }
    }

    // Uses a generated bitmap, never the real clipboard; works with a stand-in tray and a private log directory.
    static void CollabEditorChecks(string root)
    {
        var ctx = FakeTray(root);
        var logs = ctx.Config.LogDir;
        // Exercise the actual dialog buttons, entirely in memory, including a new code on reopen.
        var sent = new List<(string Route, JsonElement Body)>();
        int failStatus = 0;
        using var http = new HttpClient(new StubHttpHandler(request =>
        {
            using var message = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            sent.Add((request.RequestUri!.AbsolutePath, message.RootElement.Clone()));
            if (failStatus != 0)
                return new HttpResponseMessage((System.Net.HttpStatusCode)failStatus)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { error = failStatus == 409 ? "REV_CONFLICT" : failStatus == 400 ? "BAD_PATH" : "SAVE_FAILED" }))
                };
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { ok = true, table = new { id = "t_abc123", code = "FRESH" }, joinPrompt = "join #FRESH" }))
            };
        }));
        Set(ctx, "_http", http);
        static void SubmitFrom(Form f, string caption)
        {
            f.Controls.OfType<Button>().Single(c => c.Text.StartsWith(caption, StringComparison.Ordinal)).PerformClick();
            Application.DoEvents();
        }
        string incoming = Path.Combine(logs, "collab-files", "incoming");
        Directory.CreateDirectory(root);
        string name = "макет проекта.md", source = Path.Combine(root, name);
        File.WriteAllText(source, "старый текст");
        using var picture = new Bitmap(80, 40);
        using (var g = Graphics.FromImage(picture)) g.Clear(Color.Coral);
        string pending;
        using (var create = new CollabNewTableDialog(ctx))
        {
            var field = create.TaskFieldForTest;
            Check(field.Editor.Multiline && field.Editor.AcceptsReturn && field.Editor.WordWrap && field.Editor.ScrollBars == ScrollBars.Vertical
                && field.Editor.AllowDrop, "table task: native multiline input, scrollbar and file drop");
            int initial = field.Height;
            string text = string.Join("\r\n", Enumerable.Range(1, 90).Select(i => "Строка " + i + ": длинная задача для участников"));
            create.SetForTest(false, text, 2);
            Check(field.Height > initial && create.BuildForTest().Task == text.ReplaceLineEndings("\n"), "table task grows and keeps every line");
            field.Add(CollabDraftFile.FromPath(source));
            File.WriteAllText(source, "новый текст");
            string other = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Ещё")).FullName, name);
            File.WriteAllText(other, "другая папка");
            field.Add(CollabDraftFile.FromPath(other));
            var png = CollabDraftFile.FromImage(logs, picture);
            Check(png.Preview is { Width: 64, Height: 32 }, "pasted picture: proportionate thumbnail");
            field.Add(png);
            var body = JsonSerializer.SerializeToElement(create.BuildForTest().ToBody());
            var files = body.GetProperty("attachments");
            string Blob(int index) => Path.Combine(incoming, files[index].GetProperty("incoming").GetString() + ".blob");
            Check(files.GetArrayLength() == 3 && files[0].EnumerateObject().Single().Name == "path"
                && files[0].GetProperty("path").GetString() == source && files[1].GetProperty("path").GetString() == other,
                "new table: identical names in different directories remain distinct path-only entries");
            Check(Directory.GetFiles(incoming).Length == 1 && files[2].EnumerateObject().All(p => p.Name is "incoming" or "name" or "size" or "mime")
                && Guid.TryParseExact(files[2].GetProperty("incoming").GetString(), "N", out _),
                "a pasted image is the only incoming copy, without a local path");
            using (var thumb = new Bitmap(Blob(2)))
                Check(files[2].GetProperty("mime").GetString() == "image/png" && thumb.Size == picture.Size && Near(thumb.GetPixel(2, 3), Color.Coral),
                    "image paste stages the actual PNG bytes in the selected table's draft");
            create.ClientSize = new Size(680, 568);
            using (var b = create.RenderForPreview()) Save(b, "collab-task-small");
            var scroll = create.Controls.OfType<Panel>().Single(p => p.AutoScroll);
            Check(scroll.VerticalScroll.Visible && create.Controls.OfType<Button>().Any(c => c.Text.Contains("Прошлые столы") && c.Visible)
                && create.Controls.OfType<Button>().Any(c => c.Text.StartsWith("Создать") && c.Top >= scroll.Bottom && c.Bottom <= create.ClientSize.Height),
                "short screen: scrolling settings with fixed history and create buttons");
            int compact = field.Editor.Height;
            field.Editor.Select(8, 12);
            create.ClientSize = new Size(840, 740);
            var beforeExpand = (field.Editor.SelectionStart, field.Editor.SelectionLength);
            create.ToggleEditor();
            using (var b = create.RenderForPreview()) Save(b, "collab-task-expanded");
            Check(field.Editor.Height > compact && field.Editor.SelectionStart == 8 && field.Editor.SelectionLength == 12
                && field.TaskText == text.ReplaceLineEndings("\n") && field.Attachments().Length == 3,
                $"expanded task keeps text, selection and attachments: {compact}->{field.Editor.Height}, {beforeExpand}->({field.Editor.SelectionStart}, {field.Editor.SelectionLength}), files {field.Attachments().Length}, chars {field.TaskText.Length}");
            create.ToggleEditor();
            var expand = field.Controls.OfType<Button>().Single(b => b.Text == "Развернуть");
            field.Editor.Select(57, 20); expand.Focus(); expand.PerformClick(); Application.DoEvents();
            Check(field.Editor.SelectionStart == 57 && field.Editor.SelectionLength == 20, "expanded task: range preserved when focus comes back from the button");
            create.ToggleEditor();
            field.Editor.Text = new string('я', 8001);
            Check(field.TaskText.Length == 8001 && create.BuildForTest().Expected == 3, "over-limit text stays editable; expanding preserves table settings");
            var chips = field.Controls.OfType<FlowLayoutPanel>().Single();
            chips.Controls[0].Controls.OfType<Button>().Single().PerformClick();
            Check(File.ReadAllText(source) == "новый текст" && File.Exists(other) && File.Exists(Blob(2)) && field.Attachments().Length == 2,
                "removing a path preserves its live target, a sibling path and the clipboard copy");
        }
        Check(!Directory.EnumerateFiles(incoming).Any() && File.ReadAllText(source) == "новый текст", "discarding the dialog cleans up only draft files");
        string tooBig = Path.Combine(root, "large.bin");
        using (var stream = File.Create(tooBig)) stream.SetLength(CollabDraftFile.MaxBytes + 1);
        using (var large = CollabDraftFile.FromPath(tooBig))
            Check(large.Info.IsPath && large.Info.Size > CollabDraftFile.MaxBytes && !Directory.EnumerateFiles(incoming).Any(),
                "a file over 20 MB is a valid path without a partial snapshot");
        bool rejected = false;
        try { using var stream = File.OpenRead(tooBig); using var ignored = CollabDraftFile.Copy(logs, stream, "old.bin", "application/octet-stream"); }
        catch (IOException) { rejected = true; }
        Check(rejected && !Directory.EnumerateFiles(incoming).Any(), "the size limit still applies to copied bytes");

        using (var send = new CollabNewTableDialog(ctx))
        {
            send.SetForTest(false, "Собрать прототип", 2);
            send.TaskFieldForTest.Add(CollabDraftFile.FromImage(logs, picture));
            using var preview = send.RenderForPreview();
            SubmitFrom(send, "Создать");
            Check(sent.Count == 1 && sent[0].Route == "/local/collab/create" && sent[0].Body.GetProperty("attachments").GetArrayLength() == 1
                && send.JoinPhrase == "join #FRESH", "Create posts the text and files once and returns the server's join phrase");
        }

        var old = CollabTable.Parse(JsonSerializer.SerializeToElement(new { id = "t_f123", code = "TEST", status = "closed" }));
        using (var reopenOld = new CollabTaskDialog(ctx, old, reopen: true))
        {
            var body = JsonSerializer.SerializeToElement(reopenOld.RequestBody());
            Check(body.GetProperty("expectedTaskRev").GetInt32() == 1 && !body.TryGetProperty("task", out _) && !body.TryGetProperty("attachments", out _),
                "legacy table: unchanged reopen does not create an empty revision");
            reopenOld.Field.Add(CollabDraftFile.FromPath(source));
            var filesOnly = JsonSerializer.SerializeToElement(reopenOld.RequestBody());
            Check(!filesOnly.TryGetProperty("task", out _) && filesOnly.GetProperty("attachments").GetArrayLength() == 1
                && filesOnly.GetProperty("attachments")[0].GetProperty("path").GetString() == source,
                "an attachment-only reopen of a legacy table does not try to set an empty task");
        }
        var sample = CollabTable.Parse(JsonSerializer.SerializeToElement(new
        {
            id = "t_abc123", code = "EDIT", status = "open", task = "Уточнённая задача\nСохранить ход работы", taskRev = 3,
            attachments = new[] { new { id = "A2", name, size = 12, mime = "text/markdown" } },
            taskHistory = new[] { new { rev = 2, task = "До правки", at = "2026-12-01T10:00:00Z" } },
        }));
        Check(sample.TaskDisplay.Contains(name) && sample.TaskRev == 3 && sample.TaskHistory.Single().Text == "До правки"
            && sample.ToMarkdown().Contains(name), "table snapshots: task version, prior wording and attachment names survive parsing and export");
        using (var edit = new CollabTaskDialog(ctx, sample, reopen: false))
        {
            Check(!edit.Field.Changed, "an unchanged multiline task is not considered dirty after CRLF conversion");
            edit.Field.Editor.AppendText("\r\nПроверить детали");
            var request = JsonSerializer.SerializeToElement(edit.RequestBody());
            Check(request.GetProperty("table").GetString() == sample.Id && request.GetProperty("expectedTaskRev").GetInt32() == 3
                && request.GetProperty("phase").GetString() == "keep" && !request.TryGetProperty("attachments", out _),
                "text-only edit leaves the attachments untouched, checks the revision and keeps the phase");
            edit.StartPosition = FormStartPosition.Manual; edit.Location = new Point(-4000, -4000); edit.Opacity = 0;
            edit.Show(); Application.DoEvents();
            SubmitFrom(edit, "Сохранить задачу");
            Check(sent.Count == 2 && sent[1].Route == "/local/collab/task" && sent[1].Body.GetProperty("task").GetString()!.EndsWith("Проверить детали"),
                "Edit posts once to the task route, not the chat or reopen route");
        }
        sample.Status = "closed";
        using (var reopen = new CollabTaskDialog(ctx, sample, reopen: true))
        {
            reopen.Field.Editor.Text = "Продолжить с новой целью";
            Check(!JsonSerializer.SerializeToElement(reopen.RequestBody()).TryGetProperty("attachments", out _),
                "text-only reopen leaves the attachments untouched");
            reopen.Field.Add(CollabDraftFile.FromPath(source));
            var request = JsonSerializer.SerializeToElement(reopen.RequestBody());
            var refA = request.GetProperty("attachments")[0];
            Check(refA.GetProperty("id").GetString() == "A2" && refA.EnumerateObject().Count() == 1, "existing attachments use only their table-scoped ID");
            Check(request.GetProperty("task").GetString() == reopen.Field.TaskText && request.GetProperty("expectedTaskRev").GetInt32() == 3
                && request.GetProperty("attachments").GetArrayLength() == 2 && !request.TryGetProperty("phase", out _),
                "reopen sends the changed task and attachments in the same request");
            reopen.StartPosition = FormStartPosition.Manual; reopen.Location = new Point(-4000, -4000); reopen.Opacity = 0;
            reopen.Show(); Application.DoEvents();
            using var b = new Bitmap(reopen.Width, reopen.Height);
            reopen.DrawToBitmap(b, new Rectangle(Point.Empty, b.Size)); Save(b, "collab-task-reopen");
            SubmitFrom(reopen, "Открыть и скопировать");
            Check(sent.Count == 3 && sent[2].Route == "/local/collab/reopen" && sent[2].Body.GetProperty("task").GetString() == "Продолжить с новой целью"
                && reopen.JoinPhrase.Contains("#FRESH") && !reopen.JoinPhrase.Contains("#EDIT"),
                "Reopen posts exactly once and offers the new code, never the stale table code");
        }

        string Token(JsonElement body) => body.GetProperty("attachments")[0].GetProperty("incoming").GetString()!;
        using (var retry = new CollabNewTableDialog(ctx))
        {
            retry.SetForTest(false, "План второго этапа", 1);
            retry.TaskFieldForTest.Add(CollabDraftFile.FromImage(logs, picture));
            using var preview = retry.RenderForPreview();
            failStatus = 500;
            SubmitFrom(retry, "Создать");
            string first = Token(sent[^1].Body);
            Check(retry.Visible && retry.TaskFieldForTest.TaskText == "План второго этапа" && retry.TaskFieldForTest.Controls.OfType<Label>().Any(l => l.Visible && l.Text.Length > 0)
                && File.Exists(Path.Combine(incoming, first + ".blob")), "failed creation: the warning is visible and the task and incoming PNG survive HTTP 500");
            failStatus = 0;
            int previous = sent.Count;
            SubmitFrom(retry, "Создать");
            Check(sent.Count == previous + 1 && Token(sent[^1].Body) == first && retry.JoinPhrase == "join #FRESH",
                "retry uses the same incoming ID and closes only after success");
        }
        old.Status = "open";
        using (var conflict = new CollabTaskDialog(ctx, old, reopen: false))
        {
            conflict.Field.Add(CollabDraftFile.FromImage(logs, picture));
            conflict.StartPosition = FormStartPosition.Manual; conflict.Location = new Point(-4000, -4000); conflict.Opacity = 0;
            conflict.Show(); Application.DoEvents();
            failStatus = 409;
            SubmitFrom(conflict, "Сохранить задачу");
            var rejectedBody = sent[^1].Body;
            pending = Path.Combine(incoming, Token(rejectedBody) + ".blob");
            Check(conflict.Visible && conflict.Field.Changed && !rejectedBody.TryGetProperty("task", out _) && File.Exists(pending)
                && conflict.Field.Controls.OfType<Label>().Any(l => l.Text.Contains("изменили")),
                "file-only edit: an HTTP 409 leaves the copy and editor intact without a blank task");
            failStatus = 0;
        }
        Check(!File.Exists(pending) && File.Exists(source), "discard after conflict removes the pending file, not its source");
        sample.Status = "open";
        using (var clear = new CollabTaskDialog(ctx, sample, reopen: false))
        {
            clear.StartPosition = FormStartPosition.Manual; clear.Location = new Point(-4000, -4000); clear.Opacity = 0;
            clear.Show(); Application.DoEvents();
            clear.Field.Controls.OfType<FlowLayoutPanel>().Single().Controls[0].Controls.OfType<Button>().Single().PerformClick();
            var body = JsonSerializer.SerializeToElement(clear.RequestBody());
            Check(!body.TryGetProperty("task", out _) && body.GetProperty("attachments").GetArrayLength() == 0,
                "removing the last attachment sends an explicit empty array, not a missing field");
        }
        using (var chat = new CollabTableWindow(ctx, sample.Id))
        {
            chat.SetTableForPreview(sample);
            string longPost = new string('б', 4001);
            chat.SetDraftForTest(longPost, "person");
            using var image = chat.RenderForPreview(1320, 860);
            var button = chat.TipRectForTest(t => t.Contains("4001 / 4000"));
            int previous = sent.Count;
            Check(!button.IsEmpty && chat.ClickPartForTest(new PointF(button.X + button.Width / 2, button.Y + button.Height / 2))
                && sent.Count == previous && chat.GetDraftStateForTest().Text == longPost && chat.GetDraftStateForTest().To == "person",
                "table message: 4001 characters show the limit, never POST and never lose draft or recipient");
            chat.Close();
        }
        CollabNewEditorChecks(root, ctx, SubmitFrom, code => failStatus = code);
    }

    // Real WinForms with a private log tree, generated pixels and the in-memory HTTP fixture above.
    static void CollabNewEditorChecks(string root, TrayContext ctx, Action<Form, string> submit, Action<int> fail)
    {
        string logs = ctx.Config.LogDir, incoming = Path.Combine(logs, "collab-files", "incoming");
        string Blob(CollabDraftFile file) => Path.Combine(incoming,
            JsonSerializer.SerializeToElement(file.ToBody()).GetProperty("incoming").GetString() + ".blob");
        string folder = Path.Combine(root, "Материалы"), nested = Path.Combine(folder, "Второй");
        Directory.CreateDirectory(nested);
        string a = Path.Combine(folder, "задача.txt"), b = Path.Combine(nested, "задача.txt");
        File.WriteAllText(a, "первая"); File.WriteAllText(b, "вторая");
        var filesBefore = Directory.GetFiles(incoming).Order().ToArray();
        for (int i = 0; i < 12; i++) File.WriteAllText(Path.Combine(nested, $"item-{i}.txt"), "not shared");
        using (var reference = CollabDraftFile.FromPath(folder + Path.DirectorySeparatorChar))
        {
            var body = JsonSerializer.SerializeToElement(reference.ToBody());
            Check(reference.Info.IsDirectory && reference.Info.LocalPath == folder && reference.Info.Name == "Материалы"
                && body.EnumerateObject().Single().Name == "path" && body.GetProperty("path").GetString() == folder,
                "folder path: one path for the entire tree, no ZIP, manifest or individual files");
        }
        string empty = Path.Combine(root, "пустой.txt"); File.WriteAllBytes(empty, []);
        using (var held = new FileStream(empty, FileMode.Open, FileAccess.Read, FileShare.None))
        using (var reference = CollabDraftFile.FromPath(empty))
            Check(reference.Info.Size == 0 && !reference.Info.IsDirectory && reference.Info.IsPath && reference.Preview == null,
                "file path: no reads of file contents, even an empty and exclusively locked file may be selected");
        Check(filesBefore.SequenceEqual(Directory.GetFiles(incoming).Order()) && File.Exists(a) && File.Exists(b),
            "file and folder paths leave incoming empty and disposal leaves the originals alone");
        foreach (string path in new[] { @"relative\file.txt", @"C:relative.txt", @"\\server\share\folder", Path.Combine(root, "missing.txt") })
        {
            bool refused = false;
            try { using var unexpected = CollabDraftFile.FromPath(path); } catch (IOException) { refused = true; }
            Check(refused, "path attachment: reject non-local, relative or missing input before submission: " + Path.GetFileName(path));
        }
        bool tooLong = false;
        try { CollabDraftFile.LocalName(Path.Combine(root, new string('x', 2049))); } catch (IOException) { tooLong = true; }
        Check(tooLong, "path attachment: length checked before looking at the source");
        var paths = CollabTable.Parse(JsonSerializer.SerializeToElement(new
        {
            id = "t_112233", code = "PATH", status = "open", task = "Рабочая папка", taskRev = 4,
            attachments = new object[] {
                new { id = "A1", name = "Материалы", kind = "path", path = folder, dir = true },
                new { id = "A2", name = "задача.txt", kind = "path", path = a, dir = false, size = 5_000_000_000L },
                new { id = "A3", name = "копия.txt", size = 4, mime = "text/plain" }
            }
        }));
        Check(paths.Attachments.Count == 3 && paths.Attachments[0].IsDirectory && paths.Attachments[0].LocalPath == folder
            && paths.Attachments[1].Size == 5_000_000_000L && !paths.Attachments[2].IsPath && paths.TaskDisplay.Contains("копия.txt"),
            "mixed table snapshot keeps folder, 64-bit file size and legacy copy as distinct attachment types");
        using (var edit = new CollabTaskDialog(ctx, paths, reopen: false))
        {
            Check(!edit.Field.Changed && !JsonSerializer.SerializeToElement(edit.RequestBody()).TryGetProperty("attachments", out _),
                "unchanged path list is omitted on edit");
            edit.Field.Add(CollabDraftFile.FromPath(b));
            var refs = JsonSerializer.SerializeToElement(edit.RequestBody()).GetProperty("attachments");
            Check(refs.GetArrayLength() == 4 && Enumerable.Range(0, 3).All(i => refs[i].EnumerateObject().Single().Name == "id"
                && refs[i].GetProperty("id").GetString() == "A" + (i + 1)) && refs[3].EnumerateObject().Single().Name == "path"
                && refs[3].GetProperty("path").GetString() == b, "mixed edit: persisted items reuse IDs and only the new item sends its path");
        }
        using (var editor = new CollabTaskEditor(logs))
        {
            for (int i = 0; i < 10; i++) editor.Add(CollabDraftFile.FromPath(Path.Combine(nested, $"item-{i}.txt")));
            bool refused = false;
            try { editor.Add(CollabDraftFile.FromPath(folder)); } catch (InvalidOperationException) { refused = true; }
            Check(refused && editor.Attachments().Length == 10 && Directory.Exists(folder), "path attachments still obey the shared ten-item limit");
        }
        var sampleSettings = new CollabDraftSettings("Первый", false, 1, 0, 0, 1, false, "", "");
        string oldLogs = Directory.CreateDirectory(Path.Combine(root, "old-draft")).FullName;
        var originalBytes = System.Text.Encoding.UTF8.GetBytes("старая копия");
        using (var zip = System.IO.Compression.ZipFile.Open(CollabTaskDraft.Location(oldLogs), System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var metaEntry = zip.CreateEntry("draft.json").Open()) JsonSerializer.Serialize(metaEntry, new
            {
                Version = 1, Id = Guid.NewGuid(), Settings = sampleSettings,
                Files = new[] { new { Id = "", Name = "legacy.txt", Size = originalBytes.Length, Mime = "text/plain" } }
            });
            using var content = zip.CreateEntry("0.blob").Open(); content.Write(originalBytes);
        }
        var oldCopy = CollabTaskDraft.Load(oldLogs);
        using (var file = oldCopy.Files.Single())
        {
            string token = JsonSerializer.SerializeToElement(file.ToBody()).GetProperty("incoming").GetString()!;
            Check(!file.Info.IsPath && File.ReadAllBytes(Path.Combine(oldLogs, "collab-files", "incoming", token + ".blob")).SequenceEqual(originalBytes),
                "pre-path V1 draft still restores its original bytes as a staged copy");
        }
        string pointerLogs = Path.Combine(root, "path-draft");
        using (var original = CollabDraftFile.FromPath(empty)) CollabTaskDraft.Save(pointerLogs, sampleSettings, [original]);
        File.Delete(empty);
        var missing = CollabTaskDraft.Load(pointerLogs);
        using (var reference = missing.Files.Single())
        using (var zip = System.IO.Compression.ZipFile.OpenRead(CollabTaskDraft.Location(pointerLogs)))
            Check(reference.Info.LocalPath == empty && !File.Exists(empty) && zip.Entries.Single().FullName == "draft.json"
                && !Directory.Exists(Path.Combine(pointerLogs, "collab-files")),
                "path-only draft stays editable after a file moves and neither reads nor re-creates its target");

        using var image = new Bitmap(720, 216);
        using (var g = Graphics.FromImage(image)) { g.Clear(Color.MidnightBlue); g.FillRectangle(Brushes.Coral, 310, 70, 100, 80); }
        string savedDir = Directory.CreateDirectory(Path.Combine(logs, "collab-files", "t_efa1")).FullName;
        string savedPng = Path.Combine(savedDir, "A1.blob"); image.Save(savedPng, System.Drawing.Imaging.ImageFormat.Png);
        var meta = new CollabAttachment("A1", "Снимок.png", (int)new FileInfo(savedPng).Length, "image/png");
        using (var existing = CollabDraftFile.Existing(logs, "t_efa1", meta))
        using (var original = existing.ReadPicture())
        using (var invalid = CollabDraftFile.Existing(logs, "t_../efa1", meta))
            Check(original?.Size == image.Size && Near(original.GetPixel(355, 108), Color.Coral) && invalid.ReadPicture() == null,
                "saved screenshot reopens at original size, invalid table ID never resolves");
        Check(File.Exists(savedPng), "closing a saved screenshot leaves the table copy in place");
        using (var viewer = new CollabImagePreview(image, meta.Name))
        {
            Check(!viewer.TopMost && !viewer.ActualSize && viewer.CancelButton?.DialogResult == DialogResult.Cancel,
                "picture viewer: starts fitted, not pinned, Escape closes it");
            viewer.SetScale(true);
            var box = viewer.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<PictureBox>()).Single();
            Check(viewer.ActualSize && box.Size == image.Size && ((Panel)box.Parent!).AutoScroll, "picture viewer: native pixels with scrollbars");
            viewer.SetScale(false);
            Check(box.Dock == DockStyle.Fill && box.SizeMode == PictureBoxSizeMode.Zoom, "picture viewer: switch back to fit");
        }
        using (var prompt = CollabNewTableDialog.DraftPrompt(true))
            Check(prompt.AcceptButton?.DialogResult == DialogResult.Yes && prompt.CancelButton?.DialogResult == DialogResult.Cancel
                && prompt.Controls.OfType<Button>().Any(b => b.Text == "Сохранить черновик") && prompt.Controls.OfType<Button>().Any(b => b.DialogResult == DialogResult.No),
                "close prompt: save draft, leave without saving, or return to editing");

        // A normal message loop resumes both background file operations on the UI thread.
        using var host = new Form { ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000) };
        Exception? error = null;
        host.Shown += async (_, _) =>
        {
            try
            {
                string slot = CollabTaskDraft.Location(logs), staged;
                CollabDraftSettings initial;
                using (var create = new CollabNewTableDialog(ctx))
                {
                    var field = create.TaskFieldForTest;
                    Check(!create.TopMost && !create.HasUnsavedDraft && field.Controls.OfType<Button>().Any(b => b.Text == "Папка…"),
                        "New table is not pinned and offers a folder picker");
                    create.SetForTest(true, "План\r\n  Второй этап  ", 3, 0, 1);
                    await field.ImportAsync([a, folder, a]);
                    await field.ImportAsync([folder + Path.DirectorySeparatorChar, a.ToUpperInvariant()]);
                    Check(field.Attachments().Length == 2 && filesBefore.SequenceEqual(Directory.GetFiles(incoming).Order()),
                        "path attachment: repeated selections and case variants do not add duplicates or stage files");
                    await field.ImportAsync([], new Bitmap(image));
                    var mix = JsonSerializer.SerializeToElement(create.BuildForTest().ToBody()).GetProperty("attachments");
                    Check(mix.GetArrayLength() == 3 && mix[0].GetProperty("path").GetString() == a && mix[1].GetProperty("path").GetString() == folder
                        && mix[2].TryGetProperty("incoming", out _) && !mix[2].TryGetProperty("path", out _) && Directory.GetFiles(incoming).Length == filesBefore.Length + 1,
                        "picker/drop/paste: one path per file or folder and one staged screenshot");
                    using (var render = create.RenderForPreview()) Save(render, "collab-create-v2");
                    var chip = field.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<CollabImageChip>().Single();
                    Check(chip.TabStop && chip.HoverPicture is { Width: > 300 } preview && Near(preview.GetPixel(preview.Width / 2, preview.Height / 2), Color.Coral),
                        "image chip: keyboard accessible, hover uses enlarged pixels of the copy");
                    initial = create.CaptureSettings(); staged = Blob(field.DraftFiles()[2]);
                    await create.SaveDraftAndCloseAsync(DialogResult.Retry);
                    Check(!create.Visible && create.DialogResult == DialogResult.Retry && File.Exists(slot), "saving on the way to history preserves its destination");
                }
                File.WriteAllText(a, "источник изменён");
                Check(!File.Exists(staged), "durable draft does not rely on an expiring incoming file");
                using (var zip = System.IO.Compression.ZipFile.OpenRead(slot))
                    Check(zip.Entries.Count == 2 && zip.GetEntry("draft.json") != null && zip.GetEntry("2.blob") != null,
                        "mixed draft: path items have no payload, only the pasted screenshot is stored");
                var first = CollabTaskDraft.Load(logs);
                try
                {
                    Check(first.Settings == initial && first.Files.Length == 3 && first.Files[0].Info.LocalPath == a
                        && first.Files[1].Info.IsDirectory && first.Files[1].Info.LocalPath == folder && File.ReadAllText(a) == "источник изменён"
                        && Blob(first.Files[2]) != staged && first.Files[2].Preview != null,
                        "draft: settings, live paths and a pasted screenshot with a fresh incoming ID survive restore");
                    var broken = CollabDraftFile.FromImage(logs, image); broken.Dispose();
                    byte[] before = File.ReadAllBytes(slot); bool failed = false;
                    try { CollabTaskDraft.Save(logs, initial, [first.Files[2], broken]); } catch (IOException) { failed = true; }
                    Check(failed && before.SequenceEqual(File.ReadAllBytes(slot)) && !Directory.EnumerateFiles(logs, "*.draft.*.tmp").Any(),
                        "draft: failure during replacement keeps the old file intact and removes staging");
                    initial = initial with { Split = false, Scenario = 1, Rounds = 2, More = true, Posts = "75", Minutes = "45" };
                    CollabTaskDraft.Save(logs, initial, first.Files);
                    CollabTaskDraft.Remove(logs, first.Id);
                    Check(Directory.EnumerateFiles(logs, "*.draft").Count() == 1, "draft: exactly one slot, earlier dialog cannot remove a newer version");
                }
                finally { foreach (var file in first.Files) file.Dispose(); }
                using (var blank = new CollabNewTableDialog(ctx))
                {
                    using var render = blank.RenderForPreview();
                    Check(blank.TaskFieldForTest.Attachments().Length == 0 && blank.TaskFieldForTest.TaskText == "", "saved draft is offered, never silently included in a new table");
                    submit(blank, "Создать");
                    Check(File.Exists(slot), "creating an unrelated table leaves the saved draft available");
                }
                using (var next = new CollabNewTableDialog(ctx))
                {
                    next.ClientSize = new Size(656, 514);
                    using (var render = next.RenderForPreview()) Save(render, "collab-draft-banner");
                    await next.RestoreDraftAsync();
                    var body = next.BuildForTest();
                    Check(!next.HasUnsavedDraft && body.MaxPosts == 75 && body.MaxMinutes == 45 && body.Expected == 4 && body.MaxRounds == 3
                        && next.CaptureSettings() == initial && next.TaskFieldForTest.Attachments().Length == 3,
                        "draft: real restore fills budget, settings, task and images, ready to submit");
                    next.TaskFieldForTest.Editor.AppendText("!"); fail(400); submit(next, "Создать");
                    Check(next.Visible && next.TaskFieldForTest.Controls.OfType<Label>().Any(l => l.Visible && l.Text.Contains("Путь недоступен"))
                        && next.TaskFieldForTest.Attachments().Length == 3 && File.Exists(slot), "BAD_PATH warns and keeps the form, saved draft and attachments");
                    fail(500); submit(next, "Создать");
                    Check(next.Visible && next.HasUnsavedDraft && File.Exists(slot), "draft survives create failure");
                    fail(0); submit(next, "Создать");
                    Check(!File.Exists(slot) && next.JoinPhrase == "join #FRESH", "successful submission consumes only the restored draft");
                }
                File.WriteAllText(slot, "unreadable");
                using (var current = new CollabNewTableDialog(ctx))
                {
                    current.SetForTest(false, "Не потерять", 1); current.TaskFieldForTest.Add(CollabDraftFile.FromPath(a));
                    using var render = current.RenderForPreview();
                    await current.RestoreDraftAsync();
                    Check(current.TaskFieldForTest.TaskText == "Не потерять" && current.TaskFieldForTest.Attachments().Length == 1
                        && current.TaskFieldForTest.Controls.OfType<Label>().Any(l => l.Visible && l.Text.Length > 0),
                        "draft: damaged storage never replaces the existing form or attachments");
                }
                CollabTaskDraft.Remove(logs);
                Check(!File.Exists(slot) && File.Exists(a) && File.Exists(savedPng) && filesBefore.SequenceEqual(Directory.GetFiles(incoming).Order()),
                    "draft: remove and disposal leave no staged files and preserve originals");
            }
            catch (Exception ex) { error = ex; }
            finally { fail(0); host.Close(); }
        };
        host.ShowDialog();
        if (error != null) throw new Exception("Collab editor v2", error);
    }

    static void CollabChecks(string temp)
    {
        // ---- the switch and the tool's mode
        var perms = new PermissionsConfig();
        PermissionsStore.SetToolMode(perms, "collab", "ask");
        CollabMode.Apply(perms);
        CollabMode.Apply(perms);
        Check(PermissionsStore.GetToolMode(perms, "collab") == "allow" && perms.ModeBeforeCollab == "ask", "collab mode on: the table tool is allowed and its previous mode is kept once");
        CollabMode.Restore(perms);
        Check(PermissionsStore.GetToolMode(perms, "collab") == "ask" && perms.ModeBeforeCollab == null, "collab mode off: the table tool gets its previous mode back");

        // ---- sample tables in the server's file format
        string root = Path.Combine(temp, "collab"), dir = Path.Combine(root, "logs", "collab");
        Directory.CreateDirectory(dir);
        string Ago(int min) => DateTime.UtcNow.AddMinutes(-min).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        object M(string h, string model, string state, string brief, int chars, int joined, string? ready = null, string status = "active", string checkpoint = "") =>
            new { key = "actor_tok_" + h, handle = h, name = h, model, brief, joinedAt = Ago(60 - joined), lastSeenAt = Ago(1), status, state, ready, checkpoint, stats = new { calls = 12, posts = 4, chars } };
        int seq = 0;
        object P(string from, string type, string text, string? to = null, string? task = null, string? option = null, int ago = 3) =>
            new { seq = ++seq, ts = Ago(ago), from, type, text, to, task, option };
        object K(string id, string title, string status, string? owner, string[] files, string progress = "", string result = "", string[]? deps = null) =>
            new { id, title, detail = "", files, deps = deps ?? Array.Empty<string>(), status, owner, progress, result };
        string brief = "Сделать лендинг для курса по фотографии: страница, форма записи и тексты.";
        CollabTable Table(object spec) { using var d = JsonDocument.Parse(JsonSerializer.Serialize(spec)); return CollabTable.Parse(d.RootElement); }

        var gather = new
        {
            id = "t_0a0a0a01", code = "K7Q4", title = "Лендинг курса", task = "", scenario = "full", ideasMode = "brief", expected = 3, maxRounds = 2,
            status = "open", phase = "gather", round = 1, createdAt = Ago(9), updatedAt = Ago(1), seq = 3,
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "waiting", brief + " Ты отвечаешь за дизайн.", 9200, 1), ["b"] = M("gpt", "", "waiting", brief, 4100, 2) },
            posts = new[] { P("system", "phase", "Стол «Лендинг курса» #K7Q4 открыт."), P("claude", "brief", brief + " Ты отвечаешь за дизайн."), P("gpt", "brief", brief) },
            ideas = new { }, options = Array.Empty<object>(), votes = new { }, decisions = Array.Empty<object>(), notes = new { }, tasks = Array.Empty<object>(),
        };
        File.WriteAllText(Path.Combine(dir, "t_0a0a0a01.json"), JsonSerializer.Serialize(gather));
        var fromFile = CollabStore.LatestOpen(Path.Combine(root, "logs"));
        Check(fromFile != null && fromFile.Code == "K7Q4" && fromFile.Members.Count == 2 && fromFile.Members[0].Handle == "claude" && fromFile.Members[0].ApproxTokens == 2300
            && fromFile.WaitingFor.Count == 1 && fromFile.WaitingFor[0].Contains("одного") && !fromFile.BriefsDiffer && fromFile.Phases.Count == 7,
            "the tray reads an open table from the server's file: members by join order, ≈tokens from the characters sent, whom it waits for, the same task with a role is not «different»");

        var route = JsonSerializer.Serialize(new { id = "t_r", code = "R2D2", scenario = "split", phase = "split", status = "open", phases = new[] { "gather", "split", "work", "wrapup" }, waitingFor = new[] { "@gpt" },
            members = new[] { new { handle = "gpt", status = "active", state = "working", approxTokens = 777, joinedAt = Ago(5) } } });
        using (var d = JsonDocument.Parse(route))
        {
            var t = CollabTable.Parse(d.RootElement);
            Check(t.IsSplit && t.WaitingFor.SequenceEqual(new[] { "@gpt" }) && t.Members[0].ApproxTokens == 777 && t.JoinPrompt.Contains("#R2D2") && t.JoinPrompt.Contains("Раздельная работа"),
                "the owner route's shape (members as an array, waitingFor, approxTokens) reads too; the phrase names the kind of table");
        }
        Check(string.Join(",", CollabTable.PhasesOf("split", "brief")) == "gather,split,work,wrapup" && string.Join(",", CollabTable.PhasesOf("full", "skip")) == "gather,discuss,decide,plan,work,wrapup",
            "phases of split work and of a joint solution without the ideas phase");

        var ideas = Table(new
        {
            id = "t_i", code = "IDEA", title = "Архитектура", scenario = "full", ideasMode = "brief", maxRounds = 2, status = "open", phase = "ideas", updatedAt = Ago(1), revealed = false,
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "waiting", brief, 12000, 1), ["b"] = M("gpt", "GPT-5", "working", brief, 9000, 2) },
            ideas = new Dictionary<string, object> { ["claude"] = new { text = "Подход: статическая страница на Astro.\nКлючевое решение: форма записи через Formspree.\nГлавный риск: спам в форме.\nОбъём: 1 день.", at = Ago(2), late = false } },
            posts = Array.Empty<object>(), options = Array.Empty<object>(), tasks = Array.Empty<object>(),
        });
        Check(!ideas.Revealed && ideas.Ideas.Count == 1 && ideas.Ideas[0].Text.Contains("Astro") && ideas.WaitingFor.SequenceEqual(new[] { "@gpt" }),
            "the owner sees an idea before the ideas open for the members; the table waits for whoever has not written");

        seq = 0;
        var discuss = Table(new
        {
            id = "t_d", code = "DISC", title = "Архитектура", scenario = "full", ideasMode = "brief", maxRounds = 2, status = "open", phase = "discuss", round = 1, roundStartSeq = 2, updatedAt = Ago(1), revealed = true,
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "waiting", brief, 22000, 1), ["b"] = M("gpt", "GPT-5", "working", brief, 15500, 2) },
            posts = new[]
            {
                P("claude", "idea", "Подход A: статическая страница на Astro, форма через Formspree.", option: "I1", ago: 8),
                P("gpt", "idea", "Подход B: Next.js с API-маршрутом для формы и базой заявок.", option: "I2", ago: 8),
                P("claude", "critique", "@gpt B тяжелее: сервер и база ради одной формы. Зачем?", to: "gpt", ago: 6),
                P("owner", "owner", "Заявки нужно видеть в таблице, это важно.", ago: 5),
                P("gpt", "answer", "Затем и база: заявки уйдут в таблицу. Но можно и Formspree → Google Sheets.", ago: 4),
            },
            options = new[] { new { id = "I1", author = "claude", label = "Подход A: статическая страница на Astro", text = "Подход A" }, new { id = "I2", author = "gpt", label = "Подход B: Next.js с API", text = "Подход B" } },
            ideas = new { }, tasks = Array.Empty<object>(),
        });
        Check(discuss.WaitingFor.Count == 0 || discuss.WaitingFor.All(w => w.StartsWith("@")), "discussion: whom the table waits for is counted from the posts of this round");

        var tie = Table(new
        {
            id = "t_v", code = "VOTE", title = "Архитектура", scenario = "full", ideasMode = "brief", maxRounds = 2, status = "open", phase = "decide", updatedAt = Ago(1), revealed = true,
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "waiting", brief, 30000, 1), ["b"] = M("gpt", "GPT-5", "waiting", brief, 21000, 2) },
            options = new[] { new { id = "I1", author = "claude", label = "Статическая страница на Astro", text = "Подход A целиком" }, new { id = "I2", author = "gpt", label = "Next.js с API и базой", text = "Подход B целиком" } },
            votes = new Dictionary<string, string[]> { ["claude"] = new[] { "I1", "I2" }, ["gpt"] = new[] { "I2", "I1" } },
            pendingOwner = new { kind = "tie", options = new[] { "I1", "I2" }, at = Ago(1) },
            posts = Array.Empty<object>(), ideas = new { }, tasks = Array.Empty<object>(),
        });
        Check(tie.PendingOwner && tie.PendingOptions.SequenceEqual(new[] { "I1", "I2" }) && tie.WaitingFor.SequenceEqual(new[] { "владелец" }), "a tie: the table waits for the owner between the tied options");

        seq = 0;
        var split = Table(new
        {
            id = "t_s", code = "SHOP", title = "Магазин", scenario = "split", mode = "split", ideasMode = "brief", maxRounds = 2, status = "open", phase = "work", updatedAt = Ago(1),
            members = new Dictionary<string, object>
            {
                ["a"] = M("claude", "Claude Opus", "working", "Сделать магазин: API, витрина и тексты", 41000, 1, checkpoint: "T1: каталог и корзина готовы, осталась оплата"),
                ["b"] = M("gpt", "GPT-5", "waiting", "Сделать магазин: API, витрина и тексты", 18000, 2),
                ["c"] = M("gemini", "", "working", "Сделать магазин: API, витрина и тексты. Ты пишешь тексты.", 9000, 3),
            },
            tasks = new[]
            {
                K("T1", "API: каталог, корзина, оплата", "claimed", "claude", new[] { "server/api.js" }, "каталог и корзина готовы, осталась оплата"),
                K("T2", "Витрина и карточка товара", "done", "gpt", new[] { "web/index.html", "web/app.js" }, result: "web/: витрина, карточка, корзина"),
                K("T3", "Тексты и описания товаров", "claimed", "gemini", new[] { "content/" }, "8 из 12 описаний"),
                K("T4", "Проверка стыков и сборка", "open", null, Array.Empty<string>(), deps: new[] { "T1" }),
            },
            posts = new[]
            {
                P("gpt", "result", "T2 «Витрина» готова: web/index.html, web/app.js. Корзина ждёт POST /api/cart.", task: "T2", ago: 7),
                P("gemini", "question", "@claude какие поля у товара в API? Пишу описания под них.", to: "claude", ago: 5),
                P("claude", "answer", "id, title, price, image, tags. Цена в копейках.", ago: 4),
                P("claude", "progress", "каталог и корзина готовы, осталась оплата", task: "T1", ago: 2),
            },
            notes = new Dictionary<string, object> { ["api"] = new { text = "Цены в копейках, поля товара: id, title, price, image, tags", by = "claude", at = Ago(4) } },
            ideas = new { }, options = Array.Empty<object>(),
        });
        Check(split.IsSplit && split.WaitingFor.SequenceEqual(new[] { "T1 @claude", "T3 @gemini", "T4" }) && split.ApproxTokens == 17000, "split work: the table waits for the unfinished parts; tokens add up over the members");

        var wrap = Table(new
        {
            id = "t_w", code = "DONE", title = "Магазин", scenario = "split", status = "open", phase = "wrapup", summarySeq = 9, updatedAt = Ago(1),
            summary = "Магазин готов: API в server/api.js (каталог, корзина, оплата), витрина в web/, тексты в content/. Осталось: подключить боевой ключ оплаты.",
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "waiting", "Магазин", 52000, 1, ready: "wrapup"), ["b"] = M("gpt", "GPT-5", "working", "Магазин", 24000, 2) },
            posts = Array.Empty<object>(), tasks = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(),
        });

        // ---- the table button in the header: only with the mode on
        var ctxOff = FakeTray(root);
        Set(ctxOff, "_state", "on");
        IReadOnlyList<(RectangleF Rect, string Tip)> Render(string name, CollabTable? table, bool on, bool normal = false)
        {
            CollabSwitch.SetForTest(on);
            TrayPopupForm.CollabShowNormal = normal;
            var ctx = FakeTray(root);
            Set(ctx, "_state", "on");
            using var p = new TrayPopupForm(ctx, "panel");
            if (table != null) p.SetCollabTableForPreview(table);
            string f = Path.Combine(temp, name + ".png");
            p.RenderToBitmapFile(f);
            using (var b = new Bitmap(f)) Save(b, name);
            return p.CurrentTipsForTest.ToList();
        }
        var off = Render("collab-panel-mode-off", null, false);
        Check(!off.Any(t => t.Tip.Contains("Новый стол")), "the table button is not in the header while the collaboration mode is off");
        File.Delete(Path.Combine(dir, "t_0a0a0a01.json"));
        var none = Render("collab-panel-no-table", null, true);
        Check(none.Any(t => t.Tip.StartsWith("Новый стол")) && !none.Any(t => t.Tip.Contains("обычную панель")), "with the mode on and no table, the header has the «New table» button and the panel stays ordinary");

        foreach (var (name, table) in new[] { ("gather", Table(gather)), ("ideas", ideas), ("discuss", discuss), ("decide-tie", tie), ("split-work", split), ("wrapup", wrap) })
        {
            var tips = Render("collab-panel-" + name, table, true);
            Check(tips.Any(t => t.Tip.Contains("обычную панель")) && tips.Any(t => t.Tip.Contains("Вся лента")), $"panel in table mode ({name}): the whole panel is the table, the header button leads back to the ordinary panel");
        }
        var tieTips = Render("collab-panel-decide-tie", tie, true);
        Check(tieTips.Any(t => t.Tip == "Подход A целиком") && tieTips.Any(t => t.Tip == "Подход B целиком"), "a tie shows a card with the tied options for the owner to pick");
        var splitTips = Render("collab-panel-split-work", split, true);
        Check(splitTips.Any(t => t.Tip.Contains("T4 «Проверка стыков и сборка»")) && splitTips.Any(t => t.Tip.Contains("Точка восстановления: T1")), "split work: parts on the board, the restore point of a member in its tooltip");
        var back = Render("collab-panel-normal-with-table", split, true, normal: true);
        Check(back.Any(t => t.Tip.StartsWith("Стол #SHOP")), "the ordinary panel with an open table: the header button says which table and leads back to it");

        var lastClosed = Table(new { id = "t_2eea0021", code = "9ABC", status = "closed", phase = "closed", summary = "Готово: заголовок страницы и форма записи.", closedAt = Ago(1) });
        var closedPanel = Render("collab-closed-card", lastClosed, true);
        Check(closedPanel.Any(t => t.Tip.StartsWith("Стол #9ABC закрыт")) && closedPanel.Any(t => t.Tip.Contains("прошлые столы"))
            && !closedPanel.Any(t => t.Tip.Contains("Вся лента")), "closed table: a result card and Past tables, not the live table controls");
        Check(splitTips.Any(t => t.Tip == "Изменить задачу стола"), "active table: the task editor is reachable from the panel header");

        // ---- «New table» and the turn-on window
        CollabSwitch.SetForTest(true);
        CollabEditorChecks(Path.Combine(root, "editor"));
        CollabHistory(temp);
        using (var dlg = new CollabNewTableDialog())
        {
            var r1 = dlg.BuildForTest();
            Check(r1.Mode == "solve" && r1.Scenario == "full" && r1.IdeasMode == "brief" && r1.Expected == null && r1.MaxRounds == 2 && r1.MaxPosts == null,
                "new table: by default a joint solution — discussion + work, short theses, «don't know» sends no member count, no budget");
            using (var b = dlg.RenderForPreview()) Save(b, "collab-new-table-solve");
            dlg.SetForTest(true, "Сделать магазин: API и витрина\r\nКаталог, корзина, оплата и тексты карточек.", 2);
            var r2 = dlg.BuildForTest();
            using var body = JsonDocument.Parse(JsonSerializer.Serialize(r2.ToBody()));
            Check(dlg.IsSplitForTest && r2.Mode == "split" && r2.Expected == 3 && body.RootElement.GetProperty("scenario").GetString() == "split"
                && body.RootElement.GetProperty("title").GetString() == "Сделать магазин: API и витрина", "new table: split work sends mode and scenario split, the member count and the first line of the task as the title");
            using (var b = dlg.RenderForPreview()) Save(b, "collab-new-table-split");
            dlg.SetForTest(false, "", 0, 2);
            Check(dlg.BuildForTest().Scenario == "work", "new table: «straight to work» needs no ideas and no rounds");
            dlg.Close();
        }
        using (var turnOn = new CollabTurnOnDialog())
        {
            using (var b = turnOn.RenderForPreview()) Save(b, "collab-turn-on");
            turnOn.Close();
        }
        using (var win = new CollabTableWindow(FakeTray(root), split.Id))
        {
            win.SetTableForPreview(split);
            // #GPXK: the chat is the main view in every phase; the board opens over it only on demand
            Check(win.View == CollabView.Chat && !win.ViewChosenByOwnerForTest, "#GPXK: a table in the work phase opens on the chat, not on the board");
            win.SetViewForTest(CollabView.Chat);
            using (var b = win.RenderForPreview())
            {
                Save(b, "collab-window");
                // #88 regression: post #2 starts with "@claude какие поля..." — first body line must have painted foreground pixels!
                var p2 = win.GetPostRectForTest(2);
                Check(!p2.IsEmpty, "post #2 starting with @mention is rendered in #SHOP window");
                int bright = 0;
                // #GPXK: no bubble — the text starts after the avatar column (40 px) and fills the message rectangle
                int x0 = Math.Clamp((int)p2.X + 40, 0, b.Width - 1), x1 = Math.Clamp((int)p2.Right - 14, 0, b.Width - 1);
                int y0 = Math.Clamp((int)p2.Y, 0, b.Height - 1), y1 = Math.Clamp((int)p2.Bottom, 0, b.Height - 1);
                for (int py = y0; py < y1; py++)
                    for (int px = x0; px < x1; px++)
                    {
                        var c = b.GetPixel(px, py);
                        if (c.R + c.G + c.B > 380) bright++;
                    }
                Check(bright >= 30, $"first line of @mention post #2 renders visible text pixels ({bright} px)");
            }
            Check(split.ToMarkdown().Contains("## Части") && split.ToMarkdown().Contains("T2 [готова @gpt] Витрина"), "the table window exports the table to Markdown with its parts");
            win.Close();
        }

        // ---- T6 contract tests: fractional stats.estTokens (123.5 -> 124), estPartial, and file-computed quiet via DisplayState
        var fileQuiet = Table(new
        {
            id = "t_quiet_file", code = "QUIE", title = "Тишина из файла", scenario = "full", status = "open", phase = "work", updatedAt = Ago(1),
            members = new Dictionary<string, object>
            {
                ["a"] = new { key = "a", handle = "alpha", name = "alpha", model = "M1", brief = "b", joinedAt = Ago(30), lastSeenAt = Ago(11), lastCallAt = Ago(11), status = "active", state = "working", stats = new { calls = 4, chars = 2000, estTokens = 123.5, estPartial = true } },
                ["b"] = new { key = "b", handle = "beta", name = "beta", model = "M2", brief = "b", joinedAt = Ago(29), lastSeenAt = Ago(15), lastCallAt = Ago(15), status = "active", state = "waiting", stats = new { calls = 2, chars = 400, estTokens = 100 } },
            },
            tasks = new[] { K("T1", "Работа", "claimed", "alpha", Array.Empty<string>()) },
            posts = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(),
        });
        var mAlpha = fileQuiet.Members.First(m => m.Handle == "alpha");
        var mBeta = fileQuiet.Members.First(m => m.Handle == "beta");
        Check(mAlpha.EstTokens == 124 && mAlpha.ApproxTokens == 124 && mAlpha.IsPartialEstimate && CollabMode.UsageText(mAlpha).Contains("частично"),
            "T6: fractional stats.estTokens 123.5 rounds away from zero to 124 (not chars/4) and estPartial marks partial");
        Check(mAlpha.DisplayState == "quiet" && CollabMode.MemberStateName(mAlpha).Contains("11 мин") && CollabMode.MemberStateColor(mAlpha) == Theme.Warning,
            "T6: active claimed worker with lastCallAt 11 min ago computes quiet from file snapshot");
        Check(mBeta.DisplayState == "waiting" && CollabMode.MemberStateColor(mBeta) == Theme.Info,
            "T6: waiting member is never marked quiet even after 15 min");

        var customQuiet = Table(new
        {
            id = "t_quiet_120", code = "Q120", title = "Порог 120с", scenario = "full", status = "open", phase = "work", quietAfterSec = 120, updatedAt = Ago(1),
            members = new Dictionary<string, object> { ["a"] = new { key = "a", handle = "alpha", name = "alpha", brief = "b", joinedAt = Ago(10), lastCallAt = Ago(3), status = "active", state = "working", stats = new { calls = 1, estTokens = 10 } } },
            tasks = new[] { K("T1", "Работа", "claimed", "alpha", Array.Empty<string>()) },
            posts = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(),
        });
        Check(customQuiet.Members[0].DisplayState == "quiet" && CollabMode.MemberStateName(customQuiet.Members[0]).Contains("3 мин"),
            "T6: custom quietAfterSec=120 marks active worker quiet after 3 min");

        var closedQuiet = Table(new
        {
            id = "t_quiet_closed", code = "QCLS", title = "Закрытый", scenario = "full", status = "closed", phase = "closed", updatedAt = Ago(1),
            members = new Dictionary<string, object> { ["a"] = new { key = "a", handle = "alpha", name = "alpha", brief = "b", joinedAt = Ago(30), lastCallAt = Ago(15), status = "active", state = "done", stats = new { calls = 1, estTokens = 10 } } },
            tasks = new[] { K("T1", "Работа", "claimed", "alpha", Array.Empty<string>()) },
            posts = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(),
        });
        Check(closedQuiet.Members[0].DisplayState != "quiet", "T6: closed table never marks members quiet");

        // ---- T2/T3: honest usage model (new stats.estTokens including 0, legacy estimate, missing != 0, quiet, task notes/early/handoff)
        seq = 0;
        var richChat = Table(new
        {
            id = "t_rich", code = "CHAT", title = "Редизайн чата стола", task = "Сделать удобный чат стола с чётким разделением авторов, сворачиваниями, поиском и честным подсчётом токенов.",
            scenario = "full", ideasMode = "brief", maxRounds = 2, status = "open", phase = "work", round = 2, updatedAt = Ago(1), revealed = true,
            members = new Dictionary<string, object>
            {
                ["a"] = new
                {
                    key = "actor_tok_claude", handle = "claude", name = "Claude", model = "Claude Opus", brief = "Редизайн стола",
                    joinedAt = Ago(40), lastSeenAt = Ago(1), status = "active", state = "working", checkpoint = "T1 готова, перехожу к тестам",
                    stats = new { calls = 18, toolCalls = 24, posts = 7, chars = 32000, collabInChars = 8000, collabOutChars = 11000, toolsInChars = 5000, toolsOutChars = 8000, uniqueChars = 14000, estTokens = 11200 },
                },
                ["b"] = new
                {
                    key = "actor_tok_gemini", handle = "gemini", name = "Gemini", model = "Gemini 4 Neon", brief = "Редизайн стола",
                    joinedAt = Ago(39), lastSeenAt = Ago(6), status = "active", state = "quiet", quietSec = 360, checkpoint = "T3 окно чата почти готово",
                    stats = new { calls = 0, toolCalls = 0, posts = 0, chars = 0, estTokens = 0 },
                },
                ["c"] = new
                {
                    key = "actor_tok_linear", handle = "linear", name = "Linear", model = "GPT-5", brief = "Редизайн стола",
                    joinedAt = Ago(38), lastSeenAt = Ago(2), status = "active", state = "waiting",
                    stats = new { posts = 2 },
                },
            },
            decisions = new[] { new { id = "D1", by = "vote", option = "P1", label = "Мессенджер-чат с пузырями, сворачиваниями и честными токенами", text = "Объединённый вариант P1: владелец справа, агенты слева с цветом и полоской, сворачиваемые длинные посты и системные события, честный учёт MCP I/O без токенов рассуждения." } },
            options = new[]
            {
                new { id = "I1", author = "claude", label = "Компактный чат с цитатами", text = "Подход I1: пузыри и цитаты." },
                new { id = "P1", author = "gemini", label = "Полный чат + инспектор + токены", text = "Объединённый вариант P1 целиком." },
            },
            votes = new Dictionary<string, string[]> { ["claude"] = new[] { "P1", "I1" }, ["gemini"] = new[] { "P1", "I1" } },
            pendingOwner = new { kind = "tie", options = new[] { "I1", "P1" }, at = Ago(1) },
            tasks = new[]
            {
                new
                {
                    id = "T1", title = "Сервер: шаги и честные токены", detail = "wait:true, пакетный план, автокарточка трея и учёт всех инструментов",
                    files = new[] { "server/server.mjs", "tests/collab-v07.mjs" }, deps = Array.Empty<string>(), status = "done", owner = "claude",
                    progress = "Все 65 проверок зелёные", result = "Сервер и замер до/после готовы", early = false, handoffFrom = "",
                    notes = new[] { new { by = "gemini", text = "Проверил контракт stats.estTokens — совпадает.", at = Ago(4) } },
                },
                new
                {
                    id = "T3", title = "Окно стола как полноценный чат", detail = "Пузыри, владелец справа, сворачивания, цитаты с переходом, поиск и прокрутка инспектора",
                    files = new[] { "tray/CollabWindow.cs", "tray/CollabPanel.cs", "tests/tray-ui/CollabTests.cs" }, deps = new[] { "T1" }, status = "claimed", owner = "gemini",
                    progress = "Чат и инспектор готовы, проверяю рендеры", result = "", early = true, handoffFrom = "linear",
                    notes = new[] { new { by = "claude", text = "Добавь кнопку Копировать в hover-панель.", at = Ago(2) } },
                },
            },
            notes = new Dictionary<string, object> { ["contract"] = new { text = "estTokens != null — точная оценка MCP I/O, без токенов рассуждения.", by = "gemini", at = Ago(12) } },
            posts = new object[]
            {
                P("system", "phase", "Фаза: Обсуждение, раунд 1 из 2.", ago: 18),
                new { seq = ++seq, ts = Ago(16), from = "claude", type = "idea", text = "Предлагаю переделать окно стола в настоящий мессенджер.\n1. Владелец справа в индиго-пузыре — сразу видно указания человека.\n2. Агенты слева с уникальным цветом, левой полосой 3px и чипом модели.\n3. Группировка подряд идущих сообщений одного автора.\n4. Длинные сообщения сворачиваются до 6 строк с явной кнопкой «Развернуть».\n5. Системные и progress-события складываются в компактную пилюлю.\n6. Кликабельные цитаты ↩ #N прыгают прямо к оригиналу.\n7. Правая панель скроллится и показывает ничью прямо в окне.", option = "I1" },
                new { seq = ++seq, ts = Ago(14), from = "gemini", type = "proposal", text = "Поддерживаю! Добавляю ещё сворачиваемую полосу «Цель и решение» под шапкой, фильтр по клику на участника, поиск Ctrl+F и честную карточку расхода с предупреждением про токены рассуждения.", replyTo = 2, option = "P1" },
                new { seq = ++seq, ts = Ago(12), from = "owner", type = "owner", text = "Супер, главное чтобы сразу было понятно, где чьи сообщения, и чтобы длинные простыни можно было сворачивать!", replyTo = 3 },
                new { seq = ++seq, ts = Ago(11), from = "gemini", type = "answer", text = "Сделано: у каждого агента свой цвет и левая полоска, ваши сообщения справа, а у длинных постов явная кнопка «Развернуть / Свернуть».", to = "owner", replyTo = 4 },
                P("system", "decision", "D1: P1 @gemini — Полный чат + инспектор + честные токены", ago: 10),
                P("system", "phase", "Фаза: Работа.", ago: 9),
                P("claude", "task", "взял T1: Сервер: шаги и честные токены", task: "T1", ago: 8),
                P("claude", "progress", "добавил wait:true и учёт всех инструментов", task: "T1", ago: 6),
                P("gemini", "blocker", "Напоминание: проверяем сборку через _tools\\dotnet\\dotnet.exe, не ставим SDK через winget.", task: "T3", ago: 4),
                new { seq = ++seq, ts = Ago(2), from = "linear", type = "info", text = "Модель T2 готова: различает 0 и отсутствие данных, поддерживает quiet и заметки задач.", replyTo = 10 },
                new { seq = ++seq, ts = Ago(1), from = "owner", type = "owner", text = "Отлично! Главное проверьте цвета авторов и не трогайте живой ZeroIDE.", replyTo = 11 },
            },
            ideas = new { },
        });

        var mNew = richChat.Members.First(m => m.Handle == "claude");
        var mZero = richChat.Members.First(m => m.Handle == "gemini");
        var mMissing = richChat.Members.First(m => m.Handle == "linear");
        Check(mNew.HasUsageData && !mNew.IsLegacyEstimate && mNew.EstTokens == 11200 && mNew.ApproxTokens == 11200 && mNew.CollabChars == 19000 && mNew.ToolsChars == 13000 && mNew.UniqueChars == 14000,
            "new usage format: stats.estTokens and breakdown (collab/tools/unique) parse cleanly");
        Check(mZero.HasUsageData && !mZero.IsLegacyEstimate && mZero.EstTokens == 0 && mZero.ApproxTokens == 0 && CollabMode.MemberStateName(mZero).Contains("6 мин"),
            "measured zero estTokens is valid data (not missing); quiet state renders minutes");
        Check(!mMissing.HasUsageData && CollabMode.UsageText(mMissing) == "нет данных" && richChat.HasUsageData && richChat.HasPartialUsage,
            "missing usage data stays distinct from zero and flags partial table usage");
        var legacyMember = fromFile!.Members[0];
        Check(legacyMember.HasUsageData && legacyMember.IsLegacyEstimate && CollabMode.UsageText(legacyMember).Contains("старая оценка"),
            "legacy table snapshots keep working with IsLegacyEstimate");
        var t3Task = richChat.Tasks.First(k => k.Id == "T3");
        Check(t3Task.Early && t3Task.HandoffFrom == "linear" && t3Task.Notes.Count == 1 && t3Task.Notes[0].By == "claude",
            "subtask parses early flag, handoffFrom and per-task notes");

        // Render rich chat window previews: main chat (overview + tie card + owner bubble visible on right), tasks tab, wide chat
        using (var win = new CollabTableWindow(FakeTray(root), richChat.Id))
        {
            win.SetTableForPreview(richChat);
            win.SetViewForTest(CollabView.Chat);
            using (var b = win.RenderForPreview(1280, 820)) Save(b, "collab-window-chat-discuss");

            // #76 checks: distinct join-order agent colors (no Accent/Teal collision) + owner bubble right-aligned in frame
            var cClaude = win.GetAgentColorForTest("claude");
            var cGemini = win.GetAgentColorForTest("gemini");
            var cLinear = win.GetAgentColorForTest("linear");
            Check(cClaude != cGemini && cGemini != cLinear && cClaude != cLinear
                && cClaude != Theme.Accent && cGemini != Theme.Accent && cLinear != Theme.Accent
                && cClaude != Theme.Teal && cGemini != Theme.Teal && cLinear != Theme.Teal,
                "each member gets a distinct join-order color without colliding with Owner (Accent) or Table (Teal)");
            var ownerRect = win.GetPostRectForTest(12);
            var agentRect = win.GetPostRectForTest(11);
            var col = win.FeedColumnForTest;
            Check(!ownerRect.IsEmpty && !agentRect.IsEmpty && ownerRect.X > agentRect.X + 40f && Math.Abs(ownerRect.Right - (col.X + col.W)) < 2f,
                "owner bubble is visibly rendered and right-aligned in the feed column");
            Check(Math.Abs(agentRect.X - col.X) < 1f && agentRect.Width <= col.W + 0.5f,
                "#GPXK: an agent message starts at the left edge of the feed column (no bubble) and never leaves it");

            Check(win.VisibleFeedPostCountForTest == 12, "chat window shows all posts with filter=all");
            win.SetFilterForTest("owner");
            Check(win.VisibleFeedPostCountForTest == 2, "owner filter narrows feed to owner posts");
            win.SetFilterForTest("all");
            win.SetMemberFilterForTest("gemini");
            Check(win.VisibleFeedPostCountForTest == 3, "member filter narrows feed to selected member");
            win.SetMemberFilterForTest("");
            win.SetSearchForTest("winget");
            Check(win.VisibleFeedPostCountForTest == 1, "live search matches post text");
            win.SetSearchForTest("");

            win.SetInspectorTabForTest("tasks");
            win.ExpandTaskForTest("T3");
            win.SetGoalOpenForTest(true);
            win.SetReplyToForTest(4, "gemini");
            using (var b = win.RenderForPreview(1280, 820)) Save(b, "collab-window-tasks-open");

            win.SetSidebarsForTest(true, true);
            win.SetGoalOpenForTest(false);
            win.SetReplyToForTest(0);
            win.SetExpandAllForTest(true);
            using (var b = win.RenderForPreview(1120, 740)) Save(b, "collab-window-wide");

            // Review #54 regression tests:
            // 1) ExpandAll + fold single post folds ONLY that post while keeping others open
            win.SetExpandAllForTest(true);
            Check(win.IsPostOpenForTest(2) && win.IsPostOpenForTest(3), "expand-all marks all posts open");
            win.TogglePostFoldForTest(2);
            Check(!win.IsPostOpenForTest(2) && win.IsPostOpenForTest(3), "folding one post under expand-all collapses only that post");
            win.TogglePostFoldForTest(2);
            Check(win.IsPostOpenForTest(2), "toggling again re-opens the folded post");

            // 2) ScrollToPost into a collapsed system/routine group opens that exact group
            win.SetCollapseSystemForTest(true);
            Check(!win.IsSysGroupOpenForTest(8), "routine task/progress group starts collapsed");
            win.ScrollToPostForTest(9);
            Check(win.IsSysGroupOpenForTest(8), "jumping to quoted/target post inside collapsed group expands it");

            // 3) Table switch A -> B -> A isolates drafts, targets and replyTo, and failed send does not clobber new input
            win.SetTableForPreview(richChat);
            win.SetDraftForTest("Черновик стола A", "claude", 2);
            win.SetTableForPreview(split);
            var stB = win.GetDraftStateForTest();
            Check(stB.TableId == split.Id && stB.Text == "" && stB.To == "" && stB.ReplyTo == 0,
                "switching A -> B starts with clean composer state (no draft leak from A)");
            win.SetDraftForTest("Черновик стола B", "gpt", 1);
            // Failed send from A while viewing B must NOT overwrite B's composer
            win.HandleSendFailureForTest(richChat.Id, "Потерянное сообщение A", "claude", 2);
            Check(win.GetDraftStateForTest().Text == "Черновик стола B",
                "failed async send from table A never overwrites table B composer");
            // Failed send in active table B when user already typed new text must NOT overwrite new text
            win.HandleSendFailureForTest(split.Id, "Старый текст B", "gpt", 1);
            Check(win.GetDraftStateForTest().Text == "Черновик стола B",
                "failed async send never clobbers newly typed text in active table");
            // Switching back B -> A restores A's saved draft
            win.SetTableForPreview(richChat);
            var stA = win.GetDraftStateForTest();
            Check(stA.TableId == richChat.Id && stA.Text == "Черновик стола A" && stA.To == "claude" && stA.ReplyTo == 2,
                "switching B -> A restores table A draft, recipient and replyTo");
            // Switching via ShowTable to a missing table ID clears stale table
            win.ShowTable("t_missing_table_id");
            Check(!win.HasLoadedTableForTest, "switching to a missing table clears the previous loaded table");

            win.Close();
        }

        // ---- #W5RY frame: the «Now» strip priorities, view switching, task filter, adaptive layout
        seq = 100;
        var nowT = Table(new
        {
            id = "t_now", code = "NOW1", title = "Полоса «Сейчас»", task = "Проверить, что владелец сразу видит, что от него нужно.", scenario = "full", ideasMode = "brief", maxRounds = 2,
            status = "open", phase = "work", round = 1, createdAt = Ago(50), updatedAt = Ago(1),
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "working", brief, 100, 1), ["b"] = M("gpt", "GPT-5", "working", brief, 100, 2) },
            posts = new[]
            {
                P("system", "phase", "Фаза: Работа.", ago: 40),
                P("owner", "owner", "Начинайте.", ago: 30),
                P("gpt", "blocker", "Нет доступа к папке сборки, жду решения.", task: "T2", ago: 20),
                P("claude", "question", "Какой цвет кнопок оставить — синий или бирюзовый?", to: "owner", ago: 15),
                P("claude", "submit", "T1 готова к ревью.", task: "T1", ago: 14),
            },
            tasks = new[] { K("T1", "Сервер", "review", "claude", new[] { "server/server.mjs" }), K("T2", "Окно стола", "claimed", "gpt", new[] { "tray/CollabWindow.cs" }) },
            ideas = new { }, options = Array.Empty<object>(), votes = new { }, decisions = Array.Empty<object>(), notes = new { },
        });
        using (var win = new CollabTableWindow(FakeTray(root), nowT.Id))
        {
            win.SetTableForPreview(nowT);
            var now = win.NowItemsForTest;
            Check(now.Count == 3 && now[0].Level == "danger" && now[0].Title.Contains("блокер") && now[1].Level == "owner" && now[1].Title.Contains("спрашивает")
                && now[2].Level == "info" && now[2].Title.Contains("T1"),
                "#W5RY Now strip: an unanswered blocker, then a question to the owner, then a task waiting for review — in that order");
            Check(win.View == CollabView.Chat, "#GPXK: the work phase keeps the chat in the center");
            Check(!win.BannerRectForTest.IsEmpty && win.ChipsRectForTest.IsEmpty && win.BannerRectForTest.Bottom < win.ComposerRectForTest.Y,
                "#GPXK: a blocker shows the soft banner right above the composer (and hides the quick-phrase chips)");
            Check(win.AvatarText("claude") == "C" && win.AvatarText("gpt") == "G", "#W5RY: one letter per avatar while first letters differ");
            win.ShowTaskInFeedForTest("T2");
            Check(win.View == CollabView.Chat && win.TaskFilterForTest == "T2" && win.VisibleFeedPostCountForTest == 1,
                "#W5RY: «show in chat» opens the chat filtered to the task's posts");
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "w5ry-chat-task-filter");
            win.ShowTaskInFeedForTest("");
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "w5ry-now-blocker");
            var lay = win.LayoutForTest;
            var fc = win.FeedColumnForTest;
            Check(!lay.RailCompact && !lay.InspectorOverlay && lay.Rail.Width == 248 && lay.Rail.Y == 0 && lay.Inspector.Width == 300 && lay.Inspector.Y == 0
                && lay.CenterBody.Width > 600 && fc.W <= 760 && Math.Abs((fc.X - lay.Rail.Right) - (lay.Inspector.X - fc.X - fc.W)) < 2f,
                "#GPXK layout 1320×860: full-height side columns 248 / 300, the feed column ≤ 760 px centered between them");
            var cr = win.ComposerRectForTest;
            Check(Math.Abs(cr.X - fc.X) < 0.5f && Math.Abs(cr.Width - fc.W) < 0.5f && cr.Bottom <= 860 - 15,
                "#GPXK: the composer is as wide as the feed column and sits at the bottom of the center");
            using (var b = win.RenderForPreview(1100, 700)) Save(b, "gpxk-1100");
            lay = win.LayoutForTest;
            Check(!lay.RailCompact && lay.InspectorOverlay && lay.Inspector.IsEmpty, "#GPXK layout 1100: the right column turns into a slide-over panel below 1180 px");
            using (var b = win.RenderForPreview(980, 680)) Save(b, "w5ry-now-narrow");
            lay = win.LayoutForTest;
            Check(lay.RailCompact && lay.InspectorOverlay && lay.Rail.Width < 80 && lay.Inspector.IsEmpty && lay.CenterBody.Width > 800,
                "#GPXK layout 980×680: the left column shrinks to icons below 1000 px, the right one slides over on demand");
            win.SelectForTest("task", "T2");
            using (var b = win.RenderForPreview(980, 680)) Save(b, "w5ry-overlay-task");
            lay = win.LayoutForTest;
            // v3: the chat is a rounded panel 10 px inside the window; the slide-over column comes from the window's right edge
            Check(lay.InspectorOverlay && !lay.Inspector.IsEmpty && lay.Inspector.Right <= 980.5f && lay.Inspector.X > lay.CenterBody.X,
                "#GPXK layout 980×680: a selected task slides the right column over the center");
            win.Close();
        }

        // ---- #W5RY preview matrix: every view × three window sizes, 125%/150% text, English, a closed table
        var sizes = new (int W, int H, string Tag)[] { (1320, 860, "1320"), (1600, 1000, "1600"), (980, 680, "980") };
        var views = new (CollabView V, string Tag)[] { (CollabView.Chat, "chat"), (CollabView.Tasks, "tasks"), (CollabView.Decisions, "decisions") };
        int matrix = 0;
        using (var win = new CollabTableWindow(FakeTray(root), richChat.Id))
        {
            win.SetTableForPreview(richChat);
            foreach (var v in views)
            {
                win.SetViewForTest(v.V);
                foreach (var s in sizes)
                {
                    using var b = win.RenderForPreview(s.W, s.H);
                    Save(b, $"w5ry-{v.Tag}-{s.Tag}");
                    matrix++;
                }
                foreach (var dpi in new[] { 120f, 144f })
                {
                    using var b = win.RenderAtDpiForPreview(1320, 860, dpi);
                    Save(b, $"w5ry-{v.Tag}-1320-dpi{(int)Math.Round(dpi / 0.96f)}");
                    matrix++;
                }
            }
            string lang = I18n.CurrentLanguage;
            try
            {
                I18n.CurrentLanguage = "en";
                win.SetViewForTest(CollabView.Chat);
                using (var b = win.RenderForPreview(1320, 860)) Save(b, "w5ry-chat-1320-en");
                win.SetViewForTest(CollabView.Tasks);
                using (var b = win.RenderForPreview(1320, 860)) Save(b, "w5ry-tasks-1320-en");
                matrix += 2;
                Check(win.NowItemsForTest.FirstOrDefault()?.Title.StartsWith("Tie") == true, "#W5RY: the Now strip speaks English when the tray does");
            }
            finally { I18n.CurrentLanguage = lang; }
            win.Close();
        }
        Check(matrix == 17, $"#W5RY preview matrix rendered ({matrix} PNG: 3 views × 3 sizes, 125% and 150% text, English)");

        seq = 200;
        var closedT = Table(new
        {
            id = "t_closed", code = "DONE", title = "Готовый стол", task = "Собрать итог и закрыть стол.", scenario = "full", ideasMode = "brief", maxRounds = 2,
            status = "closed", phase = "wrapup", round = 1, createdAt = Ago(95), updatedAt = Ago(5), closedBy = "owner",
            summary = "Окно стола переделано: шапка со шкалой фаз, полоса «Сейчас», виды Чат · Задачи · Решения, доска задач и контекстный инспектор.",
            members = new Dictionary<string, object> { ["a"] = M("claude", "Claude Opus", "done", brief, 2000, 1), ["b"] = M("gpt", "GPT-5", "done", brief, 1800, 2) },
            posts = new[] { P("system", "phase", "Фаза: Итог.", ago: 10), P("claude", "summary", "Итог готов.", ago: 8) },
            tasks = new[] { K("T1", "Каркас", "done", "claude", new[] { "tray/CollabWindow.cs" }), K("T2", "Доска", "done", "gpt", new[] { "tray/CollabWindow.Board.cs" }) },
            ideas = new { }, options = Array.Empty<object>(), votes = new { }, decisions = Array.Empty<object>(), notes = new { },
        });
        using (var win = new CollabTableWindow(FakeTray(root), closedT.Id))
        {
            win.SetTableForPreview(closedT);
            Check(win.View == CollabView.Chat && win.NowItemsForTest.Count == 1 && win.NowItemsForTest[0].Title.Contains("закрыт"),
                "#GPXK: a closed table opens on the chat; its status is calm (no banner)");
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "w5ry-closed");
            Check(win.BannerRectForTest.IsEmpty && win.ChipsRectForTest.IsEmpty && !win.ComposerRectForTest.IsEmpty,
                "#GPXK: a closed table has a calm bar instead of the composer, without banner or chips");
            var reopenRects = win.TipRectsForTest(t => t.StartsWith("Открыть стол заново"));
            Check(reopenRects.Count == 2 && reopenRects.Any(r => r.Bottom <= 80) && reopenRects.Any(r => r.Y >= win.ComposerRectForTest.Y - 1),
                "Reopen: a closed table offers «Открыть заново» next to the «Закрыт» pill and in the bottom bar");
            win.Close();
        }

        // ---- Reopen: a reopened table keeps its earlier agents as «выбыл», below the new round's agents
        seq = 250;
        object RetiredMember(string h, int joined) => new
        {
            key = "actor_tok_" + h, handle = h, name = h, model = "", brief, joinedAt = Ago(500 - joined), lastSeenAt = Ago(30),
            status = "left", state = "done", retired = true, stats = new { calls = 30, posts = 10, chars = 50000 },
        };
        var reopenedT = Table(new
        {
            id = "t_reopened", code = "AGN2", title = "Рефакторинг", task = "Доделать рефакторинг.", scenario = "split", mode = "split", ideasMode = "brief", maxRounds = 2,
            status = "open", phase = "gather", round = 1, createdAt = Ago(600), updatedAt = Ago(1), reopenedAt = Ago(3),
            members = new Dictionary<string, object> { ["a"] = RetiredMember("агент-1", 1), ["b"] = RetiredMember("агент-2", 2), ["c"] = M("агент-3", "Claude Opus", "working", brief, 300, 55) },
            posts = new[]
            {
                P("system", "phase", "Стол закрыт.", ago: 40),
                P("system", "phase", "Владелец открыл стол #AGN2 заново. Прежний состав (@агент-1, @агент-2) выбыл.", ago: 3),
            },
            tasks = new[] { K("T1", "Сервер", "done", "агент-1", new[] { "server/server.mjs" }), K("T2", "Трей", "open", null, new[] { "tray" }) },
            reopens = new[] { new { at = Ago(3), closedBy = "owner", summary = "Сервер готов.", members = new[] { "агент-1", "агент-2" } } },
            ideas = new { }, options = Array.Empty<object>(), votes = new { }, decisions = Array.Empty<object>(), notes = new { },
        });
        var retiredM = reopenedT.Members.Where(m => m.Retired).ToList();
        Check(retiredM.Count == 2 && retiredM.All(m => CollabMode.MemberStateName(m) == "выбыл") && reopenedT.ReopenCount == 1
            && reopenedT.ComputeWaitingFor().SequenceEqual(new[] { "ещё одного участника" }),
            "Reopen: earlier agents parse as retired («выбыл»); the gathering counts only the new round's agents");
        using (var win = new CollabTableWindow(FakeTray(root), reopenedT.Id))
        {
            win.SetTableForPreview(reopenedT);
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "reopen-gather");
            Check(win.TipRectsForTest(t => t.StartsWith("Открыть стол заново")).Count == 0 && !win.ComposerRectForTest.IsEmpty,
                "Reopen: a reopened table is open again — the composer is back and «Открыть заново» is gone");
            win.Close();
        }

        // ---- #GPXK: a calm table — nothing needs the owner: no banner, quick-phrase chips above the empty composer
        seq = 300;
        var calmT = Table(new
        {
            id = "t_calm", code = "CALM", title = "Спокойный стол", task = "Обсудить подход и выбрать один.", scenario = "full", ideasMode = "brief", maxRounds = 2,
            status = "open", phase = "discuss", round = 1, createdAt = Ago(20), updatedAt = Ago(1),
            members = new Dictionary<string, object> { ["a"] = M("agent0", "Claude Opus", "working", brief, 300, 1), ["b"] = M("agent1", "Claude Opus", "working", brief, 300, 2) },
            posts = new[]
            {
                P("system", "phase", "Фаза: Обсуждение, раунд 1 из 2. Разберите варианты.", ago: 12),
                P("agent0", "proposal", "Объединяю I1 и I2: лента по центру, слева этапы и агенты, справа задачи.", ago: 10),
                P("agent1", "agree", "Согласен, добавлю чипы быстрых фраз.", ago: 9),
                P("owner", "owner", "Хорошо, продолжайте.", ago: 8),
            },
            tasks = Array.Empty<object>(), ideas = new { }, options = Array.Empty<object>(), votes = new { }, decisions = Array.Empty<object>(), notes = new { },
        });
        using (var win = new CollabTableWindow(FakeTray(root), calmT.Id))
        {
            win.SetTableForPreview(calmT);
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "gpxk-calm");
            Check(win.BannerRectForTest.IsEmpty && !win.ChipsRectForTest.IsEmpty && win.ChipsRectForTest.Bottom < win.ComposerRectForTest.Y,
                "#GPXK: nothing needs the owner — no banner, quick phrases as chips above the empty composer");
            win.SetDraftForTest("Текст");
            Check(win.ChipsRectForTest.IsEmpty, "#GPXK: the chips disappear while the owner types");
            win.SetDraftForTest("");
            win.OpenSearchForTest();
            Check(!win.SearchRectForTest.IsEmpty && win.SearchRectForTest.Bottom <= 70, "#GPXK v3: search opens as a field in the header of the chat panel");
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "gpxk-search");
            win.SetViewForTest(CollabView.Tasks);
            var bar = win.ViewBarRectForTest;
            Check(!bar.IsEmpty && bar.Y >= 48 && win.LayoutForTest.CenterBody.Y >= bar.Bottom,
                "#GPXK: the board opens over the feed under its «← Chat · title · ×» bar");
            win.SetViewForTest(CollabView.Chat);
            Check(win.ViewBarRectForTest.IsEmpty, "#GPXK: back in the chat there is no overlay bar");
            win.Close();
        }

        // ---- v3.1 (the owner's notes on v3): the filter bar, message numbers, the navigator, the list of tables
        using (var win = new CollabTableWindow(FakeTray(root), richChat.Id))
        {
            win.SetTableForPreview(richChat);
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "v31-chat");
            var fbar = win.FilterBarRectForTest;
            var lay31 = win.LayoutForTest;
            Check(!fbar.IsEmpty && fbar.Y >= 60 && lay31.CenterBody.Y >= fbar.Bottom - 0.5f,
                "v3.1: the filter bar sits under the header, the feed starts below it");
            var mine = win.TipRectForTest(t => t == "Только ваши сообщения");
            Check(!mine.IsEmpty && win.ClickPartForTest(Mid(mine)) && win.FilterForTest == "owner"
                && win.VisibleFeedPostCountForTest == richChat.Posts.Count(p => p.From == "owner"),
                "v3.1: the «Мои» chip shows only the owner's messages");
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "v31-filter-mine");
            var tableChip = win.TipRectForTest(t => t.StartsWith("Только сообщения стола"));
            Check(!tableChip.IsEmpty && win.ClickPartForTest(Mid(tableChip)) && win.FilterForTest == "system"
                && win.VisibleFeedPostCountForTest == richChat.Posts.Count(p => p.From == "system"),
                "v3.1: the «Стол» chip shows only the table's own messages");
            using (var b = win.RenderForPreview(1320, 860)) { }
            var allChip = win.TipRectForTest(t => t == "Все сообщения");
            Check(!allChip.IsEmpty && win.ClickPartForTest(Mid(allChip)) && win.FilterForTest == "all", "v3.1: «Все» brings every message back");

            using (var b = win.RenderForPreview(1320, 860)) { }
            var nav = win.NavigatorSeqsForTest;
            Check(nav.Count >= 5 && nav.All(s => richChat.Posts.First(p => p.Seq == s) is var np && (np.From != "system" || np.Type == "decision")),
                "v3.1: the navigator has a tick per message, without phases and service lines");
            var band = win.NavigatorBandForTest;
            var fc31 = win.FeedColumnForTest;
            Check(!band.IsEmpty && band.X >= fc31.X + fc31.W && band.Right <= lay31.CenterBody.Right,
                "v3.1: the navigator sits in the gutter right of the feed column");
            win.SetMouseForTest(new PointF(band.Right - 8, band.Y + band.Height / 2));
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "v31-navigator-hover");
            Check(win.ClickPartForTest(new PointF(band.Right - 8, band.Y + band.Height / 2)), "v3.1: a click on a tick scrolls to that message");
            win.SetMouseForTest(new PointF(-1, -1));

            win.OpenTableSwitcherForTest(new List<CollabTable> { richChat, split, nowT, closedT, calmT });
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "v31-tables-dropdown");
            var rowNow = win.TipRectForTest(t => t.StartsWith("#" + nowT.Code));
            Check(win.TableSwitcherOpenForTest && !rowNow.IsEmpty && !win.TipRectForTest(t => t.StartsWith("#" + closedT.Code)).IsEmpty,
                "v3.1: the list of tables opens under the title, a row per table");
            Check(win.ClickPartForTest(Mid(rowNow)) && !win.TableSwitcherOpenForTest, "v3.1: a click on a table closes the list and opens that table");
            win.SetTableForPreview(richChat);
            using (var b = win.RenderForPreview(1320, 860)) Save(b, "v31-title-switch");
            var title = win.TipRectForTest(t => t.Contains("все столы (5)"));
            Check(!title.IsEmpty && win.ClickPartForTest(Mid(title)) && win.TableSwitcherOpenForTest, "v3.1: the title with its ▾ opens the list of tables");
            win.Close();
        }
    }
}
