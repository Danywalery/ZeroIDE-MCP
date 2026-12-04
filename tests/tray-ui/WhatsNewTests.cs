using System.Text.Json;
using ZeroIDE.Mcp;

// «What's new» in the language of the interface and the «new» dots after an update.
// The release text: picking the language, the limit, the one-line summary, the window, the text built into the build.
// The dots: the rules of the list of new places, then the real Settings window and the tray panel, drawn off screen.
internal static partial class TrayUiTests
{
    static void WhatsNew(string temp)
    {
        string language = I18n.CurrentLanguage;
        try { ReleaseLanguage(temp); NewRules(); NewInSettings(temp); NewInPanel(temp); }
        finally { I18n.CurrentLanguage = language; }
    }

    // ------------------------------------------------------------------ the release text

    const string BothLanguages =
        "ZeroIDE can now do more.\n\n## What's new\n- **Dots:** see [the guide](https://example.com/guide) and `Settings`.\n- Faster start.\n\n---\n\n"
        + "## По-русски\n\nZeroIDE теперь умеет больше.\n\n### Что нового\n- **Точки:** смотрите [инструкцию](https://example.com/guide) и `Настройки`.\n- Быстрее запуск.\n";

    static bool Cyrillic(char c) => c >= '\u0400' && c <= '\u04FF';
    static string Head(string text) => text[..Math.Min(40, text.Length)].TrimEnd('…');

