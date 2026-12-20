using System.Globalization;
using System.Text.Json;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;

namespace ExamCenter.Server.Services;

public sealed class ServerOptions
{
    /// <summary>Folder that holds exam forms and seed media (defaults to &lt;app&gt;/Content).</summary>
    public string ContentRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "Content");
    /// <summary>Private evidence store (photos, signatures). Must not be a static web folder.</summary>
    public string EvidenceRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, "evidence");
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(12);
    public long MaxEvidenceBytes { get; set; } = 5 * 1024 * 1024;
}

public sealed class SiteTime(ExamCenterDb db)
{
    private readonly Dictionary<string, TimeZoneInfo> _cache = [];

    public async Task<TimeZoneInfo> ZoneAsync(string siteCode)
    {
        if (_cache.TryGetValue(siteCode, out var tz)) return tz;
        var site = await db.Sites.AsNoTracking().FirstAsync(s => s.Code == siteCode);
        tz = TimeZoneInfo.FindSystemTimeZoneById(site.TimeZoneId);
        _cache[siteCode] = tz;
        return tz;
    }

    public static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo tz) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz), TimeSpan.Zero);

    public static DateTime ToLocal(DateTimeOffset utc, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(utc, tz).DateTime;
}

public sealed record AppointmentQuery(
    string? Date, int? Hour, string? WeekStart, Guid? RoomId, string? Status, string? Q, string? Ccid, int Page = 1, int PageSize = 200);

