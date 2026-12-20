namespace ZeroIDE.Mcp;

/// <summary>One way to support the project: a wallet, whose address is copied, or a page, which is opened.</summary>
/// <param name="Id">A short stable name in lower case; it becomes part of the button's id.</param>
/// <param name="TitleEn">What it is, in English: the coin and its network, or the name of the page.</param>
/// <param name="TitleRu">The same in Russian.</param>
/// <param name="Value">The wallet address exactly as it must be pasted, or the https address of the page.</param>
internal sealed record SupportWay(string Id, string TitleEn, string TitleRu, string Value, string QrResource = "")
{
    /// <summary>A page to open rather than an address to copy.</summary>
    public bool IsLink => Value.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this way carries an embedded QR code image.</summary>
    public bool HasQr => !string.IsNullOrEmpty(QrResource);

    public string Title => I18n.T(TitleEn, TitleRu);
}

/// <summary>
/// «Support the project» in Settings → About.
///
/// The list is part of the program and is never fetched from the network: an address that can be changed from
/// outside invites someone to redirect the donations. While the list is empty the card is not drawn at all, so a
/// build without addresses says nothing about donations.
/// </summary>
internal static class Support
{
    /// <summary>
    /// The ways this build offers, in the order they are shown. A wallet:
    /// <c>new("usdt-trc20", "USDT · TRON network (TRC-20)", "USDT · сеть TRON (TRC-20)", "T…")</c>;
    /// a page: <c>new("page", "Other ways", "Другие способы", "https://…")</c>.
    /// Name the network in the title: coins sent over another network are lost. The tray UI tests check every
    /// address against the checksum of its network, so a mistyped one does not pass (docs/BUILDING.md).
    /// </summary>
    internal static readonly SupportWay[] BuiltIn =
    {
        new("usdt-trc20", "USDT · TRON network (TRC-20)", "USDT · сеть TRON (TRC-20)", "TBLUfXAvkLTTh4DANGbR8BN1RM82u1KQ22", "ZeroIDE.SupportQr.usdt-trc20"),
        // The coin of the TON network: it was called Toncoin (TON) until June 2026 and is Gram (GRAM) since.
        new("gram-ton", "GRAM (Toncoin) · TON network", "GRAM (Toncoin) · сеть TON", "UQDnBlP_am_w13M6mlc8e0l1FGQzkziGlfPHVWm75FaSrolL", "ZeroIDE.SupportQr.gram-ton"),
        new("btc", "Bitcoin (BTC)", "Bitcoin (BTC)", "bc1q3y27zjjpswdpvtr44ettushhs6wzw3t57npkss", "ZeroIDE.SupportQr.btc"),
    };

    /// <summary>Loads the embedded QR code image for a support way, or null if absent or unreadable.</summary>
    internal static Bitmap? LoadQrImage(SupportWay way)
    {
        if (!way.HasQr) return null;
        try
        {
            using var stream = typeof(Support).Assembly.GetManifestResourceStream(way.QrResource);
            if (stream == null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            using var img = Image.FromStream(ms);
            return new Bitmap(img);
        }
        catch { return null; }
    }

    private static IReadOnlyList<SupportWay>? _forTests;

    /// <summary>What the card shows.</summary>
    internal static IReadOnlyList<SupportWay> Ways => _forTests ?? BuiltIn;

    /// <summary>Tests show the card with ways of their own; null puts the built-in list back.</summary>
    internal static void SetForTests(IReadOnlyList<SupportWay>? ways) => _forTests = ways;

    /// <summary>
    /// The value as it is, or with its middle replaced by «…» until <paramref name="fits"/> accepts it. The
    /// beginning and the end stay: they are what people compare before they send money.
    /// </summary>
    internal static string Fit(string value, Func<string, bool> fits)
    {
        if (fits(value)) return value;
        for (int keep = value.Length - 2; keep >= 8; keep--)
        {
            int head = (keep + 1) / 2, tail = keep - head;
            string cut = value[..head] + "…" + value[^tail..];
            if (fits(cut)) return cut;
        }
        return value.Length > 9 ? value[..4] + "…" + value[^4..] : value;
    }
}
