using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ExamCenter.Desktop.ViewModels;

/// <summary>A view model that owns a window: it can ask to close it and can veto the × button.</summary>
public abstract class WindowViewModel : ObservableObject
{
    private Window? _window;
    private bool _closingByRequest;
    private bool _modal;
    private bool _closed;

    /// <summary>Connects the view model to its window. Called by the dialog service, never by views.</summary>
    public void Attach(Window window, bool modal = false)
    {
        _window = window;
        _modal = modal;
        _closed = false;
        _closingByRequest = false;
        window.Icon ??= Services.LoginBranding.AppIcon;
        window.DataContext = this;
        window.Loaded += (_, _) => OnLoaded();
        window.Closing += (_, e) =>
        {
            if (_closingByRequest) return;
            if (!CanClose()) e.Cancel = true;
        };
        window.Closed += (_, _) =>
        {
            _closed = true;
            OnClosed();
        };
        window.Activated += (_, _) => OnActivated();
    }

    protected Window? Window => _window;

    public bool IsClosed => _closed;

    /// <summary>Closes the window; for a modal window <paramref name="result"/> becomes ShowDialog's result.</summary>
    protected void Close(bool? result = null)
    {
        if (_window is null || _closed) return;
        _closingByRequest = true;
        try
        {
            if (_modal) _window.DialogResult = result ?? false;
            else _window.Close();
        }
        catch (InvalidOperationException)
        {
            _window.Close();
        }
    }

    /// <summary>Closes without asking (sign-out, area switch).</summary>
    public void ForceClose()
    {
        if (_window is null || _closed) return;
        _closingByRequest = true;
        _window.Close();
    }

    /// <summary>× / Alt+F4. Return false to keep the window open (e.g. after a "discard changes?" prompt).</summary>
    protected virtual bool CanClose() => true;

    protected virtual void OnLoaded() { }

    protected virtual void OnClosed() { }

    protected virtual void OnActivated() { }
}
