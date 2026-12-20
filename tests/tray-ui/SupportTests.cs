using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ZeroIDE.Mcp;

// «Support the project» in Settings → About: the card, its rows and buttons, and the checks that keep a mistyped
// wallet address out of a release. Nothing here touches the clipboard or opens a browser.
internal static partial class TrayUiTests
{
    static void SupportCard(string temp)
    {
        I18n.CurrentLanguage = "ru";

        // The address checks themselves: well-known public addresses pass, the same with one character changed do not.
        (string Good, string Bad)[] samples =
        {
            ("TR7NHqjeKQxGTCi8q8ZY4pL8otSzgjLj6t", "TR7NHqjeKQxGTCi8q8ZY4pL8otSzgjLj6u"),                                                         // TRON
            ("1A1zP1eP5QGefi2DMPTfTL5SLmv7DivfNa", "1A1zP1eP5QGefi2DMPTfTL5SLmv7DivfNb"),                                                         // Bitcoin, old form
            ("3J98t1WpEZ73CNmQviecrnyiWrnqRhWNLy", "3J98t1WpEZ73CNmQviecrnyiWrnqRhWNLz"),
            ("bc1qar0srrr7xfkvy5l643lydnw9re59gtzzwf5mdq", "bc1qar0srrr7xfkvy5l643lydnw9re59gtzzwf5mdx"),                                         // Bitcoin, bech32
            ("bc1p5cyxnuxmeuwuvkwfem96lqzszd02n6xdcjrs20cac6yqjjwudpxqkedrcr", "bc1p5cyxnuxmeuwuvkwfem96lqzszd02n6xdcjrs20cac6yqjjwudpxqkedrcq"), // Bitcoin, bech32m
            ("EQCD39VS5jcptHL8vMjEXrzGaRcCVYto7HUn4bpAOg8xqB2N", "EQCD39VS5jcptHL8vMjEXrzGaRcCVYto7HUn4bpAOg8xqB2M"),                             // TON
            ("UQCD39VS5jcptHL8vMjEXrzGaRcCVYto7HUn4bpAOg8xqEBI", "UQCD39VS5jcptHL8vMjEXrzGaRcCVYto7HUn4bpAOg8xqEBJ"),
            ("0x5aAeb6053F3E94C9b9A09f33669435E7Ef1BeAed", "0x5aAeb6053F3E94C9b9A09f33669435E7Ef1BeAeD"),                                         // Ethereum and the like
            ("0xfB6916095ca1df60bB79Ce92cE3Ea74c37c5d359", "0xfb6916095ca1df60bb79ce92ce3ea74c37c5d359"),                                         // lower case carries no checksum
        };
        string wrong = string.Join("; ", samples.Where(s => SupportAddressProblem(s.Good) != "").Select(s => s.Good + ": " + SupportAddressProblem(s.Good))
            .Concat(samples.Where(s => SupportAddressProblem(s.Bad) == "").Select(s => s.Bad + ": passed")));
        Check(wrong == "" && Convert.ToHexString(SupportKeccak256(Array.Empty<byte>())) == "C5D2460186F7233C927E7DB2DCC703C0E500B653CA82273B7BFAD8045D85A470"
            && SupportAddressProblem("So11111111111111111111111111111111111111112") != "",
            "address checks: TRON, Bitcoin, TON and EVM addresses pass with the right checksum, fail with one character changed, and an unknown network is refused" + (wrong == "" ? "" : " [" + wrong + "]"));

        SupportWay[] broken =
        {
            new("usdt", "USDT · TRON network (TRC-20)", "USDT · сеть TRON (TRC-20)", "ТR7NHqjeKQxGTCi8q8ZY4pL8otSzgjLj6t"), // the first letter is Cyrillic
            new("usdt", "Other ways", "", "http://example.org/support"),
            new("Page 1", "Другие способы", "Другие способы", "https://example.org/support"),
        };
        string found = SupportProblems(broken);
        Check(found.Split('\n').Length == 6 && found.Contains("plain ASCII") && found.Contains("used twice") && found.Contains("title is missing") && found.Contains("must be https")
            && found.Contains("lower-case") && found.Contains("holds Cyrillic"),
            "list checks: a Cyrillic look-alike letter in an address, a repeated id, a missing title, a page without https, a bad id and a Russian title in the English slot are all reported");

        string shipped = SupportProblems(Support.BuiltIn);
        Check(shipped == "", "the ways to support the project that this build carries are well-formed and every address passes the checksum of its network (" + Support.BuiltIn.Length + " in the list)" + (shipped == "" ? "" : " [" + shipped.Replace("\n", "; ") + "]"));
        Check(NewPlaces.Manifest.Any(p => p.Key == NewPlaces.SupportKey) == (Support.BuiltIn.Length > 0), "the support card is in the list of «new» places exactly when the build carries ways to support the project");

        const string alphabet = "abcdefghijklmnopqrstuvwxyz";
        Check(Support.Fit(alphabet, _ => true) == alphabet && Support.Fit(alphabet, s => s.Length <= 12) == "abcdef…vwxyz" && Support.Fit(alphabet, _ => false) == "abcd…wxyz" && Support.Fit("short", _ => false) == "short",
            "an address that does not fit loses its middle and keeps its beginning and its end");

        // The card. The addresses below only look like addresses: they are for the picture.
        string root = Path.Combine(temp, "support"); Directory.CreateDirectory(root);
        var ctx = FakeTray(root); Set(ctx, "_cfgPath", Path.Combine(root, "tray-config.json"));
        var dots = new NewPlaces(() => ctx.Config, () => { }, notes: false, version: "0.8.0", utcNow: () => UtcDay(2026, 12, 7), manifest: new NewPlace[] { new("0.8.0", NewPlaces.SupportKey, "about") });
        Set(ctx, "_newDots", dots);
        dots.Begin(hadSettings: true);
        SupportWay[] ways =
        {
            new("usdt-trc20", "USDT · TRON network (TRC-20)", "USDT · сеть TRON (TRC-20)", "TExampleOnlyForThePictureXXXXXXXXX"),
            new("ton", "GRAM (Toncoin) · TON network", "GRAM (Toncoin) · сеть TON", "UQExampleOnlyForThePicture_XXXXXXXXXXXXXXXXXXXXX"),
            new("long", "An address too long for its row", "Адрес длиннее строки", new string('A', 70) + "0123456789" + new string('Z', 70)),
            new("page", "Other ways", "Другие способы", "https://example.org/support"),
        };
        try
        {
            Support.SetForTests(Array.Empty<SupportWay>());
            using var form = new SettingsForm(ctx, "about");
            form.PaintForTests();
            bool hidden = !form.ZoneIdsForTests.Any(id => id.StartsWith("abt_support_")) && form.SupportRowsForTests == "" && !form.NewShownForTests.Contains(NewPlaces.SupportKey);

            Support.SetForTests(ways);
            string copied = "";
            form.CopyTextForTests = text => copied = text;
            form.PaintForTests();
            string[] rows = form.SupportRowsForTests.Split('\n');
            // The card lies below the statistics card, so its rows are reached by scrolling, like anything else on a
            // long page. Reach scrolls down step by step until the zone is on screen and leaves the page there.
            var dotsSeen = new HashSet<string>();
            bool Reach(string zone)
            {
                for (int scroll = 0; scroll <= 2400; scroll += 60)
                {
                    form.PaintForTests(scroll);
                    dotsSeen.UnionWith(form.NewShownForTests);
                    if (form.ZoneIdsForTests.Contains(zone)) return true;
                }
                return false;
            }
            bool reached = ways.All(way => Reach("abt_support_" + way.Id));
            bool drawn = hidden && rows.Length == 4 && rows[0] == "usdt-trc20|Копировать|" + ways[0].Value && rows[1] == "ton|Копировать|" + ways[1].Value && rows[3] == "page|Открыть|https://example.org/support"
                && reached && dotsSeen.Contains(NewPlaces.SupportKey);
            Check(drawn, "Settings → About: no card while the build carries no ways to support the project; with ways, a row for each: a wallet is copied, a page is opened, and the card carries a «new» dot"
                + (drawn ? "" : " [hidden before: " + hidden + "; rows: " + string.Join(" / ", rows) + "; every row reached by scrolling: " + reached + "; dots: " + string.Join(",", dotsSeen) + "]"));

            string shown = rows[2].Split('|')[2];
            Check(shown.Length < ways[2].Value.Length && shown.Contains('…') && shown.StartsWith("AAAA") && shown.EndsWith("ZZZZ")
                && Reach("abt_support_full_long") && form.ZoneTooltipForTests("abt_support_full_long") == ways[2].Value && form.ZoneTooltipForTests("abt_support_full_usdt-trc20") == "",
                "support card: an address longer than its row is cut in the middle and shown whole in a tooltip; one that fits is shown as it is");

            // The pictures show the card as a release would have it: a few wallets, the whole card on screen.
            Support.SetForTests(new[] { ways[0], ways[1], new SupportWay("btc", "Bitcoin (BTC)", "Bitcoin (BTC)", "bc1qexampleonlyforthepicturexxxxxxxxxxxxxx") });
            string png = Path.Combine(temp, "settings-support-ru.png");
            form.RenderPreviewToFile(png, "about", 380);
            using (var picture = new Bitmap(png)) Save(picture, "settings-support-ru");
            I18n.CurrentLanguage = "en";
            png = Path.Combine(temp, "settings-support-en.png");
            form.RenderPreviewToFile(png, "about", 380);
            using (var picture = new Bitmap(png)) Save(picture, "settings-support-en");
            Support.SetForTests(ways);
            form.PaintForTests(0);
            string[] english = form.SupportRowsForTests.Split('\n');
            I18n.CurrentLanguage = "ru";
            form.PaintForTests(0);
            Check(english[0].StartsWith("usdt-trc20|Copy|") && english[3].StartsWith("page|Open|"), "support card: the buttons follow the language of the interface");

            // What this build really carries: every address is shown whole in a window of the usual size, because
            // people compare all of it with what they are about to pay to.
            Support.SetForTests(null);
            form.PaintForTests(0);
            string[] real = form.SupportRowsForTests.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Check(real.Length == Support.BuiltIn.Length && Support.BuiltIn.Select((way, i) => real[i] == way.Id + "|" + (way.IsLink ? "Открыть" : "Копировать") + "|" + way.Value).All(same => same),
                "support card: every address this build carries is shown whole, not shortened (" + real.Length + " rows)");
            if (Support.BuiltIn.Length > 0)
            {
                png = Path.Combine(temp, "settings-support-built-in-ru.png");
                form.RenderPreviewToFile(png, "about", 380);
                using var builtInPicture = new Bitmap(png); Save(builtInPicture, "settings-support-built-in-ru");
            }
            // Embedded QR codes: every built-in wallet carries a valid image and its «Open QR code» button triggers the dialog.
            var qrMissing = new List<string>();
            SupportWay? openedQr = null;
            form.OpenQrForTests = w => openedQr = w;
            foreach (var w in Support.BuiltIn)
            {
                using var bmp = Support.LoadQrImage(w);
                if (!w.HasQr || bmp == null || bmp.Width < 200 || bmp.Height < 200) qrMissing.Add(w.Id);
                bool qrBtn = Reach("abt_support_qr_" + w.Id) && form.InvokeZoneForTests("abt_support_qr_" + w.Id);
                if (!qrBtn || openedQr?.Id != w.Id) qrMissing.Add("btn:" + w.Id);
            }
            form.OpenQrForTests = null;
            Check(qrMissing.Count == 0, "support card: every built-in wallet carries a valid QR code and its «Open QR code» button opens it" + (qrMissing.Count == 0 ? "" : " [" + string.Join(",", qrMissing) + "]"));
            if (Support.BuiltIn.Length > 0)
            {
                using var qrDlg = new SupportQrDialog(Support.BuiltIn[^1]);
                string qrPng = Path.Combine(temp, "support-qr-btc-ru.png");
                qrDlg.RenderPreviewToFile(qrPng);
                using var qrPic = new Bitmap(qrPng); Save(qrPic, "support-qr-btc-ru");
            }
            Support.SetForTests(ways);
            form.PaintForTests(0);

            bool pressed = Reach("abt_support_long") && form.InvokeZoneForTests("abt_support_long"); form.PaintForTests();
            rows = form.SupportRowsForTests.Split('\n');
            Check(pressed && copied == ways[2].Value && rows[2].StartsWith("long|Скопировано ✓|") && rows[0].StartsWith("usdt-trc20|Копировать|"),
                "support card: Copy takes the whole address, not the shortened one, and only its own button says that it was copied");

            form.CopyTextForTests = _ => throw new System.Runtime.InteropServices.ExternalException("the clipboard is busy");
            pressed = Reach("abt_support_ton") && form.InvokeZoneForTests("abt_support_ton"); form.PaintForTests();
            Check(pressed && form.SupportRowsForTests.Split('\n')[1].StartsWith("ton|Копировать|"), "support card: when the clipboard is busy the button does not claim that the address was copied");
        }
        finally { Support.SetForTests(null); I18n.CurrentLanguage = "ru"; }
    }

