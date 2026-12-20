using System.Net;
using System.Net.Http.Json;
using ExamCenter.Contracts;
using ExamCenter.Server.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExamCenter.Server.Tests;

public sealed class AuthTests
{
    [Fact]
    public async Task Wrong_password_is_rejected_with_the_spec_message()
    {
        await using var app = await TestApp.StartAsync();
        var res = await app.Anonymous().PostAsJsonAsync("/api/v1/auth/sessions", new LoginRequest("proctor.demo", "nope", null), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        var err = await res.ErrorAsync();
        Assert.Equal(ErrorCodes.InvalidCredentials, err.Code);
        Assert.Equal("The user name or password is incorrect.", err.Message);
    }

    [Fact]
    public async Task Login_returns_areas_from_permissions()
    {
        await using var app = await TestApp.StartAsync();
        Assert.Equal([Areas.Admissions], (await app.LoginAsync("admissions.demo")).Session.Areas);
        Assert.Equal([Areas.Delivery], (await app.LoginAsync("proctor.demo", "WS-02")).Session.Areas);
        Assert.Equal([Areas.Admissions, Areas.Delivery], (await app.LoginAsync("supervisor.demo")).Session.Areas);
    }

    [Fact]
    public async Task Requests_without_token_or_after_logout_get_401()
    {
        await using var app = await TestApp.StartAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonymous().GetAsync("/api/v1/appointments")).StatusCode);

        var (client, _) = await app.LoginAsync("admissions.demo");
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/auth/sessions/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/appointments")).StatusCode);
    }

    [Fact]
    public async Task Session_expires()
    {
        await using var app = await TestApp.StartAsync();
        var (client, _) = await app.LoginAsync("admissions.demo");
        app.Clock.Advance(TimeSpan.FromHours(13));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/appointments")).StatusCode);
    }
}

public sealed class PermissionTests
{
    [Fact]
    public async Task Proctor_only_sees_their_room()
    {
        await using var app = await TestApp.StartAsync();
        var (proctor, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var page = await (await proctor.GetAsync("/api/v1/appointments?date=2026-11-20")).ReadAsync<PagedResult<AppointmentDto>>();
        Assert.NotEmpty(page.Items);
        Assert.All(page.Items, a => Assert.Equal("Room 02", a.RoomName));

        var (am, _) = await app.LoginAsync("admissions.demo");
        var nguyen = await am.FindAsync("Nguyen"); // Room 01
        Assert.Equal(HttpStatusCode.NotFound, (await proctor.GetAsync($"/api/v1/appointments/{nguyen.Id}")).StatusCode);
    }

    [Fact]
    public async Task Admissions_account_cannot_mark_present_and_proctor_cannot_admit()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");

        var chen = await am.FindAsync("Chen"); // Admitted
        var res = await am.PostJsonAsync($"/api/v1/appointments/{chen.Id}/mark-present", new VersionedRequest(chen.Version));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);

        var jordan = await dm.FindAsync("Jordan"); // Prepared
        var content = new ByteArrayContent(HttpExtensions.Png);
        content.Headers.ContentType = new("image/png");
        Assert.Equal(HttpStatusCode.Forbidden, (await dm.PostAsync($"/api/v1/appointments/{jordan.Id}/evidence?kind=photo", content)).StatusCode);
    }

    [Fact]
    public async Task Phone_is_only_returned_with_phone_permission()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var jordan = await am.FindAsync("Jordan");
        Assert.NotNull((await (await am.GetAsync($"/api/v1/appointments/{jordan.Id}")).ReadAsync<AppointmentDetailDto>()).Phone);
        Assert.Null((await (await dm.GetAsync($"/api/v1/appointments/{jordan.Id}")).ReadAsync<AppointmentDetailDto>()).Phone);
    }
}

