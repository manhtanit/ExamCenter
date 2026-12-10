using ExamCenter.Server;
using ExamCenter.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ExamCenter.Desktop.Services;

/// <summary>
/// Demo mode: the real API runs inside the app on 127.0.0.1 over a SQLite file, with demo accounts and
/// appointments for today. Data is recreated on every launch so the demo always starts the same way.
/// </summary>
public sealed class DemoServer : IAsyncDisposable
{
    private WebApplication? _app;

    public static string Folder => Path.Combine(AppSettings.DataRoot, "demo");

    public async Task<string> StartAsync(string timeZoneId)
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        Directory.CreateDirectory(Folder);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var options = new ServerOptions { EvidenceRoot = Path.Combine(Folder, "evidence") };
        builder.Services.AddExamCenterServer(options, db => db.UseSqlite($"Data Source={Path.Combine(Folder, "examcenter-demo.db")}"));

        _app = builder.Build();
        await _app.Services.InitializeExamCenterAsync(new DemoSeedOptions { TimeZoneId = timeZoneId });
        _app.MapExamCenterApi();
        await _app.StartAsync();
        return _app.Urls.First();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null) return;
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
