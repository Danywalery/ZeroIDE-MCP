namespace ZeroIDE.Mcp;

internal class ProviderSetupForm : Form
{
    static readonly string[] Lanes = { "all", "quick", "review", "writing" };
    internal AdviserProfile? SingleResult { get; private set; }
    internal List<AdviserProfile>? BatchResult { get; private set; }
    internal readonly List<ProviderDraft> Rows = new();
    internal ProviderDraft Active { get; private set; } = null!;
    internal readonly CatalogPane Models = new();
    readonly ProviderRail rail = new();

    readonly TextBox title = new() { MaxLength = 60 }, url = new() { MaxLength = 500, PlaceholderText = "https://…/v1" }, key = new()
    {
        MaxLength = 4000,
        UseSystemPasswordChar = true,
        PlaceholderText = I18n.T("Paste the API key", "Вставьте API-ключ")
    };

    readonly TextBox rpm = new() { MaxLength = 6, PlaceholderText = I18n.T("no limit", "без лимита") }, rph = new() { MaxLength = 6, PlaceholderText = I18n.T("no limit", "без лимита") };
    readonly ProviderSelect lane = new() { Name = "lane", AccessibleName = I18n.T("Service purpose", "Назначение сервиса") };
    readonly ProviderCheck enabled = new() { Name = "providerEnabled" };
    readonly Label footer = ProviderUi.Label("", Theme.Small), count = ProviderUi.Label("", Theme.SmallStrong, Theme.AccentText);
    readonly ProviderButton save, remove = new("removeProvider", I18n.T("Remove service", "Убрать сервис"), 34, ButtonKind.Secondary, IconKind.Trash, iconOnly: true);
    readonly bool batch;
    bool binding, shown, shut, hasError;
    internal Func<string> ReadPasteText = Clipboard.GetText;