public sealed class ScheduleTests
{
    [Fact]
    public async Task Hour_counts_match_the_filtered_list()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var counts = await (await am.GetAsync("/api/v1/appointments/hour-counts?weekStart=2026-11-15")).ReadAsync<List<HourCountDto>>();
        Assert.Contains(counts, c => c is { Date: "2026-11-20", Hour: 15, Count: 4 });
        foreach (var c in counts)
        {
            var page = await (await am.GetAsync($"/api/v1/appointments?date={c.Date}&hour={c.Hour}")).ReadAsync<PagedResult<AppointmentDto>>();
            Assert.Equal(c.Count, page.Total);
        }
    }

    [Fact]
    public async Task Ccid_filter_and_local_times()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var page = await (await am.GetAsync("/api/v1/appointments?weekStart=2026-11-15&ccid=CC100246")).ReadAsync<PagedResult<AppointmentDto>>();
        var only = Assert.Single(page.Items);
        Assert.Equal("Nguyễn", only.NativeLastName);
        Assert.Equal("2026-11-20T16:30", only.LocalStart);
    }
}

public sealed class TransitionTests
{
    [Fact]
    public async Task Full_flow_across_two_workstations()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo", "WS-01");
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");

        var jordan = await am.FindAsync("Jordan");
        Assert.Equal(AppointmentStatus.Scheduled, jordan.Status);
        var admitted = await am.AdmitAsync(jordan);
        Assert.Equal(AppointmentStatus.Admitted, admitted.Status);

        // DM sees it on the next refresh, with the photo.
        var seen = await dm.FindAsync("Jordan");
        Assert.Equal(AppointmentStatus.Admitted, seen.Status);
        var photo = await dm.GetAsync($"/api/v1/appointments/{seen.Id}/evidence/{seen.PhotoEvidenceId}");
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal(HttpExtensions.Png, await photo.Content.ReadAsByteArrayAsync());

        var present = await (await dm.PostJsonAsync($"/api/v1/appointments/{seen.Id}/mark-present", new VersionedRequest(seen.Version))).ReadAsync<AppointmentDto>();
        Assert.Equal(AppointmentStatus.Present, present.Status);

        var start = await (await dm.PostJsonAsync($"/api/v1/appointments/{seen.Id}/start", new StartRequest(present.Version, "WS-02"))).ReadAsync<StartResponse>();
        Assert.Equal(AppointmentStatus.Started, start.Appointment.Status);
        Assert.Equal("WS-02", start.Appointment.WorkstationId);
        Assert.Equal(ReadinessSample.FormCode, start.ExamFormCode);
        Assert.Equal(ReadinessSample.FormVersion, start.ExamFormVersion);
        Assert.Equal(app.Clock.Now.AddMinutes(ReadinessSample.DurationMinutes), start.ExpiresAt);

