using ExamCenter.Server;
using ExamCenter.Server.Services;
using Microsoft.EntityFrameworkCore;

// Test center server: ASP.NET Core API over PostgreSQL (or SQLite for a quick local run).
// --seed-demo is a plain flag; strip it so the configuration parser does not take the next argument as its value.
var seedDemo = args.Contains("--seed-demo");
var builder = WebApplication.CreateBuilder(args.Where(a => a != "--seed-demo").ToArray());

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

app.UseHttpsRedirection();
app.MapExamCenterApi();
app.Run();