    internal ProviderSetupForm(bool multiple, AdviserProfile? seed)
    {
        batch = multiple;
        bool isNew = seed == null || string.IsNullOrWhiteSpace(seed.Name);
        bool shortcut = !batch && isNew;
        Text = batch ? I18n.T("ZeroIDE · Provider template", "ZeroIDE · Шаблон провайдеров") : isNew ? I18n.T("ZeroIDE · Connect a service", "ZeroIDE · Подключение сервиса") : "ZeroIDE · " + seed!.Name;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        SubagentDialogTheme.Window(this);
        ClientSize = batch ? new Size(934, 672) : new Size(898, 604);
        MinimumSize = SizeFromClientSize(batch ? new Size(770, 589) : new Size(735, 550));
        {
            var minLogical = batch ? new Size(770, 589) : new Size(735, 550);
            Load += (_, _) => MinimumSize = SizeFromClientSize(new Size(LogicalToDeviceUnits(minLogical.Width), LogicalToDeviceUnits(minLogical.Height)));
        }
        var root = ProviderUi.Column(56, shortcut ? 62 : 0, 8, -100, 48);
        root.Padding = new Padding(18, 8, 18, 10);
        Controls.Add(root);
        save = new ProviderButton("saveProviders", batch ? I18n.T("Add", "Добавить") : I18n.T("Save", "Сохранить"), 116, ButtonKind.Primary);
        var header = ProviderUi.Line(48, -100, 0);
        header.Controls.Add(new ProviderGlyph(batch ? IconKind.Copy : IconKind.Connection, Theme.AccentText), 0, 0);
        var headings = ProviderUi.Column(29, 22);
        headings.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        headings.Dock = DockStyle.None;
        headings.Height = 51;
        headings.Controls.Add(ProviderUi.Label(batch ? I18n.T("Several services", "Несколько сервисов") : isNew ? I18n.T("Connect a service", "Подключить сервис") : I18n.T("Service settings", "Настройки сервиса"), PanelTypography.Get(20, true), Theme.TextPrimary), 0, 0);
        headings.Controls.Add(ProviderUi.Label(batch ? I18n.T("Add keys. If a service runs out of balance, another one gets the task.", "Добавьте ключи. Если у сервиса закончится баланс, задачу получит другой.") : I18n.T("Enter the address and key. Available models appear automatically.", "Введите адрес и ключ. Доступные модели появятся автоматически."), Theme.Body), 0, 1);
        header.Controls.Add(headings, 1, 0);
        root.Controls.Add(header, 0, 0);
        if (batch)
        {
            var paste = new ProviderButton("pasteProviders", I18n.T("Paste list", "Вставить список"), 140, ButtonKind.Outline, IconKind.Copy) { Margin = new Padding(16, 0, 0, 0) };
            header.Controls.Add(paste, 2, 0);
            paste.Click += (_, _) => OpenList();
        }
        if (shortcut)
        {
            var card = new SurfacePanel(Theme.Composite(Theme.AccentSubtle, Theme.Surface), 8);
            var line = ProviderUi.Line(45, -100, 0);
            card.Content(line);
            line.Controls.Add(new ProviderGlyph(IconKind.Copy, Theme.AccentText), 0, 0);
            var copy = ProviderUi.Column(22, 22);
            copy.Controls.Add(ProviderUi.Label(I18n.T("Connecting several services?", "Подключаете несколько сервисов?"), Theme.BodyStrong, Theme.TextPrimary), 0, 0);
            copy.Controls.Add(ProviderUi.Label(I18n.T("The template adds them as a list. Models are chosen for each one separately.", "Шаблон добавит их списком. Модели выбираются отдельно для каждого."), Theme.Small), 0, 1);
            line.Controls.Add(copy, 1, 0);
            var open = new ProviderButton("openTemplate", I18n.T("Open template", "Открыть шаблон"), 132, ButtonKind.Outline) { Margin = new Padding(16, 0, 4, 0) };
            line.Controls.Add(open, 2, 0);
            open.Click += (_, _) => OpenTemplate();
            root.Controls.Add(card, 0, 1);
        }
        root.Controls.Add(batch ? BatchBody() : SingleBody(), 0, 3);
        var actions = ProviderUi.Line(-100, 0, 0);
        actions.Controls.Add(footer, 0, 0);
        var cancel = new ProviderButton("cancelProviders", I18n.T("Cancel", "Отмена"), 96, ButtonKind.Secondary) { DialogResult = DialogResult.Cancel, Margin = new Padding(16, 0, 8, 0) };
        actions.Controls.Add(cancel, 1, 0);
        actions.Controls.Add(save, 2, 0);
        root.Controls.Add(actions, 0, 4);
        CancelButton = cancel;
        save.Click += (_, _) => Submit();
        title.TextChanged += (_, _) =>
        {
            if (binding)
                return;
            Active.Name = title.Text;
            Edited();
        };
        url.TextChanged += (_, _) =>
        {
            if (binding)
                return;
            Active.SetUrl(url.Text);
            binding = true;
            try
            {
                key.Text = Active.Key;
            }
            finally { binding = false; }
            Edited();
        };
        key.TextChanged += (_, _) =>
        {
            if (binding)
                return;
            Active.SetKey(key.Text);
            Edited();
        };
        rpm.TextChanged += (_, _) => Rate(rpm, "RPM", v => Active.Rpm = v);
        rph.TextChanged += (_, _) => Rate(rph, "RPH", v => Active.Rph = v);
        lane.SelectedIndexChanged += (_, _) => { if (!binding && lane.SelectedIndex >= 0) Active.Lane = Lanes[lane.SelectedIndex]; };
        enabled.CheckedChanged += (_, _) => { if (!binding) Active.Enabled = enabled.Checked; };
        rail.SelectedIndexChanged += (_, _) => { if (!binding && rail.SelectedItem is ProviderDraft d) Bind(d); };
        var initial = new List<AdviserProfile>();
        if (batch)
        {
            if (seed != null && (!string.IsNullOrWhiteSpace(seed.Name) || !string.IsNullOrWhiteSpace(seed.BaseUrl) || !string.IsNullOrWhiteSpace(seed.Key)))
                initial.Add(seed);
            foreach (var s in new[]{
ProviderDraft.Blank("OpenAI","https://api.openai.com/v1/"),
ProviderDraft.Blank("OpenRouter","https://openrouter.ai/api/v1/")
})
                if (!initial.Any(p => SameUrl(p.BaseUrl, s.BaseUrl)))
                    initial.Add(s);
        }
        else
            initial.Add(seed ?? ProviderDraft.Blank());
        foreach (var p in initial)
            AddDraft(p);
        SelectRow(Rows[0]);
        Shown += (_, _) =>
        {
            shown = true;
            foreach (var d in Rows)
                if (d.ReadyToRead)
                    d.Schedule(true);
        };
    }

