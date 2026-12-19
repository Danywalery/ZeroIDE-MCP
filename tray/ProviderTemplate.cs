namespace ZeroIDE.Mcp;

internal sealed class ProviderTemplate : ProviderSetupForm
{
    internal List<AdviserProfile>? Result => BatchResult;
    internal ProviderTemplate() : base(true, null) { }
    internal ProviderTemplate(AdviserProfile seed) : base(true, seed) { }

    internal static List<AdviserProfile> Parse(IEnumerable<string[]> rows)
    {
        var list = new List<AdviserProfile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (var raw in rows)
        {
            n++;
            if (n > 128)
                throw new InvalidDataException(I18n.T("No more than 128 lines at a time.", "Не более 128 строк за раз."));
            var c = raw.Select(s => s.Trim()).ToArray();
            if (c.Length is < 3 or > 6)
                throw new InvalidDataException(I18n.T($"Line {n}: 3 to 6 columns are needed.", $"Строка {n}: нужно от 3 до 6 колонок."));
            if (c[2].Length == 0)
                continue;
            if (c[0].Length is < 1 or > 60 || c[0].Any(char.IsControl) || c[2].Length > 4000 || c[2].Any(char.IsControl) || c[1].Length > 500)
                throw new InvalidDataException(I18n.T($"Line {n}: check the name, address and key.", $"Строка {n}: проверьте имя, адрес и ключ."));
            Uri u;
            try
            {
                u = SwarmAdvisers.Endpoint(c[1]);
            }
            catch
            {
                throw new InvalidDataException(I18n.T($"Line {n}: a valid HTTPS Base URL is needed.", $"Строка {n}: нужен корректный HTTPS Base URL."));
            }
            if (!seen.Add(u.AbsoluteUri))
                throw new InvalidDataException(I18n.T($"Line {n}: the address is already in the template.", $"Строка {n}: адрес уже есть в шаблоне."));
            string sel = c.Length >= 4 ? c[3] : "";
            var ids = sel.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToArray();
            if ((sel.Length > 0 && ids.Length == 0) || ids.Length > 256 || ids.Any(id => !SwarmAdvisers.IsChat(id)))
                throw new InvalidDataException(I18n.T($"Line {n}: check the list of text models.", $"Строка {n}: проверьте список текстовых моделей."));
            int rpm, rph;
            try
            {
                rpm = SwarmAdvisers.ParseRate(c.Length >= 5 ? c[4] : "", "RPM");
                rph = SwarmAdvisers.ParseRate(c.Length >= 6 ? c[5] : "", "RPH");
            }
            catch (InvalidDataException e) { throw new InvalidDataException(I18n.T($"Line {n}: {e.Message}", $"Строка {n}: {e.Message}")); }
            list.Add(new(c[0], u.AbsoluteUri, c[2], "all", ids.Length == 1 ? ids[0] : "", true, ids, ids.Length == 0, rpm, rph));
        }
        if (list.Count == 0)
            throw new InvalidDataException(I18n.T("Fill in the key for at least one service.", "Заполните ключ хотя бы у одного сервиса."));
        return list;
    }
}
