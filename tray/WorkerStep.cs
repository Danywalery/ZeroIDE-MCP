using System.Text.Json;
using System.Text.Json.Nodes;

namespace ZeroIDE.Mcp;

// One model turn for an API worker. The MCP server runs the tool loop through its own permission
// pipeline; the tray only picks the service and model, applies pauses and limits, and keeps the key.
internal static partial class SwarmAdvisers
{
    static readonly SemaphoreSlim WorkerGate = new(3, 3);

    internal static async Task<string> StepAsync(string body, CancellationToken stop)
    {
        using var lease = AdviserSwitch.Lease(stop);
        if (lease == null) return Error(I18n.T("Subagents are off. The worker step was not run.", "Субагенты выключены. Шаг работника не выполнен."));
        bool entered = false;
        try
        {
            entered = await WorkerGate.WaitAsync(TimeSpan.FromSeconds(30), lease.Token);
            if (!entered) return Error(I18n.T("Too many worker steps at once.", "Слишком много одновременных шагов работников."));
            using var doc = JsonDocument.Parse(body);
            var r = doc.RootElement;
            string kind = r.TryGetProperty("taskType", out var tk) && tk.ValueKind == JsonValueKind.String && tk.GetString() is "quick" or "review" or "writing" ? tk.GetString()! : "review";
            string? wanted = r.TryGetProperty("modelId", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
            string? pinned = r.TryGetProperty("providerId", out var pi) && pi.ValueKind == JsonValueKind.String ? pi.GetString() : null;
            var messages = JsonNode.Parse(r.GetProperty("messages").GetRawText()) as JsonArray;
            var tools = JsonNode.Parse(r.GetProperty("tools").GetRawText()) as JsonArray;
            if (messages == null || tools == null || messages.Count is < 2 or > 600 || tools.Count is < 1 or > 16) return Error(I18n.T("Invalid worker step.", "Некорректный шаг работника."));
            var enabled = Load().Where(p => p.Enabled && p.Key.Length > 0 && (p.Lane == "all" || p.Lane == kind)).ToList();
            /* After the first turn the job stays on the same service: its history belongs to that model. */
            if (pinned != null) enabled = enabled.Where(p => Identity(p) == pinned).ToList();
            using var total = CancellationTokenSource.CreateLinkedTokenSource(lease.Token);
            total.CancelAfter(TimeSpan.FromSeconds(240));
            var ct = total.Token;
            var trail = new List<string>();
            int calls = 0;
            foreach (var p in enabled.OrderByDescending(p => p.Lane == kind))
            {
                ct.ThrowIfCancellationRequested();
                var id = Identity(p); int tries = 0;
                if (Paused.TryGetValue(id, out var until) && until > DateTime.UtcNow) { trail.Add(p.Name + I18n.T(": paused until ", ": пауза до ") + until.ToLocalTime().ToString("HH:mm:ss")); continue; }
                string[] ids = Approved(p);
                if (ids.Length == 0 && p.AutoCatalog)
                {
                    using var cds = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cds.CancelAfter(3500);
                    try { ids = await Models(p, cds.Token); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { trail.Add(p.Name + I18n.T(": catalog did not respond", ": каталог не ответил")); continue; }
                    catch (HttpRequestException) { trail.Add(p.Name + I18n.T(": catalog unavailable", ": каталог недоступен")); continue; }
                    catch (ProviderFault f) { trail.Add(p.Name + I18n.T(": catalog HTTP ", ": каталог HTTP ") + f.Status + Said(f)); continue; }
                }
                var queue = wanted == null ? Ranked(ids, kind) : ids.Contains(wanted, StringComparer.Ordinal) ? new[] { wanted } : Array.Empty<string>();
                foreach (var model in queue)
                {
                    var slot = id + "\n" + model;
                    if (Paused.TryGetValue(slot, out var busy) && busy > DateTime.UtcNow) { trail.Add(p.Name + " · " + model + I18n.T(": paused until ", ": пауза до ") + busy.ToLocalTime().ToString("HH:mm:ss")); continue; }
                    while (Starts.TryPeek(out var t) && DateTime.UtcNow - t >= TimeSpan.FromHours(1)) Starts.TryDequeue(out _);
                    int hourCap = HourlyCap;
                    if (hourCap > 0 && Starts.Count >= hourCap) return Error(I18n.T($"Shared limit reached: {hourCap} model answers per hour. Change it in Settings → Subagents.", $"Достигнут общий лимит: {hourCap} ответов моделей в час. Изменить: Настройки → Субагенты."));
                    var limitedBy = RateWait(p, DateTime.UtcNow);
                    if (limitedBy != null) { trail.Add(p.Name + ": " + limitedBy); break; }
                    if (calls >= MaxTries || tries >= 3) break;
                    calls++; tries++;
                    RateNote(p, DateTime.UtcNow);
                    try
                    {
                        Last = I18n.T("Worker: ", "Работник: ") + p.Name + " · " + model;
                        using var j = await Exchange(p, "chat/completions", new { model, messages, tools, tool_choice = "auto", stream = false }, ct);
                        var choice = j.RootElement.GetProperty("choices")[0];
                        var msg = choice.GetProperty("message");
                        if (msg.ValueKind != JsonValueKind.Object) return Error(I18n.T("The service returned an answer without a message.", "Сервис вернул ответ без сообщения."));
                        Starts.Enqueue(DateTime.UtcNow);
                        string? finish = choice.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String ? fr.GetString() : null;
                        return JsonSerializer.Serialize(new
                        {
                            ok = true,
                            provider = p.Name,
                            providerId = id,
                            model,
                            finish,
                            message = JsonNode.Parse(msg.GetRawText()),
                            selection = trail.Count > 0 ? I18n.T("switched: ", "переключение: ") + string.Join(", ", trail) : null
                        });
                    }
                    catch (ProviderFault f) when (f.Balance)
                    {
                        var maxWait = DateTime.MaxValue - DateTime.UtcNow - TimeSpan.FromHours(1);
                        Paused[id] = DateTime.UtcNow + (f.Wait > maxWait ? maxWait : f.Wait);
                        trail.Add(p.Name + I18n.T(": no funds or quota", ": нет средств или квоты") + Said(f));
                        break;
                    }
                    catch (ProviderFault f) when (f.Status is 429 or 503)
                    {
                        var maxWait = DateTime.MaxValue - DateTime.UtcNow - TimeSpan.FromHours(1);
                        Paused[slot] = DateTime.UtcNow + (f.Wait > maxWait ? maxWait : f.Wait);
                        trail.Add(p.Name + " · " + model + ": " + (f.Status == 429 ? I18n.T("temporary limit", "временный лимит") : I18n.T("model unavailable", "модель недоступна")) + Said(f));
                    }
                    catch (ProviderFault f) when (f.Status == 401) { Paused[id] = DateTime.UtcNow + TimeSpan.FromMinutes(10); trail.Add(p.Name + ": " + Why(f)); break; }
                    catch (ProviderFault f) when (Parked(f.Status) is TimeSpan hold) { Paused[slot] = DateTime.UtcNow + hold; trail.Add(p.Name + " · " + model + ": " + Why(f)); }
                    catch (ProviderFault f) { return Error(p.Name + " · " + model + ": " + Why(f) + I18n.T(". Check the service or model.", ". Проверьте сервис или модель.")); }
                }
                if (calls >= MaxTries) break;
            }
            return Error(trail.Count == 0 ? I18n.T("No suitable enabled model for the worker.", "Нет подходящей включённой модели для работника.") : I18n.T("No service available: ", "Нет доступного сервиса: ") + string.Join("; ", trail));
        }
        catch (OperationCanceledException) { return Error(AdviserSwitch.Enabled ? I18n.T("The step timed out. No automatic retry.", "Истекло время шага. Автоповтора нет.") : I18n.T("Subagents are off.", "Субагенты выключены.")); }
        catch (InvalidDataException e) { return Error(e.Message); }
        catch (HttpRequestException) { return Error(I18n.T("The connection to the service dropped. The step was not retried.", "Соединение с сервисом прервано. Шаг не повторён.")); }
        catch (KeyNotFoundException) { return Error(I18n.T("The service returned an answer without a message.", "Сервис вернул ответ без сообщения.")); }
        catch { return Error(I18n.T("Could not run the worker step. Keys and the service answer are not shown.", "Не удалось выполнить шаг работника. Ключи и ответ сервиса не выводятся.")); }
        finally { if (entered) WorkerGate.Release(); }
    }
}
