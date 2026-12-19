using System.Security.Cryptography;
using System.Text.Json;

namespace ZeroIDE.Mcp;

// Collaboration table (beta, docs/COLLAB_MODE.md). A switch of its own, independent of the swarm: when it is on, the
// collab tool is allowed, the tray header gets the table button, and an open table turns the whole tray panel into the
// table view until the table is closed. The state of a table lives in the server's file logs/collab/<id>.json; the
// tray reads that file (cheap, no request per frame) and sends the owner's actions to /local/collab/*.
internal static class CollabSwitch
{
    static readonly object Sync = new();
    static string FileName => Path.Combine(AppContext.BaseDirectory, "collab-state.dat");
    static bool ReadInitial()
    {
        try { var b = ProtectedData.Unprotect(File.ReadAllBytes(FileName), null, DataProtectionScope.CurrentUser); return b.Length == 1 && b[0] == 1; }
        catch { return false; /* beta: off until the owner turns it on */ }
    }
    static bool enabled = ReadInitial();
    internal static bool Enabled { get { lock (Sync) return enabled; } }
    internal static void Set(bool on)
    {
        lock (Sync)
        {
            if (enabled == on) return;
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

internal static class CollabMode
{
    internal const string Tool = "collab";

    // Explains the mode and warns about tokens first; nothing changes if the owner cancels.
    internal static bool TurnOn(IWin32Window? owner, PermissionsConfig perms)
    {
        using var dlg = new CollabTurnOnDialog();
        if ((owner == null ? dlg.ShowDialog() : dlg.ShowDialog(owner)) != DialogResult.OK) return false;
        CollabSwitch.Set(true);
        Apply(perms);
        PermissionsStore.Save(perms);
        return true;
    }

    internal static void TurnOff(PermissionsConfig perms)
    {
        CollabSwitch.Set(false);
        Restore(perms);
        PermissionsStore.Save(perms);
    }

    // Remembers the tool's mode once (repeated clicks keep the real "before") and allows it.
    internal static void Apply(PermissionsConfig perms)
    {
        perms.ModeBeforeCollab ??= PermissionsStore.GetToolMode(perms, Tool);
        PermissionsStore.SetToolMode(perms, Tool, "allow");
    }

    // The remembered mode comes back; without a record the tool goes back off.
    internal static void Restore(PermissionsConfig perms)
    {
        string mode = perms.ModeBeforeCollab is "allow" or "ask" or "deny" ? perms.ModeBeforeCollab : "deny";
        perms.ModeBeforeCollab = null;
        PermissionsStore.SetToolMode(perms, Tool, mode);
    }

    internal static string ModeName(bool split) => split ? I18n.T("Split work", "Раздельная работа") : I18n.T("Joint solution", "Общее решение");

    internal static string PhaseName(string p) => p switch
    {
        "gather" => I18n.T("Gathering", "Сбор"),
        "ideas" => I18n.T("Ideas", "Идеи"),
        "discuss" => I18n.T("Discussion", "Обсуждение"),
        "decide" => I18n.T("Decision", "Решение"),
        "plan" => I18n.T("Plan", "План"),
        "split" => I18n.T("Split", "Распределение"),
        "work" => I18n.T("Work", "Работа"),
        "wrapup" => I18n.T("Wrap-up", "Итог"),
        "closed" => I18n.T("Closed", "Закрыт"),
        _ => p,
    };

    internal static string ScenarioName(string s) => s switch
    {
        "discuss" => I18n.T("discussion only", "только обсуждение"),
        "work" => I18n.T("straight to work", "сразу к работе"),
        "split" => I18n.T("split work", "раздельная работа"),
        _ => I18n.T("discussion + work", "обсуждение + работа"),
    };

    internal static string TypeName(string type) => type switch
    {
        "brief" => I18n.T("TASK", "ЗАДАЧА"), "idea" => I18n.T("IDEA", "ИДЕЯ"), "critique" => I18n.T("CRITIQUE", "КРИТИКА"),
        "question" => I18n.T("QUESTION", "ВОПРОС"), "answer" => I18n.T("ANSWER", "ОТВЕТ"), "proposal" => I18n.T("PROPOSAL", "ПРЕДЛОЖЕНИЕ"),
        "agree" => I18n.T("AGREE", "СОГЛАСЕН"), "result" => I18n.T("RESULT", "РЕЗУЛЬТАТ"), "blocker" => I18n.T("BLOCKER", "БЛОКЕР"),
        "info" => I18n.T("INFO", "ИНФО"), "summary" => I18n.T("SUMMARY", "ИТОГ"), "owner" => I18n.T("FROM THE OWNER", "ОТ ВЛАДЕЛЬЦА"),
        "decision" => I18n.T("DECISION", "РЕШЕНИЕ"), "phase" => I18n.T("TABLE", "СТОЛ"), "task" => I18n.T("SUBTASKS", "ПОДЗАДАЧИ"),
        "progress" => I18n.T("PROGRESS", "ХОД РАБОТЫ"), "submit" => I18n.T("FOR REVIEW", "НА РЕВЬЮ"), "review" => I18n.T("REVIEW", "РЕВЬЮ"),
        _ => type.ToUpperInvariant(),
    };

    /// <summary>The colour a post type is drawn in, by meaning.</summary>
    internal static Color TypeColor(string type) => type switch
    {
        "critique" or "blocker" => Theme.Warning,
        "question" or "answer" => Theme.Info,
        "proposal" or "idea" => Theme.Violet,
        "agree" or "result" or "summary" or "decision" => Theme.Success,
        "owner" => Theme.Accent,
        "progress" or "task" or "submit" or "review" => Theme.Teal,
        _ => Theme.TextSecondary,
    };

    internal static string TaskStatusName(string s) => s switch
    {
        "open" => I18n.T("free", "свободна"), "claimed" => I18n.T("in progress", "в работе"), "review" => I18n.T("in review", "на ревью"),
        "done" => I18n.T("done", "готова"), "dropped" => I18n.T("dropped", "снята"), _ => s,
    };

    internal static string MemberStateName(CollabMember m) => m.Status switch
    {
        "left" when m.Retired => I18n.T("retired", "выбыл"),
        "left" => I18n.T("left", "вышел"),
        "away" => I18n.T("away", "отошёл"),
        _ => m.DisplayState switch
        {
            "waiting" => I18n.T("waiting", "ждёт"),
            "idle" => I18n.T("idle", "простаивает"),
            "quiet" when m.SilenceSeconds >= 60 => I18n.Format("quiet for {0} min", "молчит {0} мин", m.SilenceSeconds / 60),
            "quiet" => I18n.T("quiet", "нет активности"),
            "done" => I18n.T("done", "готово"),
            _ => I18n.T("working", "работает"),
        },
    };

    internal static Color MemberStateColor(CollabMember m) => m.Status != "active" ? Theme.TextTertiary : m.DisplayState switch
    {
        "waiting" => Theme.Info,
        "idle" or "quiet" => Theme.Warning,
        "done" => Theme.Success,
        _ => Theme.Teal,
    };

    internal static string UsageDisclaimer => I18n.T(
        "Estimated tokens for text exchanged through ZeroIDE only. Reasoning tokens, hidden context and activity outside ZeroIDE are excluded. This is not a provider bill.",
        "Оценка только для текста, переданного через ZeroIDE. Не учтены токены рассуждения, скрытый контекст и обмен вне ZeroIDE. Это не счёт провайдера.");

    internal static string UsageText(CollabMember m) => !m.HasUsageData
        ? I18n.T("no data", "нет данных")
        : $"≈{m.ApproxTokens:N0} {I18n.T("tokens", "ток.")}" + (m.IsLegacyEstimate ? I18n.T(" (legacy)", " (старая оценка)")
            : m.IsPartialEstimate ? I18n.T(" (partial)", " (частично)") : "");

    internal static string UsageMetrics(CollabMember m)
    {
        var parts = new List<string> { UsageText(m) };
        if (m.HasCharData) parts.Add(I18n.Format("{0:N0} characters", "{0:N0} зн.", m.Chars));
        if (m.HasCallData) parts.Add(I18n.Format("Table calls: {0:N0}", "Вызовы стола: {0:N0}", m.Calls));
        if (m.HasToolCallData) parts.Add(I18n.Format("Other calls: {0:N0}", "Другие вызовы: {0:N0}", m.ToolCalls));
        if (m.HasBreakdown)
        {
            parts.Add(I18n.Format("Table text: {0:N0}", "Текст стола: {0:N0} зн.", m.CollabChars));
            parts.Add(I18n.Format("Other tools: {0:N0}", "Другие инструменты: {0:N0} зн.", m.ToolsChars));
        }
        if (m.HasUniqueChars) parts.Add(I18n.Format("Unique text: {0:N0}", "Уникальный текст: {0:N0} зн.", m.UniqueChars));
        return string.Join(" · ", parts);
    }

    internal static string UsageDetails(CollabMember m) => UsageMetrics(m) + Environment.NewLine + UsageDisclaimer;

    internal static string ErrorText(string code, int status) => code switch
    {
        "table_not_found" or "TABLE_NOT_FOUND" => I18n.T("The table is no longer available.", "Стол больше недоступен."),
        "HISTORY_CONFLICT" or "BAD_HISTORY_TARGET" => I18n.T("The table changed. Refresh history before trying again.", "Стол изменился. Обновите историю перед повторной попыткой."),
        "DELETE_FAILED" => I18n.T("Could not completely delete the table and its attachments. Close any open attachment and retry.",
            "Не удалось полностью удалить стол и его вложения. Закройте открытые вложения и повторите."),
        "NOT_CLOSED" => I18n.T("The table is open already.", "Стол уже открыт."),
        "NOT_OPEN" => I18n.T("The table closed. Copy your draft, then use Reopen in history.", "Стол закрыт. Скопируйте черновик и выберите «Открыть заново» в истории."),
        "REV_CONFLICT" => I18n.T("The task changed elsewhere. Copy your draft and reopen the editor to compare versions.",
            "Задачу уже изменили. Скопируйте черновик и откройте редактор заново, чтобы сверить версии."),
        "EMPTY_TASK" => I18n.T("Enter the task before saving.", "Введите задачу перед сохранением."),
        "TASK_TOO_LONG" => I18n.T("Shorten the task to 8000 characters.", "Сократите задачу до 8000 знаков."),
        "BAD_ATTACHMENT" => I18n.T("An attachment is unavailable. Remove it and attach it again.", "Вложение недоступно. Уберите его и добавьте снова."),
        "BAD_PATH" => I18n.T("A local path is unavailable. Remove it or select the file or folder again.", "Путь недоступен. Уберите вложение или выберите файл или папку заново."),
        "TOO_MANY_ATTACHMENTS" => I18n.T("Attach up to 10 items.", "Можно добавить не больше 10 вложений."),
        "ATTACHMENT_TOO_LARGE" => I18n.T("An attachment copy must be at most 20 MB.", "Копия вложения должна быть не больше 20 МБ."),
        "NOTHING_CHANGED" => I18n.T("There are no changes to save.", "Нет изменений для сохранения."),
        "SAVE_FAILED" => I18n.T("The table could not be saved. Check the free space and try again.", "Не удалось сохранить стол. Проверьте свободное место и повторите попытку."),
        "DECIDE_FIRST" => I18n.T("The table has no decision yet: decide first.", "У стола ещё нет решения: сначала примите его."),
        "NOBODY" => I18n.T("Nobody sits at the table yet.", "За столом пока никого нет."),
        "NO_MEMBER" => I18n.T("There is no such member.", "Такого участника нет."),
        "EMPTY" or "EMPTY_DECISION" => I18n.T("The text is empty.", "Пустой текст."),
        _ when status == 403 => I18n.T("The server did not accept the tray's key. Restart MCP.", "Сервер не принял ключ трея. Перезапустите MCP."),
        _ => I18n.Format("The server answered: {0}", "Сервер ответил: {0}", code.Length > 0 ? code : status.ToString()),
    };
}

internal sealed record CollabMember(string Handle, string Name, string Model, string Status, string State, string Ready, string Brief,
    int ApproxTokens, string Checkpoint, string JoinedAt)
{
    // A measured zero is different from old tables with no statistics at all.
    public int? EstTokens { get; init; }
    public int Calls { get; init; }
    public int ToolCalls { get; init; }
    public int Chars { get; init; }
    public int CollabInChars { get; init; }
    public int CollabOutChars { get; init; }
    public int ToolsInChars { get; init; }
    public int ToolsOutChars { get; init; }
    public int UniqueChars { get; init; }
    public int CollabChars => (int)Math.Min(int.MaxValue, (long)CollabInChars + CollabOutChars);
    public int ToolsChars => (int)Math.Min(int.MaxValue, (long)ToolsInChars + ToolsOutChars);
    public bool HasUsageData => EstTokens.HasValue || ApproxTokens > 0 || Chars > 0;
    public bool IsLegacyEstimate => HasUsageData && !EstTokens.HasValue;
    public bool IsPartialEstimate { get; init; }
    public bool HasCallData { get; init; }
    public bool HasToolCallData { get; init; }
    public bool HasCharData { get; init; }
    public bool HasBreakdown { get; init; }
    public bool HasUniqueChars { get; init; }
    public string LastCallAt { get; init; } = "";
    public int QuietSec { get; init; }
    /// <summary>An agent of an earlier round of a reopened table: kept for the record, no longer at the table.</summary>
    public bool Retired { get; init; }
    // Re-evaluate elapsed time on paint/export even when the parsed file stays in the cache.
    internal DateTimeOffset? ActivityAt { get; init; }
    internal int QuietAfterSec { get; init; }
    public int SilenceSeconds => ActivityAt is DateTimeOffset at
        ? (int)Math.Clamp((DateTimeOffset.UtcNow - at).TotalSeconds, 0d, int.MaxValue)
        : QuietSec;
    public string DisplayState => QuietAfterSec > 0 && SilenceSeconds >= QuietAfterSec ? "quiet" : State;
}
internal sealed record CollabPost(int Seq, string Ts, string From, string Type, string Text, string To, string Task, string Option, int ReplyTo);
internal sealed record CollabIdea(string Author, string Text, bool Late, string At);
internal sealed record CollabOption(string Id, string Author, string Label, string Text);
internal sealed record CollabDecision(string Id, string By, string Option, string Label, string Text);
internal sealed record CollabTaskNote(string By, string Text, string At);
internal sealed record CollabTask(string Id, string Title, string Detail, string Status, string Owner, string[] Files, string[] Deps,
    string Progress, string Result)
{
    public List<CollabTaskNote> Notes { get; init; } = new();
    public bool Early { get; init; }
    public string HandoffFrom { get; init; } = "";
}

/// <summary>One table as the tray sees it: parsed from the server's table file or from GET /local/collab/state.</summary>
internal sealed class CollabTable
{
    public string Id = "", Code = "", Title = "", Task = "", Scenario = "full", IdeasMode = "brief", Phase = "gather", Status = "open";
    public string Summary = "", JoinPrompt = "", CreatedAt = "", UpdatedAt = "", ClosedBy = "", ReopenedAt = "";
    public int Round = 1, MaxRounds = 2, RoundStartSeq, SummarySeq, PostsCount, ReopenCount;
    public string ClosedAt = "";
    public int TaskRev = 1;
    public List<CollabAttachment> Attachments = new();
    public List<(int Rev, string At, string Text)> TaskHistory = new();
    public string TaskDisplay => Describe(Task, Attachments);
    static string Describe(string text, List<CollabAttachment> files) => files.Count == 0 ? text.Trim()
        : (text.Trim() + "\n" + I18n.T("Attachments: ", "Вложения: ") + string.Join(" · ", files.Select(a => a.Name))).Trim();
    public int? Expected, BudgetPosts, BudgetMinutes;
    public bool Paused, BudgetHit, Revealed, Decided, PendingOwner, KeepForever;
    public List<string> Phases = new(), WaitingFor = new(), PendingOptions = new();
    public List<CollabMember> Members = new();
    public List<CollabPost> Posts = new();
    public List<CollabIdea> Ideas = new();
    public List<CollabOption> Options = new();
    public HashSet<string> Voted = new(StringComparer.Ordinal);
    public List<CollabDecision> Decisions = new();
    public List<CollabTask> Tasks = new();
    public List<(string Key, string Text, string By)> Notes = new();

    public bool IsOpen => Status != "closed";
    public bool IsSplit => Scenario == "split";
    public IEnumerable<CollabMember> Active => Members.Where(m => m.Status == "active");
    public CollabMember? Lead => Active.OrderBy(m => m.JoinedAt, StringComparer.Ordinal).FirstOrDefault();
    public bool HasUsageData => Members.Any(m => m.HasUsageData);
    public bool HasPartialUsage => HasUsageData && Members.Any(m => !m.HasUsageData || m.IsPartialEstimate);
    public int ApproxTokens => (int)Math.Min(int.MaxValue, Members.Sum(m => (long)m.ApproxTokens));
    public string PhaseLabel => CollabMode.PhaseName(Phase)
        + (Phase == "discuss" ? I18n.Format(" · round {0} of {1}", " · раунд {0} из {1}", Round, MaxRounds) : "");

    static string S(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v)
        ? v.ValueKind switch { JsonValueKind.String => v.GetString() ?? "", JsonValueKind.Number => v.ToString(), _ => "" } : "";
    static int I(JsonElement e, string k, int def = 0) => NI(e, k) ?? def;
    static int? NI(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;
    static bool B(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    static JsonElement P(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) ? v : default;
    static IEnumerable<JsonElement> Items(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray()
        : e.ValueKind == JsonValueKind.Object ? e.EnumerateObject().Select(p => p.Value) : Enumerable.Empty<JsonElement>();
    static string[] Strings(JsonElement e) => e.ValueKind == JsonValueKind.Array
        ? e.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
    static string Or(string v, string def) => v.Length > 0 ? v : def;

    // Optional counters are never inferred from absent, negative or malformed fields.
    static int? Counter(JsonElement obj, string key)
    {
        var value = P(obj, key);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var n) || n < 0) return null;
        return (int)Math.Min(int.MaxValue, n);
    }

    // Files store tenths. Round non-negative estimates the same way as the server, not like integer counters.
    static int? TokenEstimate(JsonElement obj)
    {
        var value = P(obj, "estTokens");
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var estimate) || estimate < 0) return null;
        return (int)Math.Min(int.MaxValue, Math.Round(estimate, MidpointRounding.AwayFromZero));
    }

    static List<CollabAttachment> Files(JsonElement obj) => Items(P(obj, "attachments"))
        .Where(a => S(a, "id").Length > 0)
        .Select(a =>
        {
            var size = P(a, "size");
            long bytes = size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out long n) && n >= 0 ? n : 0;
            bool path = S(a, "kind") == "path";
            return new CollabAttachment(S(a, "id"), S(a, "name"), bytes, path ? "" : S(a, "mime"),
                path ? S(a, "path") : null, path && B(a, "dir"));
        }).ToList();

    /// <summary>Members come as an object keyed by seat (the file) or as an array (the owner route): both work.</summary>
    public static CollabTable Parse(JsonElement t)
    {
        var x = new CollabTable
        {
            Id = S(t, "id"), Code = S(t, "code"), Title = S(t, "title"), Task = S(t, "task"),
            ClosedAt = S(t, "closedAt"), KeepForever = B(t, "keepForever"), TaskRev = Math.Max(1, I(t, "taskRev", 1)), Attachments = Files(t),
            Scenario = Or(S(t, "scenario"), "full"), IdeasMode = Or(S(t, "ideasMode"), "brief"),
            Phase = Or(S(t, "phase"), "gather"), Status = Or(S(t, "status"), "open"),
            Summary = S(t, "summary"), JoinPrompt = S(t, "joinPrompt"), CreatedAt = S(t, "createdAt"),
            UpdatedAt = S(t, "updatedAt"), ClosedBy = S(t, "closedBy"), ReopenedAt = S(t, "reopenedAt"),
            Round = I(t, "round", 1), MaxRounds = I(t, "maxRounds", 2), RoundStartSeq = I(t, "roundStartSeq"),
            SummarySeq = I(t, "summarySeq"), PostsCount = I(t, "postsCount"),
            Expected = NI(t, "expected"), Paused = B(t, "paused"), BudgetHit = B(t, "budgetHit"), Revealed = B(t, "revealed"), Decided = B(t, "decided"),
        };
        if (S(t, "mode") == "split") x.Scenario = "split";
        var budget = P(t, "budget");
        x.BudgetPosts = NI(budget, "maxPosts"); x.BudgetMinutes = NI(budget, "maxMinutes");
        x.ReopenCount = Items(P(t, "reopens")).Count();
        foreach (var version in Items(P(t, "taskHistory")))
        {
            int rev = I(version, "rev");
            if (rev > 0 && rev < x.TaskRev)
                x.TaskHistory.Add((rev, S(version, "at"), Describe(S(version, "task"), Files(version))));
        }
        foreach (var m in Items(P(t, "members")))
        {
            var stats = P(m, "stats");
            var est = TokenEstimate(stats) ?? TokenEstimate(m);
            var oldEstimate = Counter(m, "approxTokens");
            var chars = Counter(stats, "chars");
            var calls = Counter(stats, "calls");
            var toolCalls = Counter(stats, "toolCalls");
            var ci = Counter(stats, "collabInChars"); var co = Counter(stats, "collabOutChars");
            var ti = Counter(stats, "toolsInChars"); var to = Counter(stats, "toolsOutChars");
            var unique = Counter(stats, "uniqueChars");
            bool breakdown = ci.HasValue && co.HasValue && ti.HasValue && to.HasValue;
            if (!chars.HasValue && breakdown)
                chars = (int)Math.Min(int.MaxValue,
                    (long)ci.GetValueOrDefault() + co.GetValueOrDefault() + ti.GetValueOrDefault() + to.GetValueOrDefault());
            // Prefer the server estimate, including zero. Only pre-upgrade snapshots need the old chars/4 approximation.
            int approx = est
                ?? (oldEstimate is > 0 ? oldEstimate.Value
                    : chars is > 0 ? Math.Max(1, (int)Math.Round(chars.Value / 4m, MidpointRounding.AwayFromZero))
                    : 0);
            x.Members.Add(new(S(m, "handle"), S(m, "name"), S(m, "model"), Or(S(m, "status"), "active"), S(m, "state"), S(m, "ready"),
                S(m, "brief"), approx, S(m, "checkpoint"), S(m, "joinedAt"))
            {
                EstTokens = est, Chars = chars ?? 0, Calls = calls ?? 0, ToolCalls = toolCalls ?? 0,
                HasCharData = chars.HasValue, HasCallData = calls.HasValue, HasToolCallData = toolCalls.HasValue,
                IsPartialEstimate = B(stats, "estPartial"),
                CollabInChars = ci ?? 0, CollabOutChars = co ?? 0, ToolsInChars = ti ?? 0, ToolsOutChars = to ?? 0,
                UniqueChars = unique ?? 0, HasUniqueChars = unique.HasValue, HasBreakdown = breakdown,
                LastCallAt = Or(S(m, "lastCallAt"), S(m, "lastSeenAt")), QuietSec = Counter(m, "quietSec") ?? 0,
                Retired = B(m, "retired"),
            });
        }
        x.Members.Sort((a, b) => string.CompareOrdinal(a.JoinedAt, b.JoinedAt));
        foreach (var p in Items(P(t, "posts")))
            x.Posts.Add(new(I(p, "seq"), S(p, "ts"), S(p, "from"), S(p, "type"), S(p, "text"), S(p, "to"), S(p, "task"), S(p, "option"), I(p, "replyTo")));
        var ideas = P(t, "ideas");
        if (ideas.ValueKind == JsonValueKind.Object)
            foreach (var kv in ideas.EnumerateObject()) x.Ideas.Add(new(kv.Name, S(kv.Value, "text"), B(kv.Value, "late"), S(kv.Value, "at")));
        x.Ideas.Sort((a, b) => string.CompareOrdinal(a.At, b.At));
        foreach (var o in Items(P(t, "options"))) x.Options.Add(new(S(o, "id"), S(o, "author"), S(o, "label"), S(o, "text")));
        var votes = P(t, "votes");
        if (votes.ValueKind == JsonValueKind.Object)
            foreach (var kv in votes.EnumerateObject())
                if (kv.Value.ValueKind == JsonValueKind.Array) x.Voted.Add(kv.Name);
        var pending = P(t, "pendingOwner");
        x.PendingOwner = pending.ValueKind == JsonValueKind.Object;
        if (x.PendingOwner) x.PendingOptions = Strings(P(pending, "options")).ToList();
        foreach (var d in Items(P(t, "decisions"))) x.Decisions.Add(new(S(d, "id"), S(d, "by"), S(d, "option"), S(d, "label"), S(d, "text")));
        foreach (var k in Items(P(t, "tasks")))
            x.Tasks.Add(new(S(k, "id"), S(k, "title"), S(k, "detail"), S(k, "status"), S(k, "owner"),
                Strings(P(k, "files")), Strings(P(k, "deps")), S(k, "progress"), S(k, "result"))
            {
                Early = B(k, "early"), HandoffFrom = S(k, "handoffFrom"),
                Notes = Items(P(k, "notes")).Where(n => n.ValueKind == JsonValueKind.Object && S(n, "text").Length > 0)
                    .Select(n => new CollabTaskNote(S(n, "by"), S(n, "text"), S(n, "at"))).ToList(),
            });
        var notes = P(t, "notes");
        if (notes.ValueKind == JsonValueKind.Object) foreach (var kv in notes.EnumerateObject()) x.Notes.Add((kv.Name, S(kv.Value, "text"), S(kv.Value, "by")));
        var phases = Strings(P(t, "phases"));
        x.Phases = phases.Length > 0 ? phases.ToList() : PhasesOf(x.Scenario, x.IdeasMode);
        var wf = P(t, "waitingFor");
        x.WaitingFor = wf.ValueKind == JsonValueKind.Array ? Strings(wf).ToList() : x.ComputeWaitingFor();
        // File snapshots omit the derived state returned by the owner view. Mirror its work predicate.
        if (x.IsOpen && P(t, "members").ValueKind == JsonValueKind.Object)
        {
            int quietAfter = Counter(t, "quietAfterSec") ?? 600;
            for (int i = 0; i < x.Members.Count; i++)
            {
                var member = x.Members[i];
                if (member.Status != "active" || member.State is "waiting" or "done" or "quiet") continue;
                if (!x.WaitingFor.Contains("@" + member.Handle) && !x.Tasks.Any(k => k.Status == "claimed" && k.Owner == member.Handle)) continue;
                if (DateTimeOffset.TryParse(member.LastCallAt, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var at) && at > DateTimeOffset.UnixEpoch)
                    x.Members[i] = member with { ActivityAt = at, QuietAfterSec = quietAfter > 0 ? quietAfter : 600 };
            }
        }
        if (x.JoinPrompt.Length == 0) x.JoinPrompt = JoinPromptFor(x);
        return x;
    }

    public static List<string> PhasesOf(string scenario, string ideasMode)
    {
        string[] list = scenario switch
        {
            "discuss" => new[] { "gather", "ideas", "discuss", "decide", "wrapup" },
            "work" => new[] { "gather", "plan", "work", "wrapup" },
            "split" => new[] { "gather", "split", "work", "wrapup" },
            _ => new[] { "gather", "ideas", "discuss", "decide", "plan", "work", "wrapup" },
        };
        return list.Where(p => p != "ideas" || ideasMode != "skip").ToList();
    }

    public static string JoinPromptFor(CollabTable t) => I18n.Format(
        "Collaboration mode «{0}», table #{1}: join the table with the collab tool, pass the task you were given and follow the table's rules.",
        "Режим совместной работы «{0}», стол #{1}: подключись к столу через инструмент collab, передай задачу, которую тебе дали, и следуй правилам стола.",
        CollabMode.ModeName(t.IsSplit), t.Code);

    static readonly HashSet<string> DiscussTypes = new(StringComparer.Ordinal) { "critique", "question", "answer", "proposal", "agree", "info", "idea" };

    /// <summary>Whom the table waits for, the way the server counts it (used when the state came from the file).</summary>
    public List<string> ComputeWaitingFor()
    {
        if (!IsOpen) return new();
        var act = Active.ToList();
        int joined = Members.Count(m => !m.Retired);
        List<string> At(IEnumerable<CollabMember> l) => l.Select(m => "@" + m.Handle).ToList();
        bool Spoke(CollabMember m) => m.Ready == "discuss" || Posts.Any(p => p.Seq > RoundStartSeq && p.From == m.Handle && DiscussTypes.Contains(p.Type));
        bool HasPart(CollabMember m) => Tasks.Any(k => k.Owner == m.Handle && k.Status == "claimed");
        switch (Phase)
        {
            case "gather":
            {
                int need = Math.Max(2, Expected ?? 2) - joined;
                if (need > 0) return new() { need == 1 ? I18n.T("one more member", "ещё одного участника")
                    : I18n.Format("{0} more members", "ещё {0} участников", need) };
                return act.Count < 2 ? new() { I18n.T("a second active member", "второй активный участник") } : new();
            }
            case "ideas":
            {
                if (IdeasMode == "lead")
                {
                    var lead = Lead;
                    return lead != null && !Ideas.Any(i => i.Author == lead.Handle) ? new() { "@" + lead.Handle } : new();
                }
                var l = At(act.Where(m => !Ideas.Any(i => i.Author == m.Handle)));
                if (Expected is int e && joined < e) l.Add(I18n.Format("{0} not joined yet", "не подключились ещё {0}", e - joined));
                return l;
            }
            case "discuss": return At(act.Where(m => !Spoke(m)));
            case "decide":
                return PendingOwner ? new() { I18n.T("the owner", "владелец") }
                    : Options.Count == 0 ? new() { I18n.T("an option (proposal)", "вариант (proposal)") }
                    : At(act.Where(m => !Voted.Contains(m.Handle)));
            case "plan": return Tasks.Any(k => k.Status != "dropped") ? At(act.Where(m => m.Ready != "plan")) : new() { I18n.T("subtasks", "подзадачи") };
            case "split":
                return !Tasks.Any(k => k.Status != "dropped") ? new() { I18n.T("parts of the task", "части задачи") }
                    : At(act.Where(m => m.Ready != "split" || !HasPart(m)));
            case "work": return Tasks.Where(k => k.Status is not ("done" or "dropped")).Select(k => k.Id + (k.Owner.Length > 0 ? " @" + k.Owner : "")).ToList();
            case "wrapup": return SummarySeq > 0 ? At(act.Where(m => m.Ready != "wrapup")) : new() { I18n.T("a summary", "итог") };
            default: return new();
        }
    }

    /// <summary>Whether the members came with noticeably different tasks (the owner should look).</summary>
    public bool BriefsDiffer
    {
        get
        {
            static string Norm(string s) => new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).Take(160).ToArray());
            var briefs = Members.Where(m => m.Brief.Length > 0).Select(m => Norm(m.Brief)).Distinct().ToList();
            if (briefs.Count < 2) return false;
            // The same task with a role added on top is not "different": compare the shorter one as a prefix.
            for (int i = 0; i < briefs.Count; i++)
                for (int j = i + 1; j < briefs.Count; j++)
                {
                    string a = briefs[i], b = briefs[j];
                    int n = Math.Min(Math.Min(a.Length, b.Length), 60);
                    if (n == 0 || a[..n] != b[..n]) return true;
                }
            return false;
        }
    }

    public string ToMarkdown()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"# {I18n.T("Table", "Стол")} #{Code} — {Title}");
        sb.AppendLine();
        sb.AppendLine($"- {I18n.T("Mode", "Режим")}: {CollabMode.ModeName(IsSplit)} ({CollabMode.ScenarioName(Scenario)})");
        sb.AppendLine($"- {I18n.T("Phase", "Фаза")}: {PhaseLabel}");
        if (ReopenCount > 0) sb.AppendLine($"- {I18n.T("Reopened", "Открыт заново")}: {ReopenCount}");
        if (TaskDisplay.Length > 0) sb.AppendLine($"- {I18n.T("Task from the owner", "Задача от владельца")} v{TaskRev}: {TaskDisplay}");
        sb.AppendLine();
        sb.AppendLine("## " + I18n.T("Members", "Участники"));
        sb.AppendLine();
        sb.AppendLine("> " + CollabMode.UsageDisclaimer);
        if (HasPartialUsage) sb.AppendLine("> " + I18n.T("Usage is incomplete for one or more members.",
            "Данные о расходе есть не у всех участников или охватывают не весь обмен."));
        sb.AppendLine();
        foreach (var m in Members)
            sb.AppendLine(
                $"- @{m.Handle}{(m.Model.Length > 0 ? " (" + m.Model + ")" : "")} — {CollabMode.MemberStateName(m)}, {CollabMode.UsageMetrics(m)}: {m.Brief.Replace("\n", " ")}");
        if (Decisions.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## " + I18n.T("Decisions", "Решения"));
            foreach (var d in Decisions) sb.AppendLine($"- {d.Id}: {d.Text.Replace("\n", " ")}");
        }
        if (Tasks.Count > 0)
        {
            sb.AppendLine(); sb.AppendLine("## " + (IsSplit ? I18n.T("Parts", "Части") : I18n.T("Subtasks", "Подзадачи")));
            foreach (var k in Tasks)
            {
                var state = CollabMode.TaskStatusName(k.Status) + (k.Owner.Length > 0 ? " @" + k.Owner : "");
                if (k.Early) state += I18n.T(", early start", ", начата заранее");
                if (k.HandoffFrom.Length > 0) state += I18n.T(", handed off by @", ", передал @") + k.HandoffFrom;
                sb.AppendLine($"- {k.Id} [{state}] {k.Title}{(k.Result.Length > 0 ? " — " + k.Result.Replace("\n", " ") : "")}");
                foreach (var n in k.Notes) sb.AppendLine($"  - @{n.By}: {n.Text.Replace("\n", " ")}");
            }
        }
        if (Notes.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## " + I18n.T("Notes", "Заметки"));
            foreach (var n in Notes) sb.AppendLine($"- **{n.Key}** (@{n.By}): {n.Text.Replace("\n", " ")}");
        }
        if (Summary.Length > 0) { sb.AppendLine(); sb.AppendLine("## " + I18n.T("Summary", "Итог")); sb.AppendLine(Summary); }
        sb.AppendLine(); sb.AppendLine("## " + I18n.T("Feed", "Лента"));
        foreach (var p in Posts)
        {
            string who = p.From == "owner" ? I18n.T("Owner", "Владелец") : p.From == "system" ? I18n.T("Table", "Стол") : "@" + p.From;
            sb.AppendLine(
                $"- #{p.Seq} {(p.Ts.Length >= 16 ? p.Ts.Substring(11, 5) : "")} **{who}** [{CollabMode.TypeName(p.Type)}]{(p.To.Length > 0 ? " → @" + p.To : "")}{(p.ReplyTo > 0 ? " ↩ #" + p.ReplyTo : "")}: {p.Text.Replace("\n", " ")}");
        }
        return sb.ToString();
    }
}

