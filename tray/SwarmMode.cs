using System.Security.Cryptography;

namespace ZeroIDE.Mcp;

// The agent swarm has a switch of its own (Settings → Agent modes → Agent swarm). Before it the swarm came only
// together with API subagents. Subagents work inside a swarm, so turning subagents on turns the swarm on too, and
// turning the swarm off turns subagents off. Without a saved state the swarm follows the subagent switch, so an
// owner who had subagents on keeps a working swarm after the update.
internal static class SwarmSwitch
{
    static readonly object Sync = new();
    static string FileName => Path.Combine(AppContext.BaseDirectory, "swarm-state.dat");
    static bool ReadInitial()
    {
        try { var b = ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser); return b.Length == 1 && b[0] == 1; }
        catch (FileNotFoundException) { return AdviserSwitch.Enabled; }
        catch { return false; /* beta: off until the owner turns it on */ }
    }
    static bool enabled = ReadInitial();
    internal static bool Enabled { get { lock (Sync) return enabled; } }
    /// <summary>The swarm works: its own switch is on, or subagents are on (they need the swarm).</summary>
    internal static bool Active => Enabled || AdviserSwitch.Enabled;
    internal static void Set(bool on)
    {
        lock (Sync)
        {
            if (enabled == on && File.Exists(FileName)) return;
            var tmp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tmp, ProtectedData.Protect(new[] { (byte)(on ? 1 : 0) }, null, DataProtectionScope.CurrentUser));
                File.Move(tmp, FileName, true);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
            enabled = on;
        }
    }
    /// <summary>Tests flip the switch in memory only.</summary>
    internal static void SetForTest(bool on) { lock (Sync) enabled = on; }
}

internal static class SwarmMode
{
    static string Title(string tool) => tool switch
    {
        "agent_message" => I18n.T("Agent messenger", "Мессенджер агентов"),
        "swarm_board" => I18n.T("Agent swarm (beta)", "Рой агентов (бета)"),
        _ => I18n.T("Keep agent connected (5 min)", "Не разрывать связь агента (5 мин)"),
    };

    // Warns first; nothing changes if the owner cancels.
    internal static bool TurnOn(IWin32Window owner, PermissionsConfig perms)
    {
        string list = string.Join("\n", SubagentMode.Tools.Select(t => "   •  " + Title(t)));
        var answer = MessageBox.Show(owner,
            I18n.T("This is a trial feature: it is just being introduced and may behave unpredictably.\n\nThe swarm works with three tools. They will be set to \"Allowed\", so agents use them without asking:\n\n",
                   "Это пробная функция: она только вводится и может работать непредсказуемо.\n\nРой работает с тремя инструментами. Они будут переведены в режим «Разрешён», и агенты станут пользоваться ими без подтверждения:\n\n")
            + list
            + I18n.T("\n\nChats will be able to message each other, share the swarm board and stay connected for up to 5 minutes while they wait for a task. When you turn the swarm off, the previous modes come back.",
                     "\n\nЧаты смогут писать друг другу, работать на общей доске роя и держать связь до 5 минут, пока ждут задание. Когда вы выключите рой, прежние режимы вернутся."),
            I18n.T("Turn on the agent swarm (beta)", "Включение роя агентов (бета)"),
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
        if (answer != DialogResult.OK) return false;
        SwarmSwitch.Set(true);
        Apply(perms);
        PermissionsStore.Save(perms);
        return true;
    }

    // Subagents live inside the swarm: with subagents on, turning the swarm off asks first and turns both off.
    internal static bool TurnOff(IWin32Window owner, PermissionsConfig perms)
    {
        if (AdviserSwitch.Enabled)
        {
            var answer = MessageBox.Show(owner,
                I18n.T("API subagents work only inside a swarm: the coordinator of a swarm hands them jobs.\n\nTurn off the swarm and subagents?",
                       "Субагенты по API работают только внутри роя: задания им раздаёт координатор роя.\n\nВыключить рой и субагентов?"),
                I18n.T("Subagents will be turned off", "Субагенты выключатся"),
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return false;
            SubagentMode.TurnOff(perms);
            return true;
        }
        SwarmSwitch.Set(false);
        SubagentMode.Restore(perms);
        return true;
    }

    // Remembers the modes once (in the same record the subagent mode uses) and allows the three swarm tools.
    // API subagents keep their mode: the swarm alone does not need them.
    internal static void Apply(PermissionsConfig perms)
    {
        perms.ModesBeforeSubagents ??= SubagentMode.Tools.Append("swarm_consult").ToDictionary(t => t, t => PermissionsStore.GetToolMode(perms, t));
        foreach (var t in SubagentMode.Tools) PermissionsStore.SetToolMode(perms, t, "allow");
    }
}
