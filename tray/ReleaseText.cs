using System.Text;
using System.Text.RegularExpressions;

namespace ZeroIDE.Mcp;

/// <summary>
/// The text of a release in the language of the interface.
///
/// A release text carries both languages: English first, then the heading «## По-русски» and the Russian text under
/// it (docs/BUILDING.md, «Releases»). A language heading is a Markdown heading that holds nothing but the name of a
/// language; its part runs to the next language heading or to the end of the text. What stands above the first
/// language heading is English. A release without a part in the wanted language is shown whole, as it always was.
///
/// English goes first for the sake of versions up to 0.6.1: they know nothing about parts, cut the text after
/// OldWindowLength characters and show what is left as it is.
/// </summary>
internal static class ReleaseText
{
    /// <summary>The longest text that is kept. Two languages of a large release fit with room to spare; GitHub itself allows 125 000.</summary>
    public const int MaxLength = 40_000;
    /// <summary>Where versions up to 0.6.1 cut the text.</summary>
    public const int OldWindowLength = 8_000;
    /// <summary>docs/RELEASE_NOTES.md, built into the program: the text of the running version.</summary>
    public const string ResourceName = "ZeroIDE.ReleaseNotes.md";
    private const string DefaultLanguage = "en";

    // A heading is compared by its letters alone, in lower case: «## 🇷🇺 По-русски:» is «порусски».
    private static readonly (string Language, string[] Names)[] Headings =
    {
        ("ru", new[] { "порусски", "нарусском", "русский", "русскаяверсия", "russian", "inrussian", "ru" }),
        ("en", new[] { "english", "inenglish", "en", "поанглийски", "наанглийском", "английский" }),
    };

    private static readonly Regex Link = new(@"\[([^\[\]]+)\]\([^()\s]+\)", RegexOptions.Compiled);
    private sealed record Picked(string Body, string Language, string Text);
    private static volatile Picked? _last;
    private static string? _installed;

