namespace ZeroIDE.Mcp;

internal enum CatalogPhase { Incomplete, Pending, Loading, Ready, Empty, Error }

// Session-only editor state. Keys, searches and results never enter logs or providers other than their own endpoint.
internal sealed class ProviderDraft : IDisposable
{
    static readonly SemaphoreSlim Readers = new(2, 2);
    const int DebounceMs = 850;
    internal string Name, Url, Key, Lane, Search = "";
    internal bool Enabled, SelectedOnly;
    internal int Rpm, Rph;
    internal readonly HashSet<string> Selected = new(StringComparer.Ordinal);
    internal string[] Catalog = Array.Empty<string>();
    internal CatalogPhase Phase { get; private set; }
    internal string Problem { get; private set; } = "";
    internal bool KeyProblem { get; private set; }
    /* True while the address points to a new scheme, host or port: the key is kept but not sent until the owner confirms. */
    internal bool HostUnconfirmed { get; private set; }
    string keyOrigin = "";
    internal bool ReadyToRead => ValidUrl(Url) != null && Key.Length is > 0 and <= 4000 && !Key.Any(char.IsControl);
    internal Task CurrentRead { get; private set; } = Task.CompletedTask;
    internal event Action<ProviderDraft>? Changed;
    CancellationTokenSource? source;
    int epoch;
    bool disposed;

    readonly Action<Action> post;

    internal ProviderDraft(AdviserProfile profile, Action<Action> postToWindow)
    {
        post = postToWindow;
        Name = profile.Name;
        Url = profile.BaseUrl;
        Key = profile.Key;
        Lane = profile.Lane;
        Enabled = profile.Enabled;
        Rpm = Math.Max(0, profile.Rpm);
        Rph = Math.Max(0, profile.Rph);
        Selected.UnionWith(SwarmAdvisers.Approved(profile));
        keyOrigin = Origin(profile.BaseUrl);
    }

