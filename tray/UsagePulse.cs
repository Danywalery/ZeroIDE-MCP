// Anonymous usage pulse of the tray. What is sent, when and why: docs/USAGE_STATS.md.
//
// At most two tiny requests a day:
//   "alive": the tray ran today;
//   "use":   an AI client called at least one tool today.
// A request carries no identifier of this PC, of the user or of the installation. The installation remembers
// one thing, locally (usage-stats.json next to the exe): the date of its last accepted pulse of each kind.
// From that date alone it answers three yes/no questions: is this my first pulse this week, this month, ever?
// The collector adds the answers up, so weekly and monthly numbers are exact although nobody, the collector
// included, can tell one installation from another.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZeroIDE.Mcp;

/// <summary>What the installation remembers between runs. It never leaves this PC.</summary>
internal sealed class UsagePulseState
{
    /// <summary>UTC date the installation folder was created.</summary>
    public string InstallDay { get; set; } = "";
    /// <summary>UTC date of the last "alive" pulse the collector accepted.</summary>
    public string LastAlive { get; set; } = "";
    /// <summary>UTC date of the last "use" pulse the collector accepted.</summary>
    public string LastUse { get; set; } = "";
    /// <summary>Nothing is sent before this UTC moment: one day after the owner was told about the statistics.</summary>
    public string NotBefore { get; set; } = "";
}

/// <summary>One pulse, exactly as it goes over the wire. There are no other fields.</summary>
internal sealed record UsagePulseBody(string Kind, string Version, string Os, string Lang, string Region, string InstallWeek, string Mode, bool FirstThisWeek, bool FirstThisMonth, bool FirstEver)
{
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteString("k", Kind);
            json.WriteString("v", Version);
            json.WriteString("os", Os);
            json.WriteString("lang", Lang);
            json.WriteString("region", Region);
            json.WriteString("woi", InstallWeek);
            json.WriteString("mode", Mode);
            json.WriteBoolean("w", FirstThisWeek);
            json.WriteBoolean("m", FirstThisMonth);
            json.WriteBoolean("new", FirstEver);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

internal sealed class UsagePulse : IDisposable
{
    public const string DefaultEndpoint = "https://zide.danywalery.cfd/v1/app";
    public const string DocsUrl = AppUpdater.RepoUrl + "/blob/main/docs/USAGE_STATS.md";
    public const string StateFileName = "usage-stats.json";
    /// <summary>After this many failed attempts the pulse is silent until the next UTC day.</summary>
    internal const int MaxFailuresPerDay = 6;
    /// <summary>An installation reports itself as new only during its first two weeks.</summary>
    internal const int NewWindowDays = 14;
    // A Monday long before the project existed: the collector files such an install week as unknown.
    private const string UnknownInstallDay = "2000-01-03";

    private readonly string _statePath, _version;
    private readonly Func<bool> _allowed;
    private readonly Func<string> _mode, _lang;
    private readonly Func<DateTime> _utcNow;
    private readonly Action<string> _log;
    private readonly HttpClient? _http;
    private readonly UsagePulseState _state;
    private string _activityDay = "", _failureDay = "";
    private int _failures;
    private bool _busy;

    /// <summary>Where pulses go; null for a copy that never reports (a development instance).</summary>
    public string? Endpoint { get; }
    public bool CanSend => _http != null;

    /// <param name="installDir">The folder with the exe: usage-stats.json lives there and its creation date is the install date.</param>
    /// <param name="endpoint">See <see cref="ResolveEndpoint"/>; null switches sending off for good.</param>
    /// <param name="allowed">Asked before every attempt: the owner's switch in Settings.</param>
    /// <param name="mode">How the PC is reachable right now, one word (see <see cref="KindOf"/>).</param>
    public UsagePulse(string installDir, string? endpoint, Func<bool> allowed, Func<string> mode, Func<string> lang, Action<string> log,
        HttpMessageHandler? handler = null, Func<DateTime>? utcNow = null, string? version = null)
    {
        _statePath = Path.Combine(installDir, StateFileName);
        _allowed = allowed; _mode = mode; _lang = lang; _log = log;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _version = CleanVersion(version ?? AppUpdater.CurrentVersion);
        Endpoint = endpoint;
        _state = LoadState(installDir);
        if (endpoint == null) return;
        // A pulse is one self-contained request: no cookies, no redirects to follow.
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(1)
        })
        { Timeout = TimeSpan.FromSeconds(10) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ZeroIDE-MCP/" + _version);
    }

