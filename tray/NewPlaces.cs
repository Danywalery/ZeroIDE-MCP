using System.Globalization;

namespace ZeroIDE.Mcp;

/// <summary>A place in the interface that a version brought or changed: after an update it gets a «new» dot.</summary>
/// <param name="Version">The release that brought it.</param>
/// <param name="Key">The name its drawing code asks by. A tool is NewPlaces.ToolKey(name); a key equal to Section stands for the whole section.</param>
/// <param name="Section">The Settings section the place is in: its row in the sidebar gets a dot as well.</param>
internal sealed record NewPlace(string Version, string Key, string Section);

/// <summary>
/// «New» dots: what the version the owner has just updated to brought with it.
///
/// The list is part of the program (Manifest): it works without a network and does not depend on the release text.
/// After an update a dot marks everything newer than the version the owner had. A dot goes out once its place has
/// been on screen, and what has been seen is kept for the running version in tray-config.json, so the next update
/// lights only what that update brings. A new installation shows no dots: nothing is «new» to someone who has just
/// installed. Dots nobody looked at go out by themselves ExpireDays after the update.
/// </summary>
internal sealed class NewPlaces
{
    /// <summary>Days after an update during which its dots are shown.</summary>
    public const int ExpireDays = 14;
    /// <summary>The place every update lights: «What's new» in Settings → About, which now tells about this version.</summary>
    public const string NotesKey = "about.notes";
    private const string NotesSection = "about";
    /// <summary>The «Support the project» card in Settings → About.</summary>
    public const string SupportKey = "about.support";
    /// <summary>The «Automatic token cleanup» card in Settings → Access.</summary>
    public const string TokenCleanupKey = "access.tokencleanup";

    /// <summary>What is new, by version. When a release brings a section, a card, a setting or a tool, add a line here
    /// and draw the dot where that place is drawn (SettingsForm.DrawNewDot asks by the key).</summary>
    internal static readonly NewPlace[] Manifest = BuildManifest();

    private static NewPlace[] BuildManifest()
    {
        var list = new List<NewPlace>
        {
            new("0.7.0", "about.stats", "about"), // Settings → About → Anonymous statistics
            new("0.7.0", TokenCleanupKey, "access"), // Settings → Access → Automatic token cleanup
            new("0.7.0", ToolKey("collab"), "tools"), // Settings → Tools → Collaboration table (beta)
            new("0.7.0", "subagents", "subagents"), // Settings → Agent modes (whole section)
        };
        // The card is drawn only by a build that carries at least one way to support the project (Support.BuiltIn),
        // and a dot for a place that is never drawn would never go out.
        if (Support.BuiltIn.Length > 0) list.Add(new("0.7.0", SupportKey, "about")); // Settings → About → Support the project
        return list.ToArray();
    }

    public static string ToolKey(string tool) => "tool:" + tool;

    private readonly Func<TrayConfig> _settings;
    private readonly Action _save;
    private readonly string _version;
    private readonly Func<DateTime> _utcNow;
    private readonly List<NewPlace> _places;
    private TrayConfig? _litFor;
    private string _litStamp = "";
    private List<NewPlace> _lit = new();

    /// <param name="settings">The settings the state is kept in (tray-config.json).</param>
    /// <param name="save">Writes the settings to disk.</param>
    /// <param name="notes">This build carries the release text of its version, so «What's new» can tell about it.</param>
    /// <param name="version">The running version; tests pass their own.</param>
    /// <param name="manifest">The list of new places; tests pass their own.</param>
    public NewPlaces(Func<TrayConfig> settings, Action save, bool notes, string? version = null, Func<DateTime>? utcNow = null, IReadOnlyList<NewPlace>? manifest = null)
    {
        _settings = settings;
        _save = save;
        _version = string.IsNullOrWhiteSpace(version) ? AppUpdater.CurrentVersion : version.Trim().TrimStart('v', 'V');
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _places = new List<NewPlace>(manifest ?? Manifest);
        if (notes) _places.Add(new NewPlace(_version, NotesKey, NotesSection));
    }

    /// <summary>Called once at start. When the version is not the one that ran last, a new round of dots begins:
    /// everything newer than the version the owner had is lit, and what was seen before is forgotten.</summary>
    /// <param name="hadSettings">tray-config.json was there before this start.</param>
    public void Begin(bool hadSettings)
    {
        var cfg = _settings();
        bool fresh = cfg.FreshInstall || !hadSettings;
        if (!fresh && string.Equals(cfg.LastRunVersion, _version, StringComparison.OrdinalIgnoreCase)) return;

        string since;
        if (fresh) since = _version;                                                                     // a new installation: nothing is new
        else if (string.IsNullOrWhiteSpace(cfg.LastRunVersion)) since = "0.0.0";                         // updated from a version that kept no record (before 0.7.0): the whole list is new
        else if (AppUpdater.IsNewerVersion(_version, cfg.LastRunVersion)) since = cfg.LastRunVersion;    // an update
        else since = _version;                                                                           // an older build put over a newer one

        cfg.FreshInstall = false;
        cfg.LastRunVersion = _version;
        cfg.NewSinceVersion = since;
        cfg.NewSinceDay = Day(_utcNow());
        cfg.NewSeen = new List<string>();
        _litStamp = "";
        _save();
    }

