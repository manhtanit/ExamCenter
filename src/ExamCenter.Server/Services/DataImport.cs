using System.Globalization;
using ClosedXML.Excel;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

// ---------------------------------------------------------------------------------------------
// One workbook (.xlsx) holds every record the app shows: site, rooms, workstations, staff
// accounts (with passwords and roles) and the schedule (candidates + appointments).
// Import replaces all data in one transaction; any error in any row rejects the whole file.
// Exam content (questions, audio) is not in the workbook: it comes from Content/*/form.json.
// ---------------------------------------------------------------------------------------------

public static class StaffRoles
{
    public const string Admissions = "Admissions";
    public const string Proctor = "Proctor";
    public const string Supervisor = "Supervisor";
    public static readonly string[] All = [Admissions, Proctor, Supervisor];

    public static IEnumerable<string> PermissionsFor(string role) => role switch
    {
        Admissions => [Permissions.AdmissionsRead, Permissions.AdmissionsAdmit, Permissions.AdmissionsRevoke, Permissions.AdmissionsPhone],
        Proctor => [Permissions.DeliveryRead, Permissions.DeliveryMarkPresent, Permissions.DeliveryStart],
        Supervisor => [.. PermissionsFor(Admissions), .. PermissionsFor(Proctor)],
        _ => [],
    };
}

public sealed record SiteRow(string Code, string Name, string TimeZoneId);
public sealed record RoomRow(string Code, string Name);
public sealed record WorkstationRow(string Id, string RoomCode);
/// <param name="Rooms">Room codes the account is limited to; empty = every room.</param>
public sealed record StaffRow(string Username, string Password, string DisplayName, string Role, IReadOnlyList<string> Rooms);
public sealed record ScheduleItem(
    DateTime Start, string RoomCode, string TestingId, string FirstName, string LastName, string? NativeFirstName, string? NativeLastName,
    string? Phone, string? Ccid, string RegId, string Client, string ExamCode, string ExamTitle, int LengthMinutes, string Language,
    bool Deliverable, AppointmentStatus Status, string ExamForm);

public sealed record ImportData(SiteRow Site, IReadOnlyList<RoomRow> Rooms, IReadOnlyList<WorkstationRow> Workstations,
    IReadOnlyList<StaffRow> Staff, IReadOnlyList<ScheduleItem> Schedule)
{
    public string Summary =>
        $"Site {Site.Code} ({Site.Name}): {Rooms.Count} rooms, {Workstations.Count} workstations, {Staff.Count} staff accounts, {Schedule.Count} appointments";
}

public sealed record ImportError(string Sheet, int Row, string Message)
{
    public override string ToString() => Row > 0 ? $"{Sheet} row {Row}: {Message}" : $"{Sheet}: {Message}";
}

public sealed class ImportResult
{
    public ImportData? Data { get; init; }
    public IReadOnlyList<ImportError> Errors { get; init; } = [];
    public bool Ok => Data is not null && Errors.Count == 0;
}

public static class Workbook
{
    public const string SiteSheet = "Site", RoomsSheet = "Rooms", WorkstationsSheet = "Workstations", StaffSheet = "Staff", ScheduleSheet = "Schedule";

    private static readonly string[] SiteCols = ["SiteCode", "SiteName", "TimeZone"];
    private static readonly string[] RoomCols = ["RoomCode", "RoomName"];
    private static readonly string[] WorkstationCols = ["WorkstationId", "RoomCode"];
    private static readonly string[] StaffCols = ["Username", "Password", "DisplayName", "Role", "Rooms"];
    private static readonly string[] ScheduleCols =
    [
        "Date", "Time", "RoomCode", "TestingId", "FirstName", "LastName", "NativeFirstName", "NativeLastName", "Phone", "CCID", "RegID",
        "Client", "ExamCode", "ExamTitle", "LengthMinutes", "Language", "Deliverable", "Status", "ExamForm",
    ];

    // ---------------- Read ----------------

