using System.Drawing.Drawing2D;

namespace ZeroIDE.Mcp;

// Settings → Agent modes (the section that used to be «Subagents»). Three ways for several AI chats to work together,
// each with a switch of its own: API subagents, the agent swarm and the collaboration table. The section opens on three
// cards: what the mode is, what it is for and a picture of how it works. A click on a card opens the page of that mode
// with its settings; the switch on a card turns the mode on or off without opening it.
internal sealed partial class SettingsForm
{
    // null = the three cards; "subagents" | "swarm" | "collab" = the page of one mode.
    private string? _modeView;
    private const float ModeArtH = 156f;

    private sealed record ModeInfo(string Id, string Title, string Tagline, string About, string UseFor, Color Tint);

    private static ModeInfo[] AgentModes() => new[]
    {
        new ModeInfo("subagents", I18n.T("Subagents", "Субагенты"),
            I18n.T("API models as helpers", "модели по API в помощь"),
            I18n.T("You connect API services with your own keys. The coordinator of a swarm hands them short jobs: a review, a draft, a quick answer or work inside the project folder.",
                   "Вы подключаете сервисы по API со своими ключами. Координатор роя отдаёт им короткие задания: ревью, черновик, быстрый ответ или работу в папке проекта."),
            I18n.T("To save the limits of your main chats and get a second opinion from another model.",
                   "Чтобы сберечь лимиты основных чатов и получить второе мнение другой модели."),
            Theme.Info),
        new ModeInfo("swarm", I18n.T("Agent swarm", "Рой агентов"),
            I18n.T("a coordinator and a team", "координатор и команда"),
            I18n.T("One chat becomes the coordinator: it splits the task into roles and hands out jobs on a shared board. The other chats take the roles, lock the files they edit and work in parallel.",
                   "Один чат становится координатором: делит задачу на роли и раздаёт задания на общей доске. Остальные чаты занимают роли, закрепляют за собой файлы и работают параллельно."),
            I18n.T("For big tasks that split into independent parts: frontend, backend, tests.",
                   "Для больших задач, которые делятся на независимые части: фронтенд, бэкенд, тесты."),
            Theme.Accent),
        new ModeInfo("collab", I18n.T("Collaboration mode (table)", "Режим совместной работы (стол)"),
            I18n.T("chats work as equals", "чаты работают на равных"),
            I18n.T("Several AI chats sit at one table: they share their tasks, write ideas blind, discuss, vote, split the work and review each other. Nobody is in charge: ZeroIDE leads the stages.",
                   "Несколько ИИ-чатов садятся за один стол: делятся задачами, пишут идеи вслепую, обсуждают, голосуют, делят работу и проверяют друг друга. Главного нет — этапы ведёт ZeroIDE."),
            I18n.T("For complex tasks where quality matters most: compare approaches, get an independent review. Takes more tokens and time.",
                   "Для сложных задач, где важнее всего качество: сравнить подходы, получить независимое ревью. Нужно больше токенов и времени."),
            Theme.Teal),
    };

    private static bool ModeOn(string id) => id switch
    {
        "subagents" => AdviserSwitch.Enabled,
        "swarm" => SwarmSwitch.Active,
        _ => CollabSwitch.Enabled,
    };

    private string ModeHint(string id) => id switch
    {
        "subagents" => I18n.T("works inside a swarm", "работает внутри роя"),
        "swarm" => SwarmSwitch.Active && _ctx.SwarmActive ? I18n.Format("“{0}” at work", "«{0}» в работе", _ctx.SwarmTitle) : "",
        _ => CollabSwitch.Enabled ? I18n.T("table button in the tray", "кнопка стола — в трее") : "",
    };

    private void ToggleMode(string id)
    {
        try
        {
            switch (id)
            {
                case "subagents":
                    if (AdviserSwitch.Enabled) SubagentMode.TurnOffKeepSwarm(_perms); else SubagentMode.TurnOn(this, _perms);
                    break;
                case "swarm":
                    if (SwarmSwitch.Active) SwarmMode.TurnOff(this, _perms); else SwarmMode.TurnOn(this, _perms);
                    break;
                default:
                    if (CollabSwitch.Enabled) CollabMode.TurnOff(_perms); else CollabMode.TurnOn(this, _perms);
                    break;
            }
        }
        catch { MessageBox.Show(this, I18n.T("Could not save the switch.", "Не удалось сохранить переключатель.")); }
        Invalidate();
    }

    private void OpenMode(string? id)
    {
        _modeView = id;
        _scrollY = 0;
        Invalidate();
    }