        // Resending Start returns the same attempt, never a second one.
        var again = await (await dm.PostJsonAsync($"/api/v1/appointments/{seen.Id}/start", new StartRequest(present.Version, "WS-02"))).ReadAsync<StartResponse>();
        Assert.Equal(start.AttemptId, again.AttemptId);
    }

    [Fact]
    public async Task Six_step_admission_appears_in_delivery_without_photo_and_can_start()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var jordan = await am.FindAsync("Jordan");
        var route = $"/api/v1/appointments/{jordan.Id}/admit-checklist";
        var incomplete = new AdmitChecklistRequest(jordan.Version, [1, 2, 3, 4, 5]);
        var complete = new AdmitChecklistRequest(jordan.Version, [1, 2, 3, 4, 5, 6]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await am.PostJsonAsync(route, incomplete)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dm.PostJsonAsync(route, complete)).StatusCode);
        var admitted = await (await am.PostJsonAsync(route, complete, "six-checks")).ReadAsync<AppointmentDto>();
        Assert.Equal(AppointmentStatus.Admitted, admitted.Status);
        var replay = await (await am.PostJsonAsync(route, complete, "six-checks")).ReadAsync<AppointmentDto>();
        Assert.Equal(admitted.Version, replay.Version);

        var seen = await dm.FindAsync("Jordan");
        Assert.Equal(jordan.Id, seen.Id);
        Assert.Equal(AppointmentStatus.Admitted, seen.Status);
        Assert.Null(seen.PhotoEvidenceId);
        var present = await (await dm.PostJsonAsync($"/api/v1/appointments/{seen.Id}/mark-present", new VersionedRequest(seen.Version))).ReadAsync<AppointmentDto>();
        var start = await (await dm.PostJsonAsync($"/api/v1/appointments/{seen.Id}/start", new StartRequest(present.Version, "WS-02"))).ReadAsync<StartResponse>();
        Assert.Equal(ReadinessSample.FormCode, start.ExamFormCode);
    }

    [Fact]
    public async Task Direct_admission_starts_one_attempt_without_recording_checks()
    {
        await using var app = await TestApp.StartAsync();
        var (supervisor, _) = await app.LoginAsync("supervisor.demo", "WS-02");
        var (wrongWorkstation, _) = await app.LoginAsync("supervisor.demo", "WS-01");
        var (delivery, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var appointment = await supervisor.FindAsync("Jordan");
        Assert.Equal(ReadinessSample.ExamCode, appointment.ExamCode);
        Assert.Equal(ReadinessSample.Title, appointment.ExamTitle);
        var route = $"/api/v1/appointments/{appointment.Id}/admit-direct";
        var request = new VersionedRequest(appointment.Version);

        Assert.Equal(HttpStatusCode.Forbidden, (await delivery.PostJsonAsync(route, request)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await wrongWorkstation.PostJsonAsync(route, request)).StatusCode);
        Assert.Equal(appointment, await supervisor.FindAsync("Jordan"));

        var admitted = await (await supervisor.PostJsonAsync(route, request, "direct")).ReadAsync<DirectAdmissionResponse>();
        var replay = await (await supervisor.PostJsonAsync(route, request, "direct")).ReadAsync<DirectAdmissionResponse>();
        Assert.Equal(admitted, replay);
        var started = Assert.IsType<StartResponse>(admitted.StartedTest);
        Assert.Equal(AppointmentStatus.Started, started.Appointment.Status);
        Assert.Equal(ReadinessSample.FormCode, started.ExamFormCode);
        var attempt = await (await supervisor.GetAsync($"/api/v1/test-attempts/{started.AttemptId}")).ReadAsync<AttemptDto>();
        Assert.Equal("Readiness Sample Test B2", attempt.Content.Title);

        using var scope = app.App.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamCenterDb>();
        var stored = await db.Appointments.SingleAsync(a => a.Id == appointment.Id);
        Assert.Empty(stored.VerifiedSteps);
        Assert.Null(stored.PhotoEvidenceId);
        Assert.Null(stored.SignatureEvidenceId);
        Assert.Single(await db.Attempts.Where(a => a.AppointmentId == appointment.Id).ToListAsync());
    }

    [Fact]
    public async Task Direct_admission_does_not_grant_delivery_access_to_admissions_only_staff()
    {
        await using var app = await TestApp.StartAsync();
        var (admissions, _) = await app.LoginAsync("admissions.demo", "WS-02");
        var appointment = await admissions.FindAsync("Jordan");
        var admitted = await (await admissions.PostJsonAsync($"/api/v1/appointments/{appointment.Id}/admit-direct",
            new VersionedRequest(appointment.Version))).ReadAsync<DirectAdmissionResponse>();

        Assert.Null(admitted.StartedTest);
        Assert.Equal(AppointmentStatus.Admitted, (await admissions.FindAsync("Jordan")).Status);
    }

    [Fact]
    public async Task Admit_and_start_creates_one_attempt_and_leaves_prepared_on_validation_failure()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo", "WS-02");
        var (wrongRoom, _) = await app.LoginAsync("supervisor.demo", "WS-01");
        var (supervisor, _) = await app.LoginAsync("supervisor.demo", "WS-02");
        var appointment = await am.FindAsync("Jordan");
        var route = $"/api/v1/appointments/{appointment.Id}/admit-and-start";
        var complete = new AdmitChecklistRequest(appointment.Version, [1, 2, 3, 4, 5, 6]);

        Assert.Equal(HttpStatusCode.Forbidden, (await am.PostJsonAsync(route, complete)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await wrongRoom.PostJsonAsync(route, complete)).StatusCode);
        var incomplete = complete with { CompletedSteps = [1, 2, 3, 4, 5] };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await supervisor.PostJsonAsync(route, incomplete)).StatusCode);
        Assert.Equal(appointment, await am.FindAsync("Jordan"));

        var started = await (await supervisor.PostJsonAsync(route, complete, "admit-and-start")).ReadAsync<StartResponse>();
        var replay = await (await supervisor.PostJsonAsync(route, complete, "admit-and-start")).ReadAsync<StartResponse>();
        Assert.Equal(started, replay);
        Assert.Equal(appointment.Id, started.Appointment.Id);
        Assert.Equal(AppointmentStatus.Started, started.Appointment.Status);
        Assert.Equal(appointment.Version + 3, started.Appointment.Version);
        Assert.Equal(ReadinessSample.FormCode, started.ExamFormCode);
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync($"/api/v1/test-attempts/{started.AttemptId}")).StatusCode);
    }

    [Fact]
    public async Task Candidate_setup_books_the_requested_slot_and_opens_the_test_after_admission()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo", "WS-02");
        var (supervisor, _) = await app.LoginAsync("supervisor.demo", "WS-02");
        const string route = "/api/v1/appointments/candidate-setup";
        var booking = new CreateCandidateAppointmentRequest("An", "Nguyen", "0900000100", "00042", "00073",
            "2026-12-14", "09:00", "R02");

        Assert.Equal(HttpStatusCode.Forbidden, (await am.PostJsonAsync(route, booking, "no-delivery")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await supervisor.PostJsonAsync(route, booking with { RoomCode = "R01" }, "wrong-room")).StatusCode);
        var registered = await (await supervisor.PostJsonAsync(route, booking, "candidate")).ReadAsync<AppointmentDto>();
        var replay = await (await supervisor.PostJsonAsync(route, booking, "candidate")).ReadAsync<AppointmentDto>();
        Assert.Equal(registered.Id, replay.Id);
        Assert.Equal(AppointmentStatus.Scheduled, registered.Status);
        Assert.Equal("2026-12-14T09:00", registered.LocalStart);
        Assert.Equal("00042", registered.Ccid);
        Assert.Equal("00073", registered.RegId);
        var slot = await (await am.GetAsync("/api/v1/appointments?date=2026-12-14&hour=9&ccid=00042")).ReadAsync<PagedResult<AppointmentDto>>();
        Assert.Equal(registered.Id, Assert.Single(slot.Items).Id);
        var detail = await (await am.GetAsync($"/api/v1/appointments/{registered.Id}")).ReadAsync<AppointmentDetailDto>();
        Assert.Equal("0900000100", detail.Phone);

        var admission = new AdmitChecklistRequest(registered.Version, [1, 2, 3, 4, 5, 6]);
        var started = await (await supervisor.PostJsonAsync($"/api/v1/appointments/{registered.Id}/admit-and-start", admission, "new-student-start"))
            .ReadAsync<StartResponse>();
        Assert.Equal(registered.Id, started.Appointment.Id);
        Assert.Equal(AppointmentStatus.Started, started.Appointment.Status);
        Assert.Equal(ReadinessSample.FormCode, started.ExamFormCode);
    }

    [Fact]
    public async Task Reset_is_available_after_admission_and_returns_the_same_appointment_to_prepared()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var appointment = await am.FindAsync("Jordan");
        var route = $"/api/v1/appointments/{appointment.Id}/reset-admission";
        Assert.Equal(HttpStatusCode.Conflict, (await am.PostJsonAsync(route, new VersionedRequest(appointment.Version))).StatusCode);

        var admitted = await am.AdmitAsync(appointment);
        var reset = await (await am.PostJsonAsync(route, new VersionedRequest(admitted.Version), "reset-jordan")).ReadAsync<AppointmentDto>();
        var replay = await (await am.PostJsonAsync(route, new VersionedRequest(admitted.Version), "reset-jordan")).ReadAsync<AppointmentDto>();
        Assert.Equal(reset, replay);
        Assert.Equal(appointment.Id, reset.Id);
        Assert.Equal(AppointmentStatus.Scheduled, reset.Status);
        Assert.Null(reset.PhotoEvidenceId);
        var admittedAgain = await am.AdmitAsync(reset);
        Assert.Equal(AppointmentStatus.Admitted, admittedAgain.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reset_keeps_prior_answers_and_allows_a_fresh_test_attempt(bool submitted)
    {
        await using var app = await TestApp.StartAsync();
        var (supervisor, _) = await app.LoginAsync("supervisor.demo", "WS-02");
        var candidate = await supervisor.FindAsync("Jordan");
        var endpoint = $"/api/v1/appointments/{candidate.Id}";
        var checks = new[] { 1, 2, 3, 4, 5, 6 };
        var first = await (await supervisor.PostJsonAsync(endpoint + "/admit-and-start",
            new AdmitChecklistRequest(candidate.Version, checks))).ReadAsync<StartResponse>();
        var testUrl = $"/api/v1/test-attempts/{first.AttemptId}";
        const string question = "b1-exercise-1-answer-1";
        await (await supervisor.PutAsJsonAsync(testUrl + "/answers/" + question,
            new SaveAnswerRequest("1973", 1), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        if (submitted) await (await supervisor.PostAsync(testUrl + "/submit", null)).ReadAsync<SubmitResponse>();

        var current = await supervisor.FindAsync("Jordan");
        var reset = await (await supervisor.PostJsonAsync(endpoint + "/reset-admission", new VersionedRequest(current.Version)))
            .ReadAsync<AppointmentDto>();
        Assert.Equal(candidate.Id, reset.Id);
        Assert.Equal(AppointmentStatus.Scheduled, reset.Status);
        Assert.Null(reset.WorkstationId);
        var second = await (await supervisor.PostJsonAsync(endpoint + "/admit-and-start",
            new AdmitChecklistRequest(reset.Version, checks))).ReadAsync<StartResponse>();
        Assert.NotEqual(first.AttemptId, second.AttemptId);

        var prior = await (await supervisor.GetAsync(testUrl)).ReadAsync<AttemptDto>();
        var fresh = await (await supervisor.GetAsync($"/api/v1/test-attempts/{second.AttemptId}")).ReadAsync<AttemptDto>();
        Assert.Equal("SUBMITTED", prior.Status);
        Assert.Equal("1973", Assert.Single(prior.Answers).Value);
        Assert.Empty(fresh.Answers);
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PutAsJsonAsync(testUrl + "/answers/" + question,
            new SaveAnswerRequest("1974", 2), ApiJson.Options)).StatusCode);
        var appointments = await (await supervisor.GetAsync("/api/v1/appointments")).ReadAsync<PagedResult<AppointmentDto>>();
        Assert.Equal(candidate.Id, Assert.Single(appointments.Items, a => a.RegId == candidate.RegId).Id);
    }

    [Fact]
    public async Task Admit_requires_all_steps_and_evidence()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var jordan = await am.FindAsync("Jordan");
        var photo = await am.UploadAsync(jordan.Id, EvidenceKinds.Photo);

        var missingStep = new AdmitRequest(jordan.Version, [1, 2, 3, 4, 5, 6], true, true, photo.EvidenceId, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await am.PostJsonAsync($"/api/v1/appointments/{jordan.Id}/admit", missingStep)).StatusCode);

        var noSignature = new AdmitRequest(jordan.Version, [1, 2, 3, 4, 5, 6, 7], true, true, photo.EvidenceId, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await am.PostJsonAsync($"/api/v1/appointments/{jordan.Id}/admit", noSignature)).StatusCode);

        var rao = await am.FindAsync("Rao"); // not deliverable
        var p = await am.UploadAsync(rao.Id, EvidenceKinds.Photo);
        var s = await am.UploadAsync(rao.Id, EvidenceKinds.Signature);
        var res = await am.PostJsonAsync($"/api/v1/appointments/{rao.Id}/admit", new AdmitRequest(rao.Version, [1, 2, 3, 4, 5, 6, 7], true, true, p.EvidenceId, s.EvidenceId));
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }

    [Fact]
    public async Task Two_workstations_updating_the_same_appointment_make_one_transition()
    {
        await using var app = await TestApp.StartAsync();
        var (dm1, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var (dm2, _) = await app.LoginAsync("supervisor.demo", "WS-03");
        var chen = await dm1.FindAsync("Chen");

        var results = await Task.WhenAll(
            dm1.PostJsonAsync($"/api/v1/appointments/{chen.Id}/mark-present", new VersionedRequest(chen.Version)),
            dm2.PostJsonAsync($"/api/v1/appointments/{chen.Id}/mark-present", new VersionedRequest(chen.Version)));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var err = await loser.ErrorAsync();
        Assert.Equal(ErrorCodes.VersionConflict, err.Code);
        Assert.Equal(AppointmentStatus.Present, err.Current!.Status);
    }

    [Fact]
    public async Task Resend_with_same_idempotency_key_returns_the_first_result()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var chen = await dm.FindAsync("Chen");

        var first = await (await dm.PostJsonAsync($"/api/v1/appointments/{chen.Id}/mark-present", new VersionedRequest(chen.Version), "key-1")).ReadAsync<AppointmentDto>();
        var resend = await dm.PostJsonAsync($"/api/v1/appointments/{chen.Id}/mark-present", new VersionedRequest(chen.Version), "key-1");
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Equal(first, await resend.ReadAsync<AppointmentDto>());
        Assert.Equal(first.Version, (await dm.FindAsync("Chen")).Version);
    }

    [Fact]
    public async Task Revoke_returns_to_prepared_and_leaves_the_DM_queue()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var chen = await am.FindAsync("Chen");
        var revoked = await (await am.PostJsonAsync($"/api/v1/appointments/{chen.Id}/revoke-admission", new VersionedRequest(chen.Version))).ReadAsync<AppointmentDto>();
        Assert.Equal(AppointmentStatus.Scheduled, revoked.Status);
        Assert.Null(revoked.PhotoEvidenceId);

        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var queue = await (await dm.GetAsync("/api/v1/appointments?date=2026-11-20&status=ADMITTED,PRESENT")).ReadAsync<PagedResult<AppointmentDto>>();
        Assert.DoesNotContain(queue.Items, a => a.Id == chen.Id);

        // Revoking again (stale version / wrong state) is refused.
        var again = await am.PostJsonAsync($"/api/v1/appointments/{chen.Id}/revoke-admission", new VersionedRequest(revoked.Version));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Start_needs_a_workstation_in_the_same_room()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, _) = await app.LoginAsync("supervisor.demo");
        var green = await dm.FindAsync("Green"); // Present, Room 02
        var res = await dm.PostJsonAsync($"/api/v1/appointments/{green.Id}/start", new StartRequest(green.Version, "WS-01"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal(AppointmentStatus.Present, (await dm.FindAsync("Green")).Status);
    }

    [Fact]
    public async Task Report_invalid_id_creates_a_case_without_changing_status()
    {
        await using var app = await TestApp.StartAsync();
        var (am, _) = await app.LoginAsync("admissions.demo");
        var rivera = await am.FindAsync("Rivera");
        var c = await (await am.PostJsonAsync($"/api/v1/appointments/{rivera.Id}/cases", new ReportCaseRequest("ID expired"))).ReadAsync<CaseDto>();
        Assert.Equal("ID expired", c.Reason);
        var after = await am.FindAsync("Rivera");
        Assert.Equal(AppointmentStatus.Scheduled, after.Status);
        Assert.Equal(rivera.Version, after.Version);
    }
}

