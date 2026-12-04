using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ZeroIDE.Mcp;

// Anonymous usage statistics: the rules of the pulse, what exactly goes over the wire, when nothing may be sent,
// the owner's switch in Settings and the checkbox of the setup wizard. No test talks to the real collector:
// requests end in a handler inside the test or in a throwaway server on 127.0.0.1.
internal static partial class TrayUiTests
{
    // A Wednesday in ISO week 2026-W49. The pulse takes its time from the test, so nothing here depends on today's date.
    static readonly DateTime UsageNoon = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
    static DateTime UtcDay(int year, int month, int day) => new(year, month, day, 12, 0, 0, DateTimeKind.Utc);

    sealed record SentPulse(string Method, string Url, string Body, string ContentType, string UserAgent, string[] HeaderNames);

    static void UsageStats(string temp)
    {
        string language = I18n.CurrentLanguage;
        I18n.CurrentLanguage = "ru";
        try { UsageRules(); UsageRequests(temp); UsageRealHttp(temp); UsageOwnerSide(temp); UsageWizard(temp); }
        finally { I18n.CurrentLanguage = language; }
    }

    /// <summary>An "installation folder" created on Monday of ISO week 2026-W49: the creation date of the folder is the install date.</summary>
    static string UsageDir(string temp, string name)
    {
        string dir = Path.Combine(temp, "usage-" + name);
        Directory.CreateDirectory(dir);
        Directory.SetCreationTimeUtc(dir, new DateTime(2026, 11, 30, 9, 0, 0, DateTimeKind.Utc));
        return dir;
    }

    /// <summary>A pulse whose requests end in the test: each one is recorded and answered with 204 unless the test says otherwise.</summary>
    static UsagePulse NewUsagePulse(string dir, Func<DateTime> now, Func<bool> allowed, List<SentPulse> seen,
        Func<HttpRequestMessage, HttpResponseMessage>? answer = null, string? endpoint = "https://collector.test/v1/app", List<string>? log = null)
    {
        var handler = new StubHttpHandler(request =>
        {
            string body = request.Content == null ? "" : request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            string[] names = request.Headers.Select(h => h.Key).Concat(request.Content == null ? Array.Empty<string>() : request.Content.Headers.Select(h => h.Key)).ToArray();
            seen.Add(new SentPulse(request.Method.Method, request.RequestUri!.AbsoluteUri, body, request.Content?.Headers.ContentType?.ToString() ?? "", request.Headers.UserAgent.ToString(), names));
            return answer != null ? answer(request) : new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        return new UsagePulse(dir, endpoint, allowed, () => "ngrok", () => "ru", line => log?.Add(line), handler, now, "0.7.0");
    }

    static int UsageTick(UsagePulse pulse) => Task.Run(() => pulse.TickAsync()).GetAwaiter().GetResult();
    static object? UsageField(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);
    static void UsageCall(object target, string method, params object?[] args) => target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    static int UsageCountNear(Bitmap bitmap, Rectangle area, Color color)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(bitmap.Height, area.Bottom); y++)
            for (int x = Math.Max(0, area.Left); x < Math.Min(bitmap.Width, area.Right); x++)
                if (Near(bitmap.GetPixel(x, y), color, 24)) count++;
        return count;
    }

