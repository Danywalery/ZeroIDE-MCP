namespace ZeroIDE.Mcp;

// Settings → Subagents: the collaboration mode card (docs/COLLAB_MODE.md §6.1), a switch of its own next to the swarm.
// Turning it on shows what the mode is and warns about tokens first (CollabTurnOnDialog).
internal sealed partial class SettingsForm
{
    float DrawCollabModeCard(Graphics g, float x, float w, float y)
    {
        bool on = CollabSwitch.Enabled;
        DrawCardSurface(g, new RectangleF(x, y, w, RowH));
        DrawSettingRow(g, x, y, w - 135, RowH, on ? ColGreen : ColOrange, "user",
            on ? I18n.T("Collaboration mode on (beta)", "Режим совместной работы включён (бета)") : I18n.T("Collaboration mode (beta)", "Режим совместной работы (бета)"),
            on ? I18n.T("Chats work on one task as equals; the table button is in the tray header.", "Чаты работают над одной задачей наравне; кнопка стола — в шапке трея.")
               : I18n.T("Complex tasks: better quality possible, more tokens, 2–3× the time.", "Сложные задачи: выше качество, больше токенов, в 2–3 раза дольше."),
            false);
        DrawPillButtonRight(g, x + w - 12, y + 16, on ? I18n.T("Turn off", "Выключить") : I18n.T("Turn on", "Включить"), ColPillIdle, ColTextPrimary, "collab_global", () =>
        {
            try
            {
                if (CollabSwitch.Enabled) CollabMode.TurnOff(_perms); else CollabMode.TurnOn(this, _perms);
                Invalidate();
            }
            catch { MessageBox.Show(this, I18n.T("Could not save the switch.", "Не удалось сохранить переключатель.")); }
        });
        return y + RowH + 12;
    }
}