    /// <summary>What is wrong with a list of ways, one problem per line; empty when the list can be shipped.</summary>
    static string SupportProblems(IReadOnlyList<SupportWay> ways)
    {
        var problems = new List<string>();
        var ids = new HashSet<string>();
        foreach (var way in ways)
        {
            string at = "«" + way.Id + "»: ";
            if (!Regex.IsMatch(way.Id, "^[a-z0-9][a-z0-9-]*$")) problems.Add(at + "the id must be lower-case letters, digits and hyphens");
            if (!ids.Add(way.Id)) problems.Add(at + "the id is used twice");
            if (string.IsNullOrWhiteSpace(way.TitleEn) || string.IsNullOrWhiteSpace(way.TitleRu)) problems.Add(at + "a title is missing");
            if (way.TitleEn.Any(c => c is >= '\u0400' and <= '\u04FF')) problems.Add(at + "the English title holds Cyrillic letters");
            if (way.Value.Length == 0 || way.Value.Any(c => c <= ' ' || c > '~')) { problems.Add(at + "the value must be plain ASCII without spaces (a Cyrillic look-alike letter?)"); continue; }
            if (way.IsLink)
            {
                if (!Uri.TryCreate(way.Value, UriKind.Absolute, out var page) || page.Host.Length == 0) problems.Add(at + "not an address of a page");
                continue;
            }
            if (way.Value.Contains("://")) { problems.Add(at + "a page must be https"); continue; }
            string problem = SupportAddressProblem(way.Value);
            if (problem != "") problems.Add(at + problem);
        }
        return string.Join("\n", problems);
    }