    /// <summary>Draws a form that is never shown: its window handles are created without making anything visible.</summary>
    static Bitmap? UsageSnapshot(Control control)
    {
        try
        {
            typeof(Control).GetMethod("CreateControl", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(bool) }, null)?.Invoke(control, new object[] { true });
            var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
            return bitmap;
        }
        catch { return null; }
    }

    /// <summary>No fixed-size label cuts its text off.</summary>
    static bool UsageLabelsFit(Control root) => FlattenControls(root).OfType<Label>().All(label =>
        label.AutoSize || TextRenderer.MeasureText(label.Text, label.Font, new Size(label.Width, 0), TextFormatFlags.WordBreak).Height <= label.Height);

    // ------------------------------------------------------------------ the rules

    static void UsageRules()
    {
        Check(UsagePulse.WeekKey(UtcDay(2026, 12, 4)) == "2026-W49" && UsagePulse.WeekKey(UtcDay(2026, 12, 28)) == "2026-W53" && UsagePulse.WeekKey(UtcDay(2027, 1, 3)) == "2026-W53"
            && UsagePulse.WeekKey(UtcDay(2027, 1, 4)) == "2027-W01" && UsagePulse.WeekKey(UtcDay(2024, 12, 30)) == "2025-W01" && UsagePulse.WeekKey(UtcDay(2000, 1, 3)) == "2000-W01",
            "usage pulse: weeks are ISO weeks, also around New Year");

        UsagePulseBody At(UsagePulseState state, string kind, DateTime now) => UsagePulse.Compose(state, kind, now, "0.7.0", "win11", "ru", "RU", "ngrok");
        var young = new UsagePulseState { InstallDay = "2026-11-30" };
        Check(At(young, "alive", UsageNoon) is { FirstThisWeek: true, FirstThisMonth: true, FirstEver: true, InstallWeek: "2026-W49" } && UsagePulse.IsDue(young, "alive", UsageNoon) && UsagePulse.IsDue(young, "use", UsageNoon),
            "usage pulse: the first signal of a young installation says first this week, first this month, new");
        UsagePulse.MarkSent(young, "alive", UsageNoon);
        Check(!UsagePulse.IsDue(young, "alive", UsageNoon.AddHours(11)) && UsagePulse.IsDue(young, "alive", UsageNoon.AddHours(12)) && UsagePulse.IsDue(young, "use", UsageNoon),
            "usage pulse: one signal of a kind per UTC day, and the two kinds are counted apart");
        Check(At(young, "alive", UtcDay(2026, 12, 3)) is { FirstThisWeek: false, FirstThisMonth: false, FirstEver: false }
            && At(young, "alive", UtcDay(2026, 12, 7)) is { FirstThisWeek: true, FirstThisMonth: false, FirstEver: false }
            && At(young, "alive", UtcDay(2027, 1, 20)) is { FirstThisWeek: true, FirstThisMonth: true, FirstEver: false },
            "usage pulse: the next day says nothing new, the next week says first this week, the next month says both");
        Check(At(new UsagePulseState { InstallDay = "2026-11-30", LastAlive = "2026-12-31" }, "alive", UtcDay(2027, 1, 1)) is { FirstThisWeek: false, FirstThisMonth: true, FirstEver: false },
            "usage pulse: January 1 can be a new month inside the same week");
        bool NewAt(string installDay) => At(new UsagePulseState { InstallDay = installDay }, "alive", UsageNoon).FirstEver;
        Check(NewAt("2026-12-02") && NewAt("2026-11-18") && !NewAt("2026-11-17") && !NewAt("") && !NewAt("2027-03-01"),
            "usage pulse: only an installation of the last two weeks calls itself new; an old one that starts reporting does not");
        Check(At(new UsagePulseState(), "use", UsageNoon).InstallWeek == "2000-W01", "usage pulse: an unknown install date becomes a week the collector files as unknown");
        Check(new UsagePulseBody("alive", "0.7.0", "win11", "ru", "RU", "2026-W49", "ngrok", true, false, true).ToJson()
            == """{"k":"alive","v":"0.7.0","os":"win11","lang":"ru","region":"RU","woi":"2026-W49","mode":"ngrok","w":true,"m":false,"new":true}""",
            "usage pulse: the request body is exactly ten short fields");

        Check(UsagePulse.CleanVersion("v0.6.1") == "0.6.1" && UsagePulse.CleanVersion("0.7.0-rc.1") == "0.7.0-rc.1" && UsagePulse.CleanVersion("0.7.0+build.5") == "0.0.0"
            && UsagePulse.CleanVersion(@"C:\Users\me") == "0.0.0" && UsagePulse.CleanVersion(AppUpdater.CurrentVersion) == AppUpdater.CurrentVersion,
            "usage pulse: the version is a plain version number or 0.0.0");
        Check(UsagePulse.CleanLang("ru-RU") == "ru" && UsagePulse.CleanLang("EN") == "en" && UsagePulse.CleanLang("") == "en" && UsagePulse.CleanLang("русский") == "en"
            && UsagePulse.CleanMode("NGROK") == "ngrok" && UsagePulse.CleanMode("my-own-proxy.example.com") == "other" && UsagePulse.CleanMode(null) == "other",
            "usage pulse: language and connection kind come from short fixed lists");
        string region = UsagePulse.RegionCode();
        Check(UsagePulse.OsName(new Version(10, 0, 22631)) == "win11" && UsagePulse.OsName(new Version(10, 0, 19045)) == "win10" && UsagePulse.OsName(new Version(6, 3, 9600)) == "win"
            && region.Length == 2 && region.All(c => c is >= 'A' and <= 'Z'),
            "usage pulse: Windows is win11, win10 or win; the region is two capital letters from Windows settings");
        Check(UsagePulse.KindOf("legacy-ngrok", null) == "ngrok" && UsagePulse.KindOf("external", "https://abc123.ngrok-free.app/mcp") == "ngrok"
            && UsagePulse.KindOf("external", "https://pc.tail1a2b.ts.net/mcp") == "tailscale" && UsagePulse.KindOf("external", "https://word-word.trycloudflare.com/mcp") == "cloudflare"
            && UsagePulse.KindOf("external", "https://mcp.example.com/mcp") == "other" && UsagePulse.KindOf("external", "http://127.0.0.1:39011/mcp") == "local" && UsagePulse.KindOf("", "") == "other",
            "usage pulse: the connection is reduced to one word; the address itself is never part of it");

        string? Resolve(params (string Name, string Value)[] env) => UsagePulse.ResolveEndpoint(name => env.FirstOrDefault(e => e.Name == name).Value);
        Check(Resolve() == UsagePulse.DefaultEndpoint && UsagePulse.DefaultEndpoint == "https://zide.danywalery.cfd/v1/app", "usage pulse: an installed copy reports to the project's collector");
        Check(Resolve(("ZEROIDE_INSTANCE_ID", "sandbox")) == null && Resolve(("ZEROIDE_INSTALL_ROOT", @"D:\lab")) == null, "usage pulse: a development copy reports nowhere");
        Check(Resolve(("ZEROIDE_INSTANCE_ID", "sandbox"), ("ZEROIDE_STATS_URL", "http://127.0.0.1:8790/v1/app")) == "http://127.0.0.1:8790/v1/app"
            && Resolve(("ZEROIDE_STATS_URL", "https://stats.example.com/v1/app")) == "https://stats.example.com/v1/app"
            && Resolve(("ZEROIDE_STATS_URL", "http://stats.example.com/v1/app")) == null && Resolve(("ZEROIDE_STATS_URL", "not an address")) == null,
            "usage pulse: ZEROIDE_STATS_URL names another collector: HTTPS, or plain HTTP on this machine only");
    }

    // ------------------------------------------------------------------ what is sent and when

    static void UsageRequests(string temp)
    {
        string dir = UsageDir(temp, "requests");
        var now = UsageNoon; var seen = new List<SentPulse>(); var log = new List<string>();
        using (var pulse = NewUsagePulse(dir, () => now, () => true, seen, log: log))
        {
            Check(pulse.CanSend && UsageTick(pulse) == 1 && seen.Count == 1, "usage pulse: the first look sends one signal: the app is running");
            string os = UsagePulse.OsName(Environment.OSVersion.Version), region = UsagePulse.RegionCode();
            Check(seen[0].Method == "POST" && seen[0].Url == "https://collector.test/v1/app" && seen[0].ContentType.StartsWith("application/json", StringComparison.Ordinal)
                && seen[0].Body == $$"""{"k":"alive","v":"0.7.0","os":"{{os}}","lang":"ru","region":"{{region}}","woi":"2026-W49","mode":"ngrok","w":true,"m":true,"new":true}""",
                "usage pulse: the signal is one POST with the ten fields and nothing else");
            Check(seen[0].UserAgent == "ZeroIDE-MCP/0.7.0" && seen[0].HeaderNames.All(name => name is "User-Agent" or "Content-Type" or "Content-Length"),
                "usage pulse: the request has no cookie, no token and no header that could tell one PC from another (" + string.Join(", ", seen[0].HeaderNames) + ")");
            Check(UsageTick(pulse) == 0 && seen.Count == 1, "usage pulse: nothing more goes out the same day while no AI client has worked");
            Check(pulse.NoteAgentActivity() && !pulse.NoteAgentActivity() && UsageTick(pulse) == 1 && seen.Count == 2 && seen[1].Body.StartsWith("""{"k":"use",""", StringComparison.Ordinal) && seen[1].Body.EndsWith("\"new\":true}", StringComparison.Ordinal),
                "usage pulse: the first tool call of the day adds the second signal, once");
            now = UsageNoon.AddDays(1);
            Check(UsageTick(pulse) == 1 && seen.Count == 3 && seen[2].Body.StartsWith("""{"k":"alive",""", StringComparison.Ordinal) && seen[2].Body.EndsWith("\"w\":false,\"m\":false,\"new\":false}", StringComparison.Ordinal),
                "usage pulse: the next day one signal again, now without the first-time marks");
        }
        using (var restarted = NewUsagePulse(dir, () => now, () => true, seen))
            Check(UsageTick(restarted) == 0 && seen.Count == 3, "usage pulse: the day of the last signal survives a restart of the app");
        var saved = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, UsagePulse.StateFileName))).RootElement;
        Check(string.Join(",", saved.EnumerateObject().Select(p => p.Name)) == "InstallDay,LastAlive,LastUse,NotBefore" && saved.GetProperty("InstallDay").GetString() == "2026-11-30"
            && saved.GetProperty("LastAlive").GetString() == "2026-12-03" && saved.GetProperty("LastUse").GetString() == "2026-12-02" && Directory.GetFiles(dir).Length == 1,
            "usage pulse: all that is kept on disk is four dates in usage-stats.json");
        Check(log.Count(line => line.StartsWith("usage stats: sent {", StringComparison.Ordinal)) == 3, "usage pulse: every signal is written to the tray log word for word");

        // The owner's switch.
        bool allowed = false; string dirOff = UsageDir(temp, "off"); var seenOff = new List<SentPulse>();
        using (var off = NewUsagePulse(dirOff, () => now, () => allowed, seenOff))
        {
            Check(UsageTick(off) == 0 && !off.NoteAgentActivity() && UsageTick(off) == 0 && seenOff.Count == 0 && !File.Exists(Path.Combine(dirOff, UsagePulse.StateFileName)),
                "usage pulse: switched off means no request at all and no file on disk");
            allowed = true;
            Check(UsageTick(off) == 2 && seenOff.Count == 2, "usage pulse: switched on, it reports from the same day on");
        }

        // The day of silence after the one-time notice.
        string dirHold = UsageDir(temp, "hold"); var seenHold = new List<SentPulse>(); var clock = UsageNoon;
        using (var held = NewUsagePulse(dirHold, () => clock, () => true, seenHold))
        {
            held.Defer(TimeSpan.FromHours(24));
            bool silent = held.Held && UsageTick(held) == 0;
            using (var reopened = NewUsagePulse(dirHold, () => clock, () => true, seenHold)) silent &= reopened.Held && UsageTick(reopened) == 0;
            clock = UsageNoon.AddHours(23).AddMinutes(59);
            silent &= held.Held && UsageTick(held) == 0 && seenHold.Count == 0;
            clock = UsageNoon.AddHours(24).AddMinutes(1);
            Check(silent && !held.Held && UsageTick(held) == 1 && seenHold.Count == 1, "usage pulse: after the notice nothing is sent for 24 hours, a restart of the app included");
            held.Defer(TimeSpan.FromHours(24));
            bool heldAgain = held.Held;
            clock = clock.AddDays(-40); // the PC clock was set back: the hold would otherwise last for weeks
            bool notForever = !held.Held;
            clock = UsageNoon.AddHours(25);
            held.Defer(TimeSpan.FromHours(24));
            held.Defer(TimeSpan.Zero);
            Check(heldAgain && notForever && !held.Held, "usage pulse: a hold can be lifted, and a jumping PC clock cannot stretch it");
        }

        // A development copy.
        var seenDev = new List<SentPulse>();
        using (var dev = NewUsagePulse(UsageDir(temp, "dev"), () => now, () => true, seenDev, endpoint: null))
            Check(!dev.CanSend && !dev.NoteAgentActivity() && UsageTick(dev) == 0 && seenDev.Count == 0, "usage pulse: a development copy sends nothing, whatever the switch says");

        // A collector that is down, overloaded or unreachable.
        var seenFail = new List<SentPulse>(); var failLog = new List<string>(); var failClock = UsageNoon; var status = HttpStatusCode.InternalServerError;
        using (var failing = NewUsagePulse(UsageDir(temp, "fail"), () => failClock, () => true, seenFail, _ => new HttpResponseMessage(status), log: failLog))
        {
            int accepted = 0;
            for (int i = 0; i < 10; i++) accepted += UsageTick(failing);
            Check(accepted == 0 && seenFail.Count == UsagePulse.MaxFailuresPerDay && failLog.Count(line => line.Contains("will try again later", StringComparison.Ordinal)) == 1,
                "usage pulse: a collector that answers with an error gets six tries a day and one line in the log");
            failClock = UsageNoon.AddDays(1); status = HttpStatusCode.TooManyRequests;
            bool nextDay = UsageTick(failing) == 0 && seenFail.Count == UsagePulse.MaxFailuresPerDay + 1;
            status = HttpStatusCode.NoContent;
            Check(nextDay && UsageTick(failing) == 1 && seenFail[^1].Body.EndsWith("\"w\":true,\"m\":true,\"new\":true}", StringComparison.Ordinal),
                "usage pulse: a signal the collector did not take is not counted as sent: the first accepted one still carries the first-time marks");
        }
        using (var offline = NewUsagePulse(UsageDir(temp, "offline"), () => now, () => true, new List<SentPulse>(), _ => throw new HttpRequestException("no route")))
            Check(UsageTick(offline) == 0 && UsageTick(offline) == 0, "usage pulse: no network is not an error for the app");

        // The state cannot be saved: a folder sits where the file should be.
        string dirLocked = UsageDir(temp, "locked"); var seenLocked = new List<SentPulse>();
        Directory.CreateDirectory(Path.Combine(dirLocked, UsagePulse.StateFileName));
        using (var locked = NewUsagePulse(dirLocked, () => now, () => true, seenLocked))
            Check(UsageTick(locked) == 0 && UsageTick(locked) == 0 && seenLocked.Count == 0 && Directory.GetFiles(dirLocked).Length == 0,
                "usage pulse: an installation that cannot remember its last signal stays silent instead of inflating the numbers");
    }

    /// <summary>A throwaway HTTP server on 127.0.0.1: answers every request with the same lines and keeps what it was sent, byte for byte.</summary>
    sealed class OneLineServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        public readonly List<string> Requests = [];
        public string Answer = "HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n";
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public OneLineServer() { _listener.Start(); _ = Task.Run(Serve); }

        private async Task Serve()
        {
            while (true)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(); } catch { return; } // the listener was stopped
                try
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        var buffer = new byte[32768]; int used = 0; string text = "";
                        while (used < buffer.Length)
                        {
                            int read = await stream.ReadAsync(buffer.AsMemory(used));
                            if (read == 0) break;
                            used += read; text = Encoding.UTF8.GetString(buffer, 0, used);
                            int head = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (head < 0) continue;
                            var length = Regex.Match(text[..head], @"(?im)^content-length:\s*(\d+)");
                            if (used - Encoding.UTF8.GetByteCount(text[..(head + 4)]) >= (length.Success ? int.Parse(length.Groups[1].Value) : 0)) break;
                        }
                        lock (Requests) Requests.Add(text);
                        await stream.WriteAsync(Encoding.ASCII.GetBytes(Answer));
                    }
                }
                catch (IOException) { /* the client went away */ }
            }
        }

        public void Dispose() => _listener.Stop();
    }

    static void UsageRealHttp(string temp)
    {
        using var server = new OneLineServer();
        string address = $"http://127.0.0.1:{server.Port}/v1/app";
        var now = UsageNoon;
        // The address is chosen the way the app chooses it: a development copy with a collector of its own.
        string? endpoint = UsagePulse.ResolveEndpoint(name => name == "ZEROIDE_STATS_URL" ? address : name == "ZEROIDE_INSTANCE_ID" ? "tests" : null);
        using var pulse = new UsagePulse(UsageDir(temp, "http"), endpoint, () => true, () => "local", () => "en", _ => { }, utcNow: () => now, version: "0.7.0");
        bool delivered = pulse.Endpoint == address && UsageTick(pulse) == 1 && server.Requests.Count == 1;
        string raw = delivered ? server.Requests[0] : "";
        int split = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        string[] lines = split > 0 ? raw[..split].Split("\r\n") : new[] { "" };
        string names = string.Join(",", lines.Skip(1).Select(line => line[..Math.Max(0, line.IndexOf(':'))].ToLowerInvariant()).OrderBy(name => name, StringComparer.Ordinal));
        Check(delivered && lines[0] == "POST /v1/app HTTP/1.1" && raw.EndsWith("\"mode\":\"local\",\"w\":true,\"m\":true,\"new\":true}", StringComparison.Ordinal),
            "usage pulse: the real HTTP client delivers the signal to a collector on this machine");
        Check(names == "content-length,content-type,host,user-agent" && lines.Contains("User-Agent: ZeroIDE-MCP/0.7.0"),
            "usage pulse: on the wire it is one request with four headers, without cookies or identifiers (" + names + ")");
        now = UsageNoon.AddDays(1);
        server.Answer = $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{server.Port}/elsewhere\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        Check(UsageTick(pulse) == 0 && server.Requests.Count == 2 && !server.Requests[1].StartsWith("POST /elsewhere", StringComparison.Ordinal), "usage pulse: a redirect is neither followed nor taken for a yes");
    }

    // ------------------------------------------------------------------ the owner's side: notice, switch, window

    static void UsageOwnerSide(string temp)
    {
        var asked = JsonSerializer.Deserialize<TrayConfig>("""{"UsageStatsEnabled":false,"UsageStatsNoticeShown":true}""")!;
        var neverAsked = JsonSerializer.Deserialize<TrayConfig>("""{"Port":39011}""")!;
        Check(new TrayConfig() is { UsageStatsEnabled: true, UsageStatsNoticeShown: false } && asked is { UsageStatsEnabled: false, UsageStatsNoticeShown: true } && neverAsked is { UsageStatsEnabled: true, UsageStatsNoticeShown: false },
            "usage stats: on unless the owner said no, and an installation that was never asked is marked as not told yet");

        // An installation that never saw the installer checkbox: an upgrade, an install made by a script.
        string root = Path.Combine(temp, "usage-owner"); Directory.CreateDirectory(root);
        string settingsFile = Path.Combine(root, "tray-config.json");
        var ctx = FakeTray(root); Set(ctx, "_cfgPath", settingsFile);
        var now = UsageNoon; var seen = new List<SentPulse>();
        var pulse = NewUsagePulse(UsageDir(temp, "owner"), () => now, () => ctx.UsageStatsAllowed, seen);
        Set(ctx, "_usagePulse", pulse);
        Check(!ctx.UsageStatsAllowed && UsageTick(pulse) == 0 && seen.Count == 0, "usage stats: nothing is sent before the owner has been told");
        var notice = ctx.TakeUsageStatsNotice();
        Check(notice.HasValue && notice.Value.Title == "Анонимная статистика" && notice.Value.Text.Contains("Настройки → О программе") && ctx.Config.UsageStatsNoticeShown && pulse.Held
            && ctx.TakeUsageStatsNotice() == null && File.ReadAllText(settingsFile).Contains("\"UsageStatsNoticeShown\": true"),
            "usage stats: the notice is given once, remembered in the settings file and starts a day of silence");
        bool quietDay = ctx.UsageStatsAllowed && UsageTick(pulse) == 0 && seen.Count == 0;
        now = UsageNoon.AddHours(25);
        Check(quietDay && UsageTick(pulse) == 1 && seen.Count == 1, "usage stats: the first signal goes out a day after the notice, not earlier");
        ctx.SetUsageStatsEnabledFromUi(false);
        now = now.AddDays(1);
        Check(!ctx.Config.UsageStatsEnabled && !ctx.UsageStatsAllowed && UsageTick(pulse) == 0 && seen.Count == 1 && File.ReadAllText(settingsFile).Contains("\"UsageStatsEnabled\": false"),
            "usage stats: the switch in Settings stops the signals at once and is saved");

        // Told, and then the owner decides by hand: no second notice and no waiting day.
        string rootB = Path.Combine(temp, "usage-owner-b"); Directory.CreateDirectory(rootB);
        var byHand = FakeTray(rootB); Set(byHand, "_cfgPath", Path.Combine(rootB, "tray-config.json"));
        var pulseB = NewUsagePulse(UsageDir(temp, "owner-b"), () => now, () => byHand.UsageStatsAllowed, new List<SentPulse>());
        Set(byHand, "_usagePulse", pulseB);
        byHand.TakeUsageStatsNotice();
        byHand.SetUsageStatsEnabledFromUi(false);
        byHand.SetUsageStatsEnabledFromUi(true);
        Check(!pulseB.Held && UsageTick(pulseB) == 1 && byHand.TakeUsageStatsNotice() == null, "usage stats: switching it on by hand needs no waiting day and no further notice");

        var refused = FakeTray(Path.Combine(temp, "usage-owner-c"));
        refused.Config.UsageStatsEnabled = false;
        Check(refused.TakeUsageStatsNotice() == null && !refused.Config.UsageStatsNoticeShown, "usage stats: an installation with statistics off gets no notice");
        Check(ctx.UsageConnectionKind() == TunnelProfiles.Mode(ctx.Config) && new[] { "local", "ngrok", "cloudflare", "tailscale", "ssh", "other" }.Contains(ctx.UsageConnectionKind()),
            "usage stats: the connection is reported as one word from the short list");

        // The timers of a started tray. They never tick here: a test has no message loop.
        string rootT = Path.Combine(temp, "usage-timers"); Directory.CreateDirectory(rootT);
        var started = FakeTray(rootT); Set(started, "_cfgPath", Path.Combine(rootT, "tray-config.json"));
        var pulseT = NewUsagePulse(UsageDir(temp, "timers"), () => now, () => started.UsageStatsAllowed, new List<SentPulse>());
        Set(started, "_usagePulse", pulseT);
        UsageCall(started, "StartUsageStats");
        var look = (System.Windows.Forms.Timer?)UsageField(started, "_usagePulseTimer");
        var tell = (System.Windows.Forms.Timer?)UsageField(started, "_usageNoticeTimer");
        Check(look is { Enabled: true, Interval: >= 90_000 and < 150_000 } && tell is { Enabled: true, Interval: 6000 }, "usage stats: after start the notice comes first, the first look a couple of minutes later");
        started.Config.UsageStatsNoticeShown = true;
        UsageCall(started, "NoteUsageActivity");
        bool soon = look!.Enabled && look.Interval == 45_000;
        look.Interval = 20 * 60 * 1000;
        UsageCall(started, "NoteUsageActivity");
        Check(soon && look.Interval == 20 * 60 * 1000, "usage stats: the first tool call of the day brings the next look forward to under a minute, later calls change nothing");
        UsageCall(started, "StopUsageStats");
        Check(UsageField(started, "_usagePulseTimer") == null && UsageField(started, "_usageNoticeTimer") == null, "usage stats: both timers are gone when the app exits");
        string rootD = Path.Combine(temp, "usage-dev-tray"); Directory.CreateDirectory(rootD);
        var devTray = FakeTray(rootD);
        Set(devTray, "_usagePulse", NewUsagePulse(UsageDir(temp, "dev-tray"), () => now, () => true, new List<SentPulse>(), endpoint: null));
        UsageCall(devTray, "StartUsageStats");
        Check(UsageField(devTray, "_usagePulseTimer") == null && UsageField(devTray, "_usageNoticeTimer") == null && !devTray.UsageStatsCanSend
            && File.ReadAllText(Path.Combine(rootD, "logs", "tray.log")).Contains("never reports"), "usage stats: a development copy starts no timers and says so in its log");

        // Settings -> About.
        using (var settings = new SettingsForm(ctx, "about"))
        {
            int scroll = 0; IReadOnlyList<string> zones = Array.Empty<string>();
            foreach (int y in new[] { 0, 120, 240, 360, 480, 600 })
            {
                settings.PaintForTests(y); zones = settings.ZoneIdsForTests; scroll = y;
                if (zones.Contains("abt_stats_toggle") && zones.Contains("abt_stats_what")) break;
            }
            Check(zones.Contains("abt_stats_toggle") && zones.Contains("abt_stats_what"), "Settings -> About has the statistics switch and the «what is sent» button");
            bool was = ctx.Config.UsageStatsEnabled;
            bool flipped = settings.InvokeZoneForTests("abt_stats_toggle") && ctx.Config.UsageStatsEnabled == !was;
            settings.PaintForTests(scroll);
            Check(flipped && settings.InvokeZoneForTests("abt_stats_toggle") && ctx.Config.UsageStatsEnabled == was, "Settings -> About: the switch turns the statistics on and off");
            string png = Path.Combine(temp, "settings-about-stats-ru.png");
            settings.RenderPreviewToFile(png, "about", scroll);
            using var shot = new Bitmap(png);
            Save(shot, "settings-about-stats-ru");
        }

        // The "what exactly is sent" window, in both languages.
        string preview = pulse.PreviewText();
        bool fits = true, wordForWord = false; string[] buttons = Array.Empty<string>();
        foreach (string lang in new[] { "en", "ru" })
        {
            I18n.CurrentLanguage = lang;
            using var dialog = new UsageStatsDialog(preview, true);
            dialog.PerformLayout();
            var flow = dialog.Controls.OfType<FlowLayoutPanel>().First();
            flow.PerformLayout();
            fits &= UsageLabelsFit(dialog) && flow.Controls.Cast<Control>().Max(c => c.Bottom + c.Margin.Bottom) <= dialog.ClientSize.Height - flow.Padding.Bottom;
            if (lang != "ru") continue;
            var box = FlattenControls(dialog).OfType<TextBox>().FirstOrDefault();
            wordForWord = dialog.ShownText == preview && box is { ReadOnly: true } && box.Text == preview;
            buttons = FlattenControls(dialog).OfType<Button>().Select(b => b.Text).ToArray();
            using var shot = UsageSnapshot(dialog);
            if (shot != null) Save(shot, "usage-stats-dialog-ru");
        }
        I18n.CurrentLanguage = "ru";
        Check(wordForWord && preview.Split("POST https://collector.test/v1/app").Length == 3 && preview.Contains("\"k\":\"alive\"") && preview.Contains("\"k\":\"use\"")
            && buttons.Contains("Подробнее") && buttons.Contains("Скопировать") && buttons.Contains("Закрыть"), "usage stats: the «what is sent» window shows both requests word for word");
        Check(fits, "usage stats: the «what is sent» window fits its texts in English and in Russian without scrolling");

        // The notice in the tray panel has its own title: it comes from the app, not from an agent.
        Set(ctx, "_userMessageText", notice!.Value.Text); Set(ctx, "_userMessageKind", "request"); Set(ctx, "_userMessageTitle", notice.Value.Title);
        bool titled = ctx.UserMessageTitle == "Анонимная статистика";
        string own = Path.Combine(temp, "panel-stats-notice.png"), plain = Path.Combine(temp, "panel-agent-request.png");
        using (var panel = new TrayPopupForm(ctx, "panel")) panel.RenderToBitmapFile(own);
        Set(ctx, "_userMessageTitle", "");
        using (var panel = new TrayPopupForm(ctx, "panel")) panel.RenderToBitmapFile(plain);
        using (var a = new Bitmap(own))
        using (var b = new Bitmap(plain))
        {
            Save(a, "tray-panel-stats-notice-ru");
            float s = a.Width / 480f; int differ = 0;
            if (a.Size == b.Size)
                for (int y = (int)(50 * s); y < Math.Min(a.Height, (int)(150 * s)); y++)
                    for (int x = 0; x < a.Width; x++)
                        if (a.GetPixel(x, y) != b.GetPixel(x, y)) differ++;
            Check(titled && a.Size == b.Size && differ > 40, $"usage stats: the notice in the panel carries its own title instead of «Запрос от агента» ({differ} pixels differ)");
        }
        Set(ctx, "_userMessageText", "");
        Check(ctx.UserMessageTitle == "", "usage stats: without a banner there is no title either");
    }

    // ------------------------------------------------------------------ the setup wizard

    static void UsageWizard(string temp)
    {
        Check(SetupWizardForm.UsageStatsArgument(true, true) == " -UsageStats on" && SetupWizardForm.UsageStatsArgument(true, false) == " -UsageStats off" && SetupWizardForm.UsageStatsArgument(false, true) == "",
            "setup wizard: the checkbox becomes -UsageStats on or off for the installer, and nothing when it was not offered");

        int linkClicks = 0; var changes = new List<bool>();
        using (var box = new WizardCheck("Отправлять анонимную статистику", "Раз в сутки: версия приложения и Windows, язык, страна. Без идентификаторов, IP-адреса не сохраняются. Выключить можно в любой момент: Настройки → О программе.", true, 620, "Что отправляется?", () => linkClicks++))
        {
            box.CheckedChanged += changes.Add;
            int accentOn, accentOff;
            using (var on = new Bitmap(box.Width, box.Height)) { box.DrawToBitmap(on, new Rectangle(0, 0, box.Width, box.Height)); accentOn = UsageCountNear(on, new Rectangle(1, 4, 16, 16), Theme.Accent); Save(on, "wizard-check-on-ru"); }
            UsageCall(box, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, 60, 12, 0));          // a click on the label
            using (var off = new Bitmap(box.Width, box.Height)) { box.DrawToBitmap(off, new Rectangle(0, 0, box.Width, box.Height)); accentOff = UsageCountNear(off, new Rectangle(1, 4, 16, 16), Theme.Accent); }
            UsageCall(box, "OnKeyDown", new KeyEventArgs(Keys.Space));                                     // Space
            UsageCall(box, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, box.Width - 12, 12, 0)); // a click on the link
            Check(accentOn > 60 && accentOff == 0 && box.Checked && changes.SequenceEqual(new[] { false, true }) && linkClicks == 1,
                $"setup wizard: the checkbox is flipped by a click and by Space, its link opens the description and flips nothing (tick: {accentOn} accent pixels, no tick: {accentOff})");
            Check(box.Height is > 24 and <= 80 && box.AccessibleRole == AccessibleRole.CheckButton && box.TabStop, $"setup wizard: the checkbox is small ({box.Height} px with its two lines of explanation) and reachable from the keyboard");
        }

        // The install step itself. The wizard looks for an installation under ZEROIDE_INSTALL_ROOT, so this PC's real one is not seen.
        string? rootBefore = Environment.GetEnvironmentVariable("ZEROIDE_INSTALL_ROOT");
        string fakeRoot = Path.Combine(temp, "wizard-root"), package = Path.Combine(temp, "wizard-package");
        Directory.CreateDirectory(fakeRoot); Directory.CreateDirectory(package);
        Environment.SetEnvironmentVariable("ZEROIDE_INSTALL_ROOT", fakeRoot);
        try
        {
            using var wizard = new SetupWizardForm(package, "install");
            string label = I18n.T("Send anonymous usage statistics", "Отправлять анонимную статистику"); // a wizard started from a package follows the language of Windows
            wizard.PerformLayout();
            var boxes = FlattenControls(wizard).OfType<WizardCheck>().ToArray();
            var body = boxes.Length == 1 ? boxes[0].Parent : null;
            body?.PerformLayout();
            Check(boxes.Length == 1 && boxes[0].Checked && boxes[0].Text == label && body != null && boxes[0].Bottom <= body.ClientSize.Height,
                "setup wizard: a new installation shows the statistics checkbox, ticked, on the install step without scrolling");
            using (var shot = UsageSnapshot(wizard)) if (shot != null) Save(shot, "wizard-install-stats-" + I18n.CurrentLanguage);
            boxes[0].Checked = false;
            bool remembered = UsageField(wizard, "_usageStats") is false;
            wizard.Navigate("install"); // what a language switch or «Check again» does: the step is built anew
            Check(remembered && FlattenControls(wizard).OfType<WizardCheck>().Single().Checked == false, "setup wizard: the answer survives a language switch and «Check again»");
            UsageCall(wizard, "Clear");
            UsageCall(wizard, "StepInstall", true);
            Check(!FlattenControls(wizard).OfType<WizardCheck>().Any(), "setup wizard: an update does not ask again: the earlier choice stays");
        }
        finally { Environment.SetEnvironmentVariable("ZEROIDE_INSTALL_ROOT", rootBefore); }
    }

    // ------------------------------------------------------------------ not a test

    /// <summary>Sends the two real signals of this build to a collector of your own and prints what happened:
    /// dotnet run --project tests/tray-ui/TrayUiTests.csproj -c Release -- --usage-live http://127.0.0.1:8790/v1/app</summary>
    static int UsageLive(string url)
    {
        string? endpoint = UsagePulse.ResolveEndpoint(name => name == "ZEROIDE_STATS_URL" ? url : name == "ZEROIDE_INSTANCE_ID" ? "live-check" : null);
        if (endpoint == null) { Console.Error.WriteLine("The address must be https://... or http:// on this machine."); return 2; }
        if (new Uri(endpoint).Host.Equals(new Uri(UsagePulse.DefaultEndpoint).Host, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("This is the project's real collector: a test signal would spoil its numbers. Start a collector of your own and name its address.");
            return 2;
        }
        string dir = Path.Combine(Path.GetTempPath(), "zeroide-usage-live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var log = new List<string>();
            using var pulse = new UsagePulse(dir, endpoint, () => true, () => "local", () => "en", log.Add);
            Console.WriteLine(pulse.PreviewText());
            Console.WriteLine();
            pulse.NoteAgentActivity();
            int accepted = UsageTick(pulse), again = UsageTick(pulse);
            foreach (string line in log) Console.WriteLine(line);
            Console.WriteLine(accepted == 2 ? "RESULT: the collector accepted both signals" : $"RESULT: the collector accepted {accepted} of 2 signals");
            Console.WriteLine(again == 0 ? "ok: a second look the same day sends nothing" : "PROBLEM: the same day sent again");
            return accepted == 2 && again == 0 ? 0 : 1;
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
