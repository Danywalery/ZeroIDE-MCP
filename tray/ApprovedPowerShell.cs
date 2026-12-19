using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZeroIDE.Mcp;

internal sealed record PcPreset(string Name, string Source, string SourcePath)
{
    internal string Id => "ps_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SourcePath + "\n" + Source))).ToLowerInvariant()[..24];
}

internal static class ApprovedPowerShell
{
    static readonly object Sync = new();
    static CancellationTokenSource revision = new();

    internal static CancellationTokenSource Lease(CancellationToken ct)
    {
        lock (Sync)
            return CancellationTokenSource.CreateLinkedTokenSource(ct, revision.Token);
    }

    internal static void Invalidate()
    {
        CancellationTokenSource r;
        lock (Sync)
        {
            r = revision;
            revision = new();
        }
        try
        {
            r.Cancel();
        }
        finally { r.Dispose(); }
    }

    internal static PcPreset? Find(PcPolicy p, string? id) => p.PowerMode is "ask" or "allow" ? (p.Presets ?? Array.Empty<PcPreset>()).FirstOrDefault(x => x != null && x.Name.Length is > 0 and <= 80 && x.Source.Length is > 0 and <= 8192 && x.Id == id) : null;

    internal static string HostMode(PcPreset preset)
    {
        try
        {
            var cfg = JsonSerializer.Deserialize<PermissionsConfig>(File.ReadAllText(PermissionsStore.GetPermissionsPath()));
            if (cfg == null || cfg.RiskGate?.Enabled != false || cfg.Confinement?.Enabled != false)
                return "deny";
            if (cfg.RedFlags == null)
                return "deny";
            if (cfg.RedFlags.Enabled && cfg.RedFlags.Patterns.Any(x => System.Text.RegularExpressions.Regex.IsMatch(preset.Source, x, System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(50))))
                return "deny";
            return PermissionsStore.GetToolMode(cfg, "run_command") switch { "allow" => "allow", "ask" => "ask", _ => "deny" };
        }
        catch { return "deny"; }
    }

    internal static bool Valid(string mode, string id)
    {
        var p = SubagentPcGrant.Load();
        return AdviserSwitch.Enabled && p.PowerMode == mode && Find(p, id) != null;
    }

    static async Task<string> Limited(StreamReader r, CancellationToken ct)
    {
        var b = new char[512];
        var s = new StringBuilder();
        int n;
        while ((n = await r.ReadAsync(b, ct)) > 0)
        {
            if (s.Length + n > 4096)
                throw new InvalidDataException(I18n.T("The local script output exceeded 4096 characters.", "Вывод локального сценария превысил 4096 символов."));
            s.Append(b, 0, n);
        }
        return s.ToString();
    }