    static bool SameUrl(string x, string y) => ProviderDraft.ValidUrl(x) is string u && StringComparer.OrdinalIgnoreCase.Equals(u, ProviderDraft.ValidUrl(y));

    void PostToWindow(Action action)
    {
        if (shut || IsDisposed || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(new Action(() => { if (!shut && !IsDisposed) action(); }));
        }
        catch (InvalidOperationException) { /* Closing. */ }
    }

    void AddDraft(AdviserProfile p)
    {
        var d = new ProviderDraft(p, PostToWindow);
        Rows.Add(d);
        d.Changed += Changed;
        if (batch)
            rail.Items.Add(d);
    }

    void Changed(ProviderDraft d)
    {
        if (shut)
            return;
        if (batch)
            rail.Invalidate();
        if (ReferenceEquals(d, Active) && !binding)
            Models.Render(d);
        UpdateFooter();
    }

    void Edited()
    {
        hasError = false;
        if (batch)
            rail.Invalidate();
        UpdateFooter();
    }

    void Error(string why)
    {
        hasError = true;
        footer.ForeColor = Theme.WarningText;
        footer.Text = why;
        footer.AccessibleName = why;
    }

    void UpdateFooter()
    {
        if (Active == null || shut)
            return;
        int n = Rows.Count(x => x.Key.Length > 0);
        if (batch)
        {
            count.Text = Rows.Count.ToString();
            save.Text = n == 0 ? I18n.T("Add", "Добавить") : I18n.T($"Add: {n}", $"Добавить: {n}");
            save.Enabled = n > 0;
            remove.Enabled = Rows.Count > 1;
        }
        else
        {
            save.Enabled = !string.IsNullOrWhiteSpace(Active.Name) && ProviderDraft.ValidUrl(Active.Url) != null;
        }
        if (hasError)
            return;
        footer.ForeColor = Theme.TextSecondary;
        footer.Text = batch ? (n > 0 ? I18n.T($"To import: {n}. Lines without a key will be skipped.", $"К импорту: {n}. Строки без ключа будут пропущены.") : I18n.T("A list with an example and checks: “Paste list”.", "Список с примером и проверкой: «Вставить список».")) : I18n.T("The key is stored encrypted on this PC.", "Ключ хранится зашифрованным на этом ПК.");
        footer.AccessibleName = footer.Text;
    }

    void SelectRow(ProviderDraft d)
    {
        if (batch)
        {
            binding = true;
            try
            {
                rail.SelectedItem = d;
            }
            finally { binding = false; }
        }
        Bind(d);
    }

    void Bind(ProviderDraft d)
    {
        binding = true;
        try
        {
            Active = d;
            title.Text = d.Name;
            url.Text = d.Url;
            key.Text = d.Key;
            rpm.Text = d.Rpm > 0 ? d.Rpm.ToString() : "";
            rph.Text = d.Rph > 0 ? d.Rph.ToString() : "";
            if (!batch)
            {
                lane.SelectedIndex = Math.Max(0, Array.IndexOf(Lanes, d.Lane));
                enabled.Checked = d.Enabled;
            }
        }
        finally { binding = false; }
        Models.Render(d);
        Edited();
    }

