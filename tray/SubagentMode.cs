namespace ZeroIDE.Mcp;

// One switch for the whole multi-agent mode (beta). Turning subagents on also allows the three tools
// that chats in a swarm rely on: they message each other, share the swarm board and wait for the next
// task in standby. The modes those tools had before are kept in permissions.json (agents cannot write it)
// and come back when subagents are turned off.
internal static class SubagentMode
{
    internal static readonly string[] Tools = { "agent_message", "swarm_board", "await_owner" };

    static string Title(string tool) => tool switch
    {
        "agent_message" => I18n.T("Agent messenger", "Мессенджер агентов"),
        "swarm_board" => I18n.T("Agent swarm (beta)", "Рой агентов (бета)"),
        _ => I18n.T("Keep agent connected (5 min)", "Не разрывать связь агента (5 мин)"),
    };

    // Warns first; nothing changes if the owner cancels.
    internal static bool TurnOn(IWin32Window owner, PermissionsConfig perms)
    {
        string list = string.Join("\n", Tools.Select(t => "   •  " + Title(t)));
        var answer = MessageBox.Show(owner,
            I18n.T("This is a trial feature: it is just being introduced and may behave unpredictably.\n\nSubagents work together with three tools. They will be set to \"Allowed\", so agents use them without asking:\n\n",
                   "Это пробная функция: она только вводится и может работать непредсказуемо.\n\nСубагенты работают вместе с тремя инструментами. Они будут переведены в режим «Разрешён», и агенты станут пользоваться ими без подтверждения:\n\n")
            + list
            + (PermissionsStore.GetToolMode(perms, "swarm_consult") == "deny" ? I18n.T("\n   •  API subagents: back to “With approval”", "\n   •  Субагенты по API: снова «С подтвержд.»") : "")
            + I18n.T("\n\nAgents will be able to message each other, share the swarm board and stay connected for up to 5 minutes while they wait for a task. When you turn subagents off, the previous modes come back.",
                     "\n\nАгенты смогут писать друг другу, работать на общей доске роя и держать связь до 5 минут, пока ждут задание. Когда вы выключите субагентов, прежние режимы вернутся."),
            I18n.T("Turn on subagents (beta)", "Включение субагентов (бета)"),
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);
        if (answer != DialogResult.OK) return false;
        AdviserSwitch.Set(true);
        SwarmSwitch.Set(true); // subagents work inside a swarm
        Apply(perms);
        PermissionsStore.Save(perms);
        return true;
    }

    // Tools the multi-agent mode cannot work without: the three it allows plus the API subagents themselves.
    internal static bool IsRequired(string tool) => Array.IndexOf(Tools, tool) >= 0 || tool == "swarm_consult";

    // Switching a required tool off while subagents are on: warn first. On OK the whole mode is turned off
    // (the other tools get their previous modes back); the caller then saves the owner's choice for this tool.
    internal static bool ConfirmToolOff(IWin32Window owner, PermissionsConfig perms, string tool, string title)
    {
        if (!SwarmSwitch.Active || !IsRequired(tool)) return true;
        if (tool == "swarm_consult" && !AdviserSwitch.Enabled) return true; // the swarm alone does not need API subagents
        var answer = MessageBox.Show(owner,
            I18n.Format("The agent swarm and subagents do not work without “{0}”.\n\nIf you turn it off, the swarm and subagents are turned off too: chats can no longer work in a swarm and API subagents become unavailable. The other swarm tools get their previous modes back.\n\nTurn off “{0}”, the swarm and subagents?",
                        "Рой агентов и субагенты не работают без инструмента «{0}».\n\nЕсли его отключить, рой и субагенты тоже выключатся: чаты не смогут работать в рое, а субагенты по API станут недоступны. Остальные инструменты роя вернутся к прежним режимам.\n\nОтключить «{0}», рой и субагентов?", title),
            I18n.T("The swarm will be turned off", "Рой выключится"),
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.OK) return false;
        TurnOff(perms);
        return true;
    }

    internal static void TurnOff(PermissionsConfig perms)
    {
        AdviserSwitch.Set(false);
        SwarmSwitch.Set(false);
        Restore(perms);
    }

    // Settings → Agent modes: subagents go off, the swarm stays on (it has a switch of its own now).
    // API subagents get a previous "off" back; the record stays for the swarm switch.
    internal static void TurnOffKeepSwarm(PermissionsConfig perms)
    {
        AdviserSwitch.Set(false);
        SwarmSwitch.Set(true);
        var before = perms.ModesBeforeSubagents;
        if (before != null && before.TryGetValue("swarm_consult", out var consult) && consult == "deny") PermissionsStore.SetToolMode(perms, "swarm_consult", "deny");
        PermissionsStore.Save(perms);
    }

    // Remembers the current modes (only once, so repeated clicks keep the real "before") and allows the three tools.
    internal static void Apply(PermissionsConfig perms)
    {
        perms.ModesBeforeSubagents ??= Tools.Append("swarm_consult").ToDictionary(t => t, t => PermissionsStore.GetToolMode(perms, t));
        foreach (var t in Tools) PermissionsStore.SetToolMode(perms, t, "allow");
        // API subagents keep their own mode (every call asks by default); only an outright "off" is lifted.
        if (PermissionsStore.GetToolMode(perms, "swarm_consult") == "deny") PermissionsStore.SetToolMode(perms, "swarm_consult", "ask");
    }

    // Puts the remembered modes back. Without a record (subagents were on before this version) only the swarm goes back off.
    internal static void Restore(PermissionsConfig perms)
    {
        var before = perms.ModesBeforeSubagents;
        perms.ModesBeforeSubagents = null;
        foreach (var t in Tools)
        {
            string? mode = before != null && before.TryGetValue(t, out var m) && m is "allow" or "ask" or "deny"
                ? m
                : (t == "swarm_board" ? "deny" : null);
            if (mode != null) PermissionsStore.SetToolMode(perms, t, mode);
        }
        if (before != null && before.TryGetValue("swarm_consult", out var consult) && consult == "deny") PermissionsStore.SetToolMode(perms, "swarm_consult", "deny");
        PermissionsStore.Save(perms);
    }
}
