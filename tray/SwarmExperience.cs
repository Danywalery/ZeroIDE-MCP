using System.Text.Json;

namespace ZeroIDE.Mcp;

internal sealed class AdviserPicker : ProviderSetupForm
{
    internal AdviserProfile? Result => SingleResult;
    internal AdviserPicker(AdviserProfile profile) : base(false, profile) { }
}

// Only display metadata. No prompt, key, reply or local data enters room history.
internal sealed class RoomPulse : IDisposable
{
    internal sealed record Entry(string Provider, string Model, string State, DateTime At);
    static readonly object Gate = new();
    static readonly Dictionary<string, Entry> Items = new();
    readonly string id, provider, model;
    bool ok;

    RoomPulse(string? i, string p, string m)
    {
        id = i ?? "";
        provider = p;
        model = m;
    }

    internal static RoomPulse Begin(string? id, string p, string m, string state)
    {
        var e = new RoomPulse(id, p, m);
        e.Mark(state);
        return e;
    }

    internal void Mark(string state)
    {
        if (id.Length == 0)
            return;
        lock (Gate)
        {
            if (Items.Count >= 128 && !Items.ContainsKey(id))
                Items.Remove(Items.MinBy(k => k.Value.At).Key);
            Items[id] = new(provider, model, state, DateTime.Now);
        }
    }

    internal static Entry? Read(string s)
    {
        lock (Gate)
            return Items.GetValueOrDefault(s);
    }

    internal void Complete()
    {
        ok = true;
        Mark(I18n.T("Answer received", "Ответ получен"));
    }

    public void Dispose()
    {
        if (!ok)
            Mark(I18n.T("Request not finished", "Запрос не завершён"));
    }
}

// Subagent rooms in the tray panel: one compact card that folds into a single line. Rooms in progress
// are one-line rows (click a row to see who is inside); finished rooms fold into one line and can be
// hidden one by one or all at once.
internal sealed partial class TrayPopupForm
{
    sealed record Room(string Id, string Title, bool Active, string Stamp, string Coord, string[] Roles, string[] Vacancies, int People);
    List<Room> roomRows = new();
    DateTime roomStamp;
    long roomSize = -1;
    bool roomError;
    // The panel is created anew on every open, so the view state is static (kept for the tray session);
    // hidden rooms are also written to disk and stay hidden after a restart.
    static bool? roomsOpenPref;
    static bool showFinished;
    static string? openRoom;
    static string HiddenRoomsFile => Path.Combine(AppContext.BaseDirectory, "rooms-hidden.json");
    static readonly HashSet<string> hiddenRooms = LoadHiddenRooms();
    const float RoomHeaderH = 38f, RoomRowH = 30f, RoomLineH = 19f, RoomFootH = 34f, RoomPadB = 8f;
    const int MaxActiveRows = 4, MaxFinishedRows = 5, MaxDetailLines = 5;

    static HashSet<string> LoadHiddenRooms()
    {
        try
        {
            var ids = JsonSerializer.Deserialize<string[]>(File.ReadAllText(HiddenRoomsFile));
            return new HashSet<string>(ids ?? Array.Empty<string>(), StringComparer.Ordinal);
        }
        catch { return new HashSet<string>(StringComparer.Ordinal); }
    }

    static void SaveHiddenRooms()
    {
        try
        {
            File.WriteAllText(HiddenRoomsFile, JsonSerializer.Serialize(hiddenRooms.Take(500).ToArray()));
        }
        catch { }
    }

    static string S(JsonElement j, string k) => j.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? (x.GetString() ?? "") : "";
    static IEnumerable<JsonElement> Values(JsonElement j, string k) => j.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.Object ? x.EnumerateObject().Select(p => p.Value) : Array.Empty<JsonElement>();

    static string MemberState(string s) => s switch
    {
        "working" => I18n.T("working", "работает"),
        "waiting" => I18n.T("waiting", "ждёт"),
        "done" => I18n.T("done", "готово"),
        "stopped" => I18n.T("stopped", "остановлен"),
        "idle" => I18n.T("idle", "свободен"),
        "joined" => I18n.T("joined", "подключён"),
        var v => v
    };

