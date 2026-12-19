using ZeroIDE.Mcp.ConnectionsV2;

namespace ZeroIDE.Mcp;

// Anonymous usage statistics inside the tray: when the pulse runs, how the owner is told about it and how it is
// switched off. The rules of the pulse itself are in UsagePulse.cs; the description for people is docs/USAGE_STATS.md.
internal sealed partial class TrayContext
{
    internal const string UsageStatsNoticeId = "usage-stats";
    private UsagePulse? _usagePulse;
    private System.Windows.Forms.Timer? _usagePulseTimer, _usageNoticeTimer;
    private string _userMessageTitle = "";

    /// <summary>Title of a banner the app itself put up. Empty for agent messages: they keep their standard titles.</summary>
    internal string UserMessageTitle => string.IsNullOrEmpty(_userMessageText) ? "" : _userMessageTitle;

    /// <summary>Reports only when the owner's switch is on and the owner has been told (installer checkbox or the one-time notice).</summary>
    internal UsagePulse UsageStats => _usagePulse ??= new UsagePulse(
        AppContext.BaseDirectory.TrimEnd('\\', '/'), UsagePulse.ResolveEndpoint(Environment.GetEnvironmentVariable),
        () => UsageStatsAllowed, UsageConnectionKind, () => _cfg.Language, Log);

    /// <summary>False for a copy that never reports whatever the switch says (a development instance).</summary>
    internal bool UsageStatsCanSend => UsageStats.CanSend;

    /// <summary>The two things a pulse needs: the owner's switch is on, and the owner has been told about it.</summary>
    internal bool UsageStatsAllowed => _cfg.UsageStatsEnabled && _cfg.UsageStatsNoticeShown;

    /// <summary>How this PC is reachable, as one word from a short list. The address stays here: only the word is reported.</summary>
    internal string UsageConnectionKind()
    {
        try
        {
            if (!UniversalRuntime) return TunnelProfiles.Mode(_cfg);
            var active = _connections!.Active;
            return active.Ownership == ConnectionOwnership.Local ? "local" : UsagePulse.KindOf(active.Adapter, active.Endpoint);
        }
        catch { return "other"; }
    }

    /// <summary>Called once from the constructor of a real tray: never for previews, demos and tests.</summary>
    private void StartUsageStats()
    {
        try
        {
            var pulse = UsageStats;
            if (!pulse.CanSend) { Log("usage stats: this copy never reports (development instance)"); return; }
            // An upgrade or an installation made by a script never showed the installer checkbox: tell the owner once.
            if (_cfg.UsageStatsEnabled && !_cfg.UsageStatsNoticeShown)
            {
                _usageNoticeTimer = new System.Windows.Forms.Timer { Interval = 6000 };
                _usageNoticeTimer.Tick += (_, _) => { _usageNoticeTimer?.Stop(); ShowUsageStatsNoticeOnce(); };
                _usageNoticeTimer.Start();
            }
            // The first pulse goes out a couple of minutes after start. Then the timer looks every 20 minutes
            // whether a new UTC day has begun or an AI client has shown up.
            _usagePulseTimer = new System.Windows.Forms.Timer { Interval = Random.Shared.Next(90_000, 150_000) };
            _usagePulseTimer.Tick += async (_, _) =>
            {
                if (_usagePulseTimer != null) _usagePulseTimer.Interval = 20 * 60 * 1000;
                await pulse.TickAsync();
            };
            _usagePulseTimer.Start();
        }
        catch (Exception ex) { Log("usage stats: " + ex.Message); }
    }

    private void StopUsageStats()
    {
        try { _usagePulseTimer?.Stop(); _usagePulseTimer?.Dispose(); _usageNoticeTimer?.Stop(); _usageNoticeTimer?.Dispose(); } catch { }
        _usagePulseTimer = null; _usageNoticeTimer = null;
        _usagePulse?.Dispose();
    }

    /// <summary>The poll loop saw new tool calls: an AI client is working through this PC today.</summary>
    private void NoteUsageActivity()
    {
        if (_usagePulse == null || _usagePulseTimer == null || !_usagePulse.NoteAgentActivity()) return;
        // The first tool call of the day: say "use" within a minute instead of waiting for the next look.
        _usagePulseTimer.Stop(); _usagePulseTimer.Interval = 45_000; _usagePulseTimer.Start();
    }

    /// <summary>Decides whether the owner still has to be told and records that it is being done now: the pulse is held
    /// for a day, so there is time to switch it off before anything is sent. Returns the notice, or null when there is nothing to say.</summary>
    internal (string Title, string Text)? TakeUsageStatsNotice()
    {
        if (_cfg.UsageStatsNoticeShown || !_cfg.UsageStatsEnabled) return null;
        UsageStats.Defer(TimeSpan.FromHours(24));
        _cfg.UsageStatsNoticeShown = true;
        SaveConfig();
        return (I18n.T("Anonymous statistics", "Анонимная статистика"), I18n.T(
            "Starting tomorrow, ZeroIDE MCP reports once a day that it is in use: app and Windows version, language, country from Windows settings. No identifiers, no file names or commands; IP addresses are not stored. To switch it off: Settings → About.",
            "С завтрашнего дня ZeroIDE MCP раз в сутки сообщает, что им пользуются: версия приложения и Windows, язык, страна из настроек Windows. Без идентификаторов, имён файлов и команд; IP-адреса не сохраняются. Выключить: Настройки → О программе."));
    }

