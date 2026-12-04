using ZeroIDE.Mcp;

// ZeroIDE-MCP-Setup.exe unpacks the release package and starts this app from it as the setup wizard
// (setup\Program.cs; the setup file itself is checked by tests\setup-smoke.ps1). Here: the app's side of it.
internal static partial class TrayUiTests
{
    static void SetupProgram(string temp)
    {
        string language = I18n.CurrentLanguage; // a wizard started from a package follows the language of Windows
        string? rootBefore = Environment.GetEnvironmentVariable("ZEROIDE_INSTALL_ROOT");
        string root = Path.Combine(temp, "setup-root");
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("ZEROIDE_INSTALL_ROOT", root);
        try
        {
            Check(SetupLaunch.SetupDir == Path.Combine(root, "ZeroIDE-Setup") && Path.GetDirectoryName(SetupLaunch.SetupDir) == Path.GetDirectoryName(SetupLaunch.InstallDir)
                && !SetupLaunch.SetupDir.StartsWith(SetupLaunch.InstallDir, StringComparison.OrdinalIgnoreCase),
                "setup program: its folder sits next to the installation folder and cannot be taken for it");

            // The agent path. A package unpacked by the Setup program must outlive the wizard; one the owner unpacked by hand is left as it is.
            string unpacked = SetupLaunch.SetupDir, byHand = Path.Combine(temp, "setup-by-hand");
            Directory.CreateDirectory(unpacked); Directory.CreateDirectory(byHand);
            File.WriteAllText(Path.Combine(unpacked, SetupLaunch.SetupMarker), "");
            using (var wizard = new SetupWizardForm(unpacked, "path"))
            {
                bool early = File.Exists(Path.Combine(unpacked, SetupLaunch.SetupKeep));
                wizard.Navigate("agent");
                string task = FlattenControls(wizard).OfType<TextBox>().Select(box => box.Text).FirstOrDefault(text => text.Contains("AGENT_INSTALL.md")) ?? "";
                Check(!early && File.Exists(Path.Combine(unpacked, SetupLaunch.SetupKeep)) && task.Contains(Path.Combine(unpacked, "AGENT_INSTALL.md")),
                    "setup program: handing the package to an agent tells the Setup program to leave it, and the task for the agent points into that folder");
            }
            using (var wizard = new SetupWizardForm(byHand, "agent"))
                Check(!Directory.EnumerateFileSystemEntries(byHand).Any(), "setup program: a package the owner unpacked by hand gets no mark of ours");

            // Leftovers: only a folder with the Setup program's mark, only a day later, only while no wizard is open.
            var now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
            string Leftover(string name, double? markedHoursAgo)
            {
                string dir = Path.Combine(temp, "setup-left-" + name);
                Directory.CreateDirectory(Path.Combine(dir, "server"));
                File.WriteAllText(Path.Combine(dir, "server", "server.mjs"), "x");
                if (markedHoursAgo is double hours)
                {
                    string mark = Path.Combine(dir, SetupLaunch.SetupMarker);
                    File.WriteAllText(mark, "");
                    File.SetLastWriteTimeUtc(mark, now.AddHours(-hours));
                }
                return dir;
            }
            string old = Leftover("old", 25), fresh = Leftover("fresh", 1), foreign = Leftover("foreign", null);
            bool removedOld = SetupLaunch.RemoveStaleSetupPackage(old, now), removedFresh = SetupLaunch.RemoveStaleSetupPackage(fresh, now), removedForeign = SetupLaunch.RemoveStaleSetupPackage(foreign, now);
            Check(removedOld && !Directory.Exists(old) && !removedFresh && Directory.Exists(fresh) && !removedForeign && File.Exists(Path.Combine(foreign, "server", "server.mjs")),
                "setup program: a package left behind is removed a day later; a fresh one and a folder without the Setup program's mark stay");
            string halfRemoved = Leftover("gone.old", 30);
            Check(SetupLaunch.RemoveStaleSetupPackage(Path.Combine(temp, "setup-left-gone"), now) && !Directory.Exists(halfRemoved), "setup program: a half-removed package (the .old folder) is cleared as well");
            string busy = Leftover("busy", 48);
            bool whileOpen;
            using (new Mutex(false, "ZeroIDE-MCP.Setup")) whileOpen = SetupLaunch.RemoveStaleSetupPackage(busy, now);
            Check(!whileOpen && Directory.Exists(busy) && SetupLaunch.RemoveStaleSetupPackage(busy, now) && !Directory.Exists(busy),
                "setup program: nothing is removed while a setup wizard is open; afterwards it is");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ZEROIDE_INSTALL_ROOT", rootBefore);
            I18n.CurrentLanguage = language;
        }
    }
}
