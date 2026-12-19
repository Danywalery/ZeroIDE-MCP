namespace ZeroIDE.Mcp;

// Table window: shared drawing helpers (buttons, usage formatting, text wrapping, scrollbars, agent colors).
internal sealed partial class CollabTableWindow
{
    Color AgentColor(string handle)
    {
        if (_t != null)
        {
            for (int i = 0; i < _t.Members.Count; i++)
                if (string.Equals(_t.Members[i].Handle, handle, StringComparison.OrdinalIgnoreCase))
                    return AgentPalette[i % AgentPalette.Length];
        }
        uint s = 2166136261;
        foreach (char c in handle) s = unchecked((s ^ c) * 16777619);
        return AgentPalette[(int)(s % (uint)AgentPalette.Length)];
    }

    /// <summary>Avatar letters that tell members apart: the first letter, plus a second character when another member
    /// of this table starts with the same letter (agent0 → A0, agent1 → A1; claude/codex → CE/CX).</summary>
    internal string AvatarText(string handle)
    {
        if (string.IsNullOrEmpty(handle)) return "?";
        char first = char.ToUpperInvariant(handle[0]);
        bool clash = _t?.Members.Any(m => m.Handle.Length > 0 && !string.Equals(m.Handle, handle, StringComparison.OrdinalIgnoreCase)
            && char.ToUpperInvariant(m.Handle[0]) == first) ?? false;
        if (!clash || handle.Length < 2) return first.ToString();
        char second = char.ToUpperInvariant(handle[^1]);
        if (second == first) second = char.ToUpperInvariant(handle[1]);
        return first.ToString() + second;
    }

    bool Hover(RectangleF r) => r.Contains(_mouse);

    void Btn(Graphics g, RectangleF r, string text, ButtonKind kind, IconKind? icon, string tip, Action click, bool active = false)
    {
        CalmButton(g, r, text, active ? ButtonKind.Secondary : kind, icon, Hover(r), Theme.SmallStrong, active);
        _hits.Add((r, click));
        if (tip.Length > 0) _tips.Add((r, tip));
    }

    /// <summary>A button in the window's calm style (#GPXK v2), like the buttons of a browser AI chat: the main action is a light
    /// pill with dark text, the others a soft graphite fill (Subtle: no fill until hover). No frames, no glow, no gradients.</summary>
    static void CalmButton(Graphics g, RectangleF r, string text, ButtonKind kind, IconKind? icon, bool hover, Font font, bool active = false)
    {
        float radius = Math.Min(10f, r.Height / 2f);
        Color back, fore;
        switch (kind)
        {
            case ButtonKind.Primary or ButtonKind.Warning or ButtonKind.Success:
                back = hover ? Calm.AccentHover : Calm.Accent; fore = Color.White; break;
            case ButtonKind.DangerSolid:
                back = hover ? Theme.DangerText : Theme.Danger; fore = Color.White; break;
            case ButtonKind.Danger:
                back = hover ? Calm.Hover : Calm.Raised2; fore = Theme.DangerText; break;
            case ButtonKind.Subtle:
                back = hover ? Calm.Hover : Color.Empty; fore = hover ? Calm.Text1 : Calm.Text2; break;
            default:
                back = active ? (hover ? Calm.Pressed : Calm.Hover) : hover ? Calm.Hover : Calm.Raised2; fore = Calm.Text1; break;
        }
        if (back != Color.Empty) Theme.FillRound(g, r, radius, back);
        if (icon is IconKind ik)
        {
            float iw = 15f;
            float tw = string.IsNullOrEmpty(text) ? 0f : (float)Math.Ceiling(Theme.MeasureText(g, text, font).Width);
            float gap = tw > 0 ? 7f : 0f;
            float total = Math.Min(r.Width - 16, iw + gap + tw);
            float x0 = r.X + Math.Max(8, (r.Width - total) / 2f);
            Theme.DrawIcon(g, ik, new RectangleF(x0, r.Y + (r.Height - iw) / 2f, iw, iw), fore, 1.7f);
            if (tw > 0) Theme.DrawText(g, text, font, fore, new RectangleF(x0 + iw + gap, r.Y, Math.Max(0, r.Right - 8 - (x0 + iw + gap)), r.Height));
            return;
        }
        Theme.DrawText(g, text, font, fore, RectangleF.Inflate(r, -10, 0), StringAlignment.Center);
    }

    // ---------------------------------------------------------------- usage formatting helpers
    static string FormatTableUsageBadge(CollabTable t)
    {
        if (!t.HasUsageData) return I18n.T("MCP usage: no data", "Расход MCP: нет данных");
        string suffix = t.HasPartialUsage
            ? I18n.T(" · partial, excl. reasoning", " · частично, без рассужд.")
            : I18n.T(" · excl. reasoning", " · без рассужд.");
        return "≈" + TrayPopupForm.Tokens(t.ApproxTokens) + I18n.T(" tok. MCP", " ток. MCP") + suffix;
    }

