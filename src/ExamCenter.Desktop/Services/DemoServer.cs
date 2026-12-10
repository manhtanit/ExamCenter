using ExamCenter.Server;
using ExamCenter.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExamCenter.Desktop.Services;

/// <summary>
/// Standalone (demo) mode: the real API runs inside the app on 127.0.0.1 over a SQLite file.
/// The database is rebuilt on every launch from the last imported workbook (<see cref="ImportedFile"/>),
/// or from the built-in demo data when nothing was imported.
/// </summary>
public sealed class DemoServer : IAsyncDisposable
{
    private WebApplication? _app;
    private string _timeZoneId = "Asia/Ho_Chi_Minh";

    public static string Folder => Path.Combine(AppSettings.DataRoot, "demo");
    /// <summary>Copy of the last imported workbook; kept outside <see cref="Folder"/>, which is wiped on start.</summary>
    public static string ImportedFile => Path.Combine(AppSettings.DataRoot, "data.xlsx");

    public bool UsesImportedData { get; private set; }
    public string DataSummary { get; private set; } = "";

    public async Task<string> StartAsync(string timeZoneId)
    {
        _timeZoneId = timeZoneId;
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        Directory.CreateDirectory(Folder);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var options = new ServerOptions { EvidenceRoot = Path.Combine(Folder, "evidence") };
        builder.Services.AddExamCenterServer(options, db => db.UseSqlite($"Data Source={Path.Combine(Folder, "examcenter-demo.db")}"));

        _app = builder.Build();
        await _app.Services.InitializeExamCenterAsync(demo: null);
        if (!await LoadImportedAsync()) await LoadDemoDataAsync();
        _app.MapExamCenterApi();
        await _app.StartAsync();
        return _app.Urls.First();
    }

    /// <summary>Validates the workbook; if valid, replaces all data and keeps a copy for the next launches.</summary>
    public async Task<ImportResult> ImportAsync(string path)
    {
        ImportResult result;
        await using (var file = File.OpenRead(path))
            result = await _app!.Services.ImportWorkbookAsync(file);
        if (!result.Ok) return result;
        DataSummary = result.Data!.Summary;
        Directory.CreateDirectory(AppSettings.DataRoot);
        File.Copy(path, ImportedFile, overwrite: true);
        UsesImportedData = true;
        return result;
    }

    /// <summary>Writes an import template filled with the demo data (dates = today in the site time zone).</summary>
    public void WriteTemplate(string path)
    {
        var demo = new DemoSeedOptions { TimeZoneId = _timeZoneId };
        var tz = TimeZoneInfo.FindSystemTimeZoneById(demo.TimeZoneId);
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).Date;
        using var file = File.Create(path);
        Workbook.Write(Seeder.DemoData(demo, today), file);
    }

    /// <summary>Forgets the imported workbook and reloads the built-in demo data.</summary>
    public async Task ResetToDemoDataAsync()
    {
        if (File.Exists(ImportedFile)) File.Delete(ImportedFile);
        await LoadDemoDataAsync();
    }

    private async Task LoadDemoDataAsync()
    {
        var demo = new DemoSeedOptions { TimeZoneId = _timeZoneId };
        var tz = TimeZoneInfo.FindSystemTimeZoneById(demo.TimeZoneId);
        var data = Seeder.DemoData(demo, TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz).Date);
        using var scope = _app!.Services.CreateScope();
        await DataImporter.ReplaceAllAsync(scope.ServiceProvider.GetRequiredService<Server.Data.ExamCenterDb>(),
            scope.ServiceProvider.GetRequiredService<ServerOptions>(), data, TimeProvider.System);
        UsesImportedData = false;
        DataSummary = "Built-in demo data";
    }

    private async Task<bool> LoadImportedAsync()
    {
        if (!File.Exists(ImportedFile)) return false;
        await using var file = File.OpenRead(ImportedFile);
        var result = await _app!.Services.ImportWorkbookAsync(file);
        if (!result.Ok) return false; // unreadable copy: fall back to demo data
        UsesImportedData = true;
        DataSummary = result.Data!.Summary;
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null) return;
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
