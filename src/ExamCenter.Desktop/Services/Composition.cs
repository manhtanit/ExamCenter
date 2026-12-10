using ExamCenter.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ExamCenter.Desktop.Services;

public static class Composition
{
    public static ServiceProvider Build(AppSettings settings, string serverUrl, DemoServer? demo)
    {
        var s = new ServiceCollection();
        // Standalone mode only: lets the login screen import a data workbook.
        s.AddSingleton(new DemoHandle(demo));
        s.AddSingleton(settings);
        s.AddSingleton(new ApiClient(serverUrl));
        s.AddSingleton<SessionState>();
        s.AddSingleton<DialogService>();
        s.AddSingleton<AppNavigator>();
        s.AddTransient<ICameraCapture, CameraSelector>();
        s.AddTransient<ISignaturePad, SimulatedSignaturePad>();
        s.AddTransient<LoginViewModel>();
        s.AddTransient<AmShellViewModel>();
        s.AddTransient<ScheduleViewModel>();
        s.AddTransient<ExamMonitorViewModel>();
        s.AddTransient<DmViewModel>();
        return s.BuildServiceProvider();
    }
}

/// <summary>The in-process server when running standalone; null when connected to a real server.</summary>
public sealed record DemoHandle(DemoServer? Server);
