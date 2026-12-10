using System.Net.Http.Headers;
using System.Net.Http.Json;
using ExamCenter.Contracts;
using ExamCenter.Server;
using ExamCenter.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExamCenter.Server.Tests;

public sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>The real API over a throw-away SQLite file, with demo seed data and a controllable clock.</summary>
public sealed class TestApp : IAsyncDisposable
{
    public const string Password = "demo123";
    private readonly string _dir;
    public WebApplication App { get; }
    public ManualClock Clock { get; }

    private TestApp(WebApplication app, ManualClock clock, string dir)
    {
        App = app;
        Clock = clock;
        _dir = dir;
    }

    public static async Task<TestApp> StartAsync()
    {
        var dir = Path.Combine(Path.GetTempPath(), "examcenter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        // 01:00 UTC = 08:00 in Asia/Ho_Chi_Minh, so the demo appointments are later "today".
        var clock = new ManualClock(new DateTimeOffset(2026, 11, 20, 1, 0, 0, TimeSpan.Zero));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        var options = new ServerOptions { EvidenceRoot = Path.Combine(dir, "evidence") };
        builder.Services.AddExamCenterServer(options, db => db.UseSqlite($"Data Source={Path.Combine(dir, "test.db")};Pooling=False"));
        builder.Services.AddSingleton<TimeProvider>(clock);
        var app = builder.Build();
        await app.Services.InitializeExamCenterAsync(new DemoSeedOptions { Password = Password });
        app.MapExamCenterApi();
        await app.StartAsync();
        return new TestApp(app, clock, dir);
    }

    public HttpClient Anonymous() => App.GetTestClient();

    public async Task<(HttpClient Client, SessionDto Session)> LoginAsync(string username, string? workstation = null)
    {
        var client = App.GetTestClient();
        var res = await client.PostAsJsonAsync("/api/v1/auth/sessions", new LoginRequest(username, Password, workstation), ApiJson.Options);
        res.EnsureSuccessStatusCode();
        var session = (await res.Content.ReadFromJsonAsync<SessionDto>(ApiJson.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Token);
        return (client, session);
    }

    public async ValueTask DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}

public static class HttpExtensions
{
    public static async Task<T> ReadAsync<T>(this HttpResponseMessage res)
    {
        if (!res.IsSuccessStatusCode)
            throw new Xunit.Sdk.XunitException($"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(ApiJson.Options))!;
    }

    public static async Task<ApiError> ErrorAsync(this HttpResponseMessage res) =>
        (await res.Content.ReadFromJsonAsync<ApiError>(ApiJson.Options))!;

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient c, string url, T body, string? idempotencyKey = null)
    {
        var msg = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: ApiJson.Options) };
        if (idempotencyKey is not null) msg.Headers.Add("Idempotency-Key", idempotencyKey);
        return c.SendAsync(msg);
    }

    public static async Task<AppointmentDto> FindAsync(this HttpClient c, string lastName)
    {
        var page = await (await c.GetAsync("/api/v1/appointments?date=2026-11-20")).ReadAsync<PagedResult<AppointmentDto>>();
        return page.Items.Single(a => a.CandidateLastName == lastName);
    }

    /// <summary>A minimal valid PNG (1×1).</summary>
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static async Task<EvidenceDto> UploadAsync(this HttpClient c, Guid appointmentId, string kind)
    {
        var content = new ByteArrayContent(Png);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return await (await c.PostAsync($"/api/v1/appointments/{appointmentId}/evidence?kind={kind}", content)).ReadAsync<EvidenceDto>();
    }

    public static async Task<AppointmentDto> AdmitAsync(this HttpClient c, AppointmentDto a, string? key = null)
    {
        var photo = await c.UploadAsync(a.Id, EvidenceKinds.Photo);
        var sig = await c.UploadAsync(a.Id, EvidenceKinds.Signature);
        var req = new AdmitRequest(a.Version, [1, 2, 3, 4, 5, 6, 7], true, true, photo.EvidenceId, sig.EvidenceId);
        return await (await c.PostJsonAsync($"/api/v1/appointments/{a.Id}/admit", req, key)).ReadAsync<AppointmentDto>();
    }
}