    static void ReleaseLanguage(string temp)
    {
        string ru = ReleaseText.For(BothLanguages, "ru"), en = ReleaseText.For(BothLanguages, "en");
        Check(ru == "ZeroIDE теперь умеет больше.\n\n### Что нового\n- **Точки:** смотрите [инструкцию](https://example.com/guide) и `Настройки`.\n- Быстрее запуск."
            && en == "ZeroIDE can now do more.\n\n## What's new\n- **Dots:** see [the guide](https://example.com/guide) and `Settings`.\n- Faster start.",
            "release text: Russian gets the part under «## По-русски», English gets what stands above it");
        Check(ReleaseText.For(BothLanguages.Replace("\n", "\r\n"), "ru") == ru && ReleaseText.For(BothLanguages, "RU ") == ru && ReleaseText.For(BothLanguages, "de") == en && ReleaseText.For(BothLanguages, null) == en,
            "release text: Windows line ends change nothing, and a language without a part of its own reads English");
        const string oneLanguage = "## What's new\n- One language only.\n- Second item.";
        Check(ReleaseText.For(oneLanguage, "ru") == oneLanguage && ReleaseText.For(oneLanguage, "en") == oneLanguage && ReleaseText.For("  ", "ru") == "" && ReleaseText.For(null, "en") == "",
            "release text: a release written in one language is shown whole, as before");
        Check(new[] { "## По-русски", "### 🇷🇺 По-русски:", "# На русском", "## Russian", "## RU", "##   русский  " }.All(h => ReleaseText.HeadingLanguage(h) == "ru")
            && new[] { "## English", "# In English", "## EN", "## По-английски" }.All(h => ReleaseText.HeadingLanguage(h) == "en")
            && new[] { "По-русски", "##По-русски", "## Русский язык в интерфейсе", "## Исправлено", "- ## По-русски", "####### По-русски", "## What's new" }.All(h => ReleaseText.HeadingLanguage(h) == ""),
            "release text: a language heading is a heading that holds nothing but the name of the language");
        const string fenced = "Intro line here.\n```\n# По-русски\n```\nMore text.";
        const string marked = "# Release 1.0\n\n## English\nHello there, world.\n\n## Русский\nПривет, мир и люди.";
        string markedEn = ReleaseText.For(marked, "en");
        Check(ReleaseText.For(fenced, "ru") == fenced && markedEn.StartsWith("# Release 1.0") && markedEn.EndsWith("Hello there, world.") && !markedEn.Any(Cyrillic) && ReleaseText.For(marked, "ru") == "Привет, мир и люди.",
            "release text: «# ...» in a code block is no heading; with both parts under headings English keeps the unmarked beginning");
        const string russianOnly = "## По-русски\nТолько русский текст.";
        Check(ReleaseText.For(russianOnly, "en") == russianOnly && ReleaseText.For(russianOnly, "ru") == "Только русский текст.", "release text: a release with a Russian part alone is shown whole to an English reader");

        Check(ReleaseText.Summary(BothLanguages, "ru") == "ZeroIDE теперь умеет больше." && ReleaseText.Summary(BothLanguages, "en") == "ZeroIDE can now do more.",
            "release text: the banner line is the first sentence in the language of the interface");
        Check(ReleaseText.Summarize("## What's new\n\n---\n- **Dots:** see [the guide](https://example.com/guide) and `Settings`.") == "Dots: see the guide and Settings."
            && ReleaseText.Summarize("## Only a heading here") == "Only a heading here" && ReleaseText.Summarize("https://example.com/only-a-link") == ""
            && ReleaseText.Summarize("- " + new string('я', 200)) is { Length: 138 } clipped && clipped.EndsWith('…'),
            "release text: the banner line carries no Markdown marks, skips separators and links, and is cut at 140 characters");
        Check(ReleaseText.Clip(new string('a', 39_990) + "\n" + new string('b', 500)).Length == 39_990 && ReleaseText.Clip(new string('c', 50_000)).Length == ReleaseText.MaxLength && ReleaseText.Clip("  short  ") == "short",
            "release text: an overlong text is cut at the end of a line, within 40 000 characters");

        // A release longer than the 8000 characters that versions up to 0.6.1 kept: the Russian part lies entirely beyond that mark.
        string longEnglish = "Long release.\n\n## What's new\n" + string.Concat(Enumerable.Range(1, 150).Select(i => $"- English item number {i}, with a few more words to make the line longer.\n"));
        string longBody = longEnglish + "\n## По-русски\n\nДлинный релиз.\n\n" + string.Concat(Enumerable.Range(1, 150).Select(i => $"- Русский пункт номер {i}, и ещё несколько слов для длины строки.\n")) + "- Последний русский пункт.";
        var parsed = AppUpdater.ParseReleaseJson(JsonSerializer.Serialize(new { tag_name = "v0.7.0", name = "ZeroIDE MCP v0.7.0", body = longBody, assets = Array.Empty<object>() }))!;
        I18n.CurrentLanguage = "ru";
        bool longRu = parsed.LocalNotes().StartsWith("Длинный релиз.") && parsed.LocalNotes().EndsWith("- Последний русский пункт.") && !parsed.LocalNotes().Contains("English item") && parsed.LocalSummary() == "Длинный релиз.";
        I18n.CurrentLanguage = "en";
        bool longEn = parsed.LocalNotes().StartsWith("Long release.") && !parsed.LocalNotes().Any(Cyrillic) && parsed.LocalSummary() == "Long release." && parsed.NotesSummary == "Long release.";
        I18n.CurrentLanguage = "ru";
        Check(longEnglish.Length > ReleaseText.OldWindowLength && parsed.ReleaseNotes.Length == longBody.Length && longRu && longEn,
            "release text: a release longer than the old 8000 limit keeps both languages, and a change of the interface language is followed at once");

        // The window.
        string Shown(ReleaseAssetInfo release, string lang, string name, bool installed = false)
        {
            I18n.CurrentLanguage = lang;
            using var dialog = new UpdateNotesDialog(release, "0.6.1", showInstallButton: !installed, installed: installed);
            string png = Path.Combine(temp, name + ".png");
            dialog.RenderPreviewToFile(png);
            using (var picture = new Bitmap(png)) Save(picture, name);
            return dialog.MetaTextForTests + "\n" + dialog.ShownTextForTests;
        }
        var both = new ReleaseAssetInfo("v0.7.0", "0.7.0", "ZeroIDE MCP v0.7.0", AppUpdater.ReleasesPageUrl, "", "", "2026-12-01T00:00:00Z", "", BothLanguages);
        string shownRu = Shown(both, "ru", "update-notes-two-languages-ru"), shownEn = Shown(both, "en", "update-notes-two-languages-en");
        Check(shownRu.Contains("ZeroIDE теперь умеет больше.") && shownRu.Contains("Точки: смотрите инструкцию и Настройки.") && !shownRu.Contains("can now do more") && !shownRu.Contains("По-русски") && !shownRu.Contains("---")
            && shownRu.Split('\n')[0].StartsWith("Версия 0.6.1  →  0.7.0"),
            "What's new window: in Russian it shows the Russian part, without Markdown marks and without the language heading");
        Check(shownEn.Contains("ZeroIDE can now do more.") && shownEn.Contains("Dots: see the guide and Settings.") && !shownEn.Any(Cyrillic) && !shownEn.Contains("---"),
            "What's new window: in English it shows the English part and nothing else");

        // The text of this repository, as it is built into the program.
        string notes = ReleaseText.Installed, notesEn = ReleaseText.For(notes, "en"), notesRu = ReleaseText.For(notes, "ru");
        Check(notes.Length > 200 && notes.Length < ReleaseText.MaxLength && notesEn.Length > 100 && notesRu.Length > 100 && notesEn != notes && notesRu != notes
            && !notesEn.Any(Cyrillic) && notesRu.Count(Cyrillic) * 3 > notesRu.Length && notes.StartsWith(notesEn.Split('\n')[0], StringComparison.Ordinal),
            "docs/RELEASE_NOTES.md is built into the program and keeps the two-language layout: English first with no Russian in it, then «## По-русски»");
        var own = ReleaseText.InstalledRelease("0.7.0")!;
        string ownRu = Shown(own, "ru", "update-notes-installed-ru", installed: true);
        Check(own is { Tag: "v0.7.0", Version: "0.7.0", IsDemo: false } && own.HtmlUrl.EndsWith("/releases/tag/v0.7.0") && ownRu.Split('\n')[0] == "Версия 0.7.0  ·  установлена"
            && ownRu.Contains(Head(ReleaseText.Summary(notes, "ru"))) && !ownRu.Contains(Head(ReleaseText.Summary(notes, "en"))),
            "What's new window: after an update it tells about the running version, from the text built into the program");

        // Settings: the update banner, and the button in About when no update is waiting.
        I18n.CurrentLanguage = "ru";
        var ctx = FakeTray(Path.Combine(temp, "whats-new-banner")); Set(ctx, "_state", "on");
        ctx.Updater.SetStateForPreview(new UpdateStateSnapshot(UpdateStage.Available, AppUpdater.CurrentVersion, both, 0, "", DateTimeOffset.Now, "", false));
        using (var settings = new SettingsForm(ctx, "home"))
        {
            settings.PaintForTests(); string bannerRu = settings.UpdateBannerTextForTests;
            I18n.CurrentLanguage = "en"; settings.PaintForTests(); string bannerEn = settings.UpdateBannerTextForTests;
            I18n.CurrentLanguage = "ru";
            Check(bannerRu == "ZeroIDE теперь умеет больше." && bannerEn == "ZeroIDE can now do more.", "update banner in Settings: its second line follows the language of the interface");
        }
        var quiet = FakeTray(Path.Combine(temp, "whats-new-own"));
        var builtIn = quiet.OwnReleaseNotes();
        using (var about = new SettingsForm(quiet, "about"))
        {
            about.PaintForTests();
            Check(quiet.HasOwnReleaseNotes && builtIn != null && builtIn.Version == AppUpdater.CurrentVersion && builtIn.ReleaseNotes == notes
                && about.ZoneIdsForTests.Contains("abt_upd_notes") && !about.ZoneIdsForTests.Contains("abt_upd_releases"),
                "Settings → About: with no update waiting, What's new tells about the running version");
        }
        var fromGitHub = new ReleaseAssetInfo("v" + AppUpdater.CurrentVersion, AppUpdater.CurrentVersion, "ZeroIDE MCP", AppUpdater.ReleasesPageUrl, "", "", "", "", "The text as it stands on GitHub now.");
        quiet.Updater.SetStateForPreview(new UpdateStateSnapshot(UpdateStage.UpToDate, AppUpdater.CurrentVersion, fromGitHub, 0, "", DateTimeOffset.Now, "", false));
        bool prefersGitHub = ReferenceEquals(quiet.OwnReleaseNotes(), fromGitHub);
        quiet.Updater.SetStateForPreview(new UpdateStateSnapshot(UpdateStage.UpToDate, AppUpdater.CurrentVersion, fromGitHub with { Tag = "v0.1.0", Version = "0.1.0" }, 0, "", DateTimeOffset.Now, "", false));
        Check(prefersGitHub && quiet.OwnReleaseNotes()!.ReleaseNotes == notes, "What's new prefers the text GitHub holds for the running version, and never shows another version's text as its own");
    }

