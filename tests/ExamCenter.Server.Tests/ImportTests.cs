using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using ExamCenter.Contracts;
using ExamCenter.Server.Services;

namespace ExamCenter.Server.Tests;

public sealed class ImportTests
{
    private static readonly DateTime Day = new(2026, 11, 20);

    private static MemoryStream Template(Action<XLWorkbook>? edit = null)
    {
        var ms = new MemoryStream();
        Workbook.Write(Seeder.DemoData(new DemoSeedOptions(), Day), ms);
        if (edit is not null)
        {
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            edit(wb);
            ms = new MemoryStream();
            wb.SaveAs(ms);
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Template_round_trips_through_the_reader()
    {
        var result = Workbook.Read(Template());
        Assert.True(result.Ok, string.Join("\n", result.Errors));
        var data = result.Data!;
        Assert.Equal(2, data.Rooms.Count);
        Assert.Equal(3, data.Staff.Count);
        Assert.Equal(10, data.Schedule.Count);
        var nguyen = data.Schedule.Single(a => a.LastName == "Nguyen");
        Assert.Equal(Day.AddHours(16).AddMinutes(30), nguyen.Start);
        Assert.Equal("Nguyễn", nguyen.NativeLastName);
        Assert.Equal("735104207", nguyen.RegId);
        Assert.False(data.Schedule.Single(a => a.LastName == "Rao").Deliverable);
        Assert.Equal(["R02"], data.Staff.Single(s => s.Username == "proctor.demo").Rooms);
    }

    [Fact]
    public void Errors_are_reported_per_row_and_nothing_is_returned()
    {
        var result = Workbook.Read(Template(wb =>
        {
            var schedule = wb.Worksheet(Workbook.ScheduleSheet);
            schedule.Cell(2, 1).Value = "not a date";
            schedule.Cell(3, 3).Value = "R99";
            schedule.Cell(4, 18).Value = "Started";
            var staff = wb.Worksheet(Workbook.StaffSheet);
            staff.Cell(3, 1).Value = "admissions.demo"; // duplicate username
            staff.Cell(2, 2).Value = "123";             // short password
            staff.Cell(2, 4).Value = "Boss";            // unknown role
        }));
        Assert.False(result.Ok);
        Assert.Null(result.Data);
        var text = string.Join("\n", result.Errors);
        Assert.Contains("Schedule row 2: Date", text);
        Assert.Contains("Schedule row 3: Room 'R99'", text);
        Assert.Contains("Schedule row 4: Status", text);
        Assert.Contains("Staff row 3: Duplicate username", text);
        Assert.Contains("Staff row 2: Password", text);
        Assert.Contains("Staff row 2: Role", text);
    }

    [Fact]
    public void Missing_sheet_or_column_is_reported()
    {
        var result = Workbook.Read(Template(wb =>
        {
            wb.Worksheet(Workbook.WorkstationsSheet).Delete();
            wb.Worksheet(Workbook.RoomsSheet).Cell(1, 2).Value = "Name";
        }));
        var text = string.Join("\n", result.Errors);
        Assert.Contains("Workstations: Sheet is missing", text);
        Assert.Contains("Rooms row 1: Missing column(s): RoomName", text);
    }

    [Fact]
    public async Task Import_replaces_all_data_and_new_accounts_can_sign_in()
    {
        await using var app = await TestApp.StartAsync();
        var (oldClient, _) = await app.LoginAsync("supervisor.demo");

        var file = Template(wb =>
        {
            var staff = wb.Worksheet(Workbook.StaffSheet);
            staff.Row(3).Delete(); // proctor.demo
            staff.Cell(2, 1).Value = "lan.tran";
            staff.Cell(2, 2).Value = "secret-123";
            var rooms = wb.Worksheet(Workbook.RoomsSheet);
            rooms.Cell(2, 2).Value = "Lab A";
            var schedule = wb.Worksheet(Workbook.ScheduleSheet);
            schedule.Cell(2, 5).Value = "Lan";
            schedule.Cell(2, 6).Value = "Pham";
        });
        var result = await app.App.Services.ImportWorkbookAsync(file);
        Assert.True(result.Ok, string.Join("\n", result.Errors));

        // Old sessions and accounts are gone.
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldClient.GetAsync("/api/v1/appointments")).StatusCode);
        var gone = await app.Anonymous().PostAsJsonAsync("/api/v1/auth/sessions", new LoginRequest("proctor.demo", TestApp.Password, null), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, gone.StatusCode);

        var login = await app.Anonymous().PostAsJsonAsync("/api/v1/auth/sessions", new LoginRequest("lan.tran", "secret-123", null), ApiJson.Options);
        var session = await login.ReadAsync<SessionDto>();
        Assert.Equal([Areas.Admissions], session.Areas);

        var (am, _) = await app.LoginAsync("supervisor.demo");
        var rooms = await (await am.GetAsync("/api/v1/rooms")).ReadAsync<List<RoomDto>>();
        Assert.Contains(rooms, r => r.Name == "Lab A");
        var pham = await am.FindAsync("Pham");
        Assert.Equal("Lan", pham.CandidateFirstName);
        Assert.Equal(AppointmentStatus.Scheduled, pham.Status);
        Assert.NotNull((await am.FindAsync("Chen")).PhotoEvidenceId); // imported as Admitted → placeholder photo
    }

    [Fact]
    public async Task Invalid_workbook_changes_nothing()
    {
        await using var app = await TestApp.StartAsync();
        var result = await app.App.Services.ImportWorkbookAsync(Template(wb => wb.Worksheet(Workbook.StaffSheet).Cell(2, 4).Value = "Boss"));
        Assert.False(result.Ok);
        var (am, _) = await app.LoginAsync("admissions.demo");
        Assert.Equal("Jordan", (await am.FindAsync("Jordan")).CandidateLastName);
    }
}
