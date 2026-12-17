using ExamCenter.Contracts;
using Microsoft.Extensions.Configuration;

namespace ExamCenter.Desktop.Services;

/// <summary>Per-workstation settings from appsettings.json and the command line.</summary>
public sealed class AppSettings
{
    public string ServerUrl { get; init; } = "";
    public bool Demo { get; init; }
    public string? WorkstationId { get; init; }
    public string DefaultArea { get; init; } = Areas.Admissions;
    public string DemoTimeZoneId { get; init; } = "Asia/Ho_Chi_Minh";
    public string? UpdateSource { get; init; }

    public static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExamCenter");

    public static string Version =>
        typeof(AppSettings).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.1.0";

    /// <summary>
    /// Command line: <c>--demo</c> runs the API in-process; <c>--server https://host:7443</c> uses a real server;
    /// <c>--workstation WS-02</c> and <c>--area AM|DM</c> override the workstation settings.
    /// </summary>
    public static AppSettings Load(string[] args)
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .Build();

        string? Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        // A configured server URL always wins; demo mode only without one, or with --demo.
        var url = Arg("--server") ?? config["Server:Url"] ?? "";
        var demo = args.Contains("--demo");
        return new AppSettings
        {
            ServerUrl = url,
            Demo = demo || string.IsNullOrWhiteSpace(url),
            WorkstationId = Arg("--workstation") ?? NullIfEmpty(config["Workstation:Id"]),
            DefaultArea = (Arg("--area") ?? config["Workstation:DefaultArea"] ?? Areas.Admissions).ToUpperInvariant(),
            DemoTimeZoneId = config["Demo:TimeZoneId"] ?? "Asia/Ho_Chi_Minh",
            UpdateSource = NullIfEmpty(Environment.GetEnvironmentVariable("EXAMCENTER_UPDATE_SOURCE")?.Trim()),
        };
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