    /// <summary>Empty when the wallet address passes the checksum of its network, otherwise what is wrong with it.</summary>
    static string SupportAddressProblem(string a)
    {
        if (a.StartsWith("0x", StringComparison.Ordinal)) return SupportEvmProblem(a);
        if (a.StartsWith("bc1", StringComparison.OrdinalIgnoreCase)) return SupportBech32(a) ? "" : "the checksum of the Bitcoin address does not match";
        if (a.Length == 48 && new[] { "EQ", "UQ", "kQ", "0Q" }.Any(p => a.StartsWith(p, StringComparison.Ordinal))) return SupportTonProblem(a);
        if (a.Length == 34 && a[0] == 'T') return SupportBase58Check(a) is { Length: 21 } tron && tron[0] == 0x41 ? "" : "the checksum of the TRON address does not match";
        if (a.Length is >= 26 and <= 35 && a[0] is '1' or '3') return SupportBase58Check(a) is { Length: 21 } btc && btc[0] is 0x00 or 0x05 ? "" : "the checksum of the Bitcoin address does not match";
        return "its network is not one these tests can check (TRON, Bitcoin, TON, EVM): add a check to SupportTests.cs";
    }

    /// <summary>The bytes of a Base58Check string without the four checksum bytes, or null when the checksum is wrong.</summary>
    static byte[]? SupportBase58Check(string s)
    {
        const string digits = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
        BigInteger n = BigInteger.Zero;
        foreach (char c in s)
        {
            int d = digits.IndexOf(c);
            if (d < 0) return null;
            n = n * 58 + d;
        }
        byte[] big = n.IsZero ? Array.Empty<byte>() : n.ToByteArray(isUnsigned: true, isBigEndian: true);
        int zeros = s.TakeWhile(c => c == '1').Count();
        byte[] raw = new byte[zeros + big.Length];
        big.CopyTo(raw, zeros);
        if (raw.Length < 5) return null;
        byte[] body = raw[..^4];
        return SHA256.HashData(SHA256.HashData(body)).AsSpan(0, 4).SequenceEqual(raw.AsSpan(raw.Length - 4)) ? body : null;
    }

