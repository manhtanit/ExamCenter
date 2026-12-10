using System.Windows;
using System.Windows.Threading;
using ExamCenter.Desktop.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ExamCenter.Desktop;

public partial class App : Application
{
    private DemoServer? _demo;
    private ServiceProvider? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        try
        {
            var settings = AppSettings.Load(e.Args);
            var url = settings.ServerUrl;
            if (settings.Demo)
            {
                _demo = new DemoServer();
                url = await _demo.StartAsync(settings.DemoTimeZoneId);
            }
            _services = Composition.Build(settings, url, _demo);
            _services.GetRequiredService<AppNavigator>().ShowLogin();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Exam Center could not start.\n\n{ex.Message}", "Exam Center", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        if (_demo is { } demo) Task.Run(() => demo.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(5));
        base.OnExit(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Exam Center", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
