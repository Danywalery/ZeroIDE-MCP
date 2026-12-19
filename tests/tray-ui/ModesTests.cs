using ZeroIDE.Mcp;

// Settings → Agent modes: three mode cards (subagents, swarm, collaboration table), the page of each mode and the
// swarm switch of its own. ZEROIDE_TRAY_UI_ONLY=modes runs only this part.
internal static partial class TrayUiTests
{
    static void AgentModes(string temp)
    {
        var perms = new PermissionsConfig();
        PermissionsStore.SetToolMode(perms, "swarm_consult", "deny");
        PermissionsStore.SetToolMode(perms, "await_owner", "deny");
        SwarmMode.Apply(perms);
        Check(SubagentMode.Tools.All(t => PermissionsStore.GetToolMode(perms, t) == "allow") && PermissionsStore.GetToolMode(perms, "swarm_consult") == "deny",
            "turning the swarm on allows its three tools and leaves API subagents as they were");
        SubagentMode.Apply(perms);
        Check(PermissionsStore.GetToolMode(perms, "swarm_consult") == "ask" && perms.ModesBeforeSubagents!["swarm_consult"] == "deny",
            "turning subagents on over a working swarm keeps the modes from before the swarm");
        SubagentMode.Restore(perms);
        Check(PermissionsStore.GetToolMode(perms, "swarm_board") == "deny" && PermissionsStore.GetToolMode(perms, "await_owner") == "deny"
            && PermissionsStore.GetToolMode(perms, "swarm_consult") == "deny" && perms.ModesBeforeSubagents == null, "turning the swarm off restores the previous modes");

        Check(SubagentGuide.Sections.Any(s => s.title.Contains("стол")) && SubagentGuide.Sections.Count(s => s.title.Contains("стол", StringComparison.OrdinalIgnoreCase)) >= 3, "the guide explains the collaboration table too");
        bool adv = AdviserSwitch.Enabled, sw = SwarmSwitch.Enabled, co = CollabSwitch.Enabled;
        try
        {
            var ctx = FakeTray(Path.Combine(temp, "modes"));
            AdviserSwitch.Set(false); SwarmSwitch.SetForTest(false); CollabSwitch.SetForTest(false);
            Check(!SwarmSwitch.Active, "the swarm is off when neither its switch nor subagents are on");
            AdviserSwitch.Set(true);
            Check(SwarmSwitch.Active, "subagents on means a working swarm");
            AdviserSwitch.Set(false);
            using var form = new SettingsForm(ctx, "subagents/swarm");
            Check(form.ModeViewForTests == "swarm", "Settings opens straight on the page of a mode (subagents/swarm)");
            form.NavigateToSection("subagents");
            Check(form.ModeViewForTests == null, "the sidebar opens Agent modes on the three cards");
            foreach (var (on, tag) in new[] { (false, "off"), (true, "on") })
            {
                SwarmSwitch.SetForTest(on); CollabSwitch.SetForTest(on);
                foreach (var lang in new[] { "ru", "en" })
                {
                    I18n.CurrentLanguage = lang;
                    string file = Path.Combine(temp, $"settings-modes-{tag}-{lang}.png");
                    form.RenderPreviewToFile(file, "subagents");
                    using var bmp = new Bitmap(file);
                    Save(bmp, $"settings-modes-{tag}-{lang}");
                    Check(bmp.Width >= 1000 && bmp.Height >= 680, $"Agent modes: three cards render ({tag}, {lang})");
                }
            }
            I18n.CurrentLanguage = "ru";
            foreach (var page in new[] { "subagents", "swarm", "collab" })
                foreach (int scroll in new[] { 0, 100000 })
                {
                    string name = $"settings-mode-{page}" + (scroll > 0 ? "-end" : "");
                    string file = Path.Combine(temp, name + ".png");
                    form.RenderPreviewToFile(file, "subagents/" + page, scroll);
                    using var bmp = new Bitmap(file);
                    Save(bmp, name);
                    Check(form.ModeViewForTests == page, $"Agent modes: the page of «{page}» renders" + (scroll > 0 ? " (scrolled to the end)" : ""));
                }
            form.Size = new Size(1000, 720);
            string narrow = Path.Combine(temp, "settings-modes-narrow.png");
            form.RenderPreviewToFile(narrow, "subagents");
            using (var nb = new Bitmap(narrow)) { Save(nb, "settings-modes-narrow"); Check(nb.Width == 1000, "Agent modes: a narrow window stacks the cards"); }
        }
        finally
        {
            AdviserSwitch.Set(adv); SwarmSwitch.SetForTest(sw); CollabSwitch.SetForTest(co);
            I18n.CurrentLanguage = "ru";
        }
    }
}