internal static class CollabStore
{
    static readonly object Gate = new();
    static readonly Dictionary<string, (DateTime Stamp, long Size, CollabTable? Table)> Cache = new(StringComparer.OrdinalIgnoreCase);

    internal static string Dir(string logDir) =>
        Path.Combine(string.IsNullOrWhiteSpace(logDir) ? Path.Combine(AppContext.BaseDirectory, "logs") : logDir, "collab");

    /// <summary>The open table the tray shows: the most recently updated one, or null.</summary>
    internal static CollabTable? LatestOpen(string logDir) =>
        All(logDir).Where(t => t.IsOpen).OrderByDescending(t => t.UpdatedAt, StringComparer.Ordinal).FirstOrDefault();

    internal static List<CollabTable> All(string logDir)
    {
        var list = new List<CollabTable>();
        try
        {
            var dir = new DirectoryInfo(Dir(logDir));
            if (!dir.Exists) return list;
            foreach (var f in dir.GetFiles("t_*.json"))
            {
                var t = Load(f);
                if (t != null) list.Add(t);
            }
        }
        catch { }
        return list;
    }

    internal static CollabTable? Find(string logDir, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var f = new FileInfo(Path.Combine(Dir(logDir), id + ".json"));
        return Load(f);
    }

    // Parsed once per change of the file: the server rewrites it (tmp + rename) on every event at the table.
    static CollabTable? Load(FileInfo f)
    {
        try
        {
            f.Refresh();
            if (!f.Exists || f.Length > 16_000_000) return null;
            lock (Gate) if (Cache.TryGetValue(f.FullName, out var c) && c.Stamp == f.LastWriteTimeUtc && c.Size == f.Length) return c.Table;
            CollabTable? table;
            using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var doc = JsonDocument.Parse(s))
                table = CollabTable.Parse(doc.RootElement);
            lock (Gate) Cache[f.FullName] = (f.LastWriteTimeUtc, f.Length, table);
            return table;
        }
        catch { return null; }
    }
}