    void RefreshRooms()
    {
        if (!SwarmSwitch.Active)
        {
            roomRows.Clear();
            roomSize = -1;
            roomError = false;
            return;
        }
        try
        {
            var dir = string.IsNullOrWhiteSpace(_ctx.Config.LogDir) ? Path.Combine(AppContext.BaseDirectory, "logs") : _ctx.Config.LogDir;
            var f = new FileInfo(Path.Combine(dir, "swarm-rooms.json"));
            if (!f.Exists)
            {
                roomRows.Clear();
                roomSize = -1;
                roomError = false;
                return;
            }
            if (f.LastWriteTimeUtc == roomStamp && f.Length == roomSize && !roomError)
                return;
            if (f.Length > 8_000_000)
                throw new InvalidDataException();
            using var stream = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            var rooms = new List<Room>();
            foreach (var r in doc.RootElement.GetProperty("rooms").EnumerateArray())
            {
                string coord = S(r, "coordinatorKey");
                var members = Values(r, "members").ToArray();
                var roles = members.Select(m =>
                {
                    var role = S(m, "roleKey");
                    var name = S(m, "displayName");
                    var state = MemberState(S(m, "status"));
                    return (role == coord ? I18n.T("Coordinator", "Координатор") : role) + (name.Length > 0 && name != role ? " · " + name : "") + (state.Length > 0 ? "  ·  " + state : "");
                }).ToArray();
                var vac = Values(r, "slots").Where(v => string.IsNullOrEmpty(S(v, "claimedBySession"))).Select(v => S(v, "roleKey") + "  ·  " + I18n.T("open slot", "свободное место")).ToArray();
                string title = S(r, "title");
                if (title.Length == 0)
                    title = S(r, "swarmId");
                rooms.Add(new(S(r, "swarmId"), title, S(r, "status") == "active", S(r, "updatedAt"), coord, roles, vac, members.Length));
            }
            roomRows = rooms.OrderByDescending(r => r.Active).ThenByDescending(r => r.Stamp, StringComparer.Ordinal).ToList();
            roomSize = f.Length;
            roomStamp = f.LastWriteTimeUtc;
            roomError = false;
        }
        catch { roomError = true; }
    }

    List<Room> ActiveRooms => roomRows.Where(r => r.Active).ToList();
    List<Room> FinishedRooms => roomRows.Where(r => !r.Active && !hiddenRooms.Contains(r.Id)).ToList();
    bool RoomsOpen => roomsOpenPref ?? roomRows.Any(r => r.Active);

    string[] RoomDetails(Room r)
    {
        var lines = new List<string>();
        var p = RoomPulse.Read(r.Id);
        if (p != null)
            lines.Add(p.State + " · " + p.Provider + " / " + p.Model);
        lines.AddRange(r.Roles);
        lines.AddRange(r.Vacancies);
        if (lines.Count == 0)
            lines.Add(I18n.T("Nobody in the room yet", "В комнате пока никого"));
        if (lines.Count > MaxDetailLines)
        {
            int rest = lines.Count - (MaxDetailLines - 1);
            lines = lines.Take(MaxDetailLines - 1).ToList();
            lines.Add(I18n.T($"and {rest} more", $"и ещё {rest}"));
        }
        return lines.ToArray();
    }

    float RoomRowHeight(Room r) => RoomRowH + (openRoom == r.Id ? RoomDetails(r).Length * RoomLineH + 6f : 0f);

    float RoomsHeight
    {
        get
        {
            float h = RoomHeaderH;
            if (!RoomsOpen)
                return h;
            var act = ActiveRooms;
            var fin = FinishedRooms;
            if (act.Count == 0 && fin.Count == 0)
                return h + RoomRowH + RoomPadB;
            foreach (var r in act.Take(MaxActiveRows))
                h += RoomRowHeight(r);
            if (act.Count > MaxActiveRows)
                h += RoomLineH + 4f;
            if (fin.Count > 0)
            {
                h += RoomFootH;
                if (showFinished)
                {
                    foreach (var r in fin.Take(MaxFinishedRows))
                        h += RoomRowHeight(r);
                    if (fin.Count > MaxFinishedRows)
                        h += RoomLineH + 4f;
                }
            }
            return h + RoomPadB;
        }
    }

