using System.Windows;
using ExamCenter.Contracts;
using ExamCenter.Desktop.ViewModels;
using ExamCenter.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;

namespace ExamCenter.Desktop.Services;

/// <summary>Moves between the login screen and the two areas (AM, DM) that share one session.</summary>
public sealed class AppNavigator
{
    private readonly IServiceProvider _services;
    private readonly ApiClient _api;
    private readonly SessionState _session;
    private readonly DialogService _dialogs;
    private readonly AppSettings _settings;
    private Window? _areaWindow;
    private bool _endingSession;

    public AppNavigator(IServiceProvider services, ApiClient api, SessionState session, DialogService dialogs, AppSettings settings)
    {
        _services = services;
        _api = api;
        _session = session;
        _dialogs = dialogs;
        _settings = settings;
        _api.SessionEnded += (_, _) => Application.Current.Dispatcher.BeginInvoke(OnSessionEnded);
    }

    public IServiceProvider Services => _services;

    public void ShowLogin()
    {
        var vm = _services.GetRequiredService<LoginViewModel>();
        _dialogs.Show(new LoginWindow(), vm);
    }

    /// <summary>After sign-in: the only granted area, or the workstation's default area when both are granted.</summary>
    public void OpenDefaultArea()
    {
        var areas = _session.Current!.Areas;
        var area = areas.Count == 1 ? areas[0] : areas.Contains(_settings.DefaultArea) ? _settings.DefaultArea : areas[0];
        OpenArea(area);
    }

    public void OpenArea(string area)
    {
        if (!_session.HasArea(area)) return;
        var previous = _areaWindow;
        if (area == Areas.Admissions)
        {
            var vm = _services.GetRequiredService<AmShellViewModel>();
            _areaWindow = new AmShellWindow();
            _dialogs.Show(_areaWindow, vm);
        }
        else
        {
            var vm = _services.GetRequiredService<DmViewModel>();
            _areaWindow = new DmWindow();
            _dialogs.Show(_areaWindow, vm);
        }
        CloseQuietly(previous);
    }

    public async Task SignOutAsync()
    {
        // Yield first: this may be called from a window's Closing handler.
        await Task.Yield();
        await _api.LogoutAsync();
        _session.End();
        var area = _areaWindow;
        _areaWindow = null;
        ShowLogin();
        CloseQuietly(area);
        foreach (var w in Application.Current.Windows.OfType<Window>().Where(w => w is not LoginWindow).ToList()) CloseQuietly(w);
    }

    /// <summary>Deferred so it is safe to call from a window's Closing handler.</summary>
    /// <summary>True once the app is shutting down: windows close without asking again.</summary>
    public bool IsExiting { get; private set; }

    public void Exit() => Application.Current.Dispatcher.BeginInvoke(async () =>
    {
        if (IsExiting) return;
        IsExiting = true;
        if (_session.Current is not null)
        {
            await _api.LogoutAsync();
            _session.End();
        }
        Application.Current.Shutdown();
    });

    /// <summary>True when this window is the current area window (closing it with × should exit the area).</summary>
    public bool IsAreaWindow(Window w) => ReferenceEquals(w, _areaWindow);

    private async void OnSessionEnded()
    {
        if (_endingSession || _session.Current is null) return;
        _endingSession = true;
        try
        {
            _dialogs.Info(_areaWindow is DmWindow ? Area.Dm : Area.Am, "Exam Center", "Your session has ended. Sign in again.", DialogIcon.Warning);
            await SignOutAsync();
        }
        finally
        {
            _endingSession = false;
        }
    }

    private static void CloseQuietly(Window? w)
    {
        if (w is null) return;
        if (w.DataContext is WindowViewModel vm) vm.ForceClose();
        else w.Close();
    }
}
