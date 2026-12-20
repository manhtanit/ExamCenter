using ExamCenter.Contracts;
using ExamCenter.Server.Data;
using ExamCenter.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace ExamCenter.Server;

public static class ExamCenterServer
{
    /// <summary>Registers the API services. <paramref name="configureDb"/> picks the provider (Npgsql or SQLite).</summary>
    public static IServiceCollection AddExamCenterServer(this IServiceCollection services, ServerOptions options, Action<DbContextOptionsBuilder> configureDb)
    {
        services.AddSingleton(options);
        services.AddDbContext<ExamCenterDb>(configureDb);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<StaffContext>();
        services.AddScoped<SiteTime>();
        services.AddScoped<AuthService>();
        services.AddScoped<IdempotencyStore>();
        services.AddSingleton<EvidenceStore>();
        services.AddScoped<AppointmentService>();
        services.AddScoped<AttemptService>();
        services.AddHostedService<ExpiryWorker>();
        services.ConfigureHttpJsonOptions(o => ApiJson.Configure(o.SerializerOptions));
        return services;
    }

    /// <summary>Creates the schema if needed, loads exam forms and (optionally) demo data.</summary>
    public static async Task InitializeExamCenterAsync(this IServiceProvider services, DemoSeedOptions? demo)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ExamCenterDb>();
        var options = scope.ServiceProvider.GetRequiredService<ServerOptions>();
        await db.Database.EnsureCreatedAsync();
        await Seeder.SeedExamFormsAsync(db, options);
        if (demo is not null) await Seeder.SeedDemoAsync(db, options, demo, scope.ServiceProvider.GetRequiredService<TimeProvider>());
    }

    /// <summary>Validates a data workbook and, if it has no errors, replaces all data with it.</summary>
    public static async Task<ImportResult> ImportWorkbookAsync(this IServiceProvider services, Stream xlsx)
    {
        var result = Workbook.Read(xlsx);
        if (!result.Ok) return result;
        using var scope = services.CreateScope();
        await DataImporter.ReplaceAllAsync(scope.ServiceProvider.GetRequiredService<ExamCenterDb>(),
            scope.ServiceProvider.GetRequiredService<ServerOptions>(), result.Data!, scope.ServiceProvider.GetRequiredService<TimeProvider>());
        return result;
    }

    public static WebApplication MapExamCenterApi(this WebApplication app)
    {
        app.UseMiddleware<ApiErrorMiddleware>();
        var api = app.MapGroup("/api/v1");

        api.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        api.MapPost("/auth/sessions", async (LoginRequest req, AuthService auth) => Results.Ok(await auth.LoginAsync(req)));

        var secured = api.MapGroup("").AddEndpointFilter<StaffAuthFilter>();

        secured.MapDelete("/auth/sessions/current", async (AuthService auth, StaffContext staff) =>
        {
            await auth.LogoutAsync(staff.SessionId);
            return Results.NoContent();
        });

        secured.MapGet("/rooms", async (AppointmentService svc) => Results.Ok(await svc.RoomsAsync()));

        secured.MapGet("/appointments", async (
            AppointmentService svc, string? date, int? hour, string? weekStart, Guid? roomId, string? status, string? q, string? ccid,
            int? page, int? pageSize) =>
            Results.Ok(await svc.ListAsync(new AppointmentQuery(date, hour, weekStart, roomId, status, q, ccid, page ?? 1, pageSize ?? 200))));

        secured.MapGet("/appointments/hour-counts", async (AppointmentService svc, string weekStart, Guid? roomId) =>
            Results.Ok(await svc.HourCountsAsync(weekStart, roomId)));

        secured.MapGet("/appointments/{id:guid}", async (Guid id, AppointmentService svc) => Results.Ok(await svc.GetAsync(id)));

        secured.MapPost("/appointments/candidate-setup", (CreateCandidateAppointmentRequest req,
            [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) => svc.CreateFromCandidateSetupAsync(req, key));

        secured.MapPost("/appointments/{id:guid}/evidence", async (Guid id, string kind, HttpRequest request, AppointmentService svc) =>
        {
            var type = request.ContentType?.Split(';')[0].Trim().ToLowerInvariant() ?? "";
            return Results.Ok(await svc.UploadEvidenceAsync(id, kind, type, request.Body));
        });

        secured.MapGet("/appointments/{id:guid}/evidence/{evidenceId:guid}", async (Guid id, Guid evidenceId, AppointmentService svc) =>
        {
            var (stream, type) = await svc.OpenEvidenceAsync(id, evidenceId);
            return Results.Stream(stream, type);
        });

        secured.MapPost("/appointments/{id:guid}/admit", (Guid id, AdmitRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.AdmitAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/admit-checklist", (Guid id, AdmitChecklistRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.AdmitChecklistAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/admit-and-start", (Guid id, AdmitChecklistRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.AdmitAndStartAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/admit-direct", (Guid id, VersionedRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.AdmitDirectAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/revoke-admission", (Guid id, VersionedRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.RevokeAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/reset-admission", (Guid id, VersionedRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.ResetAdmissionAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/mark-present", (Guid id, VersionedRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.MarkPresentAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/start", (Guid id, StartRequest req, [FromHeader(Name = "Idempotency-Key")] string? key, AppointmentService svc) =>
            svc.StartAsync(id, req, key));

        secured.MapPost("/appointments/{id:guid}/cases", async (Guid id, ReportCaseRequest req, AppointmentService svc) =>
            Results.Ok(await svc.ReportInvalidIdAsync(id, req)));

        secured.MapGet("/test-attempts/{id:guid}", async (Guid id, AttemptService svc) => Results.Ok(await svc.GetAsync(id)));

        secured.MapPut("/test-attempts/{id:guid}/answers/{questionId}", async (Guid id, string questionId, SaveAnswerRequest req, AttemptService svc) =>
            Results.Ok(await svc.SaveAnswerAsync(id, questionId, req)));

        secured.MapPost("/test-attempts/{id:guid}/submit", async (Guid id, AttemptService svc) => Results.Ok(await svc.SubmitAsync(id)));

        secured.MapGet("/test-attempts/{id:guid}/assets/{name}", async (Guid id, string name, AttemptService svc) =>
        {
            var (path, type) = await svc.AssetAsync(id, name);
            return Results.File(path, type);
        });

        return app;
    }
}