    internal static string? ValidUrl(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 500)
            return null;
        try
        {
            return SwarmAdvisers.Endpoint(raw).AbsoluteUri;
        }
        catch { return null; }
    }

    internal static string Host(string raw) => ValidUrl(raw) is string normal ? new Uri(normal).Host : "";
    internal static string Origin(string raw) => ValidUrl(raw) is string normal ? new Uri(normal).GetLeftPart(UriPartial.Authority).ToLowerInvariant() : "";

    /* A model ID typed by hand: a text model without spaces, at most 200 characters. */
    internal static string? ManualId(string? raw)
    {
        var id = (raw ?? "").Trim();
        return id.Length is > 0 and <= 200 && !id.Any(char.IsWhiteSpace) && SwarmAdvisers.IsChat(id) ? id : null;
    }

    internal string Badge => HostUnconfirmed ? I18n.T("Press Refresh", "Нажмите «Обновить»") : Phase switch
    {
        CatalogPhase.Loading or CatalogPhase.Pending => I18n.T("Fetching catalog", "Получаем каталог"),
        CatalogPhase.Error => I18n.T("Catalog unavailable", "Каталог недоступен"),
        _ when Selected.Count > 0 => I18n.T($"Selected: {Selected.Count}", $"Выбрано: {Selected.Count}"),
        CatalogPhase.Ready => I18n.T($"Models: {Catalog.Length} · auto", $"Моделей: {Catalog.Length} · авто"),
        CatalogPhase.Empty => I18n.T("Empty catalog", "Пустой каталог"),
        _ => Key.Length == 0 ? I18n.T("Key needed", "Нужен ключ") : I18n.T("Address needed", "Нужен адрес")
    };

    internal static AdviserProfile Blank(string name = "", string url = "") => new(name, url, "", "all", "", true, Array.Empty<string>(), true);

    internal AdviserProfile Profile()
    {
        var ids = Selected.Order(StringComparer.Ordinal).ToArray();
        return new(Name.Trim(), SwarmAdvisers.Endpoint(Url).AbsoluteUri, Key.Trim(), Lane, ids.Length == 1 ? ids[0] : "", Enabled, ids, ids.Length == 0, Rpm, Rph);
    }

    internal void SetUrl(string raw)
    {
        if (raw == Url)
            return;
        var before = ValidUrl(Url);
        Url = raw;
        var after = ValidUrl(Url);
        if (before != null && StringComparer.Ordinal.Equals(before, after))
        {
            Changed?.Invoke(this);
            return;
        }
        // Fixing the address keeps the key and the checked models. The key still never leaves for another service on its own: a new scheme, host or port waits until the owner presses Refresh or re-enters the key.
        var origin = Origin(Url);
        if (Key.Length > 0 && origin.Length > 0 && !string.Equals(origin, keyOrigin, StringComparison.Ordinal))
        {
            Hold();
            return;
        }
        Schedule();
    }

    internal void SetKey(string raw)
    {
        raw = raw.Trim();
        if (Key == raw)
            return;
        Key = raw;
        keyOrigin = Origin(Url);
        Schedule();
    }

    static void Cancel(CancellationTokenSource? s)
    {
        try
        {
            s?.Cancel();
        }
        catch (ObjectDisposedException) { /* Request already completed. */ }
    }

    internal void Schedule(bool immediate = false)
    {
        if (disposed)
            return;
        int version = ++epoch;
        var prev = source;
        source = null;
        Cancel(prev);
        Catalog = Array.Empty<string>();
        Problem = "";
        KeyProblem = false;
        HostUnconfirmed = false;
        if (!ReadyToRead)
        {
            Phase = CatalogPhase.Incomplete;
            CurrentRead = Task.CompletedTask;
            Changed?.Invoke(this);
            return;
        }
        var cs = new CancellationTokenSource();
        source = cs;
        Phase = CatalogPhase.Pending;
        Changed?.Invoke(this);
        var profile = Profile();
        CurrentRead = Fetch(profile, version, cs, immediate);
    }

    async Task Fetch(AdviserProfile profile, int version, CancellationTokenSource cs, bool immediate)
    {
        var ct = cs.Token;
        bool entered = false;
        string[] ids = Array.Empty<string>();
        string problem = "";
        bool keyIssue = false;
        CatalogPhase phase = CatalogPhase.Error;
        try
        {
            await Task.Delay(immediate ? 1 : DebounceMs, ct).ConfigureAwait(false);
            await Readers.WaitAsync(ct).ConfigureAwait(false);
            entered = true;
            ct.ThrowIfCancellationRequested();
            post(() =>
            {
                if (!disposed && epoch == version && !ct.IsCancellationRequested)
                {
                    Phase = CatalogPhase.Loading;
                    Changed?.Invoke(this);
                }
            });
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(12000);
            var result = await SwarmAdvisers.Models(profile, deadline.Token).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            ids = result.Order(StringComparer.OrdinalIgnoreCase).ToArray();
            phase = ids.Length == 0 ? CatalogPhase.Empty : CatalogPhase.Ready;
        }
        catch (Exception ex)
        {
            keyIssue = ex.Message is "HTTP 401" or "HTTP 403" or "HTTP 429";
            problem = ex.Message switch
            {
                "HTTP 401" or "HTTP 403" => I18n.T("The key was rejected. Check the API key.", "Ключ отклонён. Проверьте API-ключ."),
                "HTTP 404" => I18n.T("Catalog not found. Check the Base URL.", "Каталог не найден. Проверьте Base URL."),
                "HTTP 429" => I18n.T("The service asks to wait. Try again later.", "Сервис просит подождать. Повторите позже."),
                _ when ex is OperationCanceledException => I18n.T("The service did not answer in time.", "Сервис не ответил вовремя."),
                _ => I18n.T("The model list is unavailable. Check the address and connection.", "Список моделей недоступен. Проверьте адрес и подключение.")
            };
        }
        finally
        {
            if (entered)
                Readers.Release();
            try
            {
                post(() =>
                {
                    if (ReferenceEquals(source, cs))
                        source = null;
                    if (disposed || epoch != version || ct.IsCancellationRequested)
                        return;
                    Catalog = ids;
                    Problem = problem;
                    KeyProblem = keyIssue;
                    Phase = phase;
                    Changed?.Invoke(this);
                });
            }
            finally { cs.Dispose(); }
        }
    }

    /* Refresh pressed: the key may now go to the current address. */
    internal void Refresh()
    {
        if (disposed)
            return;
        keyOrigin = Origin(Url);
        Schedule(true);
    }

    void Hold()
    {
        ++epoch;
        var prev = source;
        source = null;
        Cancel(prev);
        Catalog = Array.Empty<string>();
        Problem = "";
        KeyProblem = false;
        HostUnconfirmed = true;
        Phase = CatalogPhase.Incomplete;
        CurrentRead = Task.CompletedTask;
        Changed?.Invoke(this);
    }

    /* The search text as a model to check by hand, or null. */
    internal string? Addable() => ManualId(Search) is string id && Selected.Count < 256 && !Selected.Contains(id) ? id : null;

    /* force: the + button. Enter only adds when nothing in the list still matches, so pressing Enter while searching never invents a model. */
    internal bool AddTyped(bool force)
    {
        if (Addable() is not string id)
            return false;
        if (!force && !Catalog.Contains(id, StringComparer.Ordinal) && VisibleIds().Any())
            return false;
        Selected.Add(id);
        Search = "";
        SelectedOnly = false;
        Changed?.Invoke(this);
        return true;
    }

    internal IEnumerable<string> VisibleIds() => Catalog.Concat(Selected.Order(StringComparer.Ordinal)).Distinct(StringComparer.Ordinal)
            .Where(id => (!SelectedOnly || Selected.Contains(id)) && id.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase));

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? I18n.T("New service", "Новый сервис") : Name;

    internal void Notify()
    {
        if (!disposed)
            Changed?.Invoke(this);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        epoch++;
        Changed = null;
        Cancel(source);
        source = null;
        Key = "";
    }
}