    /// <summary>The project's collector for an installed copy. Development copies (an isolated instance or a redirected install
    /// root) report nowhere, unless ZEROIDE_STATS_URL names a collector of their own: https, or plain http on this machine.</summary>
    internal static string? ResolveEndpoint(Func<string, string?> env)
    {
        string custom = (env("ZEROIDE_STATS_URL") ?? "").Trim();
        if (custom.Length > 0)
            return Uri.TryCreate(custom, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)) ? url.AbsoluteUri : null;
        bool development = !string.IsNullOrWhiteSpace(env("ZEROIDE_INSTANCE_ID")) || !string.IsNullOrWhiteSpace(env("ZEROIDE_INSTALL_ROOT"));
        return development ? null : DefaultEndpoint;
    }

    // ------------------------------------------------------------------ the rules (pure, covered by tests)

    internal static string Day(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    internal static bool TryDay(string? text, out DateTime day) =>
        DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out day);

    /// <summary>ISO 8601 week, like "2026-W49": weeks start on Monday, week 1 holds January 4. The collector counts weeks the same way.</summary>
    internal static string WeekKey(DateTime utc) =>
        ISOWeek.GetYear(utc).ToString("0000", CultureInfo.InvariantCulture) + "-W" + ISOWeek.GetWeekOfYear(utc).ToString("00", CultureInfo.InvariantCulture);

    /// <summary>One pulse of a kind per UTC day.</summary>
    internal static bool IsDue(UsagePulseState state, string kind, DateTime utcNow) => (kind == "use" ? state.LastUse : state.LastAlive) != Day(utcNow);

    /// <summary>The pulse of this kind as it would go out at this moment. Changes nothing.</summary>
    internal static UsagePulseBody Compose(UsagePulseState state, string kind, DateTime utcNow, string version, string os, string lang, string region, string mode)
    {
        string today = Day(utcNow);
        string last = kind == "use" ? state.LastUse : state.LastAlive;
        bool sentBefore = TryDay(last, out var lastDay);
        bool installKnown = TryDay(state.InstallDay, out var installDay);
        if (!installKnown) TryDay(UnknownInstallDay, out installDay);
        double age = (utcNow.Date - installDay.Date).TotalDays;
        return new UsagePulseBody(kind, version, os, lang, region, WeekKey(installDay), mode,
            FirstThisWeek: !sentBefore || WeekKey(lastDay) != WeekKey(utcNow),
            FirstThisMonth: !sentBefore || last[..7] != today[..7],
            // "New" is said once, by the very first pulse, and only while the installation is young: an old
            // installation that starts reporting after an update is not a new one.
            FirstEver: !sentBefore && installKnown && age >= -1 && age <= NewWindowDays);
    }

    internal static void MarkSent(UsagePulseState state, string kind, DateTime utcNow)
    {
        if (kind == "use") state.LastUse = Day(utcNow); else state.LastAlive = Day(utcNow);
    }

    internal static string OsName(Version windows) => windows.Major != 10 ? "win" : windows.Build >= 22000 ? "win11" : "win10";

    /// <summary>"Country or region" from Windows settings. Never derived from the network address.</summary>
    internal static string RegionCode()
    {
        try
        {
            string code = RegionInfo.CurrentRegion.TwoLetterISORegionName.ToUpperInvariant();
            return code.Length == 2 && code.All(c => c is >= 'A' and <= 'Z') ? code : "ZZ";
        }
        catch { return "ZZ"; }
    }

    internal static string CleanLang(string? lang)
    {
        string l = (lang ?? "").Trim().ToLowerInvariant();
        return l.Length >= 2 && l[..2].All(c => c is >= 'a' and <= 'z') ? l[..2] : "en";
    }

    internal static string CleanMode(string? mode)
    {
        string m = (mode ?? "").Trim().ToLowerInvariant();
        return m is "local" or "ngrok" or "cloudflare" or "tailscale" or "ssh" ? m : "other";
    }

    internal static string CleanVersion(string? version)
    {
        string v = (version ?? "").Trim().TrimStart('v', 'V').ToLowerInvariant();
        return Regex.IsMatch(v, @"^\d{1,3}\.\d{1,3}\.\d{1,3}(-[0-9a-z.]{1,12})?$") ? v : "0.0.0";
    }

    /// <summary>One word from a short fixed list for "how is this PC reachable". The address is looked at here, on this PC,
    /// only to pick the word: it is never sent.</summary>
    internal static string KindOf(string? adapter, string? endpoint)
    {
        string a = (adapter ?? "").Trim().ToLowerInvariant();
        if (a.StartsWith("legacy-", StringComparison.Ordinal)) a = a["legacy-".Length..];
        if (a is "local" or "ngrok" or "cloudflare" or "tailscale" or "ssh") return a;
        if (Uri.TryCreate(endpoint, UriKind.Absolute, out var url))
        {
            string host = url.Host.ToLowerInvariant();
            if (url.IsLoopback) return "local";
            if (host.EndsWith(".ts.net", StringComparison.Ordinal)) return "tailscale";
            if (host.Contains("ngrok", StringComparison.Ordinal)) return "ngrok";
            if (host.EndsWith(".trycloudflare.com", StringComparison.Ordinal)) return "cloudflare";
        }
        return "other";
    }

    /// <summary>The day the installation folder appeared. An update keeps the folder, so the day stays.</summary>
    internal static string InstallDayOf(string installDir, DateTime utcNow)
    {
        try
        {
            var created = Directory.GetCreationTimeUtc(installDir);
            if (created.Year >= 2025 && created <= utcNow.AddDays(1)) return Day(created);
        }
        catch { /* unknown */ }
        return UnknownInstallDay;
    }

    // ------------------------------------------------------------------ state on disk

    private UsagePulseState LoadState(string installDir)
    {
        UsagePulseState? state = null;
        try { if (File.Exists(_statePath)) state = JsonSerializer.Deserialize<UsagePulseState>(File.ReadAllText(_statePath)); }
        catch { /* an unreadable file is the same as no file */ }
        state ??= new UsagePulseState();
        state.LastAlive ??= ""; state.LastUse ??= ""; state.NotBefore ??= "";
        if (!TryDay(state.InstallDay, out _)) state.InstallDay = InstallDayOf(installDir, _utcNow());
        return state;
    }

    private bool SaveState()
    {
        string temp = _statePath + ".tmp-" + Environment.ProcessId;
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, _statePath, overwrite: true);
            return true;
        }
        catch (Exception e)
        {
            try { File.Delete(temp); } catch { /* nothing to clean up */ }
            _log("usage stats: state not saved: " + e.Message);
            return false;
        }
    }

    // ------------------------------------------------------------------ what the tray calls

    /// <summary>Holds every pulse back for a while: the owner has just been told and gets time to switch it off. Zero lifts the hold.</summary>
    public void Defer(TimeSpan delay)
    {
        _state.NotBefore = delay > TimeSpan.Zero ? _utcNow().Add(delay).ToString("o", CultureInfo.InvariantCulture) : "";
        SaveState();
    }

    internal bool Held
    {
        get
        {
            if (!DateTime.TryParse(_state.NotBefore, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var until)) return false;
            var left = until.ToUniversalTime() - _utcNow();
            // A hold never outlives the day it was set for: a PC clock that jumped must not silence the pulse for years.
            return left > TimeSpan.Zero && left <= TimeSpan.FromHours(25);
        }
    }

    /// <summary>The tray saw an AI client call a tool. True when a "use" pulse for today has just become due.</summary>
    public bool NoteAgentActivity()
    {
        var now = _utcNow();
        string today = Day(now);
        if (_activityDay == today) return false;
        _activityDay = today;
        return CanSend && _allowed() && IsDue(_state, "use", now);
    }

    private UsagePulseBody Compose(string kind, DateTime now) =>
        Compose(_state, kind, now, _version, OsName(Environment.OSVersion.Version), CleanLang(_lang()), RegionCode(), CleanMode(_mode()));

    /// <summary>Both pulses as they would go out right now: the text of the "What exactly is sent" window.</summary>
    public string PreviewText()
    {
        var now = _utcNow();
        string target = "POST " + (Endpoint ?? DefaultEndpoint);
        return target + Environment.NewLine + Compose("alive", now).ToJson() + Environment.NewLine + Environment.NewLine
            + target + Environment.NewLine + Compose("use", now).ToJson();
    }

    /// <summary>Sends what is due. Returns how many pulses the collector accepted. Never throws.</summary>
    public async Task<int> TickAsync()
    {
        if (_http == null || _busy || !_allowed() || Held) return 0;
        _busy = true;
        int accepted = 0;
        try
        {
            foreach (string kind in new[] { "alive", "use" })
            {
                var now = _utcNow();
                string today = Day(now);
                if (_failureDay != today) { _failureDay = today; _failures = 0; }
                if (_failures >= MaxFailuresPerDay) break;
                if (kind == "use" && _activityDay != today) continue;
                if (!IsDue(_state, kind, now)) continue;
                // An installation that cannot remember its last pulse would say "first this week" again after every
                // restart and inflate the numbers: such an installation stays silent.
                if (!SaveState()) { _failures = MaxFailuresPerDay; break; }
                var body = Compose(kind, now);
                if (!await SendAsync(body)) { _failures++; break; }
                MarkSent(_state, kind, now);
                SaveState();
                accepted++;
                _log("usage stats: sent " + body.ToJson());
            }
        }
        catch (Exception e) { _failures++; _log("usage stats: " + e.Message); }
        finally { _busy = false; }
        return accepted;
    }

    private async Task<bool> SendAsync(UsagePulseBody body)
    {
        try
        {
            using var content = new StringContent(body.ToJson(), Encoding.UTF8, "application/json");
            using var response = await _http!.PostAsync(Endpoint, content);
            if ((int)response.StatusCode is >= 200 and < 300) return true;
            if (_failures == 0) _log("usage stats: the collector answered " + (int)response.StatusCode + ", will try again later");
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            // Offline, or the collector is down. Nothing is queued: the next attempt builds the pulse anew.
            if (_failures == 0) _log("usage stats: the collector is not reachable, will try again later");
            return false;
        }
    }

    public void Dispose() => _http?.Dispose();
}