    static void Audit(string id, string state)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(dir);
        File.AppendAllText(Path.Combine(dir, "subagent-operations.jsonl"), JsonSerializer.Serialize(new { at = DateTimeOffset.UtcNow, action = id, state }) + Environment.NewLine);
    }

    internal static async Task<string> Run(PcPreset preset, string mode, bool confirmed, CancellationToken ct)
    {
        string access = HostMode(preset);
        if (access == "deny" || (access == "ask" && !confirmed) || !Valid(mode, preset.Id))
            throw new InvalidDataException(I18n.T("Permission for the script was revoked.", "Разрешение на сценарий отозвано."));
        ct.ThrowIfCancellationRequested();
        string path = preset.SourcePath;
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || !path.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new InvalidDataException(I18n.T("A local .ps1 on this PC's disk is required.", "Нужен локальный .ps1 на диске ПК."));
        using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (locked.Length > 16384)
            throw new InvalidDataException(I18n.T("The script has changed.", "Сценарий изменился."));
        using var reader = new StreamReader(locked, Encoding.UTF8, true, 1024, true);
        if (await reader.ReadToEndAsync(ct) != preset.Source)
            throw new InvalidDataException(I18n.T("The script has changed. Add it again.", "Сценарий изменился. Добавьте его заново."));
        using var clock = CancellationTokenSource.CreateLinkedTokenSource(ct);
        clock.CancelAfter(12000);
        var token = clock.Token;
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
            WorkingDirectory = Path.GetTempPath()
        };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-File", path })
            info.ArgumentList.Add(arg);
        info.Environment.Clear();
        foreach (var k in new[] { "SystemRoot", "windir", "TEMP", "TMP", "COMSPEC" })
            if (Environment.GetEnvironmentVariable(k) is string v)
                info.Environment[k] = v;
        info.Environment["PATH"] = Environment.SystemDirectory + ";" + Path.GetDirectoryName(info.FileName);
        using var p = new Process { StartInfo = info };
        Audit(preset.Id, "start");
        if (!p.Start())
            throw new InvalidDataException(I18n.T("PowerShell did not start.", "PowerShell не запустился."));
        void Kill()
        {
            try
            {
                if (!p.HasExited)
                    p.Kill(true);
            }
            catch { }
        }
        using var reg = token.Register(Kill);
        try
        {
            var stdout = Limited(p.StandardOutput, token);
            var stderr = Limited(p.StandardError, token);
            var wait = p.WaitForExitAsync(token);
            var firstFault = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            foreach (var ch in new Task[] { stdout, stderr })
                _ = ch.ContinueWith(_ => firstFault.TrySetResult(), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default); // Only a local, owner-approved snapshot is input. No provider text, paths, parameters or environment values.
            p.StandardInput.Close();
            if (!Valid(mode, preset.Id))
                throw new InvalidDataException(I18n.T("Permission revoked.", "Разрешение отозвано."));
            var all = Task.WhenAll(stdout, stderr, wait);
            if (await Task.WhenAny(all, firstFault.Task) != all)
            {
                Kill();
                try
                {
                    await all;
                }
                catch { }
                throw new InvalidDataException(I18n.T("The script output exceeds the limit.", "Вывод сценария превышает лимит."));
            }
            await all;
            token.ThrowIfCancellationRequested();
            if (p.ExitCode != 0 || !Valid(mode, preset.Id))
                throw new InvalidDataException(I18n.T("The script did not finish or permission was revoked. The output was not sent.", "Сценарий не завершён или разрешение отозвано. Вывод не передан."));
            Audit(preset.Id, "completed");
            return await stdout;
        }
        finally { Kill(); }
    }
}

internal sealed class PresetPolicyEditor : Form
{
    readonly PcModeOption deny = new(I18n.T("Deny", "Запретить"), I18n.T("The subagent gets no PowerShell access.", "Субагент не получает доступ к PowerShell."), Theme.TextTertiary), ask = new(I18n.T("With approval", "С подтверждением"), I18n.T("One card per script, task and recipient.", "Одна карточка на сценарий, задачу и получателя."), Theme.Warning), allow = new(I18n.T("Always allow", "Разрешать всегда"), I18n.T("Scripts you allowed run without a card.", "Разрешённые вами сценарии выполняются без карточки."), Theme.Success);
    readonly ListBox list = new();
    readonly List<PcPreset> items;
    internal PcPolicy? Choice { get; private set; }