    public static ImportResult Read(Stream xlsx)
    {
        var errors = new List<ImportError>();
        XLWorkbook wb;
        try { wb = new XLWorkbook(xlsx); }
        catch (Exception ex) { return new ImportResult { Errors = [new ImportError("File", 0, $"Not a readable .xlsx file ({ex.Message}).")] }; }

        using (wb)
        {
            var site = ReadSite(wb, errors);
            var rooms = ReadRows(wb, RoomsSheet, RoomCols, errors, (r, row) => new RoomRow(Req(r, "RoomCode", row, errors), Req(r, "RoomName", row, errors)));
            var stations = ReadRows(wb, WorkstationsSheet, WorkstationCols, errors, (r, row) => new WorkstationRow(Req(r, "WorkstationId", row, errors), Req(r, "RoomCode", row, errors)));
            var staff = ReadRows(wb, StaffSheet, StaffCols, errors, (r, row) => ReadStaff(r, row, errors));
            var schedule = ReadRows(wb, ScheduleSheet, ScheduleCols, errors, (r, row) => ReadSchedule(r, row, errors));
            if (site is null) return new ImportResult { Errors = errors };

            var data = new ImportData(site, rooms.Select(x => x.Item).ToList(), stations.Select(x => x.Item).ToList(),
                staff.Select(x => x.Item).ToList(), schedule.Select(x => x.Item).OfType<ScheduleItem>().ToList());
            Validate(data, rooms, stations, staff, schedule, errors);
            return new ImportResult { Data = errors.Count == 0 ? data : null, Errors = errors };
        }
    }

    private static SiteRow? ReadSite(XLWorkbook wb, List<ImportError> errors)
    {
        var rows = ReadRows(wb, SiteSheet, SiteCols, errors, (r, row) => new SiteRow(Req(r, "SiteCode", row, errors), Req(r, "SiteName", row, errors),
            Opt(r, "TimeZone") ?? "Asia/Ho_Chi_Minh"));
        if (rows.Count != 1)
        {
            if (wb.Worksheets.Contains(SiteSheet)) errors.Add(new ImportError(SiteSheet, 0, "Enter exactly one site (one row under the headers)."));
            return null;
        }
        var site = rows[0].Item;
        try { TimeZoneInfo.FindSystemTimeZoneById(site.TimeZoneId); }
        catch (Exception) { errors.Add(new ImportError(SiteSheet, rows[0].Row, $"Unknown time zone '{site.TimeZoneId}' (use e.g. Asia/Ho_Chi_Minh).")); }
        return site;
    }