    void DrawRooms(Graphics g, RectangleF r)
    {
        Surface(g, r);
        var act = ActiveRooms;
        var fin = FinishedRooms;
        bool open = RoomsOpen;
        float x = r.X + 14f, w = r.Width - 28f, y = r.Y;
        var small = PanelTypography.Get(12f, false);
        var smallBold = PanelTypography.Get(12f, true);
        Color tint = act.Count > 0 ? Theme.Teal : Theme.TextSecondary;
        // Header: the whole line folds and unfolds the card.
        Theme.DrawText(g, open ? "▾" : "▸", smallBold, tint, new RectangleF(x, y + 9f, 14f, 20f));
        Theme.DrawText(g, I18n.T("SUBAGENT ROOMS", "КОМНАТЫ СУБАГЕНТОВ"), smallBold, tint, new RectangleF(x + 16f, y + 9f, w * 0.6f, 20f));
        string summary = act.Count > 0
            ? I18n.T($"{act.Count} in progress", $"в работе: {act.Count}") + (fin.Count > 0 ? I18n.T($"  ·  {fin.Count} finished", $"  ·  завершено: {fin.Count}") : "")
            : fin.Count > 0 ? I18n.T($"{fin.Count} finished", $"завершено: {fin.Count}")
            : roomError ? I18n.T("status unavailable", "состояние недоступно") : I18n.T("no rooms", "комнат нет");
        if (act.Count > 0)
        {
            float sw = Theme.MeasureText(g, summary, small).Width;
            Theme.DrawStatusDot(g, new PointF(x + w - sw - 9f, y + 19f), 3.2f, Theme.Teal, halo: true);
        }
        Theme.DrawText(g, summary, small, TextSec, new RectangleF(x + w * 0.4f, y + 9f, w * 0.6f, 20f), StringAlignment.Far);
        _hits.Add((new RectangleF(r.X, y, r.Width, RoomHeaderH), () => ChangeView(() => roomsOpenPref = !open)));
        y += RoomHeaderH;
        if (!open)
            return;
        using var line = new Pen(Theme.Border, 1f);
        g.DrawLine(line, x, y - 2f, x + w, y - 2f);
        if (act.Count == 0 && fin.Count == 0)
        {
            DrawFitted(g, I18n.T("No rooms yet  ·  open swarm settings", "Комнат пока нет  ·  открыть настройки роя"), small, Theme.AccentText, new RectangleF(x, y + 5f, w, 20f));
            _hits.Add((new RectangleF(x, y, w, RoomRowH), () =>
            {
                Close();
                _ctx.OpenSettingsWindow("subagents/swarm");
            }
            ));
            return;
        }
        foreach (var room in act.Take(MaxActiveRows))
            y = DrawRoomRow(g, room, x, w, y, false);
        if (act.Count > MaxActiveRows)
        {
            Theme.DrawText(g, I18n.T($"and {act.Count - MaxActiveRows} more in progress", $"и ещё в работе: {act.Count - MaxActiveRows}"), small, TextSec, new RectangleF(x + 16f, y, w - 16f, RoomLineH));
            y += RoomLineH + 4f;
        }
        if (fin.Count == 0)
            return;
        if (act.Count > 0)
            g.DrawLine(line, x, y, x + w, y);
        // Finished rooms fold into one line and can be hidden one by one or all at once.
        Theme.DrawText(g, (showFinished ? "▾  " : "▸  ") + I18n.T($"Finished: {fin.Count}", $"Завершённые: {fin.Count}"), PanelTypography.Get(12.5f, true), TextSec, new RectangleF(x, y + 7f, w - 120f, 20f));
        _hits.Add((new RectangleF(x, y, w - 116f, RoomFootH), () => ChangeView(() => showFinished = !showFinished)));
        DrawSmallPill(g, new RectangleF(x + w - 108f, y + 6f, 108f, 22f), I18n.T("Hide all", "Скрыть все"), () => ChangeView(() =>
        {
            foreach (var f in fin)
                hiddenRooms.Add(f.Id);
            SaveHiddenRooms();
            showFinished = false;
            if (openRoom != null && fin.Any(f => f.Id == openRoom))
                openRoom = null;
        }));
        y += RoomFootH;
        if (!showFinished)
            return;
        foreach (var room in fin.Take(MaxFinishedRows))
            y = DrawRoomRow(g, room, x, w, y, true);
        if (fin.Count > MaxFinishedRows)
            Theme.DrawText(g, I18n.T($"and {fin.Count - MaxFinishedRows} older", $"и ещё {fin.Count - MaxFinishedRows} постарше"), small, TextSec, new RectangleF(x + 16f, y, w - 16f, RoomLineH));
    }

    float DrawRoomRow(Graphics g, Room room, float x, float w, float y, bool closable)
    {
        bool open = openRoom == room.Id;
        var small = PanelTypography.Get(12f, false);
        Theme.DrawStatusDot(g, new PointF(x + 5f, y + RoomRowH / 2f), 3.4f, room.Active ? Theme.Teal : Theme.TextTertiary, halo: room.Active);
        string meta = I18n.T($"{room.People} in room", $"{room.People} уч.") + (room.Vacancies.Length > 0 ? I18n.T($"  ·  {room.Vacancies.Length} open", $"  ·  мест: {room.Vacancies.Length}") : "");
        float right = x + w - (closable ? 26f : 0f);
        float metaW = Theme.MeasureText(g, meta, small).Width + 4f;
        DrawFitted(g, (roomError ? I18n.T("cache · ", "кэш · ") : "") + room.Title, PanelTypography.Get(13.5f, true), room.Active ? TextPri : TextSec, new RectangleF(x + 16f, y + 5f, Math.Max(40f, right - metaW - x - 24f), 20f));
        Theme.DrawText(g, meta, small, TextSec, new RectangleF(right - metaW, y + 6f, metaW, 20f), StringAlignment.Far);
        _hits.Add((new RectangleF(x, y, right - x, RoomRowH), () => ChangeView(() => openRoom = open ? null : room.Id)));
        if (closable)
        {
            var close = new RectangleF(x + w - 22f, y + 4f, 22f, 22f);
            Theme.DrawText(g, "×", PanelTypography.Get(15f, false), TextSec, close, StringAlignment.Center);
            _hits.Add((close, () => ChangeView(() =>
            {
                hiddenRooms.Add(room.Id);
                SaveHiddenRooms();
                if (openRoom == room.Id)
                    openRoom = null;
            })));
            _tips.Add((close, I18n.T("Hide this room", "Скрыть комнату")));
        }
        y += RoomRowH;
        if (!open)
            return y;
        foreach (var l in RoomDetails(room))
        {
            DrawFitted(g, l, small, TextSec, new RectangleF(x + 16f, y, w - 16f, RoomLineH));
            y += RoomLineH;
        }
        return y + 6f;
    }
}