    // ------------------------------------------------------------------ the dots: rules

    /// <summary>The last row of Settings → Tools: far below the first screen.</summary>
    static string FarTool => PermissionsStore.AllTools.Last(t => t.CategoryEn == "Journal").Name;

    static NewPlace[] NewManifest => new NewPlace[]
    {
        new("0.7.0", "about.stats", "about"),
        new("0.7.0", NewPlaces.ToolKey(FarTool), "tools"),
        new("0.7.0", NewPlaces.ToolKey("swarm_board"), "tools"), // carries a beta badge: the dot stands after it
        new("0.8.0", "changes", "changes"),                       // a section that is new as a whole
        new("0.9.0", "about.later", "about"),                     // from a release the build is not yet
    };

    static NewPlaces Dots(TrayConfig settings, string version, Func<DateTime> now, Action? save = null, IReadOnlyList<NewPlace>? manifest = null, bool notes = true)
        => new(() => settings, save ?? (() => { }), notes, version, now, manifest ?? NewManifest);

    /// <summary>Settings as a version before 0.7.0 left them: no record of the version that ran.</summary>
    static TrayConfig FromOlderVersion() => JsonSerializer.Deserialize<TrayConfig>("""{"Port":39011,"SetupCompleted":true}""")!;

    static void NewRules()
    {
        DateTime now = UtcDay(2026, 12, 4); int saved = 0;
        string farTool = NewPlaces.ToolKey(FarTool), betaTool = NewPlaces.ToolKey("swarm_board");

        var installed = new TrayConfig { FreshInstall = true };
        var fresh = Dots(installed, "0.7.0", () => now, () => saved++);
        fresh.Begin(hadSettings: true);
        var bare = new TrayConfig(); var copy = Dots(bare, "0.7.0", () => now); copy.Begin(hadSettings: false);
        Check(!fresh.Any && saved == 1 && installed is { FreshInstall: false, LastRunVersion: "0.7.0", NewSinceVersion: "0.7.0", NewSinceDay: "2026-12-04" } && !copy.Any && bare.LastRunVersion == "0.7.0",
            "new dots: a new installation lights nothing, it only records the version it starts with");
        fresh.Begin(hadSettings: true);
        Check(saved == 1 && !fresh.Any, "new dots: the same version started again changes nothing");

        var settings = FromOlderVersion();
        var update = Dots(settings, "0.7.0", () => now, () => saved++);
        bool litBeforeStart = update.Any;
        update.Begin(hadSettings: true);
        Check(!litBeforeStart && update.Unseen.Select(p => p.Key).OrderBy(k => k).SequenceEqual(new[] { "about.stats", NewPlaces.NotesKey, betaTool, farTool }.OrderBy(k => k))
            && update.SectionHasNew("about") && update.SectionHasNew("tools") && !update.SectionHasNew("changes") && !update.SectionHasNew("general") && settings.NewSinceVersion == "0.0.0",
            "new dots: an update from a version that kept no record lights the whole list up to the running version, and nothing from later releases");

        saved = 0;
        update.MarkSeen(new[] { "about.stats", "no.such.place" });
        update.MarkSeen(new[] { "about.stats" });
        Check(saved == 1 && !update.IsNew("about.stats") && update.IsNew(NewPlaces.NotesKey) && update.SectionHasNew("about") && settings.NewSeen.SequenceEqual(new[] { "0.7.0:about.stats" }),
            "new dots: a place the owner has seen goes out and is kept as version:key; the rest of its section stays lit");

        var restarted = JsonSerializer.Deserialize<TrayConfig>(JsonSerializer.Serialize(settings))!;
        var again = Dots(restarted, "0.7.0", () => now, () => saved++);
        again.Begin(hadSettings: true);
        Check(saved == 1 && !again.IsNew("about.stats") && again.IsNew(farTool) && again.IsNew(NewPlaces.NotesKey), "new dots: what was seen is remembered after a restart");

        var next = Dots(restarted, "0.8.0", () => now);
        next.Begin(hadSettings: true);
        Check(next.Unseen.Select(p => p.Key).OrderBy(k => k).SequenceEqual(new[] { "changes", NewPlaces.NotesKey }.OrderBy(k => k)) && restarted.NewSeen.Count == 0 && restarted is { NewSinceVersion: "0.7.0", LastRunVersion: "0.8.0" },
            "new dots: the next update lights only what it brings, and dots of the previous version nobody looked at do not come back");

        var skipper = FromOlderVersion(); var skipped = Dots(skipper, "0.8.0", () => now); skipped.Begin(hadSettings: true);
        Check(skipped.Unseen.Count == 5 && skipped.IsNew("about.stats") && skipped.IsNew("changes") && !skipped.IsNew("about.later"), "new dots: an owner who skipped a version sees what both versions brought");

        var twice = new NewPlace[] { new("0.7.0", "about.stats", "about"), new("0.8.0", "about.stats", "about") };
        var changed = new TrayConfig { LastRunVersion = "0.7.0", NewSinceVersion = "0.0.0", NewSinceDay = "2026-12-01", NewSeen = new List<string> { "0.7.0:about.stats" } };
        var relit = Dots(changed, "0.8.0", () => now, manifest: twice, notes: false);
        relit.Begin(hadSettings: true);
        bool litAgain = relit.IsNew("about.stats");
        relit.MarkSeen(new[] { "about.stats" });
        var leaper = FromOlderVersion(); var leapt = Dots(leaper, "0.8.0", () => now, manifest: twice, notes: false); leapt.Begin(hadSettings: true);
        bool listedTwice = leapt.Unseen.Count == 2; leapt.MarkSeen(new[] { "about.stats" });
        Check(litAgain && changed.NewSeen.SequenceEqual(new[] { "0.8.0:about.stats" }) && !relit.Any && listedTwice && !leapt.Any && leaper.NewSeen.Count == 2,
            "new dots: a place that changes again in a later release is lit again, although it was seen in the earlier one");

        var waiting = FromOlderVersion(); DateTime clock = now; var slow = Dots(waiting, "0.7.0", () => clock); slow.Begin(hadSettings: true);
        clock = now.AddDays(NewPlaces.ExpireDays - 1); bool lastDay = slow.Any;
        clock = now.AddDays(NewPlaces.ExpireDays); bool gone = !slow.Any && !slow.IsNew("about.stats") && !slow.SectionHasNew("about");
        Check(NewPlaces.ExpireDays == 14 && lastDay && gone, "new dots: dots nobody looked at go out by themselves 14 days after the update");

        var newer = new TrayConfig { LastRunVersion = "0.8.0", NewSinceVersion = "0.7.0", NewSinceDay = "2026-12-01" };
        var older = Dots(newer, "0.7.0", () => now); older.Begin(hadSettings: true);
        Check(!older.Any && newer is { LastRunVersion: "0.7.0", NewSinceVersion: "0.7.0" }, "new dots: an older build put over a newer one lights nothing");

        var plain = FromOlderVersion(); var noText = Dots(plain, "0.7.0", () => now, notes: false); noText.Begin(hadSettings: true);
        var damaged = JsonSerializer.Deserialize<TrayConfig>("""{"NewSeen":null,"NewSinceVersion":"0.0.0","NewSinceDay":"2026-12-04","LastRunVersion":"0.7.0"}""")!;
        var mended = Dots(damaged, "0.7.0", () => now, notes: false); mended.Begin(hadSettings: true);
        bool litWithoutList = mended.IsNew("about.stats"); mended.MarkSeen(new[] { "about.stats" });
        Check(!noText.IsNew(NewPlaces.NotesKey) && noText.Unseen.Count == 3 && litWithoutList && damaged.NewSeen is { Count: 1 } && !mended.IsNew("about.stats"),
            "new dots: a build without its release text has no What's new dot, and settings with the list missing do not break the dots");

        var defaults = new TrayConfig();
        Check(defaults is { FreshInstall: false, LastRunVersion: "", NewSinceVersion: "", NewSinceDay: "" } && defaults.NewSeen.Count == 0
            && NewPlaces.Manifest.Length > 0 && NewPlaces.Manifest.All(p => AppUpdater.TryParseVersion(p.Version, out _, out _, out _, out _) && SettingsSections.Contains(p.Section)
                && (!p.Key.StartsWith("tool:", StringComparison.Ordinal) || PermissionsStore.AllTools.Any(t => NewPlaces.ToolKey(t.Name) == p.Key)))
            && NewPlaces.Manifest.Select(p => p.Version + ":" + p.Key).Distinct().Count() == NewPlaces.Manifest.Length,
            "new dots: the list built into the program names real versions, sections and tools, each place once per version");
    }

