using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace ZeroIDE.Mcp;

// No path, command or URL supplied by a model is ever interpreted. A published note is a snapshot.
internal sealed record PcPolicy(string Mode, string Note, string PowerMode = "deny", PcPreset[]? Presets = null);

internal static class SubagentPcGrant
{
    static readonly string Store = Path.Combine(AppContext.BaseDirectory, "subagent-pc.dat");
    const string Local = "pc_info", Note = "shared_note";

    internal static PcPolicy Load()
    {
        try
        {
            var p = JsonSerializer.Deserialize<PcPolicy>(ProtectedData.Unprotect(File.ReadAllBytes(Store), null, DataProtectionScope.CurrentUser));
            if (p != null && p.Mode is "deny" or "ask" or "allow" && p.Note != null && p.Note.Length <= 6000)
                return p;
        }
        catch { }
        return new("deny", "");
    }

    internal static void Save(PcPolicy p)
    {
        if (p.Mode is not ("deny" or "ask" or "allow") || p.Note.Length > 6000)
            throw new InvalidDataException();
        var tmp = Store + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(tmp, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(p), null, DataProtectionScope.CurrentUser));
            File.Move(tmp, Store, true);
            ApprovedPowerShell.Invalidate();
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static string Label(string scope) => scope == "powershell" ? I18n.T("One local PowerShell script approved by the owner", "Один локальный сценарий PowerShell, одобренный владельцем") : scope == Local ? I18n.T("OS version, architecture and logical processor count", "Версия ОС, архитектура и число логических процессоров") : I18n.T("Text published by the owner", "Текст, опубликованный владельцем");

    internal static string Scope(JsonElement j)
    {
        var s = j.TryGetProperty("pcAccess", out var x) ? x.GetString() : "none";
        return s is "none" or Local or Note or "powershell" ? s : throw new InvalidDataException(I18n.T("Unknown PC access type", "Неизвестный вид доступа к ПК"));
    }

    internal static string Snapshot(string s, PcPolicy p) => s switch
    {
        Local => JsonSerializer.Serialize(new
        {
            os = RuntimeInformation.OSDescription,
            arch = RuntimeInformation.OSArchitecture.ToString(),
            logicalProcessors = Environment.ProcessorCount
        }),
        Note when !string.IsNullOrWhiteSpace(p.Note) => p.Note,
        _ => throw new InvalidDataException(I18n.T("Nothing published", "Нет опубликованного материала"))
    };

    internal static bool StillValid(PcPolicy old, string scope)
    {
        var p = Load();
        return p.Mode == old.Mode && p.Mode != "deny" && (scope != Note || old.Note == p.Note);
    }

    internal static Task<bool> Ask(SynchronizationContext? ui, string destination, string model, string scope, string brief, string preview, CancellationToken ct)
    {
        if (ui == null || ct.IsCancellationRequested)
            return Task.FromResult(false);
        var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reg = ct.Register(() => reply.TrySetResult(false));
        ui.Post(_ =>
        {
            if (reply.Task.IsCompleted)
            {
                reg.Dispose();
                return;
            }
            try
            {
                using var f = new Form
                {
                    Text = I18n.T("ZeroIDE · Subagent permission", "ZeroIDE · Разрешение субагенту"),
                    StartPosition = FormStartPosition.CenterScreen,
                    Size = new Size(640, 490),
                    TopMost = true,
                    MinimizeBox = false,
                    MaximizeBox = false
                };
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3 };
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                f.Controls.Add(layout);
                layout.Controls.Add(new Label
                {
                    AutoSize = true,
                    MaximumSize = new Size(570, 0),
                    Text = I18n.T("Allow this subagent the access below for this task?\nRecipient: ", "Разрешить этому субагенту указанный доступ для этой задачи?\nПолучатель: ") + destination + I18n.T("\nModel: ", "\nМодель: ") + model + I18n.T("\nAccess: ", "\nДоступ: ") + Label(scope)
                }, 0, 0);
                layout.Controls.Add(new TextBox
                {
                    Dock = DockStyle.Fill,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Text = I18n.T("Coordinator's task:\r\n", "Задача координатора:\r\n") + brief + I18n.T("\r\n\r\nWhat is allowed and what data the model gets:\r\n", "\r\n\r\nЧто разрешено и какие данные получит модель:\r\n") + preview
                }, 0, 1);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
                var no = new Button { Text = I18n.T("Deny", "Запретить"), AutoSize = true, DialogResult = DialogResult.Cancel };
                var yes = new Button { Text = I18n.T("Allow once", "Разрешить один раз"), AutoSize = true, DialogResult = DialogResult.Yes };
                bar.Controls.Add(no);
                bar.Controls.Add(yes);
                layout.Controls.Add(bar, 0, 2);
                f.AcceptButton = no;
                f.CancelButton = no;
                using var tick = new System.Windows.Forms.Timer { Interval = 150 };
                tick.Tick += (_, _) => { if (reply.Task.IsCompleted || ct.IsCancellationRequested) f.Close(); };
                tick.Start();
                reply.TrySetResult(f.ShowDialog() == DialogResult.Yes && !ct.IsCancellationRequested);
            }
            catch { reply.TrySetResult(false); }
            finally { reg.Dispose(); }
        }, null);
        return reply.Task;
    }

    internal static void Settings(IWin32Window parent)
    {
        using var form = new PresetPolicyEditor(Load());
        if (form.ShowDialog(parent) != DialogResult.OK || form.Choice == null)
            return;
        try
        {
            Save(form.Choice);
        }
        catch
        {
            MessageBox.Show(parent, I18n.T("Could not save the policy. The previous settings are unchanged.", "Не удалось сохранить политику. Прежние настройки не изменены."), "ZeroIDE", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