    /// <summary>A Bitcoin address of the bech32 family: bech32 for witness version 0, bech32m for the later ones.</summary>
    static bool SupportBech32(string s)
    {
        const string digits = "qpzry9x8gf2tvdw0s3jn54khce6mua7l";
        if (s != s.ToLowerInvariant() && s != s.ToUpperInvariant()) return false;
        s = s.ToLowerInvariant();
        int separator = s.LastIndexOf('1');
        if (separator < 1 || separator + 7 > s.Length) return false;
        string prefix = s[..separator], data = s[(separator + 1)..];
        if (prefix != "bc" || data.Any(c => digits.IndexOf(c) < 0)) return false;
        var values = prefix.Select(c => c >> 5).Append(0).Concat(prefix.Select(c => c & 31)).Concat(data.Select(c => digits.IndexOf(c)));
        uint[] generator = { 0x3b6a57b2, 0x26508e6d, 0x1ea119fa, 0x3d4233dd, 0x2a1462b3 };
        uint check = 1;
        foreach (int v in values)
        {
            uint top = check >> 25;
            check = ((check & 0x1ffffff) << 5) ^ (uint)v;
            for (int i = 0; i < 5; i++) if (((top >> i) & 1) != 0) check ^= generator[i];
        }
        return digits.IndexOf(data[0]) == 0 ? check == 1 : check == 0x2bc830a3;
    }