    Control SingleBody()
    {
        var split = ProviderUi.Line(-40, 12, -60);
        var cred = new SurfacePanel();
        var form = ProviderUi.Column(30, 52, 52, 52, 52, 52, 31, -100);
        cred.Content(form);
        form.Controls.Add(ProviderUi.Label(I18n.T("Service", "Сервис"), Theme.Title, Theme.TextPrimary), 0, 0);
        ProviderUi.Field(form, 1, I18n.T("Name", "Название"), title, "serviceName");
        ProviderUi.Field(form, 2, "Base URL", url, "serviceUrl");
        ProviderUi.Field(form, 3, I18n.T("API key", "API-ключ"), key, "serviceKey");
        var purposes = ProviderUi.Column(20, -100);
        purposes.Controls.Add(ProviderUi.Label(I18n.T("Use for", "Для каких задач"), Theme.SmallStrong), 0, 0);
        lane.Margin = new Padding(0, 0, 0, 4);
        lane.SetItems(I18n.T("Any text tasks", "Любые текстовые"), I18n.T("Quick answer", "Быстрый ответ"), I18n.T("Review and analysis", "Ревью и анализ"), I18n.T("Writing", "Написание текста"));
        purposes.Controls.Add(lane, 0, 1);
        form.Controls.Add(Limits(), 0, 4);
        form.Controls.Add(purposes, 0, 5);
        ProviderUi.Check(enabled, I18n.T("Use for swarm tasks", "Использовать для задач роя"));
        form.Controls.Add(enabled, 0, 6);
        split.Controls.Add(cred, 0, 0);
        split.Controls.Add(Models, 2, 0);
        return split;
    }

    Control BatchBody()
    {
        var split = ProviderUi.Line(228, 12, -100);
        var railCard = new SurfacePanel(pad: 12);
        var left = ProviderUi.Column(33, -100, 42);
        railCard.Content(left);
        var caption = ProviderUi.Line(-100, 36);
        caption.Controls.Add(ProviderUi.Label(I18n.T("Services", "Сервисы"), Theme.Title, Theme.TextPrimary), 0, 0);
        count.TextAlign = ContentAlignment.MiddleRight;
        caption.Controls.Add(count, 1, 0);
        left.Controls.Add(caption, 0, 0);
        left.Controls.Add(rail, 0, 1);
        var controls = ProviderUi.Line(0, -100, 0);
        var add = new ProviderButton("addProvider", I18n.T("Add", "Добавить"), 108, ButtonKind.Secondary, IconKind.Plus) { Anchor = AnchorStyles.Left };
        controls.Controls.Add(add, 0, 0);
        controls.Controls.Add(remove, 2, 0);
        left.Controls.Add(controls, 0, 2);
        add.Click += (_, _) =>
        {
            if (Rows.Count >= 64)
            {
                Error(I18n.T("One template can set up to 64 services.", "В одном шаблоне можно настроить до 64 сервисов."));
                return;
            }
            AddDraft(ProviderDraft.Blank());
            SelectRow(Rows[^1]);
            title.Focus();
        };
        remove.Click += (_, _) =>
        {
            if (Rows.Count <= 1)
                return;
            var old = Active;
            int i = Rows.IndexOf(old);
            binding = true;
            try
            {
                rail.Items.Remove(old);
                Rows.Remove(old);
                old.Dispose();
            }
            finally { binding = false; }
            SelectRow(Rows[Math.Min(i, Rows.Count - 1)]);
        };
        split.Controls.Add(railCard, 0, 0);
        var detail = ProviderUi.Column(202, 10, -100);
        var cred = new SurfacePanel(pad: 12);
        var stack = ProviderUi.Column(52, 52, 52, -100);
        cred.Content(stack);
        var pair = ProviderUi.Line(-42, 10, -58);
        var nm = ProviderUi.Column(-100);
        var endpoint = ProviderUi.Column(-100);
        ProviderUi.Field(nm, 0, I18n.T("Name", "Название"), title, "serviceName");
        ProviderUi.Field(endpoint, 0, "Base URL", url, "serviceUrl");
        pair.Controls.Add(nm, 0, 0);
        pair.Controls.Add(endpoint, 2, 0);
        stack.Controls.Add(pair, 0, 0);
        ProviderUi.Field(stack, 1, I18n.T("API key", "API-ключ"), key, "serviceKey");
        var tip = ProviderUi.Label(I18n.T("Setup only fetches the catalog and never calls models.", "При настройке запрашивается каталог, без вызова моделей."), Theme.Small);
        stack.Controls.Add(Limits(), 0, 2);
        stack.Controls.Add(tip, 0, 3);
        detail.Controls.Add(cred, 0, 0);
        detail.Controls.Add(Models, 0, 2);
        split.Controls.Add(detail, 2, 0);
        return split;
    }