/// <summary>What the «New table» window hands to POST /local/collab/create.</summary>
internal sealed record CollabCreateRequest(string Mode, string Task, string Scenario, string IdeasMode, int? Expected, int MaxRounds,
    int? MaxPosts, int? MaxMinutes, object[]? Attachments = null)
{
    public object ToBody() => new
    {
        mode = Mode, title = TitleFrom(Task), task = Task, scenario = Mode == "split" ? "split" : Scenario, ideasMode = IdeasMode,
        expected = Expected, maxRounds = MaxRounds, budget = new { maxPosts = MaxPosts, maxMinutes = MaxMinutes },
        attachments = Attachments ?? Array.Empty<object>(),
    };
    static string TitleFrom(string task)
    {
        string first = task.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        if (first.Length <= 80) return first;
        int end = char.IsHighSurrogate(first[78]) ? 78 : 79;
        return first[..end] + "…";
    }
}

internal sealed partial class TrayContext
{
    // The owner's actions at the table: loopback + the control secret, like /local/owner-message.
    internal async Task<(bool Ok, string Error, string Body)> CollabCallAsync(string route, object body)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{_cfg.Port}/local/collab/{route}");
            if (!string.IsNullOrEmpty(_cfg.ControlSecret)) req.Headers.Add("X-ZeroIDE-Control", _cfg.ControlSecret);
            req.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            using var res = await _http.SendAsync(req);
            string text = await res.Content.ReadAsStringAsync();
            Log($"collab {route}: {(int)res.StatusCode}");
            if (res.IsSuccessStatusCode) return (true, "", text);
            string err = "";
            try
            {
                using var d = JsonDocument.Parse(text);
                err = d.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
            }
            catch { }
            return (false, CollabMode.ErrorText(err, (int)res.StatusCode), text);
        }
        catch (Exception ex)
        {
            Log("collab " + route + " error: " + ex.Message);
            return (false, I18n.T("MCP does not answer. Turn MCP on and try again.", "MCP не отвечает. Включите MCP и повторите."), "");
        }
    }

    /// <summary>Creates a table; returns its id and the phrase for the chats.</summary>
    internal async Task<(string Id, string Prompt, string Error)> CollabCreateAsync(CollabCreateRequest r)
    {
        var (ok, err, body) = await CollabCallAsync("create", r.ToBody());
        if (!ok) return ("", "", err);
        try
        {
            using var d = JsonDocument.Parse(body);
            string id = d.RootElement.GetProperty("table").GetProperty("id").GetString() ?? "";
            string prompt = d.RootElement.TryGetProperty("joinPrompt", out var jp) ? jp.GetString() ?? "" : "";
            return (id, prompt, "");
        }
        catch { return ("", "", I18n.T("The server's answer could not be read.", "Не удалось прочитать ответ сервера.")); }
    }

    internal CollabTable? CollabOpenTable() => CollabSwitch.Enabled ? CollabStore.LatestOpen(_cfg.LogDir) : null;

    // «New table» from the tray header: the window, then the phrase in the clipboard and the panel in table mode.
    internal void OpenCollabNewTable()
    {
        using var dlg = new CollabNewTableDialog(this);
        var choice = dlg.ShowDialog();
        if (choice == DialogResult.Retry) { OpenCollabHistory(); return; }
        if (choice != DialogResult.OK) return;
        // The dialog posts once, remaining editable on failure. Do not create a second table here.
        CopyCollabPhrase(dlg.JoinPhrase);
        ShowTrayPopup("panel");
    }

    internal void OpenCollabHistory() => CollabHistoryWindow.ShowFor(this);

    internal void OpenCollabWindow(string tableId)
    {
        var f = Application.OpenForms.OfType<CollabTableWindow>().FirstOrDefault(w => !w.IsDisposed);
        if (f != null) { f.ShowTable(tableId); f.Activate(); return; }
        new CollabTableWindow(this, tableId).Show();
    }

    // Asks first, from the tray rather than the panel (a modal window would close the panel under it).
    internal async void CollabConfirmAndRun(string tableId, string question, string title, string route, object body, bool reopenPanel = true)
    {
        if (MessageBox.Show(question, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        var (ok, err, _) = await CollabCallAsync(route, body);
        if (!ok) MessageBox.Show(err, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        if (reopenPanel) ShowTrayPopup("panel");
    }

    // The owner's own decision when the agents are stuck (a tie): free text, optionally on top of an option.
    internal async void CollabDecideOwn(string tableId)
    {
        using var dlg = new CollabInputDialog(I18n.T("Your decision", "Ваше решение"),
            I18n.T("The table takes it as the decision and goes on.", "Стол примет его как решение и продолжит работу."),
            I18n.T("Decide", "Принять решение"));
        if (dlg.ShowDialog() != DialogResult.OK || dlg.Value.Length == 0) return;
        var (ok, err, _) = await CollabCallAsync("decide", new { table = tableId, text = dlg.Value });
        if (!ok) MessageBox.Show(err, I18n.T("Decision", "Решение"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        ShowTrayPopup("panel");
    }

    // From /local/status: a tie at an open table blinks the tray icon and shows a balloon, once per tie.
    readonly HashSet<string> _collabNotified = new(StringComparer.Ordinal);
    readonly HashSet<string> _collabSeenOpen = new(StringComparer.Ordinal);
    void CollabOnStatus(JsonElement collab)
    {
        if (!CollabSwitch.Enabled || !collab.TryGetProperty("tables", out var ts) || ts.ValueKind != JsonValueKind.Array) return;
        foreach (var t in ts.EnumerateArray())
        {
            string tableId = t.TryGetProperty("id", out var ident) ? ident.GetString() ?? "" : "";
            if (t.TryGetProperty("status", out var st) && st.ValueKind == JsonValueKind.String && st.GetString() == "closed")
            {
                // Only signal an actual open → closed transition, not the whole archive at startup.
                if (_collabSeenOpen.Remove(tableId))
                    Balloon(I18n.Format("Table #{0} closed", "Стол #{0} закрыт", t.TryGetProperty("code", out var cc) ? cc.GetString() ?? "" : ""),
                        I18n.T("Open Past tables in the tray to read the result or continue.", "Итог и продолжение доступны в трее в разделе «Прошлые столы»."));
                continue;
            }
            if (tableId.Length > 0) _collabSeenOpen.Add(tableId);
            if (!t.TryGetProperty("pendingOwner", out var po) || po.ValueKind != JsonValueKind.Object) continue;
            string key = (t.TryGetProperty("id", out var id) ? id.GetString() : "") + "|" + (po.TryGetProperty("at", out var at) ? at.GetString() : "");
            if (!_collabNotified.Add(key)) continue;
            string code = t.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "";
            TriggerBlink();
            Balloon(I18n.Format("Table #{0}: your decision", "Стол #{0}: нужно ваше решение", code),
                I18n.T("The agents could not agree. Open the panel and choose an option.", "Агенты не договорились. Откройте панель и выберите вариант."));
        }
    }
}