    /// <summary>A TON address in its usual form: 36 bytes in base64, the last two are CRC-16 of the rest.</summary>
    static string SupportTonProblem(string s)
    {
        byte[] raw;
        try { raw = Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/')); } catch (FormatException) { return "the TON address is not base64"; }
        if (raw.Length != 36) return "a TON address holds 36 bytes";
        int crc = 0;
        for (int i = 0; i < 34; i++)
        {
            crc ^= raw[i] << 8;
            for (int bit = 0; bit < 8; bit++) crc = ((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1) & 0xFFFF;
        }
        if (crc != ((raw[34] << 8) | raw[35])) return "the checksum of the TON address does not match";
        if ((raw[0] & 0x80) != 0) return "this is a TON testnet address";
        return raw[0] is 0x11 or 0x51 ? "" : "an unknown kind of TON address";
    }

    /// <summary>An address of Ethereum and compatible networks: the case of its letters is the checksum (EIP-55).</summary>
    static string SupportEvmProblem(string s)
    {
        string hex = s[2..];
        if (hex.Length != 40 || hex.Any(c => !Uri.IsHexDigit(c))) return "an EVM address is 0x and 40 hex digits";
        if (hex == hex.ToLowerInvariant() || hex == hex.ToUpperInvariant()) return "write the EVM address with its checksum (mixed case): in one case a typo cannot be noticed";
        string hash = Convert.ToHexString(SupportKeccak256(Encoding.ASCII.GetBytes(hex.ToLowerInvariant())));
        for (int i = 0; i < 40; i++)
        {
            if (char.IsDigit(hex[i])) continue;
            bool upper = Convert.ToInt32(hash[i].ToString(), 16) >= 8;
            if (upper != char.IsUpper(hex[i])) return "the checksum of the EVM address (the case of its letters) does not match";
        }
        return "";
    }

    /// <summary>Keccak-256 as Ethereum uses it (not the SHA-3 of the standard: the padding differs).</summary>
    static byte[] SupportKeccak256(byte[] data)
    {
        ulong[] roundConstants =
        {
            0x0000000000000001, 0x0000000000008082, 0x800000000000808A, 0x8000000080008000, 0x000000000000808B, 0x0000000080000001,
            0x8000000080008081, 0x8000000000008009, 0x000000000000008A, 0x0000000000000088, 0x0000000080008009, 0x000000008000000A,
            0x000000008000808B, 0x800000000000008B, 0x8000000000008089, 0x8000000000008003, 0x8000000000008002, 0x8000000000000080,
            0x000000000000800A, 0x800000008000000A, 0x8000000080008081, 0x8000000000008080, 0x0000000080000001, 0x8000000080008008,
        };
        int[] rotations = { 1, 3, 6, 10, 15, 21, 28, 36, 45, 55, 2, 14, 27, 41, 56, 8, 25, 43, 62, 18, 39, 61, 20, 44 };
        int[] lanes = { 10, 7, 11, 17, 18, 3, 5, 16, 8, 21, 24, 4, 15, 23, 19, 13, 12, 2, 20, 14, 22, 9, 6, 1 };
        const int rate = 136;
        byte[] padded = new byte[(data.Length / rate + 1) * rate];
        data.CopyTo(padded, 0);
        padded[data.Length] = 0x01;
        padded[^1] |= 0x80;
        var state = new ulong[25];
        var column = new ulong[5];
        for (int offset = 0; offset < padded.Length; offset += rate)
        {
            for (int i = 0; i < rate / 8; i++) state[i] ^= BitConverter.ToUInt64(padded, offset + 8 * i);
            for (int round = 0; round < 24; round++)
            {
                for (int x = 0; x < 5; x++) column[x] = state[x] ^ state[x + 5] ^ state[x + 10] ^ state[x + 15] ^ state[x + 20];
                for (int x = 0; x < 5; x++)
                {
                    ulong d = column[(x + 4) % 5] ^ BitOperations.RotateLeft(column[(x + 1) % 5], 1);
                    for (int y = 0; y < 25; y += 5) state[y + x] ^= d;
                }
                ulong moved = state[1];
                for (int i = 0; i < 24; i++)
                {
                    int lane = lanes[i];
                    ulong next = state[lane];
                    state[lane] = BitOperations.RotateLeft(moved, rotations[i]);
                    moved = next;
                }
                for (int y = 0; y < 25; y += 5)
                {
                    for (int x = 0; x < 5; x++) column[x] = state[y + x];
                    for (int x = 0; x < 5; x++) state[y + x] = column[x] ^ (~column[(x + 1) % 5] & column[(x + 2) % 5]);
                }
                state[0] ^= roundConstants[round];
            }
        }
        byte[] hash = new byte[32];
        for (int i = 0; i < 4; i++) BitConverter.GetBytes(state[i]).CopyTo(hash, 8 * i);
        return hash;
    }
}
