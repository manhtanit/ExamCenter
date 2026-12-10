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

    /// <summary>Loads every Content/*/form.json into ExamForms (insert only; a new version needs a new number).</summary>
    public static async Task SeedExamFormsAsync(ExamCenterDb db, ServerOptions options)
    {
        if (!Directory.Exists(options.ContentRoot)) return;
        foreach (var file in Directory.EnumerateFiles(options.ContentRoot, "form.json", SearchOption.AllDirectories))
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

    /// <summary>
    /// Demo site, rooms, workstations, three staff accounts and appointments for today and tomorrow (site time).
    /// Runs only on an empty database.
    /// </summary>
    public static async Task SeedDemoAsync(ExamCenterDb db, ServerOptions options, DemoSeedOptions demo, TimeProvider clock)
    {
        if (await db.Sites.AnyAsync()) return;

        var site = demo.SiteCode;
        db.Sites.Add(new Site { Code = site, Name = demo.SiteName, TimeZoneId = demo.TimeZoneId });
        db.Rooms.AddRange(
            new Room { Id = Room01, SiteCode = site, Code = "R01", Name = "Room 01" },
            new Room { Id = Room02, SiteCode = site, Code = "R02", Name = "Room 02" });
        db.Workstations.AddRange(
            new Workstation { Id = "WS-01", SiteCode = site, RoomId = Room01 },
            new Workstation { Id = "WS-02", SiteCode = site, RoomId = Room02 },
            new Workstation { Id = "WS-03", SiteCode = site, RoomId = Room02 });

        var hash = PasswordHasher.Hash(demo.Password);
        StaffAccount Staff(string user, string name, params (string Perm, Guid? Room)[] grants)
        {
            var s = new StaffAccount { Id = Guid.NewGuid(), Username = user, DisplayName = name, PasswordHash = hash, SiteCode = site };
            s.Grants = grants.Select(g => new PermissionGrant { Id = Guid.NewGuid(), StaffAccountId = s.Id, Permission = g.Perm, SiteCode = site, RoomId = g.Room }).ToList();
            return s;
        }

        db.Staff.AddRange(
            Staff("admissions.demo", "Admissions Demo",
                (Permissions.AdmissionsRead, null), (Permissions.AdmissionsAdmit, null), (Permissions.AdmissionsRevoke, null), (Permissions.AdmissionsPhone, null)),
            Staff("proctor.demo", "Proctor Demo",
                (Permissions.DeliveryRead, Room02), (Permissions.DeliveryMarkPresent, Room02), (Permissions.DeliveryStart, Room02)),
            Staff("supervisor.demo", "Supervisor Demo",
                (Permissions.AdmissionsRead, null), (Permissions.AdmissionsAdmit, null), (Permissions.AdmissionsRevoke, null), (Permissions.AdmissionsPhone, null),
                (Permissions.DeliveryRead, null), (Permissions.DeliveryMarkPresent, null), (Permissions.DeliveryStart, null)));

        var tz = TimeZoneInfo.FindSystemTimeZoneById(demo.TimeZoneId);
        var today = SiteTime.ToLocal(clock.GetUtcNow(), tz).Date;

        // Placeholder portrait for appointments that start the demo already admitted.
        var store = new EvidenceStore(options);
        var placeholder = Path.Combine(options.ContentRoot, "seed", "placeholder-photo.png");

        var n = 0;
        async Task Add(DateTime day, int hour, int minute, Guid room, string first, string last, AppointmentStatus status,
            bool deliverable = true, string? ccid = null, string? nativeFirst = null, string? nativeLast = null)
        {
            n++;
            var cand = new Candidate
            {
                Id = Guid.NewGuid(), TestingId = $"EC{1040 + n}", FirstName = first, LastName = last,
                NativeFirstName = nativeFirst, NativeLastName = nativeLast, Phone = $"+84 90 555 {n:D4}",
            };
            var appt = new Appointment
            {
                Id = Guid.NewGuid(), SiteCode = site, RoomId = room, CandidateId = cand.Id, Ccid = ccid,
                RegId = (735104200 + n).ToString(), Client = "Exam Center English", ExamCode = "L3-ENG-W",
                ExamTitle = "Level 3 English Practice (Written)", ExamFormCode = ExamFormCode, LengthMinutes = 120,
                Language = "ENU", StartsAt = SiteTime.ToUtc(day.AddHours(hour).AddMinutes(minute), tz),
                Deliverable = deliverable, Status = status,
            };
            if (status is AppointmentStatus.Admitted or AppointmentStatus.Present && File.Exists(placeholder))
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
            db.Candidates.Add(cand);
            db.Appointments.Add(appt);
        }

        await Add(today, 15, 0, Room02, "Sam", "Rivera", AppointmentStatus.Scheduled);
        await Add(today, 15, 15, Room02, "Casey", "Chen", AppointmentStatus.Admitted);
        await Add(today, 15, 30, Room02, "Jamie", "Rao", AppointmentStatus.Scheduled, deliverable: false);
        await Add(today, 15, 45, Room02, "Alex", "Jordan", AppointmentStatus.Scheduled);
        await Add(today, 16, 0, Room02, "Taylor", "Green", AppointmentStatus.Present);
        await Add(today, 16, 15, Room02, "Riley", "Tran", AppointmentStatus.Admitted, ccid: "CC100245");
        await Add(today, 16, 30, Room01, "Linh", "Nguyen", AppointmentStatus.Scheduled, ccid: "CC100246", nativeFirst: "Linh", nativeLast: "Nguyễn");
        await Add(today, 17, 0, Room01, "Minjun", "Kim", AppointmentStatus.Scheduled, ccid: "CC100247", nativeFirst: "민준", nativeLast: "김");
        await Add(today.AddDays(1), 14, 0, Room02, "Morgan", "Lee", AppointmentStatus.Scheduled, ccid: "CC100248");
        await Add(today.AddDays(1), 14, 30, Room01, "Jordan", "Pham", AppointmentStatus.Scheduled, ccid: "CC100249");

        await db.SaveChangesAsync();
    }
}
