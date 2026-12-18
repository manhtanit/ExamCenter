using System.Text.Json;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

public sealed class DemoSeedOptions
{
    public string SiteCode { get; set; } = "1042";
    public string SiteName { get; set; } = "Exam Center Demo Site";
    public string TimeZoneId { get; set; } = "Asia/Ho_Chi_Minh";
    /// <summary>Password of the three demo accounts. Demo data only — never use on a real site.</summary>
    public string Password { get; set; } = "demo123";
}

public static class Seeder
{
    public const string ExamFormCode = "L3-ENG-PRACTICE";
    public static readonly Guid Room01 = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid Room02 = Guid.Parse("10000000-0000-0000-0000-000000000002");

    private sealed record FormFile(string Code, int Version, string Title, int DurationMinutes, List<ExamSectionDto> Sections);

    /// <summary>Loads the form manifests in Content into ExamForms. Versioned manifests share their directory's media.</summary>
    public static async Task SeedExamFormsAsync(ExamCenterDb db, ServerOptions options)
    {
        if (!Directory.Exists(options.ContentRoot)) return;
        foreach (var file in Directory.EnumerateFiles(options.ContentRoot, "form*.json", SearchOption.AllDirectories))
        {
            var form = JsonSerializer.Deserialize<FormFile>(await File.ReadAllTextAsync(file), ApiJson.Options)!;
            if (await db.ExamForms.AnyAsync(f => f.Code == form.Code && f.Version == form.Version)) continue;
            var content = new ExamContentDto(form.Title, form.DurationMinutes, form.Sections);
            db.ExamForms.Add(new ExamForm
            {
                Code = form.Code, Version = form.Version, Title = form.Title, DurationMinutes = form.DurationMinutes, IsReady = true,
                ContentJson = JsonSerializer.Serialize(content, ApiJson.Options),
                MediaFolder = Path.GetRelativePath(options.ContentRoot, Path.GetDirectoryName(file)!),
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Demo data (also the content of the import template): appointments for today and tomorrow in site time.</summary>
    public static ImportData DemoData(DemoSeedOptions demo, DateTime today)
    {
        var n = 0;
        ScheduleItem A(DateTime day, int hour, int minute, string room, string first, string last, AppointmentStatus status,
            bool deliverable = true, string? ccid = null, string? nativeFirst = null, string? nativeLast = null)
        {
            n++;
            return new ScheduleItem(day.AddHours(hour).AddMinutes(minute), room, $"EC{1040 + n}", first, last, nativeFirst, nativeLast,
                $"+84 90 555 {n:D4}", ccid, (735104200 + n).ToString(), "Exam Center English", ReadinessSample.FormCode,
                ReadinessSample.Title, ReadinessSample.DurationMinutes, "ENU", deliverable, status, ReadinessSample.FormCode);
        }

        var all = new List<string>();
        return new ImportData(
            new SiteRow(demo.SiteCode, demo.SiteName, demo.TimeZoneId),
            [new RoomRow("R01", "Room 01"), new RoomRow("R02", "Room 02")],
            [new WorkstationRow("WS-01", "R01"), new WorkstationRow("WS-02", "R02"), new WorkstationRow("WS-03", "R02")],
            [
                new StaffRow("admissions.demo", demo.Password, "Admissions Demo", StaffRoles.Admissions, all),
                new StaffRow("proctor.demo", demo.Password, "Proctor Demo", StaffRoles.Proctor, ["R02"]),
                new StaffRow("supervisor.demo", demo.Password, "Supervisor Demo", StaffRoles.Supervisor, all),
            ],
            [
                A(today, 15, 0, "R02", "Sam", "Rivera", AppointmentStatus.Scheduled),
                A(today, 15, 15, "R02", "Casey", "Chen", AppointmentStatus.Admitted),
                A(today, 15, 30, "R02", "Jamie", "Rao", AppointmentStatus.Scheduled, deliverable: false),
                A(today, 15, 45, "R02", "Alex", "Jordan", AppointmentStatus.Scheduled),
                A(today, 16, 0, "R02", "Taylor", "Green", AppointmentStatus.Present),
                A(today, 16, 15, "R02", "Riley", "Tran", AppointmentStatus.Admitted, ccid: "CC100245"),
                A(today, 16, 30, "R01", "Linh", "Nguyen", AppointmentStatus.Scheduled, ccid: "CC100246", nativeFirst: "Linh", nativeLast: "Nguyễn"),
                A(today, 17, 0, "R01", "Minjun", "Kim", AppointmentStatus.Scheduled, ccid: "CC100247", nativeFirst: "민준", nativeLast: "김"),
                A(today.AddDays(1), 14, 0, "R02", "Morgan", "Lee", AppointmentStatus.Scheduled, ccid: "CC100248"),
                A(today.AddDays(1), 14, 30, "R01", "Jordan", "Pham", AppointmentStatus.Scheduled, ccid: "CC100249"),
            ]);
    }

    /// <summary>Loads <see cref="DemoData"/> into an empty database.</summary>
    public static async Task SeedDemoAsync(ExamCenterDb db, ServerOptions options, DemoSeedOptions demo, TimeProvider clock)
    {
        if (await db.Sites.AnyAsync()) return;
        var tz = TimeZoneInfo.FindSystemTimeZoneById(demo.TimeZoneId);
        var today = SiteTime.ToLocal(clock.GetUtcNow(), tz).Date;
        await DataImporter.ReplaceAllAsync(db, options, DemoData(demo, today), clock);
    }
}
