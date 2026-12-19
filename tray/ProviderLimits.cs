using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ZeroIDE.Mcp;

// Optional request budgets. RPM/RPH protect a service's own rate limit and count every request sent to it;
// the global hourly cap protects the owner's balance and counts only answers that came back (0 = no limit).
internal static partial class SwarmAdvisers
{
    internal const int MaxRate = 100000;
    static readonly Dictionary<string, Queue<DateTime>> Sent = new(StringComparer.Ordinal);
    static readonly object RateSync = new();
    static int? hourlyCap;
    static string CapFile => Path.Combine(AppContext.BaseDirectory, "subagents-limit.dat");

    internal static int HourlyCap { get { lock (RateSync) return hourlyCap ??= ReadCap(); } }

    static int ReadCap()
    {
        try
        {
            var b = ProtectedData.Unprotect(File.ReadAllBytes(CapFile), null, DataProtectionScope.CurrentUser);
            return int.TryParse(Encoding.ASCII.GetString(b), NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v is >= 0 and <= MaxRate ? v : 0;
        }
        catch { return 0; }
    }

    internal static void SetHourlyCap(int value)
    {
        if (value is < 0 or > MaxRate)
            throw new InvalidDataException(I18n.T($"Limit: a whole number from 0 to {MaxRate}.", $"Лимит: целое число от 0 до {MaxRate}."));
        lock (RateSync)
        {
            var tmp = CapFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.ASCII.GetBytes(value.ToString(CultureInfo.InvariantCulture)), null, DataProtectionScope.CurrentUser));
                File.Move(tmp, CapFile, true);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
            hourlyCap = value;
        }
    }

    /// <summary>Null when the service may get one more request now, otherwise a short reason with the wait.</summary>
    internal static string? RateWait(AdviserProfile p, DateTime now)
    {
        if (p.Rpm <= 0 && p.Rph <= 0)
            return null;
        lock (RateSync)
        {
            if (!Sent.TryGetValue(Identity(p), out var q))
                return null;
            while (q.TryPeek(out var t) && now - t >= TimeSpan.FromHours(1))
                q.Dequeue();
            if (p.Rph > 0 && q.Count >= p.Rph)
                return I18n.T($"limit {p.Rph} per hour, free in {Later(q.Peek() + TimeSpan.FromHours(1) - now)}", $"лимит {p.Rph} в час, свободно через {Later(q.Peek() + TimeSpan.FromHours(1) - now)}");
            if (p.Rpm > 0)
            {
                var minute = q.Where(t => now - t < TimeSpan.FromMinutes(1)).ToArray();
                if (minute.Length >= p.Rpm)
                    return I18n.T($"limit {p.Rpm} per minute, free in {Later(minute[^p.Rpm] + TimeSpan.FromMinutes(1) - now)}", $"лимит {p.Rpm} в минуту, свободно через {Later(minute[^p.Rpm] + TimeSpan.FromMinutes(1) - now)}");
            }
            return null;
        }
    }

    internal static void RateNote(AdviserProfile p, DateTime now)
    {
        lock (RateSync)
        {
            var id = Identity(p);
            if (!Sent.TryGetValue(id, out var q))
                Sent[id] = q = new();
            q.Enqueue(now);
            while (q.TryPeek(out var t) && now - t >= TimeSpan.FromHours(1))
                q.Dequeue();
            while (q.Count > MaxRate)
                q.Dequeue();
        }
    }

    static string Later(TimeSpan t)
    {
        int s = Math.Max(1, (int)Math.Ceiling(t.TotalSeconds));
        return s < 60 ? s + I18n.T(" s", " с") : (s + 59) / 60 + I18n.T(" min", " мин");
    }

    /// <summary>Empty or 0 means no limit.</summary>
    internal static int ParseRate(string raw, string what)
    {
        raw = (raw ?? "").Trim();
        if (raw.Length == 0)
            return 0;
        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) || v > MaxRate)
            throw new InvalidDataException(I18n.T($"{what}: a whole number from 0 to {MaxRate}, empty means no limit.", $"{what}: целое число от 0 до {MaxRate}, пусто — без лимита."));
        return v;
    }
}