    static string TableUsageTooltip(CollabTable t)
    {
        var lines = new List<string> { CollabMode.UsageDisclaimer };
        foreach (var m in t.Members) lines.Add("@" + m.Handle + ": " + CollabMode.UsageMetrics(m));
        return string.Join(Environment.NewLine, lines);
    }

    // ---------------------------------------------------------------- shared drawing / text helpers
    static void DrawScrollbar(Graphics g, RectangleF view, float scroll, float contentH, float viewH)
    {
        if (contentH <= viewH + 2) return;
        float track = Math.Max(20, view.Height - 16);
        float thumb = Math.Max(28, track * viewH / contentH);
        float ty = view.Y + 8 + (track - thumb) * Math.Clamp(scroll / Math.Max(1, contentH - viewH), 0f, 1f);
        Theme.FillRound(g, new RectangleF(view.Right - 6, ty, 3, thumb), 1.5f, Theme.BorderStrong);
    }

    // DPI-safe line height: strictly greater than Font.GetHeight(g) so GDI+ LineLimit never drops a line
    static float LineH(Graphics g, Font f, float pad = 3f) => (float)Math.Ceiling(f.GetHeight(g)) + pad;

    static string Hm(string ts) => DateTimeOffset.TryParse(ts, out var d) ? d.ToLocalTime().ToString("HH:mm") : "";

    static string FirstLine(string s)
    {
        string first = s.Replace("\r", "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
        return first.Length > 120 ? first[..119] + "…" : first;
    }

    static List<string> WrapMultiline(Graphics g, string text, Font f, float maxW)
    {
        var result = new List<string>();
        foreach (var para in text.Replace("\r", "").Split('\n'))
            result.AddRange(WrapPara(g, para, f, maxW));
        return result;
    }

    static IEnumerable<string> WrapPara(Graphics g, string para, Font f, float w)
    {
        if (para.Length == 0) { yield return ""; yield break; }
        float safeW = Math.Max(40f, w);
        var words = para.Split(' ');
        string line = "";
        foreach (var rawWord in words)
        {
            string word = rawWord;
            // Break overlong unbroken paths/URLs cleanly so they never overflow a chat bubble
            while (word.Length > 1 && Theme.MeasureText(g, word, f).Width > safeW)
            {
                if (line.Length > 0) { yield return line; line = ""; }
                int cut = Math.Max(1, Math.Min(word.Length - 1, (int)(word.Length * safeW / Math.Max(safeW, Theme.MeasureText(g, word, f).Width))));
                while (cut > 1 && Theme.MeasureText(g, word[..cut], f).Width > safeW) cut--;
                yield return word[..cut];
                word = word[cut..];
            }
            string next = line.Length == 0 ? word : line + " " + word;
            if (Theme.MeasureText(g, next, f).Width <= safeW || line.Length == 0) { line = next; continue; }
            yield return line;
            line = word;
        }
        if (line.Length > 0) yield return line;
    }
}

/// <summary>The table window's own calm palette (#GPXK v2): neutral graphite like the dark theme of a browser AI chat,
/// instead of the tray's blue-tinted surfaces. Three background levels and three text levels; colour is left to states
/// (a blocker, a question to the owner, the current stage) and to the agents' avatars.</summary>
internal static class Calm
{
    public static readonly Color Side = Color.FromArgb(0x19, 0x19, 0x1C);      // the window and the side columns
    public static readonly Color Main = Color.FromArgb(0x22, 0x22, 0x26);      // the rounded chat panel in the middle
    public static readonly Color Card = Color.FromArgb(0x2B, 0x2B, 0x30);      // cards: agents' messages, the table's task, a decision
    public static readonly Color Raised2 = Color.FromArgb(0x32, 0x32, 0x38);   // the input, buttons, the active item of a list
    public static readonly Color Input = Raised2;
    public static readonly Color Hover = Color.FromArgb(0x3A, 0x3A, 0x41);
    public static readonly Color Pressed = Color.FromArgb(0x43, 0x43, 0x4B);
    // The one accent: the send button, the main actions, the owner's own messages
    public static readonly Color Accent = Color.FromArgb(0x60, 0x55, 0xF2);
    public static readonly Color AccentHover = Color.FromArgb(0x74, 0x6A, 0xF6);
    public static readonly Color Line = Color.FromArgb(22, 255, 255, 255);
    public static readonly Color Text1 = Color.FromArgb(0xEC, 0xEC, 0xEE);
    public static readonly Color Text2 = Color.FromArgb(0xA8, 0xA8, 0xAF);
    public static readonly Color Text3 = Color.FromArgb(0x78, 0x78, 0x80);
    public static readonly Color OnLight = Color.FromArgb(0x18, 0x18, 0x1B);

    /// <summary>A soft white veil over a background: hover and selection without a colour of their own.</summary>
    public static Color Veil(Color under, int alpha) => Theme.Composite(Color.FromArgb(alpha, 255, 255, 255), under);
}