    private static StaffRow ReadStaff(Dictionary<string, IXLCell> r, int row, List<ImportError> errors)
    {
        var role = Req(r, "Role", row, errors);
        var match = StaffRoles.All.FirstOrDefault(x => x.Equals(role, StringComparison.OrdinalIgnoreCase));
        if (role.Length > 0 && match is null)
            errors.Add(new ImportError(StaffSheet, row, $"Role must be {string.Join(", ", StaffRoles.All)}."));
        var password = Req(r, "Password", row, errors);
        if (password.Length is > 0 and < 6) errors.Add(new ImportError(StaffSheet, row, "Password must have at least 6 characters."));
        var rooms = (Opt(r, "Rooms") ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var user = Req(r, "Username", row, errors);
        return new StaffRow(user, password, Opt(r, "DisplayName") ?? user, match ?? role, rooms);
    }

    private static ScheduleItem? ReadSchedule(Dictionary<string, IXLCell> r, int row, List<ImportError> errors)
    {
        void Err(string m) => errors.Add(new ImportError(ScheduleSheet, row, m));

        var date = ReadDate(r["Date"]);
        var time = ReadTime(r["Time"]);
        if (date is null) Err("Date must be a date (e.g. 2026-12-10).");
        if (time is null) Err("Time must be a time (e.g. 15:30).");

        var length = 120;
        if (Opt(r, "LengthMinutes") is { } len && (!int.TryParse(len, NumberStyles.Integer, CultureInfo.InvariantCulture, out length) || length <= 0))
            Err("LengthMinutes must be a whole number of minutes.");

        var deliverable = true;
        if (Opt(r, "Deliverable") is { } d)
        {
            if (Yes(d)) deliverable = true;
            else if (No(d)) deliverable = false;
            else Err("Deliverable must be Y or N.");
        }

        var status = AppointmentStatus.Scheduled;
        switch ((Opt(r, "Status") ?? "Prepared").ToLowerInvariant())
        {
            case "prepared" or "scheduled": break;
            case "admitted": status = AppointmentStatus.Admitted; break;
            case "present": status = AppointmentStatus.Present; break;
            default: Err("Status must be Prepared, Admitted or Present."); break;
        }
        if (status != AppointmentStatus.Scheduled && !deliverable) Err("An appointment that is not deliverable must be Prepared.");

        var item = new ScheduleItem(
            date is { } dd && time is { } tt ? dd.Date + tt : default,
            Req(r, "RoomCode", row, errors), Req(r, "TestingId", row, errors), Req(r, "FirstName", row, errors), Req(r, "LastName", row, errors),
            Opt(r, "NativeFirstName"), Opt(r, "NativeLastName"), Opt(r, "Phone"), Opt(r, "CCID"), Req(r, "RegID", row, errors),
            Opt(r, "Client") ?? "Exam Center English", Req(r, "ExamCode", row, errors), Req(r, "ExamTitle", row, errors), length,
            Opt(r, "Language") ?? "ENU", deliverable, status, Opt(r, "ExamForm") ?? Seeder.ExamFormCode);
        return date is null || time is null ? null : item;
    }

    private static void Validate(ImportData data, List<(RoomRow Item, int Row)> rooms, List<(WorkstationRow Item, int Row)> stations,
        List<(StaffRow Item, int Row)> staff, List<(ScheduleItem? Item, int Row)> schedule, List<ImportError> errors)
    {
        void Dupes<T>(string sheet, List<(T Item, int Row)> rows, Func<T, string> key, string what)
        {
            foreach (var g in rows.GroupBy(x => key(x.Item), StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0 && g.Count() > 1))
                foreach (var x in g.Skip(1)) errors.Add(new ImportError(sheet, x.Row, $"Duplicate {what} '{g.Key}'."));
        }

        if (rooms.Count == 0) errors.Add(new ImportError(RoomsSheet, 0, "Add at least one room."));
        if (staff.Count == 0) errors.Add(new ImportError(StaffSheet, 0, "Add at least one staff account, or nobody can sign in."));
        Dupes(RoomsSheet, rooms, x => x.Code, "room code");
        Dupes(WorkstationsSheet, stations, x => x.Id, "workstation");
        Dupes(StaffSheet, staff, x => x.Username, "username");
        Dupes(ScheduleSheet, schedule.Where(x => x.Item is not null).Select(x => (x.Item!, x.Row)).ToList(), x => x.RegId, "RegID");

        var roomCodes = rooms.Select(x => x.Item.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (w, row) in stations.Where(x => x.Item.RoomCode.Length > 0 && !roomCodes.Contains(x.Item.RoomCode)))
            errors.Add(new ImportError(WorkstationsSheet, row, $"Room '{w.RoomCode}' is not on the Rooms sheet."));
        foreach (var (s, row) in staff)
        foreach (var code in s.Rooms.Where(c => !roomCodes.Contains(c)))
            errors.Add(new ImportError(StaffSheet, row, $"Room '{code}' is not on the Rooms sheet."));

        // One candidate (TestingId) must have the same name on every appointment.
        foreach (var g in schedule.Where(x => x.Item is not null).GroupBy(x => x.Item!.TestingId, StringComparer.OrdinalIgnoreCase))
        {
            var first = g.First().Item!;
            foreach (var x in g.Skip(1).Where(x => !x.Item!.FirstName.Equals(first.FirstName) || !x.Item.LastName.Equals(first.LastName)))
                errors.Add(new ImportError(ScheduleSheet, x.Row, $"TestingId '{g.Key}' is used for two different names."));
        }
        foreach (var (s, row) in schedule.Where(x => x.Item is not null && x.Item.RoomCode.Length > 0 && !roomCodes.Contains(x.Item.RoomCode)))
            errors.Add(new ImportError(ScheduleSheet, row, $"Room '{s!.RoomCode}' is not on the Rooms sheet."));
    }

    private static List<(T Item, int Row)> ReadRows<T>(XLWorkbook wb, string sheet, string[] columns, List<ImportError> errors,
        Func<Dictionary<string, IXLCell>, int, T> read)
    {
        var list = new List<(T, int)>();
        if (!wb.TryGetWorksheet(sheet, out var ws))
        {
            errors.Add(new ImportError(sheet, 0, "Sheet is missing. Start from the template (Get template…)."));
            return list;
        }

        var header = ws.Row(1);
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cell in header.CellsUsed()) map[cell.GetString().Trim()] = cell.Address.ColumnNumber;
        var missing = columns.Where(c => !map.ContainsKey(c)).ToList();
        if (missing.Count > 0)
        {
            errors.Add(new ImportError(sheet, 1, $"Missing column(s): {string.Join(", ", missing)}."));
            return list;
        }

        var last = ws.LastRowUsed()?.RowNumber() ?? 1;
        for (var row = 2; row <= last; row++)
        {
            var cells = columns.ToDictionary(c => c, c => ws.Cell(row, map[c]), StringComparer.OrdinalIgnoreCase);
            if (cells.Values.All(c => c.IsEmpty() || c.GetString().Trim().Length == 0)) continue; // blank line
            list.Add((read(cells, row), row));
        }
        return list;
    }