    // ------------------------------------------------------------------ the dots: Settings and the tray panel

    /// <summary>The sidebar of Settings, top to bottom: a row is 44 px high and the first one starts at 70.</summary>
    static readonly string[] SettingsSections = { "home", "general", "tools", "subagents", "access", "approvals", "notifications", "connection", "audit", "changes", "screenshots", "uninstall", "about" };

    static void NewInSettings(string temp)
    {
        I18n.CurrentLanguage = "ru";
        string root = Path.Combine(temp, "new-dots"); Directory.CreateDirectory(root);
        var ctx = FakeTray(root); Set(ctx, "_cfgPath", Path.Combine(root, "tray-config.json")); Set(ctx, "_state", "on");
        DateTime now = UtcDay(2026, 12, 4); int saved = 0;
        var dots = new NewPlaces(() => ctx.Config, () => saved++, notes: true, version: "0.8.0", utcNow: () => now, manifest: NewManifest);
        Set(ctx, "_newDots", dots);
        dots.Begin(hadSettings: true);
        string farTool = NewPlaces.ToolKey(FarTool);
        const string tip = "Новое в этой версии";
        var content = new Rectangle(240, 290, 930, 500); // the scrolled part of a section, below the logo of About
        Bitmap Picture(SettingsForm window, string section, string name, int scroll = 0)
        {
            string png = Path.Combine(temp, name + ".png");
            window.RenderPreviewToFile(png, section, scroll);
            var picture = new Bitmap(png); Save(picture, name); return picture;
        }

        using var form = new SettingsForm(ctx, "home");
        form.PaintForTests();
        using (var home = Picture(form, "home", "settings-new-dots-home-ru"))
        {
            bool Dot(string id) => Near(home.GetPixel(210, 70 + 44 * Array.IndexOf(SettingsSections, id) + 20), Theme.NewDot, 24);
            Check(new[] { "about", "tools", "changes" }.All(id => form.ZoneTooltipForTests("nav_" + id) == tip && Dot(id)) && new[] { "home", "general", "access" }.All(id => form.ZoneTooltipForTests("nav_" + id) == "" && !Dot(id)),
                "Settings after an update: the sections that hold something new carry a dot in the sidebar, the others do not");
        }

        form.InvokeZoneForTests("nav_about"); form.PaintForTests();
        int aboutLit;
        using (var about = Picture(form, "about", "settings-new-dots-about-ru"))
        {
            aboutLit = UsageCountNear(about, content, Theme.NewDot);
            Check(form.NewShownForTests.Contains("about.stats") && form.NewShownForTests.Contains(NewPlaces.NotesKey) && !form.NewShownForTests.Contains("about.later")
                && dots.IsNew("about.stats"),
                "Settings → About after an update: the new card and the What's new button carry a dot, and it stays while the section is open");
        }
        saved = 0;
        form.InvokeZoneForTests("nav_home"); form.PaintForTests();
        Check(saved == 1 && !dots.IsNew("about.stats") && !dots.IsNew(NewPlaces.NotesKey) && !dots.SectionHasNew("about") && form.ZoneTooltipForTests("nav_about") == "" && form.ZoneTooltipForTests("nav_tools") == tip
            && ctx.Config.NewSeen.Contains("0.7.0:about.stats") && ctx.Config.NewSeen.Contains("0.8.0:" + NewPlaces.NotesKey),
            "Settings: leaving a section puts out the dots that were on screen and saves that; the other sections keep theirs");
        form.InvokeZoneForTests("nav_about"); form.PaintForTests();
        using (var seen = Picture(form, "about", "settings-new-dots-about-seen-ru"))
            Check(aboutLit - UsageCountNear(seen, content, Theme.NewDot) >= 60 && form.NewShownForTests.Count == 0, "Settings → About: once seen, the two dots are gone from the picture and do not come back");

        form.InvokeZoneForTests("nav_tools"); form.PaintForTests();
        bool belowFirstScreen = !form.NewShownForTests.Contains(farTool);
        form.InvokeZoneForTests("nav_home"); form.PaintForTests();
        bool stillLit = dots.IsNew(farTool) && dots.SectionHasNew("tools");
        form.InvokeZoneForTests("nav_tools"); form.PaintForTests(100_000);
        bool reached = form.NewShownForTests.Contains(farTool);
        // Other things on the page are close to the colour of the dot (the green of «allowed»), so the dots are counted as the difference between two pictures.
        var page = new Rectangle(240, 130, 930, 660);
        int toolsLit;
        using (var tools = Picture(form, "tools", "settings-new-dots-tools-ru", 100_000)) toolsLit = UsageCountNear(tools, page, Theme.NewDot);
        Check(belowFirstScreen && stillLit && reached, "Settings → Tools: a new tool far down the list keeps its dot until the owner has scrolled to it");
        form.InvokeZoneForTests("nav_home"); form.PaintForTests();
        bool toolsOut = !dots.IsNew(farTool) && !dots.SectionHasNew("tools") && form.ZoneTooltipForTests("nav_tools") == "";
        form.InvokeZoneForTests("nav_tools");
        using (var toolsSeen = Picture(form, "tools", "settings-new-dots-tools-seen-ru", 100_000))
            Check(toolsOut && toolsLit - UsageCountNear(toolsSeen, page, Theme.NewDot) >= 60, "Settings → Tools: after that visit the dots are out, in the list and in the sidebar");
        form.InvokeZoneForTests("nav_home"); form.PaintForTests();

        form.InvokeZoneForTests("nav_changes"); form.PaintForTests();
        bool wholeSection = form.NewShownForTests.Contains("changes");
        form.LeaveSection(); // what closing the window does
        Check(wholeSection && !dots.Any && !dots.SectionHasNew("changes"), "Settings: a section that is new as a whole is seen once it is open, and closing the window counts as leaving");

        // A picture rendered for a preview is not a visit.
        var other = FakeTray(Path.Combine(temp, "new-dots-preview"));
        var otherDots = new NewPlaces(() => other.Config, () => { }, notes: true, version: "0.7.0", utcNow: () => now, manifest: NewManifest);
        Set(other, "_newDots", otherDots); otherDots.Begin(hadSettings: true);
        using (var preview = new SettingsForm(other, "about"))
        {
            using (Picture(preview, "about", "settings-new-dots-preview-ru")) { }
            preview.NavigateToSection("home");
            Check(preview.NewShownForTests.Count == 0 && otherDots.IsNew("about.stats"), "Settings: a picture rendered for a preview puts no dot out");
        }

        // The real wiring: the context keeps the state in its own settings and writes them to tray-config.json.
        string file = Path.Combine(root, "real-tray-config.json");
        File.WriteAllText(file, """{"Port":39011}""");
        var real = FakeTray(Path.Combine(temp, "new-dots-real")); Set(real, "_cfgPath", file);
        real.NewDots.Begin(hadSettings: true);
        var written = JsonSerializer.Deserialize<TrayConfig>(File.ReadAllText(file))!;
        Check(written.LastRunVersion == AppUpdater.CurrentVersion && written.NewSinceVersion == "0.0.0" && written.NewSinceDay.Length == 10 && real.NewDots.IsNew(NewPlaces.NotesKey) && real.NewDots.SectionHasNew("about"),
            "new dots: the app keeps the state in tray-config.json, and every update lights What's new in Settings → About");
    }

