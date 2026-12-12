using ExamCenter.Server;
using ExamCenter.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

// Test center server: ASP.NET Core API over PostgreSQL (or SQLite for a quick local run).
// --seed-demo is a plain flag and --import takes a file; strip both so the configuration parser ignores them.
var seedDemo = args.Contains("--seed-demo");
var importIndex = Array.IndexOf(args, "--import");
var importFile = importIndex >= 0 && importIndex + 1 < args.Length ? args[importIndex + 1] : null;
var builder = WebApplication.CreateBuilder(args.Where((a, i) =>
    a != "--seed-demo" && (importIndex < 0 || (i != importIndex && i != importIndex + 1))).ToArray());
var previewRoot = builder.Configuration["LocalPreviewRoot"];

var options = new ServerOptions();
builder.Configuration.GetSection("ExamCenter").Bind(options);
var provider = builder.Configuration["Database:Provider"] ?? "Postgres";
var connection = builder.Configuration.GetConnectionString("ExamCenter")
                 ?? throw new InvalidOperationException("Set ConnectionStrings:ExamCenter.");

builder.Services.AddExamCenterServer(options, db =>
{
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) db.UseSqlite(connection);
    else db.UseNpgsql(connection);
});

var app = builder.Build();

// --seed-demo: create the demo site, accounts and appointments on an empty database.
DemoSeedOptions? demo = null;
if (seedDemo)
{
    demo = new DemoSeedOptions();
    builder.Configuration.GetSection("DemoSeed").Bind(demo);
}
await app.Services.InitializeExamCenterAsync(demo);

// --import data.xlsx: replace ALL data with the workbook (site, rooms, workstations, staff, schedule), then serve.
if (importFile is not null)
{
    await using var file = File.OpenRead(importFile);
    var result = await app.Services.ImportWorkbookAsync(file);
    if (!result.Ok)
    {
        foreach (var e in result.Errors) Console.Error.WriteLine(e);
        Console.Error.WriteLine("Import failed: nothing was changed.");
        return 1;
    }
    Console.WriteLine($"Imported {result.Data!.Summary}.");
}

using var previews = previewRoot is null ? null : new PhysicalFileProvider(previewRoot);
if (previews is null)
{
    app.UseHttpsRedirection();
}
else
{
    app.MapGet("/", () => Results.Redirect("/preview/local-preview.html"));
    app.UseStaticFiles(new StaticFileOptions { FileProvider = previews, RequestPath = "/preview" });
}
app.MapExamCenterApi();
app.Run();
return 0;