public sealed class AttemptTests
{
    private const string FirstAnswer = "b1-exercise-1-answer-1";

    private static async Task<(HttpClient Dm, StartResponse Start)> StartGreenAsync(TestApp app)
    {
        var (dm, _) = await app.LoginAsync("proctor.demo", "WS-02");
        var green = await dm.FindAsync("Green");
        var start = await (await dm.PostJsonAsync($"/api/v1/appointments/{green.Id}/start", new StartRequest(green.Version, null))).ReadAsync<StartResponse>();
        return (dm, start);
    }

    [Fact]
    public async Task Answers_are_saved_and_reloaded_with_forward_only_revisions()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, start) = await StartGreenAsync(app);
        var url = $"/api/v1/test-attempts/{start.AttemptId}";

        var attempt = await (await dm.GetAsync(url)).ReadAsync<AttemptDto>();
        Assert.Equal(ReadinessSample.Title, attempt.Content.Title);
        Assert.Equal(120, attempt.Content.DurationMinutes);
        Assert.Equal(120, start.Appointment.LengthMinutes);
        Assert.Equal(18, attempt.Content.Sections.Count);
        var reading = attempt.Content.Sections.Where(section => section.Skill == "Reading").ToArray();
        Assert.Equal(10, reading.Length);
        var kinds = Enumerable.Repeat("choice", 4).Concat(Enumerable.Repeat("multi_choice", 3)).Concat(Enumerable.Repeat("short", 3));
        foreach (var (section, kind) in reading.Zip(kinds))
        {
            Assert.False(string.IsNullOrWhiteSpace(section.Passage));
            Assert.Equal(5, section.Questions.Count);
            Assert.All(section.Questions, question =>
            {
                Assert.False(string.IsNullOrWhiteSpace(question.Prompt));
                Assert.Equal(kind, question.Kind);
                if (kind == "multi_choice") Assert.Equal(2, question.SelectionCount);
            });
        }
        Assert.Equal(50, reading.SelectMany(section => section.Questions).Select(question => question.Id).Distinct().Count());
        Assert.Equal("OPEN", attempt.Status);

        await (await dm.PutAsJsonAsync($"{url}/answers/{FirstAnswer}", new SaveAnswerRequest("1", 2), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        var stale = await (await dm.PutAsJsonAsync($"{url}/answers/{FirstAnswer}", new SaveAnswerRequest("0", 1), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        Assert.Equal(2, stale.Revision);

        var reloaded = await (await dm.GetAsync(url)).ReadAsync<AttemptDto>();
        Assert.Equal("1", Assert.Single(reloaded.Answers).Value);

        Assert.Equal(HttpStatusCode.NotFound, (await dm.PutAsJsonAsync($"{url}/answers/nope", new SaveAnswerRequest("x", 1), ApiJson.Options)).StatusCode);
        var audio = attempt.Content.Sections.Select(section => section.Audio).OfType<string>().ToArray();
        Assert.Equal(4, audio.Length);
        foreach (var track in audio)
        {
            using var response = await dm.GetAsync($"{url}/assets/{track}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("audio/mpeg", response.Content.Headers.ContentType?.MediaType);
        }
        using var picture = await dm.GetAsync($"{url}/assets/61688-i32599_87_g1.png");
        Assert.Equal(HttpStatusCode.OK, picture.StatusCode);
        Assert.Equal("image/png", picture.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, (await dm.GetAsync($"{url}/assets/..%2Fform.json")).StatusCode);
    }

    [Theory]
    [InlineData(1, 70, 10, 18)]
    [InlineData(2, 120, 12, 20)]
    [InlineData(3, 120, 18, 26)]
    public async Task Legacy_readiness_attempt_keeps_its_time_limit_and_screen_count(int formVersion, int minutes, int sections, int invalidIndex)
    {
        await using var app = await TestApp.StartAsync();
        using (var scope = app.App.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ExamCenterDb>();
            var newer = await db.ExamForms.Where(form =>
                form.Code == ReadinessSample.FormCode && form.Version > formVersion).ToListAsync();
            foreach (var form in newer) form.IsReady = false;
            await db.SaveChangesAsync();
        }

        var (dm, start) = await StartGreenAsync(app);
        var url = $"/api/v1/test-attempts/{start.AttemptId}";
        var attempt = await (await dm.GetAsync(url)).ReadAsync<AttemptDto>();
        Assert.Equal(formVersion, attempt.ExamFormVersion);
        Assert.Equal(minutes, attempt.Content.DurationMinutes);
        Assert.Equal(app.Clock.Now.AddMinutes(minutes), start.ExpiresAt);
        Assert.Equal(sections, attempt.Content.Sections.Count);
        var checkpointUrl = $"{url}/answers/{ReadinessSample.CheckpointId}";
        var beyondLegacyEnd = $$$"""{"index":{{{invalidIndex}}},"entered":1763611200000,"drafts":{}}""";
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await dm.PutAsJsonAsync(checkpointUrl, new SaveAnswerRequest(beyondLegacyEnd, 1), ApiJson.Options)).StatusCode);
        if (formVersion == 3)
        {
            const string secondReading = """{"index":4,"entered":1763611200000,"drafts":{}}""";
            const string firstReading = """{"index":3,"entered":1763611201000,"drafts":{}}""";
            await (await dm.PutAsJsonAsync(checkpointUrl, new SaveAnswerRequest(secondReading, 1), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
            Assert.Equal(HttpStatusCode.Conflict,
                (await dm.PutAsJsonAsync(checkpointUrl, new SaveAnswerRequest(firstReading, 2), ApiJson.Options)).StatusCode);
        }
    }

    [Fact]
    public async Task Submit_locks_answers_and_moves_the_appointment_to_submitted()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, start) = await StartGreenAsync(app);
        var url = $"/api/v1/test-attempts/{start.AttemptId}";

        var submitted = await (await dm.PostAsync($"{url}/submit", null)).ReadAsync<SubmitResponse>();
        Assert.Equal("SUBMITTED", submitted.Status);
        var twice = await (await dm.PostAsync($"{url}/submit", null)).ReadAsync<SubmitResponse>();
        Assert.Equal(submitted.SubmittedAt, twice.SubmittedAt);

        var res = await dm.PutAsJsonAsync($"{url}/answers/{FirstAnswer}", new SaveAnswerRequest("1", 1), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Equal(AppointmentStatus.Submitted, (await dm.FindAsync("Green")).Status);
    }

    [Fact]
    public async Task Time_up_locks_the_attempt_on_saved_answers()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, start) = await StartGreenAsync(app);
        var url = $"/api/v1/test-attempts/{start.AttemptId}";
        await (await dm.PutAsJsonAsync($"{url}/answers/{FirstAnswer}", new SaveAnswerRequest("2", 1), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();

        app.Clock.Advance(TimeSpan.FromMinutes(ReadinessSample.DurationMinutes + 1));
        var res = await dm.PutAsJsonAsync($"{url}/answers/{FirstAnswer}", new SaveAnswerRequest("0", 2), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);

        var attempt = await (await dm.GetAsync(url)).ReadAsync<AttemptDto>();
        Assert.Equal("SUBMITTED", attempt.Status);
        Assert.Equal(start.ExpiresAt, attempt.SubmittedAt);
        Assert.Equal("2", Assert.Single(attempt.Answers).Value);
    }

    [Fact]
    public async Task Readiness_checkpoint_saves_back_navigation_within_reading_only()
    {
        await using var app = await TestApp.StartAsync();
        var (dm, start) = await StartGreenAsync(app);
        var url = $"/api/v1/test-attempts/{start.AttemptId}";
        var checkpoint = $"{url}/answers/{ReadinessSample.CheckpointId}";
        const string first = """{"index":5,"entered":1763611200000,"drafts":{}}""";
        const string next = """{"index":6,"entered":1763611201000,"drafts":{"5":{"answer0":"B"}}}""";
        const string back = """{"index":5,"entered":1763611202000,"drafts":{"5":{"answer0":"B"}}}""";
        await (await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(first, 1), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        await (await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(next, 2), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        await (await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(back, 3), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        var malformed = await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest("[]", 4), ApiJson.Options);
        Assert.False(malformed.IsSuccessStatusCode);
        var reopened = await (await dm.GetAsync(url)).ReadAsync<AttemptDto>();
        Assert.Equal(back, Assert.Single(reopened.Answers).Value);
        const string last = """{"index":25,"entered":1763611202000,"drafts":{}}""";
        await (await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(last, 4), ApiJson.Options)).ReadAsync<SaveAnswerResponse>();
        var rewind = await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(back, 5), ApiJson.Options);
        Assert.Equal(HttpStatusCode.Conflict, rewind.StatusCode);
        const string beyondLast = """{"index":26,"entered":1763611202000,"drafts":{}}""";
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await dm.PutAsJsonAsync(checkpoint, new SaveAnswerRequest(beyondLast, 5), ApiJson.Options)).StatusCode);
    }
}