    /// <summary>Test hook: the inner page of Agent modes that is open (null = the three cards).</summary>
    internal string? ModeViewForTests => _modeView;

    private float DrawAgentModesContent(Graphics g, float x, float w, float y)
    {
        var mode = _modeView == null ? null : AgentModes().FirstOrDefault(m => m.Id == _modeView);
        return mode == null ? DrawModesOverview(g, x, w, y) : DrawModePage(g, mode, x, w, y);
    }

    // ------------------------------------------------------------------ the three cards
    private float DrawModesOverview(Graphics g, float x, float w, float y)
    {
        string intro = I18n.T("Three ways for several AI chats to work together. Each mode has its own switch; click a card to open its settings.",
                              "Три способа, которыми несколько ИИ-чатов работают вместе. У каждого режима свой переключатель, а по нажатию на карточку открываются его настройки.");
        var introFont = PanelTypography.Get(13f);
        float ih = WrappedHeight(g, intro, introFont, w - 8f);
        Theme.DrawText(g, intro, introFont, ColTextSecondary, new RectangleF(x + 4f, y, w - 8f, ih + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        y += ih + 14f;
        var modes = AgentModes();
        if (w >= 780f)
        {
            const float gap = 14f;
            float cw = (w - gap * 2f) / 3f;
            float h = modes.Max(m => ModeCard(g, m, new RectangleF(0f, 0f, cw, 0f), true, false));
            for (int i = 0; i < modes.Length; i++)
                ModeCard(g, modes[i], new RectangleF(x + i * (cw + gap), y, cw, h), true, true);
            y += h + 16f;
        }
        else
        {
            foreach (var m in modes)
            {
                float h = ModeCard(g, m, new RectangleF(0f, 0f, w, 0f), false, false);
                ModeCard(g, m, new RectangleF(x, y, w, h), false, true);
                y += h + 12f;
            }
            y += 4f;
        }
        return DrawModesGuideRow(g, x, w, y);
    }

    private float DrawModesGuideRow(Graphics g, float x, float w, float y)
    {
        DrawCardSurface(g, new RectangleF(x, y, w, RowH));
        DrawSettingRow(g, x, y, w - 135, RowH, ColBlue, "list", I18n.T("Guide", "Инструкция"), I18n.T("The swarm, subagents and the table: why and how to use them", "Рой, субагенты и стол: зачем нужны и как ими пользоваться"), false);
        DrawPillButtonRight(g, x + w - 12, y + 16, I18n.T("Open", "Открыть"), ColPillIdle, ColTextPrimary, "adv_guide", () =>
        {
            using var guide = new SubagentGuide();
            guide.ShowDialog(this);
        });
        return y + RowH + 16f;
    }

    // One mode card. columns: the picture on top (three cards in a row); otherwise the picture is on the left.
    // draw == false only measures: it returns the height the card needs at the width of r.
    private float ModeCard(Graphics g, ModeInfo m, RectangleF r, bool columns, bool draw)
    {
        bool on = ModeOn(m.Id);
        var titleFont = PanelTypography.Get(15.5f, true);
        var bodyFont = PanelTypography.Get(12.5f);
        const float pad = 16f, toggleW = 44f, footH = 40f;
        RectangleF art;
        float tx, tw, ty;
        if (columns)
        {
            art = new RectangleF(r.X + 12f, r.Y + 12f, r.Width - 24f, ModeArtH);
            tx = r.X + pad; tw = r.Width - pad * 2f; ty = art.Bottom + 14f;
        }
        else
        {
            float aw = Math.Min(300f, r.Width * 0.38f);
            art = new RectangleF(r.X + 12f, r.Y + 12f, aw, ModeArtH);
            tx = art.Right + 18f; tw = r.Right - pad - tx; ty = r.Y + 16f;
        }
        float titleW = tw - toggleW - 12f;
        float titleH = WrappedHeight(g, m.Title, titleFont, titleW);
        float aboutH = WrappedHeight(g, m.About, bodyFont, tw);
        float useH = WrappedHeight(g, m.UseFor, bodyFont, tw);
        float textH = titleH + 6f + 20f + 10f + aboutH + 12f + 18f + useH;
        float h = columns ? (ty - r.Y) + textH + 14f + footH : Math.Max(ModeArtH + 24f + footH, 16f + textH + 14f + footH);
        if (!draw) return h;

        bool hover = r.Contains(_mousePos);
        Theme.FillRound(g, r, Theme.RadiusCard, ColCardBg);
        Theme.FillRoundGradient(g, r, Theme.RadiusCard, Theme.WithAlpha(m.Tint, on ? 22 : 10), Theme.WithAlpha(m.Tint, 2));
        Theme.StrokeRound(g, r, Theme.RadiusCard, hover ? Theme.WithAlpha(m.Tint, 150) : on ? Theme.WithAlpha(m.Tint, 80) : ColCardBorder, hover ? 1.4f : 1f);
        DrawModeArt(g, m, art, on);

        // The switch goes first: its hit zone takes the click before the card's.
        string id = m.Id;
        DrawIosToggle(g, tx + tw - toggleW, ty + 1f, on, "mode_toggle_" + id, () => ToggleMode(id));
        DrawModeText(g, m, on, tx, tw, titleW, ty, titleFont, bodyFont, titleH, aboutH, useH);

        // Footer: where the settings of the mode are.
        float fy = r.Bottom - footH;
        Theme.DrawDivider(g, columns ? r.X + 1f : tx, r.Right - 1f, fy);
        string open = I18n.T("Settings", "Настройки");
        var openFont = PanelTypography.Get(12.5f, true);
        float ow = Theme.MeasureText(g, open, openFont).Width;
        Color linkCol = hover ? ColTextPrimary : Theme.AccentText;
        Theme.DrawText(g, open, openFont, linkCol, new RectangleF(tx, fy, ow + 4f, footH));
        Theme.DrawIcon(g, IconKind.ChevronRight, new RectangleF(tx + ow + 6f, fy + footH / 2f - 6f, 12f, 12f), linkCol, 1.8f);
        string hint = ModeHint(id);
        if (hint.Length > 0)
            Theme.DrawText(g, hint, PanelTypography.Get(12f), Theme.TextTertiary, new RectangleF(tx + ow + 26f, fy, tw - ow - 26f, footH), StringAlignment.Far);
        _hitZones.Add(new HitZone(r, "mode_card_" + id, () => OpenMode(id)));
        return h;
    }

    // Title, «on · tagline», what the mode is and what it is for; shared by the cards and the page of a mode.
    private void DrawModeText(Graphics g, ModeInfo m, bool on, float tx, float tw, float titleW, float ty, Font titleFont, Font bodyFont, float titleH, float aboutH, float useH)
    {
        Theme.DrawText(g, m.Title, titleFont, ColTextPrimary, new RectangleF(tx, ty, titleW, titleH + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        float cy = ty + titleH + 6f;
        Theme.DrawStatusDot(g, new PointF(tx + 4f, cy + 10f), 3.5f, on ? ColGreen : Theme.TextTertiary, halo: on);
        string state = (on ? I18n.T("On", "Включён") : I18n.T("Off", "Выключен")) + "  ·  " + m.Tagline;
        Theme.DrawText(g, state, PanelTypography.Get(12f, true), on ? Theme.TextVariant(ColGreen) : ColTextSecondary, new RectangleF(tx + 14f, cy, tw - 14f, 20f));
        cy += 30f;
        Theme.DrawText(g, m.About, bodyFont, ColTextSecondary, new RectangleF(tx, cy, tw, aboutH + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        cy += aboutH + 12f;
        DrawTracked(g, I18n.T("WHAT FOR", "ДЛЯ ЧЕГО"), PanelTypography.Get(11f, true), Theme.TextVariant(m.Tint), tx, cy, 0.6f);
        cy += 18f;
        Theme.DrawText(g, m.UseFor, bodyFont, ColTextPrimary, new RectangleF(tx, cy, tw, useH + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
    }

    // ------------------------------------------------------------------ the page of one mode
    private float DrawModePage(Graphics g, ModeInfo m, float x, float w, float y)
    {
        string backText = I18n.T("All modes", "Все режимы");
        var backFont = PanelTypography.Get(12.5f, true);
        var back = new RectangleF(x, y, Theme.MeasureText(g, backText, backFont).Width + 42f, 30f);
        bool bh = back.Contains(_mousePos);
        Theme.FillRound(g, back, 9f, bh ? Theme.HoverOverlay : Color.FromArgb(14, 255, 255, 255));
        Theme.StrokeRound(g, back, 9f, ColCardBorder);
        Color bc = bh ? ColTextPrimary : ColTextSecondary;
        Theme.DrawIcon(g, IconKind.ChevronLeft, new RectangleF(back.X + 11f, back.Y + 9f, 12f, 12f), bc, 1.8f);
        Theme.DrawText(g, backText, backFont, bc, new RectangleF(back.X + 29f, back.Y, back.Width - 31f, back.Height));
        _hitZones.Add(new HitZone(back, "mode_back", () => OpenMode(null)));
        y += back.Height + 14f;

        y = DrawModeHero(g, m, x, w, y);
        switch (m.Id)
        {
            case "subagents":
                if (!SwarmSwitch.Active)
                    y = DrawInfoBanner(g, x, w, y, I18n.T("Subagents work inside a swarm: the coordinator of a swarm hands them jobs. Turning subagents on turns the agent swarm on too.",
                                                          "Субагенты работают внутри роя: задания им раздаёт координатор роя. При включении субагентов рой агентов тоже включится.")) + 16f;
                y = DrawSubagentServices(g, x, w, y);
                break;
            case "swarm":
                y = DrawGroupTitle(g, x, y, I18n.T("SWARM STATUS", "СОСТОЯНИЕ РОЯ"));
                y = DrawSwarmCard(g, x, w, y, RowH);
                y += 4f;
                y = DrawGroupTitle(g, x, y, I18n.T("HOW IT WORKS", "КАК ЭТО РАБОТАЕТ"));
                y = DrawSwarmHowTo(g, x, w, y);
                y += 4f;
                DrawCardSurface(g, new RectangleF(x, y, w, RowH));
                DrawSettingRow(g, x, y, w - 135, RowH, Theme.Info, "server", I18n.T("API subagents for the coordinator", "Субагенты по API для координатора"),
                    AdviserSwitch.Enabled ? I18n.T("On · the coordinator can hand jobs to API models", "Включены · координатор может раздавать задания моделям по API")
                                          : I18n.T("Off · a separate mode, turn it on if you need it", "Выключены · отдельный режим, включите при необходимости"), false);
                DrawPillButtonRight(g, x + w - 12, y + 16, I18n.T("Open", "Открыть"), ColPillIdle, ColTextPrimary, "mode_goto_subagents", () => OpenMode("subagents"));
                y += RowH + 16f;
                y = DrawModesGuideRow(g, x, w, y);
                break;
            default:
                y = DrawGroupTitle(g, x, y, I18n.T("HOW IT WORKS", "КАК ЭТО РАБОТАЕТ"));
                y = DrawStepsCard(g, x, w, y, Theme.Teal,
                    I18n.T("The table is for tasks where quality matters: several chats look for the best solution together and review each other.",
                           "Стол нужен, когда важно качество: несколько чатов вместе ищут лучшее решение и проверяют друг друга."),
                    new[]
                    {
                        I18n.T("Turn the mode on. A table button appears in the tray header, to the left of the MCP switch.",
                               "Включите режим. В шапке трея, слева от переключателя MCP, появится кнопка стола."),
                        I18n.T("Write “Collaboration mode” and the task in each chat. The first chat opens a table, the others sit down at it by themselves; you can also name the table, e.g. “table #K7Q”.",
                               "Напишите в каждом чате «Режим совместной работы» и задачу. Первый чат откроет стол, остальные сядут за него сами; можно указать и код стола, например «стол #K7Q»."),
                        I18n.T("The chats go through the stages: tasks, blind ideas, discussion, vote, plan and work with reviews. You see the whole table in the tray and can write to the members.",
                               "Чаты проходят этапы: задачи, идеи вслепую, обсуждение, голосование, план и работа с ревью. Весь стол виден в трее, и вы можете написать участникам."),
                    });
                y += 4f;
                y = DrawGroupTitle(g, x, y, I18n.T("TWO KINDS OF TABLE", "ДВА ВИДА СТОЛА"));
                y = DrawCollabKinds(g, x, w, y);
                y = DrawCollabTokenNote(g, x, w, y);
                y = DrawModesGuideRow(g, x, w, y);
                break;
        }
        return y;
    }

    private float DrawModeHero(Graphics g, ModeInfo m, float x, float w, float y)
    {
        bool on = ModeOn(m.Id);
        var titleFont = PanelTypography.Get(18f, true);
        var bodyFont = PanelTypography.Get(12.5f);
        float aw = Math.Min(320f, w * 0.36f);
        float tx = x + 12f + aw + 22f, tw = x + w - 20f - tx;
        float titleW = tw - 60f;
        float titleH = WrappedHeight(g, m.Title, titleFont, titleW);
        float aboutH = WrappedHeight(g, m.About, bodyFont, tw);
        float useH = WrappedHeight(g, m.UseFor, bodyFont, tw);
        float textH = 18f + titleH + 6f + 30f + aboutH + 12f + 18f + useH + 18f;
        float h = Math.Max(ModeArtH + 24f, textH);
        var card = new RectangleF(x, y, w, h);
        Theme.FillRound(g, card, Theme.RadiusCard, ColCardBg);
        Theme.FillRoundGradient(g, card, Theme.RadiusCard, Theme.WithAlpha(m.Tint, on ? 22 : 10), Theme.WithAlpha(m.Tint, 2));
        Theme.StrokeRound(g, card, Theme.RadiusCard, on ? Theme.WithAlpha(m.Tint, 80) : ColCardBorder);
        DrawModeArt(g, m, new RectangleF(x + 12f, y + (h - ModeArtH) / 2f, aw, ModeArtH), on);
        float ty = y + 18f;
        string id = m.Id;
        DrawIosToggle(g, x + w - 20f - 44f, ty + 3f, on, "mode_toggle_" + id, () => ToggleMode(id));
        DrawModeText(g, m, on, tx, tw, titleW, ty, titleFont, bodyFont, titleH, aboutH, useH);
        return y + h + 16f;
    }

    // A lead line and numbered steps (the swarm has its own DrawSwarmHowTo in the same style).
    private float DrawStepsCard(Graphics g, float x, float w, float y, Color tint, string lead, string[] steps)
    {
        var leadFont = PanelTypography.Get(13f, true);
        var stepFont = PanelTypography.Get(12.5f);
        float leadW = w - 36f, stepX = x + 52f, stepW = w - 52f - 18f;
        float leadH = WrappedHeight(g, lead, leadFont, leadW);
        float[] stepH = steps.Select(s => Math.Max(22f, WrappedHeight(g, s, stepFont, stepW))).ToArray();
        float h = 14f + leadH + 12f + stepH.Sum() + 8f * (steps.Length - 1) + 14f;
        DrawCardSurface(g, new RectangleF(x, y, w, h));
        float cy = y + 14f;
        Theme.DrawText(g, lead, leadFont, ColTextPrimary, new RectangleF(x + 18f, cy, leadW, leadH + 2f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        cy += leadH + 12f;
        var numFont = PanelTypography.Get(12f, true);
        for (int i = 0; i < steps.Length; i++)
        {
            var dot = new RectangleF(x + 18f, cy, 22f, 22f);
            Theme.FillRound(g, dot, 11f, Theme.WithAlpha(tint, 46));
            Theme.DrawText(g, (i + 1).ToString(), numFont, Theme.TextVariant(tint), dot, StringAlignment.Center, StringAlignment.Center);
            Theme.DrawText(g, steps[i], stepFont, ColTextSecondary, new RectangleF(stepX, cy + 2f, stepW, stepH[i] + 2f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
            cy += stepH[i] + 8f;
        }
        return y + h + 12f;
    }

    private float DrawCollabKinds(Graphics g, float x, float w, float y)
    {
        var kinds = new[]
        {
            (Icon: IconKind.Lightbulb, Title: I18n.T("Joint solution", "Общее решение"), Flow: I18n.T("Ideas → vote → plan → work with reviews", "Идеи → голосование → план → работа с ревью"),
             Text: I18n.T("The chats compare approaches, choose the best one together and review each other’s work.", "Чаты сравнивают подходы, вместе выбирают лучший и проверяют работу друг друга.")),
            (Icon: IconKind.Sliders, Title: I18n.T("Split work", "Раздельная работа"), Flow: I18n.T("Split → work → summary", "Распределение → работа → итог"),
             Text: I18n.T("The chats split the task into parts; each does its own part its own way, with no votes or reviews.", "Чаты делят задачу на части, и каждый делает свою по-своему — без голосований и ревью.")),
        };
        const float gap = 14f;
        float kw = (w - gap) / 2f;
        var body = PanelTypography.Get(12.5f);
        float textH = kinds.Max(k => WrappedHeight(g, k.Text, body, kw - 32f));
        float h = 60f + textH + 16f;
        for (int i = 0; i < kinds.Length; i++)
        {
            var k = kinds[i];
            var r = new RectangleF(x + i * (kw + gap), y, kw, h);
            DrawCardSurface(g, r);
            DrawTintTile(g, new RectangleF(r.X + 16f, r.Y + 14f, 34f, 34f), k.Icon, Theme.Teal, 10f, 17f);
            Theme.DrawText(g, k.Title, UiBodyStrong, ColTextPrimary, new RectangleF(r.X + 62f, r.Y + 12f, kw - 76f, 20f));
            Theme.DrawText(g, k.Flow, PanelTypography.Get(12f), Theme.TextVariant(Theme.Teal), new RectangleF(r.X + 62f, r.Y + 32f, kw - 76f, 18f));
            Theme.DrawText(g, k.Text, body, ColTextSecondary, new RectangleF(r.X + 16f, r.Y + 60f, kw - 32f, textH + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        }
        string pick = I18n.T("The kind is picked when a table is opened: name it in the chat (“split work”), otherwise the table is a joint solution.",
                             "Вид выбирается при открытии стола: назовите его в чате («раздельная работа»), иначе стол будет общим решением.");
        var capFont = PanelTypography.Get(12f);
        float ph = WrappedHeight(g, pick, capFont, w - 8f);
        Theme.DrawText(g, pick, capFont, Theme.TextTertiary, new RectangleF(x + 4f, y + h + 8f, w - 8f, ph + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        return y + h + 8f + ph + 14f;
    }

    private float DrawCollabTokenNote(Graphics g, float x, float w, float y)
    {
        string text = I18n.T("Joint review can improve results on complex tasks. It uses more tokens and can take 2–3 times as long. For a simple question or a small fix one chat is enough.",
                             "На больших и сложных задачах качество может вырасти. Нужно больше токенов и в 2–3 раза больше времени. Для простого вопроса или небольшой правки хватит одного чата.");
        var body = PanelTypography.Get(12.5f);
        float th = WrappedHeight(g, text, body, w - 62f);
        float h = 16f + 22f + 4f + th + 16f;
        var warn = new RectangleF(x, y, w, h);
        Theme.FillRound(g, warn, Theme.RadiusCard, Theme.Composite(Theme.WarningSubtle, Theme.Bg1));
        Theme.StrokeRound(g, warn, Theme.RadiusCard, Theme.WithAlpha(Theme.Warning, 110));
        Theme.DrawIcon(g, IconKind.Warning, new RectangleF(warn.X + 16f, warn.Y + 17f, 20f, 20f), Theme.Warning, 1.8f);
        Theme.DrawText(g, I18n.T("More tokens and time", "Больше токенов и времени"), Theme.BodyStrong, Theme.WarningText, new RectangleF(warn.X + 46f, warn.Y + 16f, w - 60f, 22f));
        Theme.DrawText(g, text, body, ColTextSecondary, new RectangleF(warn.X + 46f, warn.Y + 42f, w - 62f, th + 4f), StringAlignment.Near, StringAlignment.Near, ellipsis: false, wrap: true);
        return y + h + 16f;
    }

    // ------------------------------------------------------------------ pictures: how each mode works
    private static void DrawModeArt(Graphics g, ModeInfo m, RectangleF r, bool on)
    {
        var st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.RoundRect(r, 12f))
        {
            using (var bg = new LinearGradientBrush(RectangleF.Inflate(r, 1f, 1f), Theme.Composite(Theme.WithAlpha(m.Tint, 34), Theme.Bg0), Theme.Composite(Theme.WithAlpha(m.Tint, 8), Theme.Bg0), 60f))
                g.FillPath(bg, path);
            g.SetClip(path, CombineMode.Intersect);
            using var dot = new SolidBrush(Theme.WithAlpha(m.Tint, 30));
            for (float gx = r.X + 10f; gx < r.Right; gx += 16f)
                for (float gy = r.Y + 10f; gy < r.Bottom; gy += 16f)
                    g.FillEllipse(dot, gx - 0.9f, gy - 0.9f, 1.8f, 1.8f);
        }
        switch (m.Id)
        {
            case "subagents": ArtSubagents(g, r, m.Tint); break;
            case "swarm": ArtSwarm(g, r, m.Tint); break;
            default: ArtCollab(g, r, m.Tint); break;
        }
        g.Restore(st);
        Theme.StrokeRound(g, r, 12f, Theme.WithAlpha(m.Tint, on ? 96 : 50));
    }

    private static void ArtNode(Graphics g, PointF c, float rad, IconKind icon, Color tint, bool strong = false)
    {
        var rr = new RectangleF(c.X - rad, c.Y - rad, rad * 2f, rad * 2f);
        using (var halo = new SolidBrush(Theme.WithAlpha(tint, strong ? 44 : 24))) g.FillEllipse(halo, RectangleF.Inflate(rr, 4f, 4f));
        using (var fill = new SolidBrush(Theme.Composite(Theme.WithAlpha(tint, strong ? 80 : 50), Theme.Bg1))) g.FillEllipse(fill, rr);
        using (var pen = new Pen(Theme.WithAlpha(tint, 210), 1.3f)) g.DrawEllipse(pen, rr);
        float s = rad;
        Theme.DrawIcon(g, icon, new RectangleF(c.X - s / 2f, c.Y - s / 2f, s, s), Theme.TextVariant(tint), 1.6f);
    }

    private static void ArtLabel(Graphics g, string text, RectangleF r, Color color, bool strong = false, StringAlignment align = StringAlignment.Center)
        => Theme.DrawText(g, text, PanelTypography.Get(11f, strong), color, r, align);

    private static void ArtLink(Graphics g, PointF a, PointF b, Color tint, bool arrow = true)
    {
        using var pen = new Pen(Theme.WithAlpha(tint, 160), 1.4f) { DashPattern = new[] { 3f, 2.5f } };
        if (arrow) pen.CustomEndCap = new AdjustableArrowCap(3.5f, 4f, true);
        g.DrawLine(pen, a, b);
    }

    private static void ArtPill(Graphics g, RectangleF r, IconKind icon, string text, Color tint)
    {
        Theme.FillRound(g, r, r.Height / 2f, Theme.Composite(Theme.WithAlpha(tint, 44), Theme.Bg1));
        Theme.StrokeRound(g, r, r.Height / 2f, Theme.WithAlpha(tint, 160));
        float s = r.Height * 0.52f;
        Theme.DrawIcon(g, icon, new RectangleF(r.X + 9f, r.Y + (r.Height - s) / 2f, s, s), Theme.TextVariant(tint), 1.5f);
        Theme.DrawText(g, text, PanelTypography.Get(11f, true), Theme.TextPrimary, new RectangleF(r.X + 14f + s, r.Y, r.Width - 18f - s, r.Height));
    }

    // Subagents: the coordinator of a swarm sends short jobs to API models.
    private static void ArtSubagents(Graphics g, RectangleF r, Color tint)
    {
        var coord = new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.44f);
        ArtNode(g, coord, 22f, IconKind.User, Theme.Accent, true);
        ArtLabel(g, I18n.T("Coordinator", "Координатор"), new RectangleF(coord.X - 60f, coord.Y + 30f, 120f, 16f), Theme.TextPrimary, true);
        ArtLabel(g, I18n.T("of the swarm", "роя"), new RectangleF(coord.X - 60f, coord.Y + 45f, 120f, 15f), Theme.TextSecondary);
        float pw = Math.Min(r.Width * 0.46f, 150f), ph = 26f, px = r.Right - 14f - pw;
        string[] jobs = { I18n.T("API · review", "API · ревью"), I18n.T("API · draft", "API · черновик"), I18n.T("API · code", "API · код") };
        for (int i = 0; i < jobs.Length; i++)
        {
            float cy = r.Y + r.Height * (0.2f + 0.3f * i);
            ArtLink(g, new PointF(coord.X + 27f, coord.Y + (i - 1) * 8f), new PointF(px - 4f, cy), tint);
            ArtPill(g, new RectangleF(px, cy - ph / 2f, pw, ph), IconKind.Server, jobs[i], tint);
        }
    }

    // Swarm: a coordinator, a shared task board and chats that lock their files.
    private static void ArtSwarm(Graphics g, RectangleF r, Color tint)
    {
        float cx = r.X + r.Width / 2f;
        var coord = new PointF(cx, r.Y + 24f);
        ArtNode(g, coord, 15f, IconKind.User, tint, true);
        ArtLabel(g, I18n.T("Coordinator", "Координатор"), new RectangleF(cx + 24f, coord.Y - 8f, r.Right - cx - 30f, 16f), Theme.TextPrimary, true, StringAlignment.Near);
        float bw = Math.Min(r.Width * 0.62f, 210f);
        var board = new RectangleF(cx - bw / 2f, r.Y + 50f, bw, 38f);
        ArtLink(g, new PointF(cx, coord.Y + 19f), new PointF(cx, board.Y - 3f), tint);
        Theme.FillRound(g, board, 8f, Theme.Composite(Theme.WithAlpha(tint, 40), Theme.Bg1));
        Theme.StrokeRound(g, board, 8f, Theme.WithAlpha(tint, 170));
        ArtLabel(g, I18n.T("Task board", "Доска задач"), new RectangleF(board.X + 8f, board.Y + 3f, board.Width - 16f, 15f), Theme.TextSecondary, true, StringAlignment.Near);
        Color[] chips = { Theme.Success, Theme.Warning, Theme.Info };
        float chipW = (board.Width - 16f - 12f) / 3f;
        for (int i = 0; i < 3; i++)
            Theme.FillRound(g, new RectangleF(board.X + 8f + i * (chipW + 6f), board.Y + 22f, chipW, 9f), 4.5f, Theme.WithAlpha(chips[i], 170));
        string[] roles = { I18n.T("frontend", "фронт"), I18n.T("backend", "бэк"), I18n.T("tests", "тесты") };
        float wy = r.Bottom - 40f, spread = Math.Min(r.Width * 0.31f, 96f);
        for (int i = 0; i < 3; i++)
        {
            var c = new PointF(cx + (i - 1) * spread, wy);
            ArtLink(g, new PointF(board.X + 8f + i * (chipW + 6f) + chipW / 2f, board.Bottom + 2f), new PointF(c.X, c.Y - 17f), tint);
            ArtNode(g, c, 13f, IconKind.User, chips[i]);
            var lockR = new RectangleF(c.X + 7f, c.Y - 17f, 14f, 14f);
            using (var lb = new SolidBrush(Theme.Bg1)) g.FillEllipse(lb, lockR);
            using (var lp = new Pen(Theme.WithAlpha(chips[i], 200), 1f)) g.DrawEllipse(lp, lockR);
            Theme.DrawIcon(g, IconKind.Lock, RectangleF.Inflate(lockR, -3f, -3f), Theme.TextVariant(chips[i]), 1.3f);
            ArtLabel(g, roles[i], new RectangleF(c.X - 40f, c.Y + 16f, 80f, 15f), Theme.TextSecondary);
        }
    }

    // Collaboration: chats around one table, with ideas and votes.
    private static void ArtCollab(Graphics g, RectangleF r, Color tint)
    {
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height * 0.5f;
        float trx = Math.Min(r.Width * 0.19f, 62f), try_ = r.Height * 0.17f;
        float mrx = Math.Min(r.Width * 0.37f, 120f), mry = r.Height * 0.36f;
        Color[] seats = { Theme.Teal, Theme.Info, Theme.Accent, Theme.Warning, BetaBadge.Pink };
        var pos = new PointF[seats.Length];
        for (int i = 0; i < seats.Length; i++)
        {
            double a = (-90.0 + 72.0 * i) * Math.PI / 180.0;
            pos[i] = new PointF(cx + mrx * (float)Math.Cos(a), cy + mry * (float)Math.Sin(a));
            var edge = new PointF(cx + trx * (float)Math.Cos(a), cy + try_ * (float)Math.Sin(a));
            ArtLink(g, pos[i], edge, seats[i], arrow: false);
        }
        var table = new RectangleF(cx - trx, cy - try_, trx * 2f, try_ * 2f);
        using (var tb = new SolidBrush(Theme.Composite(Theme.WithAlpha(tint, 60), Theme.Bg1))) g.FillEllipse(tb, table);
        using (var tp = new Pen(Theme.WithAlpha(tint, 200), 1.4f)) g.DrawEllipse(tp, table);
        Theme.DrawText(g, I18n.T("table", "стол"), PanelTypography.Get(10.5f), Theme.TextSecondary, new RectangleF(table.X, table.Y + 3f, table.Width, table.Height / 2f - 2f), StringAlignment.Center, StringAlignment.Far);
        Theme.DrawText(g, "#K7Q", PanelTypography.Get(12f, true), Theme.TextVariant(tint), new RectangleF(table.X, cy - 1f, table.Width, table.Height / 2f), StringAlignment.Center, StringAlignment.Near);
        for (int i = 0; i < seats.Length; i++) ArtNode(g, pos[i], 12f, IconKind.User, seats[i]);
        ArtBubble(g, new PointF(pos[0].X + 16f, pos[0].Y - 15f), IconKind.Lightbulb, Theme.Warning);
        ArtBubble(g, new PointF(pos[1].X + 14f, pos[1].Y - 22f), IconKind.Check, Theme.Success);
        ArtBubble(g, new PointF(pos[4].X - 38f, pos[4].Y - 22f), IconKind.Lightbulb, Theme.Warning);
    }

    private static void ArtBubble(Graphics g, PointF at, IconKind icon, Color tint)
    {
        var b = new RectangleF(at.X, at.Y, 24f, 18f);
        Theme.FillRound(g, b, 7f, Theme.Composite(Theme.WithAlpha(tint, 60), Theme.Bg1));
        Theme.StrokeRound(g, b, 7f, Theme.WithAlpha(tint, 190));
        Theme.DrawIcon(g, icon, new RectangleF(b.X + 6f, b.Y + 3f, 12f, 12f), Theme.TextVariant(tint), 1.4f);
    }
}