    static void NewInPanel(string temp)
    {
        I18n.CurrentLanguage = "ru";
        string root = Path.Combine(temp, "new-dots-panel"); Directory.CreateDirectory(root);
        var ctx = FakeTray(root); Set(ctx, "_cfgPath", Path.Combine(root, "tray-config.json"));
        DateTime now = UtcDay(2026, 12, 4);
        var dots = new NewPlaces(() => ctx.Config, () => { }, notes: true, version: "0.7.0", utcNow: () => now, manifest: NewManifest);
        Set(ctx, "_newDots", dots);
        const string tip = "В настройках есть новое в этой версии";
        (bool Tip, bool Dot) Panel(string mode, string name)
        {
            using var panel = new TrayPopupForm(ctx, mode);
            string png = Path.Combine(temp, name + ".png");
            panel.RenderToBitmapFile(png);
            using var picture = new Bitmap(png); Save(picture, name);
            var button = panel.CurrentTipsForTest.FirstOrDefault(t => t.Tip == tip);
            if (button.Tip == null) return (false, false);
            // The dot sits on the upper right corner of the button; the panel is drawn at the scale of the screen, the mini panel is not.
            float scale = mode == "mini" ? 1f : picture.Width / 480f, inset = mode == "mini" ? 3f : 4f;
            return (true, Near(picture.GetPixel((int)((button.Rect.Right - inset) * scale), (int)((button.Rect.Y + inset) * scale)), Theme.NewDot, 24));
        }
        var before = Panel("panel", "tray-panel-no-new-ru");
        dots.Begin(hadSettings: true);
        var lit = Panel("panel", "tray-panel-new-dot-ru"); var mini = Panel("mini", "tray-mini-new-dot-ru");
        dots.MarkSeen(dots.Unseen.Select(p => p.Key).ToList());
        var after = Panel("panel", "tray-panel-new-seen-ru");
        Check(!before.Tip && lit is { Tip: true, Dot: true } && mini is { Tip: true, Dot: true } && !after.Tip,
            "tray panel: the Settings button carries a dot while Settings hold something new, in the panel and in the mini panel");
    }
}