    /// <summary>Something is still marked as new.</summary>
    public bool Any => Lit().Count > 0;

    /// <summary>The places that are lit now.</summary>
    public IReadOnlyList<NewPlace> Unseen => Lit();

    /// <summary>The place with this key is new and the owner has not seen it yet.</summary>
    public bool IsNew(string key)
    {
        foreach (var place in Lit())
        {
            if (place.Key == key) return true;
        }
        return false;
    }

    /// <summary>The section holds a place the owner has not seen yet.</summary>
    public bool SectionHasNew(string section)
    {
        foreach (var place in Lit())
        {
            if (place.Section == section) return true;
        }
        return false;
    }

    /// <summary>These places have been on screen: their dots go out and stay out for this version.</summary>
    public void MarkSeen(IEnumerable<string> keys)
    {
        var wanted = new HashSet<string>(keys, StringComparer.Ordinal);
        var marks = Lit().Where(place => wanted.Contains(place.Key)).Select(Mark).ToList();
        if (marks.Count == 0) return;
        var cfg = _settings();
        cfg.NewSeen ??= new List<string>();
        foreach (string mark in marks)
        {
            if (!cfg.NewSeen.Contains(mark)) cfg.NewSeen.Add(mark);
        }
        _litStamp = "";
        _save();
    }

    private List<NewPlace> Lit()
    {
        var cfg = _settings();
        string today = Day(_utcNow());
        string stamp = cfg.NewSinceVersion + "|" + cfg.NewSinceDay + "|" + (cfg.NewSeen?.Count ?? 0) + "|" + today;
        if (ReferenceEquals(cfg, _litFor) && stamp == _litStamp) return _lit; // asked on every repaint

        var lit = new List<NewPlace>();
        if (!string.IsNullOrWhiteSpace(cfg.NewSinceVersion) && StillShown(cfg.NewSinceDay, today))
        {
            foreach (var place in _places)
            {
                // Newer than what the owner had, and not from a release this build is not yet.
                bool brought = AppUpdater.IsNewerVersion(place.Version, cfg.NewSinceVersion) && !AppUpdater.IsNewerVersion(place.Version, _version);
                if (brought && cfg.NewSeen?.Contains(Mark(place)) != true) lit.Add(place);
            }
        }
        _litFor = cfg;
        _litStamp = stamp;
        _lit = lit;
        return lit;
    }

    // Seen places are kept with the version that brought them: the same place can be new again in a later release.
    private static string Mark(NewPlace place) => place.Version + ":" + place.Key;

    private static string Day(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool StillShown(string? sinceDay, string today)
    {
        return DateTime.TryParseExact(sinceDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var since)
            && DateTime.TryParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var now)
            && (now - since).TotalDays < ExpireDays;
    }
}

internal sealed partial class TrayContext
{
    private NewPlaces? _newDots;

    /// <summary>«New» dots after an update (NewPlaces).</summary>
    internal NewPlaces NewDots => _newDots ??= new NewPlaces(() => _cfg, SaveConfig, notes: ReleaseText.Installed.Length > 0);

    /// <summary>«What's new» has something to tell when no update is waiting: the notes of the running version.</summary>
    internal bool HasOwnReleaseNotes => ReleaseText.Installed.Length > 0 || LatestIsRunningVersion() != null;

    /// <summary>The notes of the running version. The text GitHub holds is preferred when the last check brought it
    /// (a release text can be corrected after the release); otherwise the text built into the program.</summary>
    internal ReleaseAssetInfo? OwnReleaseNotes() => LatestIsRunningVersion() ?? ReleaseText.InstalledRelease(AppUpdater.CurrentVersion);

    private ReleaseAssetInfo? LatestIsRunningVersion()
    {
        var state = Updater.State;
        var latest = state.Latest;
        bool own = latest != null && !state.HasUpdate && !string.IsNullOrWhiteSpace(latest.ReleaseNotes)
            && string.Equals(latest.Version, AppUpdater.CurrentVersion, StringComparison.OrdinalIgnoreCase);
        return own ? latest : null;
    }
}