    /// <summary>The part of a release text in the given language; the whole text when the release has no such part.</summary>
    public static string For(string? body, string? language)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        string want = (language ?? "").Trim().ToLowerInvariant();
        if (!Headings.Any(h => h.Language == want)) want = DefaultLanguage;
        // Windows repaint often and ask for the same text every time.
        var last = _last;
        if (last != null && ReferenceEquals(last.Body, body) && last.Language == want) return last.Text;
        string text = Pick(body.Replace("\r\n", "\n").Replace('\r', '\n').Trim(), want);
        _last = new Picked(body, want, text);
        return text;
    }

    private static string Pick(string text, string want)
    {
        var parts = new List<(string Language, StringBuilder Text)> { ("", new StringBuilder()) };
        bool fenced = false;
        foreach (string line in text.Split('\n'))
        {
            // Inside a code block «# ...» is a comment, not a heading.
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) fenced = !fenced;
            string language = fenced ? "" : HeadingLanguage(line);
            if (language.Length > 0) parts.Add((language, new StringBuilder()));
            else parts[^1].Text.Append(line).Append('\n');
        }
        if (parts.Count == 1) return text; // one language only: there is nothing to choose from

        var own = new StringBuilder();
        foreach (var (language, part) in parts)
        {
            if (language == want || (language.Length == 0 && want == DefaultLanguage)) own.Append(part).Append('\n');
        }
        string picked = Tidy(own.ToString());
        return picked.Length > 0 ? picked : text;
    }

    /// <summary>The language a heading announces: "ru", "en", or "" for any other line.</summary>
    internal static string HeadingLanguage(string line)
    {
        string t = line.Trim();
        int marks = 0;
        while (marks < t.Length && t[marks] == '#') marks++;
        if (marks is 0 or > 6 || marks >= t.Length || !char.IsWhiteSpace(t[marks])) return "";
        var letters = new StringBuilder();
        foreach (char ch in t)
        {
            if (!char.IsLetter(ch)) continue;
            if (letters.Length == 16) return ""; // longer than any name of a language
            letters.Append(char.ToLowerInvariant(ch));
        }
        string name = letters.ToString();
        foreach (var (language, names) in Headings)
        {
            if (Array.IndexOf(names, name) >= 0) return language;
        }
        return "";
    }

    /// <summary>A Markdown separator line: «---», «***» or «___».</summary>
    internal static bool IsRule(string line)
    {
        string t = line.Replace(" ", "").Replace("\t", "");
        return t.Length >= 3 && (t.Trim('-').Length == 0 || t.Trim('*').Length == 0 || t.Trim('_').Length == 0);
    }

    /// <summary>Drops the empty lines and the separators a part begins and ends with.</summary>
    private static string Tidy(string part)
    {
        var lines = part.Split('\n').ToList();
        while (lines.Count > 0 && (string.IsNullOrWhiteSpace(lines[^1]) || IsRule(lines[^1]))) lines.RemoveAt(lines.Count - 1);
        while (lines.Count > 0 && (string.IsNullOrWhiteSpace(lines[0]) || IsRule(lines[0]))) lines.RemoveAt(0);
        return string.Join("\n", lines);
    }

    /// <summary>One line for a banner: the first sentence of the release text in the given language.</summary>
    public static string Summary(string? body, string? language) => Summarize(For(body, language));

    /// <summary>The first line that says something: not a heading, not a link, not a separator. A heading is taken when there is nothing else.</summary>
    internal static string Summarize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string? heading = null;
        bool fenced = false;
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string t = raw.Trim();
            if (t.StartsWith("```", StringComparison.Ordinal)) { fenced = !fenced; continue; }
            if (fenced || t.Length == 0 || IsRule(t)) continue;
            bool isHeading = t[0] == '#';
            string line = Plain(t.TrimStart('#', '-', '*', '•', '>', ' ', '\t')).Trim();
            if (line.Length < 8) continue;
            if (line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || line.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
            string clipped = line.Length > 140 ? line[..137] + "…" : line;
            if (!isHeading) return clipped;
            heading ??= clipped;
        }
        return heading ?? "";
    }

    /// <summary>A line without Markdown marks: bold, code and links are shown as plain words.</summary>
    public static string Plain(string text)
    {
        if (text.IndexOf('[') >= 0) text = Link.Replace(text, "$1");
        return text.Replace("**", "").Replace("__", "").Replace("`", "");
    }

    /// <summary>Keeps an overlong text within MaxLength, cutting at the end of a line.</summary>
    public static string Clip(string? body)
    {
        string text = (body ?? "").Trim();
        if (text.Length <= MaxLength) return text;
        int cut = text.LastIndexOf('\n', MaxLength - 1);
        if (cut < MaxLength / 2) cut = char.IsHighSurrogate(text[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return text[..cut].TrimEnd();
    }

    /// <summary>The release text of the running version: docs/RELEASE_NOTES.md as it was when the program was built.
    /// Empty in a build that carries none.</summary>
    public static string Installed => _installed ??= ReadInstalled();

    private static string ReadInstalled()
    {
        try
        {
            using var stream = typeof(ReleaseText).Assembly.GetManifestResourceStream(ResourceName);
            if (stream == null) return "";
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return Clip(reader.ReadToEnd());
        }
        catch (Exception) { return ""; }
    }

    /// <summary>The running version as a release, for the «What's new» window. Null when the build carries no text.</summary>
    public static ReleaseAssetInfo? InstalledRelease(string version)
    {
        string notes = Installed;
        if (notes.Length == 0) return null;
        string tag = "v" + version;
        return new ReleaseAssetInfo(tag, version, "ZeroIDE MCP " + tag, AppUpdater.ReleasesPageUrl + "/tag/" + tag, "", "", "", Summary(notes, DefaultLanguage), notes);
    }
}
