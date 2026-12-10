using ExamCenter.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ExamCenter.Desktop.Services;

public static class Composition
{
    public static ServiceProvider Build(AppSettings settings, string serverUrl)
    {
        var s = new ServiceCollection();
        s.AddSingleton(settings);
        s.AddSingleton(new ApiClient(serverUrl));
        s.AddSingleton<SessionState>();
        s.AddSingleton<DialogService>();
        s.AddSingleton<AppNavigator>();
        s.AddTransient<ICameraCapture, SimulatedCamera>();
        s.AddTransient<ISignaturePad, SimulatedSignaturePad>();
        s.AddTransient<LoginViewModel>();
        s.AddTransient<AmShellViewModel>();
        s.AddTransient<ScheduleViewModel>();
        s.AddTransient<ExamMonitorViewModel>();
        s.AddTransient<DmViewModel>();
        return s.BuildServiceProvider();
    }
}