    private static string Req(Dictionary<string, IXLCell> r, string col, int row, List<ImportError> errors)
    {
        var v = Opt(r, col);
        if (v is null)
        {
            errors.Add(new ImportError(SheetOf(r), row, $"{col} is required."));
            return "";
        }
        return v;
    }

    private static string? Opt(Dictionary<string, IXLCell> r, string col)
    {
        var s = r[col].GetFormattedString().Trim();
        if (r[col].DataType == XLDataType.Number) s = r[col].GetDouble().ToString(CultureInfo.InvariantCulture);
        return s.Length == 0 ? null : s;
    }

    private static string SheetOf(Dictionary<string, IXLCell> r) => r.Values.First().Worksheet.Name;

    private static bool Yes(string s) => s.Trim().ToUpperInvariant() is "Y" or "YES" or "TRUE" or "1" or "X";
    private static bool No(string s) => s.Trim().ToUpperInvariant() is "N" or "NO" or "FALSE" or "0";

    private static DateTime? ReadDate(IXLCell c)
    {
        if (c.IsEmpty()) return null;
        if (c.DataType == XLDataType.DateTime) return c.GetDateTime().Date;
        if (c.DataType == XLDataType.Number) return DateTime.FromOADate(c.GetDouble()).Date;
        var s = c.GetString().Trim();
        string[] formats = ["yyyy-MM-dd", "d/M/yyyy", "dd/MM/yyyy", "M/d/yyyy", "yyyy/MM/dd"];
        return DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static TimeSpan? ReadTime(IXLCell c)
    {
        if (c.IsEmpty()) return null;
        switch (c.DataType)
        {
            case XLDataType.TimeSpan: return c.GetTimeSpan();
            case XLDataType.DateTime: return c.GetDateTime().TimeOfDay;
            case XLDataType.Number:
                var frac = c.GetDouble() % 1;
                return TimeSpan.FromMinutes(Math.Round(frac * 24 * 60));
        }
        var s = c.GetString().Trim();
        string[] formats = ["H:mm", "HH:mm", "h:mm tt", "h:mmtt", "htt", "h tt"];
        return DateTime.TryParseExact(s.ToUpperInvariant(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.TimeOfDay : null;
    }

    // ---------------- Write (template / export) ----------------

    public static void Write(ImportData data, Stream output)
    {
        using var wb = new XLWorkbook();
        Help(wb.AddWorksheet("Instructions"));
        Sheet(wb, SiteSheet, SiteCols, [[data.Site.Code, data.Site.Name, data.Site.TimeZoneId]]);
        Sheet(wb, RoomsSheet, RoomCols, data.Rooms.Select(r => new object?[] { r.Code, r.Name }));
        Sheet(wb, WorkstationsSheet, WorkstationCols, data.Workstations.Select(w => new object?[] { w.Id, w.RoomCode }));
        Sheet(wb, StaffSheet, StaffCols, data.Staff.Select(s => new object?[] { s.Username, s.Password, s.DisplayName, s.Role, string.Join(",", s.Rooms) }));
        var schedule = Sheet(wb, ScheduleSheet, ScheduleCols, data.Schedule.Select(a => new object?[]
        {
            a.Start.Date, a.Start.TimeOfDay, a.RoomCode, a.TestingId, a.FirstName, a.LastName, a.NativeFirstName, a.NativeLastName, a.Phone,
            a.Ccid, a.RegId, a.Client, a.ExamCode, a.ExamTitle, a.LengthMinutes, a.Language, a.Deliverable ? "Y" : "N",
            AppointmentStatusText.Label(a.Status), a.ExamForm,
        }));
        schedule.Column(1).Style.DateFormat.Format = "yyyy-mm-dd";
        schedule.Column(2).Style.DateFormat.Format = "hh:mm";
        foreach (var col in new[] { 9, 11 }) schedule.Column(col).Style.NumberFormat.Format = "@"; // phone, RegID as text
        wb.SaveAs(output);
    }

    private static IXLWorksheet Sheet(XLWorkbook wb, string name, string[] columns, IEnumerable<object?[]> rows)
    {
        var ws = wb.AddWorksheet(name);
        for (var c = 0; c < columns.Length; c++)
        {
            var h = ws.Cell(1, c + 1);
            h.Value = columns[c];
            h.Style.Font.Bold = true;
            h.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F2");
        }
        var r = 2;
        foreach (var values in rows)
        {
            for (var c = 0; c < values.Length; c++)
            {
                var cell = ws.Cell(r, c + 1);
                cell.Value = values[c] switch
                {
                    null => Blank.Value,
                    DateTime d => d,
                    TimeSpan t => t,
                    int i => i,
                    var v => v.ToString(),
                };
            }
            r++;
        }
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(r, 200), 8, 45);
        return ws;
    }

    private static void Help(IXLWorksheet ws)
    {
        string[] lines =
        [
            "Exam Center — data workbook",
            "Import replaces ALL data in the app with the content of this file. If any row has an error, nothing is imported.",
            "",
            "Site: exactly one row. TimeZone is an IANA id, e.g. Asia/Ho_Chi_Minh. Dates and times in Schedule are in this time zone.",
            "Rooms: RoomCode (short, unique, e.g. R01) and RoomName shown in the app (e.g. Room 01).",
            "Workstations: WorkstationId (e.g. WS-02) and the RoomCode it is in. The app's workstation setting must match one of these.",
            "Staff: Username, Password (min 6 characters), DisplayName, Role = Admissions | Proctor | Supervisor.",
            "   Admissions = Schedule, Admit, Revoke, phone numbers.  Proctor = Delivery Manager (Mark Present, Start).  Supervisor = both.",
            "   Rooms = room codes separated by commas to limit the account to those rooms; empty = all rooms.",
            "   Passwords are stored hashed in the app. Keep this file safe: it contains passwords in plain text.",
            "Schedule: one row per appointment.",
            "   Date (yyyy-mm-dd) and Time (hh:mm, 24 h) of the exam start; RoomCode; TestingId identifies the candidate (same TestingId = same person).",
            "   FirstName, LastName required; NativeFirstName/NativeLastName optional (\"Show native names\"); Phone optional.",
            "   CCID optional; RegID required and unique; Client, ExamCode, ExamTitle; LengthMinutes (default 120); Language (default ENU).",
            "   Deliverable Y/N (default Y). Status = Prepared (default), Admitted or Present.",
            "   ExamForm = exam content code (default " + Seeder.ExamFormCode + ").",
        ];
        for (var i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).Value = lines[i];
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Column(1).Width = 140;
    }
}

public static class DataImporter
{
    /// <summary>Deletes every record (including sessions, attempts and evidence rows) and loads <paramref name="data"/>, in one transaction.</summary>
    public static async Task ReplaceAllAsync(ExamCenterDb db, ServerOptions options, ImportData data, TimeProvider clock)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Answers.ExecuteDeleteAsync();
        await db.Attempts.ExecuteDeleteAsync();
        await db.Idempotency.ExecuteDeleteAsync();
        await db.Events.ExecuteDeleteAsync();
        await db.Evidence.ExecuteDeleteAsync();
        await db.Appointments.ExecuteDeleteAsync();
        await db.Candidates.ExecuteDeleteAsync();
        await db.Sessions.ExecuteDeleteAsync();
        await db.Grants.ExecuteDeleteAsync();
        await db.Staff.ExecuteDeleteAsync();
        await db.Workstations.ExecuteDeleteAsync();
        await db.Rooms.ExecuteDeleteAsync();
        await db.Sites.ExecuteDeleteAsync();
        db.ChangeTracker.Clear();

        var site = data.Site.Code;
        db.Sites.Add(new Site { Code = site, Name = data.Site.Name, TimeZoneId = data.Site.TimeZoneId });
        var rooms = data.Rooms.ToDictionary(r => r.Code, r => new Room { Id = Guid.NewGuid(), SiteCode = site, Code = r.Code, Name = r.Name },
            StringComparer.OrdinalIgnoreCase);
        // Keep the well-known demo room ids so links/tests stay stable.
        if (rooms.TryGetValue("R01", out var r01)) r01.Id = Seeder.Room01;
        if (rooms.TryGetValue("R02", out var r02)) r02.Id = Seeder.Room02;
        db.Rooms.AddRange(rooms.Values);
        db.Workstations.AddRange(data.Workstations.Select(w => new Workstation { Id = w.Id, SiteCode = site, RoomId = rooms[w.RoomCode].Id }));

        foreach (var s in data.Staff)
        {
            var account = new StaffAccount
            {
                Id = Guid.NewGuid(), Username = s.Username, DisplayName = s.DisplayName, PasswordHash = PasswordHasher.Hash(s.Password), SiteCode = site,
            };
            var scopes = s.Rooms.Count == 0 ? [null] : s.Rooms.Select(c => (Guid?)rooms[c].Id).ToList();
            account.Grants = StaffRoles.PermissionsFor(s.Role)
                .SelectMany(p => scopes.Select(room => new PermissionGrant { Id = Guid.NewGuid(), StaffAccountId = account.Id, Permission = p, SiteCode = site, RoomId = room }))
                .ToList();
            db.Staff.Add(account);
        }

        var tz = TimeZoneInfo.FindSystemTimeZoneById(data.Site.TimeZoneId);
        var store = new EvidenceStore(options);
        var placeholder = Path.Combine(options.ContentRoot, "seed", "placeholder-photo.png");
        var candidates = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in data.Schedule)
        {
            if (!candidates.TryGetValue(a.TestingId, out var cand))
            {
                cand = new Candidate
                {
                    Id = Guid.NewGuid(), TestingId = a.TestingId, FirstName = a.FirstName, LastName = a.LastName,
                    NativeFirstName = a.NativeFirstName, NativeLastName = a.NativeLastName, Phone = a.Phone,
                };
                candidates[a.TestingId] = cand;
                db.Candidates.Add(cand);
            }
            var appt = new Appointment
            {
                Id = Guid.NewGuid(), SiteCode = site, RoomId = rooms[a.RoomCode].Id, CandidateId = cand.Id, Ccid = a.Ccid, RegId = a.RegId,
                Client = a.Client, ExamCode = a.ExamCode, ExamTitle = a.ExamTitle, ExamFormCode = a.ExamForm, LengthMinutes = a.LengthMinutes,
                Language = a.Language, StartsAt = SiteTime.ToUtc(a.Start, tz), Deliverable = a.Deliverable, Status = a.Status,
            };
            // Imported as already admitted: a placeholder photo stands in for the admission photo.
            if (a.Status != AppointmentStatus.Scheduled && File.Exists(placeholder))
            {
                await using var png = File.OpenRead(placeholder);
                var stored = await store.SaveAsync(png, "image/png");
                var ev = new EvidenceFile
                {
                    Id = Guid.NewGuid(), AppointmentId = appt.Id, Kind = EvidenceKinds.Photo, ContentType = "image/png",
                    StorageKey = stored.Key, Sha256 = stored.Sha256, Size = stored.Size, CreatedAt = clock.GetUtcNow(),
                };
                db.Evidence.Add(ev);
                appt.PhotoEvidenceId = ev.Id;
                appt.VerifiedSteps = "1,2,3,4,5,6,7";
            }
            db.Appointments.Add(appt);
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