    private void ShowUsageStatsNoticeOnce()
    {
        try
        {
            if (TakeUsageStatsNotice() is not { } notice) return;
            ShowAppNotice(UsageStatsNoticeId, notice.Title, notice.Text, MessageLink.TryCreate("url", UsagePulse.DocsUrl, false));
            Log("usage stats: the owner has been told; nothing is sent during the next 24 hours");
        }
        catch (Exception ex) { Log("usage stats notice: " + ex.Message); }
    }

    /// <summary>A banner from the app itself: the same place in the panel as an agent message, but with its own title,
    /// and it is not forwarded to Telegram.</summary>
    internal void ShowAppNotice(string id, string title, string text, MessageLink? link)
    {
        _userMessageText = text;
        _userMessageKind = "request";
        _userMessageId = id;
        _userMessageAgent = "";
        _userMessageLink = link;
        _userMessageTitle = title;
        Balloon(title, text);
    }

    public void SetUsageStatsEnabledFromUi(bool on)
    {
        _cfg.UsageStatsEnabled = on;
        // Flipping the switch by hand is the owner's own decision: no separate notice and no waiting day after it.
        _cfg.UsageStatsNoticeShown = true;
        SaveConfig();
        if (on) _usagePulse?.Defer(TimeSpan.Zero);
        if (_userMessageId == UsageStatsNoticeId && !string.IsNullOrEmpty(_userMessageText)) ClearUserMessage();
        Log("usage stats: switched " + (on ? "on" : "off") + " in Settings");
    }

    public void ShowUsageStatsDetailsFromUi(IWin32Window? owner)
    {
        try
        {
            using var dialog = new UsageStatsDialog(UsageStats.PreviewText(), _cfg.UsageStatsEnabled);
            dialog.ShowDialog(owner);
        }
        catch (Exception ex) { Log("usage stats window: " + ex.Message); }
    }
}

/// <summary>"What exactly is sent": the two requests as they would go out right now, and what each field means.</summary>
internal sealed class UsageStatsDialog : ConnectionDialogBase
{
    public string ShownText { get; }

    public UsageStatsDialog(string requests, bool enabled) : base(I18n.T("Anonymous statistics", "Анонимная статистика"), 640)
    {
        ShownText = requests;
        Explanation(I18n.T(
            "Once a day ZeroIDE MCP tells its author that the app is in use. Below are the two requests exactly as they would be sent right now. The first one goes out when the app is running, the second one when an AI client has called at least one tool that day.",
            "Раз в сутки ZeroIDE MCP сообщает автору, что приложением пользуются. Ниже два запроса в точности так, как они ушли бы прямо сейчас. Первый отправляется, когда приложение запущено, второй: когда ИИ-клиент в этот день вызвал хотя бы один инструмент."), 84);
        Body.Controls.Add(new TextBox
        {
            Text = requests,
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            TabStop = false,
            Width = 590,
            Height = 150,
            Font = Theme.FontMono(9),
            BackColor = Color.FromArgb(32, 36, 47),
            ForeColor = ForeColor,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 0, 14),
        });
        Explanation(I18n.T(
            "k: kind of signal. v: app version. os: Windows version. lang: interface language. region: country from Windows settings. woi: the week the app was installed. mode: how this PC is connected. w, m, new: whether this is the first signal this week, this month, ever.",
            "k: вид сигнала. v: версия приложения. os: версия Windows. lang: язык интерфейса. region: страна из настроек Windows. woi: неделя установки. mode: способ подключения. w, m, new: первый ли это сигнал за неделю, за месяц, за всё время."), 84);
        Explanation(I18n.T(
            "Nothing else is sent: no computer or user name, no identifiers, no paths, commands or addresses. The server does not store IP addresses.",
            "Больше ничего не отправляется: ни имени компьютера или пользователя, ни идентификаторов, ни путей, команд и адресов. Сервер не сохраняет IP-адреса."), 46);
        Explanation(enabled
            ? I18n.T("Statistics are on. To switch them off: Settings → About.", "Сейчас статистика включена. Выключить: Настройки → О программе.")
            : I18n.T("Statistics are off: nothing is sent.", "Сейчас статистика выключена: ничего не отправляется."), 26);
        var buttons = Actions();
        buttons.Controls.Add(new ConnectionDialogButton(I18n.T("Read more", "Подробнее"), () => DesktopLauncher.OpenUrl(UsagePulse.DocsUrl), true, 150));
        buttons.Controls.Add(new ConnectionDialogButton(I18n.T("Copy", "Скопировать"), () => { try { Copy(requests); } catch { } }, false, 150));
        buttons.Controls.Add(new ConnectionDialogButton(I18n.T("Close", "Закрыть"), Close, false, 150));
    }
}