public sealed class AppointmentService(
    ExamCenterDb db, StaffContext staff, SiteTime siteTime, TimeProvider clock, IdempotencyStore idempotency, EvidenceStore evidenceStore)
{
    public async Task<IResult> CreateFromCandidateSetupAsync(CreateCandidateAppointmentRequest req, string? key)
    {
        const string route = "candidate-setup";
        if (string.IsNullOrWhiteSpace(key)) throw ApiException.Validation("An Idempotency-Key is required.");
        if (string.IsNullOrWhiteSpace(req.FirstName) || string.IsNullOrWhiteSpace(req.LastName) || string.IsNullOrWhiteSpace(req.RegId))
            throw ApiException.Validation("FirstName, LastName and RegID are required.");
        if (!DateTime.TryParseExact($"{req.Date}T{req.Time}", "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            throw ApiException.Validation("Enter Date as YYYY-MM-DD and Time as HH:MM.");
        if (string.IsNullOrWhiteSpace(req.RoomCode)) throw ApiException.Validation("RoomCode is required.");

        var roomCode = req.RoomCode.Trim().ToUpperInvariant();
        var room = await db.Rooms.SingleOrDefaultAsync(r => r.SiteCode == staff.SiteCode && r.Code == roomCode)
                   ?? throw ApiException.Validation($"Room {roomCode} does not exist at this site.");
        Require(Permissions.AdmissionsRead, room.Id);
        Require(Permissions.AdmissionsAdmit, room.Id);
        Require(Permissions.DeliveryRead, room.Id);
        Require(Permissions.DeliveryMarkPresent, room.Id);
        Require(Permissions.DeliveryStart, room.Id);

        if (await idempotency.FindAsync(key, staff.StaffId, route) is { } replay) return replay;
        if (staff.WorkstationId is { } workstationId &&
            !await db.Workstations.AsNoTracking().AnyAsync(w => w.Id == workstationId && w.SiteCode == staff.SiteCode && w.RoomId == room.Id))
            throw ApiException.Validation($"Workstation {workstationId} is not in {room.Name}. Use that room's workstation for Candidate setup.");

        var zone = await siteTime.ZoneAsync(staff.SiteCode);
        if (zone.IsInvalidTime(local)) throw ApiException.Validation("That time does not exist in the site's time zone.");
        var candidate = new Candidate
        {
            Id = Guid.NewGuid(), FirstName = req.FirstName.Trim(), LastName = req.LastName.Trim(), Phone = req.Phone?.Trim(),
        };
        candidate.TestingId = $"DM-{candidate.Id:N}".ToUpperInvariant();
        var appointment = new Appointment
        {
            Id = Guid.NewGuid(), SiteCode = staff.SiteCode, RoomId = room.Id, Room = room, Candidate = candidate,
            CandidateId = candidate.Id, Ccid = req.Ccid?.Trim(), RegId = req.RegId.Trim(), StartsAt = SiteTime.ToUtc(local, zone),
            Client = "Exam Center English", ExamCode = ReadinessSample.ExamCode, ExamFormCode = ReadinessSample.FormCode,
            ExamTitle = ReadinessSample.Title, LengthMinutes = ReadinessSample.DurationMinutes, Status = AppointmentStatus.Scheduled,
        };
        db.Appointments.Add(appointment);
        db.Events.Add(NewEvent(appointment, appointment.Status, appointment.Status, "CREATE_APPOINTMENT", null));
        var response = ToDto(appointment, zone);
        try
        {
            await idempotency.SaveAsync(key, staff.StaffId, route, 200, response);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await idempotency.FindAsync(key, staff.StaffId, route) is { } concurrentReplay) return concurrentReplay;
            throw;
        }
        return Results.Ok(response);
    }

    // ---------- Reads ----------

    public async Task<PagedResult<AppointmentDto>> ListAsync(AppointmentQuery q)
    {
        var tz = await siteTime.ZoneAsync(staff.SiteCode);
        var query = ReadableAppointments();

        if (q.RoomId is { } room) query = query.Where(a => a.RoomId == room);

        if (!string.IsNullOrWhiteSpace(q.Date))
        {
            var day = ParseDate(q.Date);
            var from = q.Hour is { } h ? day.AddHours(h) : day;
            var to = q.Hour is not null ? from.AddHours(1) : day.AddDays(1);
            var fromUtc = SiteTime.ToUtc(from, tz);
            var toUtc = SiteTime.ToUtc(to, tz);
            query = query.Where(a => a.StartsAt >= fromUtc && a.StartsAt < toUtc);
        }
        else if (!string.IsNullOrWhiteSpace(q.WeekStart))
        {
            var week = ParseDate(q.WeekStart);
            var fromUtc = SiteTime.ToUtc(week, tz);
            var toUtc = SiteTime.ToUtc(week.AddDays(7), tz);
            query = query.Where(a => a.StartsAt >= fromUtc && a.StartsAt < toUtc);
        }

        if (!string.IsNullOrWhiteSpace(q.Status))
        {
            var statuses = q.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ParseStatus).ToList();
            query = query.Where(a => statuses.Contains(a.Status));
        }

        if (!string.IsNullOrWhiteSpace(q.Ccid))
        {
            var ccid = q.Ccid.Trim();
            query = query.Where(a => a.Ccid == ccid);
        }

        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var term = q.Q.Trim().ToLower();
            query = query.Where(a =>
                a.Candidate!.FirstName.ToLower().Contains(term) || a.Candidate.LastName.ToLower().Contains(term) ||
                a.Candidate.TestingId.ToLower().Contains(term) || a.RegId.Contains(term));
        }

        var total = await query.CountAsync();
        var pageSize = Math.Clamp(q.PageSize, 1, 500);
        var page = Math.Max(1, q.Page);
        var items = await query
            .OrderBy(a => a.StartsAt).ThenBy(a => a.Candidate!.LastName).ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        return new PagedResult<AppointmentDto>(items.Select(a => ToDto(a, tz)).ToList(), total, page, pageSize);
    }

    /// <summary>Counts per site-local date and hour for the Schedule grid, before any paging.</summary>
    public async Task<IReadOnlyList<HourCountDto>> HourCountsAsync(string weekStart, Guid? roomId)
    {
        var tz = await siteTime.ZoneAsync(staff.SiteCode);
        var week = ParseDate(weekStart);
        var fromUtc = SiteTime.ToUtc(week, tz);
        var toUtc = SiteTime.ToUtc(week.AddDays(7), tz);
        var query = ReadableAppointments().Where(a => a.StartsAt >= fromUtc && a.StartsAt < toUtc);
        if (roomId is { } room) query = query.Where(a => a.RoomId == room);
        var starts = await query.Select(a => a.StartsAt).ToListAsync();
        return starts
            .Select(s => SiteTime.ToLocal(s, tz))
            .GroupBy(l => (Date: l.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.Hour))
            .Select(g => new HourCountDto(g.Key.Date, g.Key.Hour, g.Count()))
            .OrderBy(c => c.Date).ThenBy(c => c.Hour)
            .ToList();
    }

    public async Task<AppointmentDetailDto> GetAsync(Guid id)
    {
        var a = await LoadReadableAsync(id);
        var tz = await siteTime.ZoneAsync(staff.SiteCode);
        var attemptId = await db.Attempts.Where(t => t.AppointmentId == id).Select(t => (Guid?)t.Id).FirstOrDefaultAsync();
        var phone = staff.Has(Permissions.AdmissionsPhone, a.RoomId) ? a.Candidate!.Phone : null;
        var steps = a.VerifiedSteps.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        return new AppointmentDetailDto(ToDto(a, tz), phone, steps, a.SignatureEvidenceId, attemptId);
    }

    public async Task<IReadOnlyList<RoomDto>> RoomsAsync()
    {
        var readable = ReadableRooms();
        var rooms = await db.Rooms.AsNoTracking().Where(r => r.SiteCode == staff.SiteCode).OrderBy(r => r.Code).ToListAsync();
        return rooms.Where(r => readable is null || readable.Contains(r.Id)).Select(r => new RoomDto(r.Id, r.Code, r.Name)).ToList();
    }

    // ---------- Evidence ----------

    public async Task<EvidenceDto> UploadEvidenceAsync(Guid id, string kind, string contentType, Stream body)
    {
        var a = await LoadReadableAsync(id);
        Require(Permissions.AdmissionsAdmit, a.RoomId);
        if (kind is not (EvidenceKinds.Photo or EvidenceKinds.Signature)) throw ApiException.Validation("Evidence kind must be photo or signature.");
        if (contentType is not ("image/png" or "image/jpeg")) throw ApiException.Validation("Evidence must be a PNG or JPEG image.");
        if (a.Status != AppointmentStatus.Scheduled) throw ApiException.InvalidState("Evidence can only be added before admission.", await DtoAsync(a));

        var stored = await evidenceStore.SaveAsync(body, contentType);
        var file = new EvidenceFile
        {
            Id = Guid.NewGuid(), AppointmentId = a.Id, Kind = kind, ContentType = contentType,
            StorageKey = stored.Key, Sha256 = stored.Sha256, Size = stored.Size,
            CreatedBy = staff.StaffId, CreatedAt = clock.GetUtcNow(),
        };
        db.Evidence.Add(file);
        await db.SaveChangesAsync();
        return new EvidenceDto(file.Id, file.Kind, file.ContentType, file.Size);
    }

    public async Task<(Stream Stream, string ContentType)> OpenEvidenceAsync(Guid id, Guid evidenceId)
    {
        var a = await LoadReadableAsync(id);
        var file = await db.Evidence.AsNoTracking().FirstOrDefaultAsync(e => e.Id == evidenceId && e.AppointmentId == a.Id)
                   ?? throw ApiException.NotFound("Evidence");
        return (evidenceStore.Open(file.StorageKey), file.ContentType);
    }

    // ---------- Transitions ----------

    public Task<IResult> AdmitAsync(Guid id, AdmitRequest req, string? idempotencyKey) =>
        Transition(id, "admit", idempotencyKey, async a =>
        {
            await ValidateAdmissionAsync(a, req.ExpectedVersion);
            var missing = Enumerable.Range(1, 7).Except(req.CompletedSteps).ToList();
            if (missing.Count > 0) throw ApiException.Validation($"Admission steps not completed: {string.Join(", ", missing)}.");
            if (!req.IdVerified) throw ApiException.Validation("The identification document has not been verified.");
            if (!req.SignatureMatched) throw ApiException.Validation("The signature has not been matched to the identification document.");
            await RequireEvidenceAsync(a.Id, req.PhotoEvidenceId, EvidenceKinds.Photo);
            await RequireEvidenceAsync(a.Id, req.SignatureEvidenceId, EvidenceKinds.Signature);

            a.PhotoEvidenceId = req.PhotoEvidenceId;
            a.SignatureEvidenceId = req.SignatureEvidenceId;
            a.VerifiedSteps = string.Join(',', req.CompletedSteps.Distinct().Order());
            return Move(a, AppointmentStatus.Admitted, "ADMIT",
                JsonSerializer.Serialize(new { photo = req.PhotoEvidenceId, signature = req.SignatureEvidenceId, steps = a.VerifiedSteps }));
        });

    public Task<IResult> AdmitChecklistAsync(Guid id, AdmitChecklistRequest req, string? idempotencyKey) =>
        Transition(id, "admit-checklist", idempotencyKey, async a =>
        {
            await ValidateAdmissionAsync(a, req.ExpectedVersion);
            return CompleteChecklistAdmission(a, req.CompletedSteps);
        });

    public Task<IResult> AdmitAndStartAsync(Guid id, AdmitChecklistRequest req, string? idempotencyKey) =>
        Transition(id, "admit-and-start", idempotencyKey, async a =>
        {
            await ValidateAdmissionAsync(a, req.ExpectedVersion);
            Require(Permissions.DeliveryMarkPresent, a.RoomId);
            Require(Permissions.DeliveryStart, a.RoomId);
            Require(Permissions.DeliveryRead, a.RoomId);
            var attempt = await PrepareAttemptAsync(a, staff.WorkstationId);
            CompleteChecklistAdmission(a, req.CompletedSteps);
            Move(a, AppointmentStatus.Present, "MARK_PRESENT", null);
            return StartAttempt(a, attempt);
        });

    public Task<IResult> AdmitDirectAsync(Guid id, VersionedRequest req, string? idempotencyKey) =>
        Transition(id, "admit-direct", idempotencyKey, async a =>
        {
            await ValidateAdmissionAsync(a, req.ExpectedVersion);
            var canStart = staff.Has(Permissions.DeliveryMarkPresent, a.RoomId) &&
                staff.Has(Permissions.DeliveryStart, a.RoomId) && staff.Has(Permissions.DeliveryRead, a.RoomId);
            var attempt = canStart ? await PrepareAttemptAsync(a, staff.WorkstationId) : null;

            a.VerifiedSteps = "";
            Move(a, AppointmentStatus.Admitted, "ADMIT", """{"mode":"direct"}""");
            if (attempt is null) return () => new DirectAdmissionResponse(null);

            Move(a, AppointmentStatus.Present, "MARK_PRESENT", null);
            var started = StartAttempt(a, attempt);
            return () => new DirectAdmissionResponse(started());
        });

    private Func<object> CompleteChecklistAdmission(Appointment a, IReadOnlyList<int> completedSteps)
    {
        if (completedSteps is null || !completedSteps.Order().SequenceEqual(Enumerable.Range(1, 6)))
            throw ApiException.Validation("Complete all six admission checks.");

        a.VerifiedSteps = "1,2,3,4,5,6";
        return Move(a, AppointmentStatus.Admitted, "ADMIT",
            JsonSerializer.Serialize(new { checklist = "six-step", steps = a.VerifiedSteps }));
    }

    private async Task ValidateAdmissionAsync(Appointment a, int expectedVersion)
    {
        Require(Permissions.AdmissionsAdmit, a.RoomId);
        await ExpectAsync(a, expectedVersion, AppointmentStatus.Scheduled);
        if (!a.Deliverable) throw ApiException.InvalidState("This appointment is not deliverable.", await DtoAsync(a));
    }

    public Task<IResult> RevokeAsync(Guid id, VersionedRequest req, string? idempotencyKey) =>
        Transition(id, "revoke", idempotencyKey, async a =>
        {
            Require(Permissions.AdmissionsRevoke, a.RoomId);
            await ExpectAsync(a, req.ExpectedVersion, AppointmentStatus.Admitted);
            // Evidence rows and the ADMIT event stay for audit; the appointment drops its references.
            var details = JsonSerializer.Serialize(new { photo = a.PhotoEvidenceId, signature = a.SignatureEvidenceId, steps = a.VerifiedSteps });
            a.PhotoEvidenceId = null;
            a.SignatureEvidenceId = null;
            a.VerifiedSteps = "";
            return Move(a, AppointmentStatus.Scheduled, "REVOKE_ADMISSION", details);
        });

    public Task<IResult> ResetAdmissionAsync(Guid id, VersionedRequest req, string? idempotencyKey) =>
        Transition(id, "reset-admission", idempotencyKey, async a =>
        {
            Require(Permissions.AdmissionsRevoke, a.RoomId);
            if (a.Version != req.ExpectedVersion) throw ApiException.Conflict(await DtoAsync(a));
            if (a.Status is not (AppointmentStatus.Admitted or AppointmentStatus.Present or AppointmentStatus.Started or AppointmentStatus.Submitted))
                throw ApiException.InvalidState("Reset is available after admission.", await DtoAsync(a));

            var attempt = await db.Attempts.SingleOrDefaultAsync(t => t.AppointmentId == a.Id);
            var archivedId = attempt is null ? (Guid?)null : ArchiveAttempt(a, attempt);
            var details = JsonSerializer.Serialize(new
            {
                archivedAppointment = archivedId, attempt = attempt?.Id, photo = a.PhotoEvidenceId,
                signature = a.SignatureEvidenceId, steps = a.VerifiedSteps,
            });
            a.PhotoEvidenceId = null;
            a.SignatureEvidenceId = null;
            a.WorkstationId = null;
            a.VerifiedSteps = "";
            return Move(a, AppointmentStatus.Scheduled, "RESET_ADMISSION", details);
        });

    private Guid ArchiveAttempt(Appointment original, ExamAttempt attempt)
    {
        var archive = new Appointment
        {
            Id = Guid.NewGuid(), SiteCode = original.SiteCode, RoomId = original.RoomId, CandidateId = original.CandidateId,
            Ccid = original.Ccid, RegId = original.RegId, Client = original.Client, ExamCode = original.ExamCode,
            ExamTitle = original.ExamTitle, ExamFormCode = original.ExamFormCode, LengthMinutes = original.LengthMinutes,
            Language = original.Language, StartsAt = original.StartsAt, RequiresWorkstation = original.RequiresWorkstation,
            WorkstationId = original.WorkstationId, PhotoEvidenceId = original.PhotoEvidenceId,
            SignatureEvidenceId = original.SignatureEvidenceId, VerifiedSteps = original.VerifiedSteps,
            Deliverable = false, Status = AppointmentStatus.Archived,
        };
        db.Appointments.Add(archive);
        attempt.AppointmentId = archive.Id;
        if (!attempt.IsSubmitted)
        {
            attempt.IsSubmitted = true;
            var now = clock.GetUtcNow();
            attempt.SubmittedAt = now < attempt.ExpiresAt ? now : attempt.ExpiresAt;
        }
        return archive.Id;
    }

    public Task<IResult> MarkPresentAsync(Guid id, VersionedRequest req, string? idempotencyKey) =>
        Transition(id, "mark-present", idempotencyKey, async a =>
        {
            Require(Permissions.DeliveryMarkPresent, a.RoomId);
            await ExpectAsync(a, req.ExpectedVersion, AppointmentStatus.Admitted);
            return Move(a, AppointmentStatus.Present, "MARK_PRESENT", null);
        });

    public async Task<IResult> StartAsync(Guid id, StartRequest req, string? idempotencyKey)
    {
        // A resend after a lost response returns the attempt that already exists.
        var existing = await db.Attempts.AsNoTracking().FirstOrDefaultAsync(t => t.AppointmentId == id);
        if (existing is not null)
        {
            var a = await LoadReadableAsync(id);
            Require(Permissions.DeliveryStart, a.RoomId);
            if (a.Status == AppointmentStatus.Archived)
                throw ApiException.InvalidState("This attempt was archived by an admission reset.", await DtoAsync(a));
            return Results.Ok(new StartResponse(existing.Id, existing.ExamFormCode, existing.ExamFormVersion, existing.ExpiresAt, await DtoAsync(a)));
        }

        return await Transition(id, "start", idempotencyKey, async a =>
        {
            Require(Permissions.DeliveryStart, a.RoomId);
            await ExpectAsync(a, req.ExpectedVersion, AppointmentStatus.Present);

            var attempt = await PrepareAttemptAsync(a, req.WorkstationId ?? staff.WorkstationId);
            return StartAttempt(a, attempt);
        });
    }

    private async Task<ExamAttempt> PrepareAttemptAsync(Appointment a, string? workstationId)
    {
        if (workstationId is not null)
        {
            var ws = await db.Workstations.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workstationId && w.SiteCode == a.SiteCode);
            if (ws is null || ws.RoomId != a.RoomId) throw ApiException.Validation($"Workstation {workstationId} is not in {a.Room!.Name}.");
        }
        else if (a.RequiresWorkstation)
        {
            throw ApiException.Validation("This exam requires a workstation. Configure the workstation ID and try again.");
        }

        var form = await db.ExamForms.AsNoTracking()
            .Where(f => f.Code == a.ExamFormCode && f.IsReady)
            .OrderByDescending(f => f.Version).FirstOrDefaultAsync();
        if (form is null)
            throw new ApiException(409, ErrorCodes.ExamNotReady,
                $"The exam content is not ready. The appointment stays {AppointmentStatusText.Label(a.Status)}; try again later.", await DtoAsync(a));

        var now = clock.GetUtcNow();
        return new ExamAttempt
        {
            Id = Guid.NewGuid(), AppointmentId = a.Id, ExamFormCode = form.Code, ExamFormVersion = form.Version,
            WorkstationId = workstationId, StartedAt = now, ExpiresAt = now.AddMinutes(form.DurationMinutes),
        };
    }

    private Func<StartResponse> StartAttempt(Appointment a, ExamAttempt attempt)
    {
        db.Attempts.Add(attempt);
        a.WorkstationId = attempt.WorkstationId;
        if (attempt.ExamFormCode == ReadinessSample.FormCode)
            a.LengthMinutes = (int)(attempt.ExpiresAt - attempt.StartedAt).TotalMinutes;
        Move(a, AppointmentStatus.Started, "START",
            JsonSerializer.Serialize(new { attempt = attempt.Id, form = attempt.ExamFormCode, version = attempt.ExamFormVersion }));
        return () => new StartResponse(attempt.Id, attempt.ExamFormCode, attempt.ExamFormVersion, attempt.ExpiresAt, ToDtoUnsafe(a));
    }

    public async Task<CaseDto> ReportInvalidIdAsync(Guid id, ReportCaseRequest req)
    {
        var a = await LoadReadableAsync(id);
        Require(Permissions.AdmissionsAdmit, a.RoomId);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw ApiException.Validation("Enter a reason for the case.");
        var ev = NewEvent(a, a.Status, a.Status, "CASE_INVALID_ID", JsonSerializer.Serialize(new { reason = req.Reason.Trim() }));
        db.Events.Add(ev);
        await db.SaveChangesAsync();
        return new CaseDto(ev.Id, a.Id, req.Reason.Trim(), ev.OccurredAt);
    }

    // ---------- Internals ----------

    private TimeZoneInfo? _tz;

    /// <summary>
    /// Runs one state change in a transaction: idempotency replay, version check, update, audit event and
    /// the stored idempotent response all commit together. A concurrent writer gets 409 with the latest record.
    /// </summary>
    private async Task<IResult> Transition(Guid id, string action, string? idempotencyKey, Func<Appointment, Task<Func<object>>> apply)
    {
        var route = $"{action}:{id}";
        if (await idempotency.FindAsync(idempotencyKey, staff.StaffId, route) is { } replay) return replay;

        _tz = await siteTime.ZoneAsync(staff.SiteCode);
        await using var tx = await db.Database.BeginTransactionAsync();
        var a = await LoadReadableAsync(id, tracking: true);
        var result = await apply(a);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            var current = await LoadReadableAsync(id);
            throw ApiException.Conflict(ToDto(current, _tz));
        }

        var body = result();
        await idempotency.SaveAsync(idempotencyKey, staff.StaffId, route, 200, body);
        await tx.CommitAsync();
        return Results.Json(body, ApiJson.Options);
    }

    private Func<object> Move(Appointment a, AppointmentStatus to, string action, string? details)
    {
        var from = a.Status;
        a.Status = to;
        a.Version += 1;
        db.Events.Add(NewEvent(a, from, to, action, details));
        return () => ToDtoUnsafe(a);
    }

    private AppointmentEvent NewEvent(Appointment a, AppointmentStatus from, AppointmentStatus to, string action, string? details) => new()
    {
        Id = Guid.NewGuid(), AppointmentId = a.Id, Action = action, FromStatus = from, ToStatus = to,
        StaffAccountId = staff.StaffId, WorkstationId = staff.WorkstationId, RoomId = a.RoomId,
        OccurredAt = clock.GetUtcNow(), Details = details,
    };

    private async Task ExpectAsync(Appointment a, int expectedVersion, AppointmentStatus expected)
    {
        if (a.Version != expectedVersion) throw ApiException.Conflict(await DtoAsync(a));
        if (a.Status != expected)
            throw ApiException.InvalidState(
                $"The appointment is {AppointmentStatusText.Label(a.Status)}; this action needs {AppointmentStatusText.Label(expected)}.",
                await DtoAsync(a));
    }

    private async Task RequireEvidenceAsync(Guid appointmentId, Guid evidenceId, string kind)
    {
        var ok = await db.Evidence.AnyAsync(e => e.Id == evidenceId && e.AppointmentId == appointmentId && e.Kind == kind);
        if (!ok) throw ApiException.Validation($"The {kind} has not been saved for this appointment.");
    }

    private void Require(string permission, Guid roomId)
    {
        if (!staff.Has(permission, roomId)) throw ApiException.Forbidden();
    }

    private HashSet<Guid>? ReadableRooms()
    {
        var am = staff.RoomsWith(Permissions.AdmissionsRead);
        var dm = staff.RoomsWith(Permissions.DeliveryRead);
        if (!staff.HasAny(Permissions.AdmissionsRead) && !staff.HasAny(Permissions.DeliveryRead)) throw ApiException.Forbidden();
        if ((staff.HasAny(Permissions.AdmissionsRead) && am is null) || (staff.HasAny(Permissions.DeliveryRead) && dm is null)) return null;
        var rooms = new HashSet<Guid>();
        if (am is not null) rooms.UnionWith(am);
        if (dm is not null) rooms.UnionWith(dm);
        return rooms;
    }

    private IQueryable<Appointment> ReadableAppointments()
    {
        var rooms = ReadableRooms();
        var q = db.Appointments.AsNoTracking().Include(a => a.Candidate).Include(a => a.Room)
            .Where(a => a.SiteCode == staff.SiteCode && a.Status != AppointmentStatus.Archived);
        if (rooms is not null) q = q.Where(a => rooms.Contains(a.RoomId));
        return q;
    }

    private async Task<Appointment> LoadReadableAsync(Guid id, bool tracking = false)
    {
        var rooms = ReadableRooms();
        var q = db.Appointments.Include(a => a.Candidate).Include(a => a.Room).Where(a => a.Id == id && a.SiteCode == staff.SiteCode);
        if (!tracking) q = q.AsNoTracking();
        var a = await q.FirstOrDefaultAsync() ?? throw ApiException.NotFound("Appointment");
        if (rooms is not null && !rooms.Contains(a.RoomId)) throw ApiException.NotFound("Appointment");
        return a;
    }

    private async Task<AppointmentDto> DtoAsync(Appointment a) => ToDto(a, await siteTime.ZoneAsync(a.SiteCode));

    private AppointmentDto ToDtoUnsafe(Appointment a) => ToDto(a, _tz!);

    public static AppointmentDto ToDto(Appointment a, TimeZoneInfo tz) => new(
        a.Id, a.StartsAt, SiteTime.ToLocal(a.StartsAt, tz).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        a.Candidate!.FirstName, a.Candidate.LastName, a.Candidate.NativeFirstName, a.Candidate.NativeLastName,
        a.Candidate.TestingId, a.Ccid, a.RegId, a.Client,
        a.ExamFormCode == ReadinessSample.FormCode ? ReadinessSample.ExamCode : a.ExamCode,
        a.ExamFormCode == ReadinessSample.FormCode ? ReadinessSample.Title : a.ExamTitle,
        a.ExamFormCode == ReadinessSample.FormCode && a.Status < AppointmentStatus.Started ? ReadinessSample.DurationMinutes : a.LengthMinutes,
        a.Language,
        a.Deliverable, a.Status, a.RoomId, a.Room!.Name, a.WorkstationId, a.PhotoEvidenceId, a.Version);

    private static DateTime ParseDate(string s) =>
        DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : throw ApiException.Validation("Dates must use the yyyy-MM-dd format.");

    private static AppointmentStatus ParseStatus(string s) =>
        Enum.TryParse<AppointmentStatus>(s.Replace("_", ""), ignoreCase: true, out var st)
            ? st : throw ApiException.Validation($"Unknown status '{s}'.");
}