    internal PresetPolicyEditor(PcPolicy p)
    {
        Text = I18n.T("ZeroIDE · Subagent PC access", "ZeroIDE · Доступ субагентов к ПК");
        ClientSize = new(730, 610);
        MinimumSize = new(650, 570);
        Load += (_, _) => MinimumSize = new(LogicalToDeviceUnits(650), LogicalToDeviceUnits(570));
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        SubagentDialogTheme.Window(this);
        items = (p.Presets ?? Array.Empty<PcPreset>()).ToList();
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 0 };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(root);
        void Row(Control c, SizeType t = SizeType.AutoSize, float h = 0)
        {
            int n = root.RowCount++;
            root.RowStyles.Add(new(t, h));
            c.Dock = DockStyle.Fill;
            root.Controls.Add(c, 0, n);
        }
        Row(SubagentDialogTheme.Text(I18n.T("PowerShell for subagents", "PowerShell для субагентов"), true));
        Row(deny, SizeType.Absolute, 56);
        Row(ask, SizeType.Absolute, 56);
        Row(allow, SizeType.Absolute, 56);
        (p.PowerMode == "ask" ? ask : p.PowerMode == "allow" ? allow : deny).Checked = true;
        var hint = SubagentDialogTheme.Text(I18n.T("Add your own .ps1 files for builds, tests or diagnostics. The model sets no code or arguments. If a file changes, you have to allow it again. The chosen provider receives the output. Keep secrets out of the scripts.", "Добавьте свои .ps1 для сборки, тестов или диагностики. Модель не задаёт код или аргументы. Если файл изменится, его придётся разрешить заново. Вывод получает выбранный провайдер. Не включайте в сценарии секреты."));
        hint.MaximumSize = new(640, 0);
        root.Resize += (_, _) => hint.MaximumSize = new(Math.Max(120, root.ClientSize.Width - root.Padding.Horizontal - hint.Margin.Horizontal), 0);
        Row(hint);
        list.BackColor = Theme.Surface;
        DarkScroll.Apply(list);
        list.ForeColor = Theme.TextPrimary;
        list.BorderStyle = BorderStyle.FixedSingle;
        Row(list, SizeType.Percent, 100);
        void Draw()
        {
            list.Items.Clear();
            foreach (var i in items)
                list.Items.Add(i.Name + "  ·  " + i.Id[3..11]);
        }
        Draw();
        var bar = new FlowLayoutPanel { AutoSize = true };
        var add = new Button { Text = I18n.T("Add .ps1", "Добавить .ps1") };
        var remove = new Button { Text = I18n.T("Remove from list", "Убрать из списка") };
        var view = new Button { Text = I18n.T("View", "Посмотреть") };
        bar.Controls.AddRange(new Control[] { add, view, remove });
        Row(bar);
        bool Review(string name, string source, bool approve)
        {
            using var f = new Form { Text = "PowerShell · " + name, StartPosition = FormStartPosition.CenterParent, ClientSize = new(630, 425) };
            SubagentDialogTheme.Window(f);
            var code = new TextBox
            {
                ReadOnly = true,
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = source
            };
            var b = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            var close = new Button
            {
                Text = approve ? I18n.T("Cancel", "Отмена") : I18n.T("Close", "Закрыть"),
                DialogResult = DialogResult.Cancel
            };
            b.Controls.Add(close);
            if (approve)
                b.Controls.Add(new Button { Text = I18n.T("Allow this script", "Разрешить этот сценарий"), DialogResult = DialogResult.OK });
            f.Controls.Add(code);
            f.Controls.Add(b);
            f.CancelButton = close;
            SubagentDialogTheme.Inputs(f);
            return f.ShowDialog(this) == DialogResult.OK;
        }
        add.Click += (_, _) =>
        {
            using var open = new OpenFileDialog { Filter = "PowerShell (*.ps1)|*.ps1", CheckFileExists = true, Multiselect = false };
            if (open.ShowDialog(this) != DialogResult.OK)
                return;
            try
            {
                if (items.Count >= 16 || new FileInfo(open.FileName).Length > 16384)
                    throw new InvalidDataException();
                var name = Path.GetFileNameWithoutExtension(open.FileName);
                var s = File.ReadAllText(open.FileName);
                if (name.Length is < 1 or > 80 || s.Length is < 1 or > 8192)
                    throw new InvalidDataException();
                var item = new PcPreset(name, s, Path.GetFullPath(open.FileName));
                if (items.Any(i => i.Id == item.Id))
                    return;
                if (Review(name, s, true))
                {
                    items.Add(item);
                    Draw();
                }
            }
            catch
            {
                MessageBox.Show(this, I18n.T("Could not add. Up to 16 scripts, at most 8192 characters each.", "Не удалось добавить. До 16 сценариев, не более 8192 символов в каждом."));
            }
        };
        view.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i >= 0)
                Review(items[i].Name, items[i].Source, false);
        };
        remove.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i >= 0)
            {
                items.RemoveAt(i);
                Draw();
            }
        };
        var foot = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
        var save = new Button { Text = I18n.T("Save", "Сохранить") };
        var cancel = new Button { Text = I18n.T("Cancel", "Отмена"), DialogResult = DialogResult.Cancel };
        foot.Controls.Add(save);
        foot.Controls.Add(cancel);
        Row(foot);
        CancelButton = cancel;
        save.Click += (_, _) =>
        {
            string mode = ask.Checked ? "ask" : allow.Checked ? "allow" : "deny";
            Choice = new(mode == "deny" ? "deny" : p.Mode, p.Note, mode, items.ToArray());
            DialogResult = DialogResult.OK;
        };
        SubagentDialogTheme.Inputs(root);
    }
}