    void OpenTemplate()
    {
        var p = new AdviserProfile(Active.Name, Active.Url, Active.Key, Active.Lane, "", true, Active.Selected.ToArray(), Active.Selected.Count == 0, Active.Rpm, Active.Rph);
        using var dialog = new ProviderTemplate(p);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result != null)
        {
            BatchResult = dialog.Result;
            DialogResult = DialogResult.OK;
        }
    }

    Control Limits()
    {
        var line = ProviderUi.Line(-50, 10, -50);
        var a = ProviderUi.Column(-100);
        var b = ProviderUi.Column(-100);
        ProviderUi.Field(a, 0, I18n.T("RPM · per minute", "RPM · в минуту"), rpm, "serviceRpm");
        ProviderUi.Field(b, 0, I18n.T("RPH · per hour", "RPH · в час"), rph, "serviceRph");
        line.Controls.Add(a, 0, 0);
        line.Controls.Add(b, 2, 0);
        return line;
    }

    void Rate(TextBox box, string what, Action<int> apply)
    {
        if (binding)
            return;
        try
        {
            apply(SwarmAdvisers.ParseRate(box.Text, what));
            Edited();
        }
        catch (InvalidDataException ex) { Error(ex.Message); }
    }

    void OpenList()
    {
        using var dialog = new ProviderListDialog(ImportText, ReadPasteText);
        dialog.ShowDialog(this);
    }

    /// <summary>Rows copied from the built-in example must never be imported by accident.</summary>
    internal static bool ExampleRow(string[] cols) => cols.Length >= 3 && ((cols[2].Contains("ВСТАВЬТЕ", StringComparison.OrdinalIgnoreCase) || cols[2].Contains("PASTE-KEY", StringComparison.OrdinalIgnoreCase)) || Uri.TryCreate(cols[1], UriKind.Absolute, out var u) && (u.Host.EndsWith("example.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("example.org", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Columns: name | Base URL | key | models (optional) | RPM (optional) | RPH (optional), split by Tab or |.</summary>
    internal static List<(AdviserProfile profile, int line)> ParseList(string text)
    {
        if (text.Length > 262144)
            throw new InvalidDataException(I18n.T("The list is too large to paste.", "Слишком большой список для вставки."));
        var list = new List<(AdviserProfile profile, int line)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int index = 0;
        foreach (var raw in text.Split('\n'))
        {
            index++;
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#'))
                continue;
            var cols = line.Split(line.Contains('\t') ? '\t' : '|').Select(v => v.Trim()).ToArray();
            if (cols.Length is < 3 or > 6)
                throw new InvalidDataException(I18n.T($"Line {index}: name | Base URL | key are required, then optional models | RPM | RPH.", $"Строка {index}: нужны имя | Base URL | ключ, дальше по желанию модели | RPM | RPH."));
            if (list.Count == 0 && cols[1].Equals("Base URL", StringComparison.OrdinalIgnoreCase))
                continue;
            if (ExampleRow(cols))
                throw new InvalidDataException($"Строка {index}: это строка из примера. Замените адрес и ключ своими.");
            var u = ProviderDraft.ValidUrl(cols[1]);
            if (u == null || cols[0].Length is < 1 or > 60 || cols[0].Any(char.IsControl) || cols[2].Length > 4000 || cols[2].Any(char.IsControl))
                throw new InvalidDataException(I18n.T($"Line {index}: check the name, address and key.", $"Строка {index}: проверьте название, адрес и ключ."));
            var ids = (cols.Length >= 4 ? cols[3] : "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
            if (ids.Length > 256 || ids.Any(v => !SwarmAdvisers.IsChat(v)))
                throw new InvalidDataException(I18n.T($"Line {index}: invalid model list.", $"Строка {index}: неверный список моделей."));
            int rpm, rph;
            try
            {
                rpm = SwarmAdvisers.ParseRate(cols.Length >= 5 ? cols[4] : "", "RPM");
                rph = SwarmAdvisers.ParseRate(cols.Length >= 6 ? cols[5] : "", "RPH");
            }
            catch (InvalidDataException e)
            {
                throw new InvalidDataException(I18n.T($"Line {index}: {e.Message}", $"Строка {index}: {e.Message}"));
            }
            if (!seen.Add(u))
                throw new InvalidDataException(I18n.T($"Line {index}: the address repeats.", $"Строка {index}: адрес повторяется."));
            list.Add((new(cols[0], u, cols[2], "all", "", true, ids, ids.Length == 0, rpm, rph), index));
            if (list.Count > 64)
                throw new InvalidDataException(I18n.T("No more than 64 services at a time.", "Не более 64 сервисов за раз."));
        }
        if (list.Count == 0)
            throw new InvalidDataException(I18n.T("Copy lines with a name, address and key.", "Скопируйте строки с именем, адресом и ключом."));
        return list;
    }

    internal void ImportText(string text)
    {
        if (!batch)
            throw new InvalidOperationException();
        var plan = new List<(AdviserProfile profile, ProviderDraft? replace)>();
        foreach (var (p, index) in ParseList(text))
        {
            var prev = Rows.FirstOrDefault(row => SameUrl(row.Url, p.BaseUrl));
            if (prev != null && prev.Key.Length > 0)
                throw new InvalidDataException(I18n.T($"Line {index}: this service already has a key. Change it in the list.", $"Строка {index}: у этого сервиса уже есть ключ. Измените его в списке."));
            plan.Add((p, prev));
        }
        if (Rows.Count + plan.Count(p => p.replace == null) > 64)
            throw new InvalidDataException(I18n.T("Limit: 64 services.", "Лимит: 64 сервиса."));
        var targets = new List<ProviderDraft>();
        binding = true;
        try
        {
            foreach (var (p, prev) in plan)
            {
                if (prev != null)
                {
                    int at = Rows.IndexOf(prev);
                    prev.Dispose();
                    var n = new ProviderDraft(p, PostToWindow);
                    n.Changed += Changed;
                    Rows[at] = n;
                    rail.Items[at] = n;
                    targets.Add(n);
                }
                else
                {
                    AddDraft(p);
                    targets.Add(Rows[^1]);
                }
            }
        }
        finally { binding = false; }
        SelectRow(targets[0]);
        if (shown)
            foreach (var d in targets)
                if (d.ReadyToRead)
                    d.Schedule(true);
    }

    internal void Submit()
    {
        try
        {
            SwarmAdvisers.ParseRate(rpm.Text, "RPM");
            SwarmAdvisers.ParseRate(rph.Text, "RPH");
            if (batch)
            {
                var rows = Rows.Select(d => new[]{
d.Name,
d.Url,
d.Key,
string.Join(',',d.Selected.Order(StringComparer.Ordinal)),
d.Rpm>0?d.Rpm.ToString():"",
d.Rph>0?d.Rph.ToString():""
});
                BatchResult = ProviderTemplate.Parse(rows);
            }
            else
            {
                var d = Active;
                if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Any(char.IsControl))
                    throw new InvalidDataException(I18n.T("Enter the service name.", "Укажите название сервиса."));
                var p = d.Profile();
                if (p.Key.Any(char.IsControl) || p.Enabled && p.Key.Length == 0 && !SwarmAdvisers.Endpoint(p.BaseUrl).IsLoopback)
                    throw new InvalidDataException(I18n.T("Enter a key for the enabled service.", "Укажите ключ для включённого сервиса."));
                SingleResult = p;
            }
            DialogResult = DialogResult.OK;
        }
        catch (InvalidDataException ex) { Error(ex.Message); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !shut)
        {
            shut = true;
            foreach (var d in Rows)
                d.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            /* Not parented in every mode. */
            lane.Dispose();
            enabled.Dispose();
            remove.Dispose();
        }
    }
}
