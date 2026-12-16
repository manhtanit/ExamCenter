using System.Text.Json;
using System.Windows;
using ExamCenter.Contracts;
using ExamCenter.Desktop.Services;
using ExamCenter.Desktop.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace ExamCenter.Desktop.Views;

public partial class ReadinessSampleWindow
{
    private const string Host = "readiness.examcenter.example";
    private const string Page = "https://" + Host + "/readiness-b1/desktop.html";

    public ReadinessSampleWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await OpenAsync();
        Closed += (_, _) => Player.Dispose();
    }

    private async Task OpenAsync()
    {
        LaunchActions.Visibility = Visibility.Collapsed;
        LaunchStatus.Text = "Opening the practice test…";
        try
        {
            if (Player.CoreWebView2 is null)
            {
                var environment = await CoreWebView2Environment.CreateAsync(
                    userDataFolder: Path.Combine(AppSettings.DataRoot, "readiness-webview"));
                if (DataContext is ReadinessSampleViewModel { IsClosed: true }) return;
                await Player.EnsureCoreWebView2Async(environment);
                var browser = Player.CoreWebView2 ?? throw new InvalidOperationException("WebView2 initialization did not create a browser.");
                browser.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "ReadinessSample"),
                    CoreWebView2HostResourceAccessKind.DenyCors);
                browser.Settings.AreDevToolsEnabled = false;
                browser.Settings.AreDefaultContextMenusEnabled = false;
                browser.Settings.AreBrowserAcceleratorKeysEnabled = false;
                browser.NavigationStarting += (_, args) => args.Cancel = args.Uri != Page;
                browser.NewWindowRequested += (_, args) => args.Handled = true;
                browser.WebMessageReceived += OnWebMessageReceived;
                browser.NavigationCompleted += (_, args) =>
                {
                    if (args.IsSuccess)
                    {
                        Player.Visibility = Visibility.Visible;
                        LaunchPanel.Visibility = Visibility.Collapsed;
                        Player.Focus();
                    }
                    else ShowError("The practice page could not be loaded. Retry or return to Delivery Manager.");
                };
            }
            Player.CoreWebView2?.Navigate(Page);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError("Microsoft Edge WebView2 Runtime is required. Install it, then select Retry.");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException
                                   or IOException or UnauthorizedAccessException)
        {
            ShowError("ExamCenter could not open the practice test. Retry or return to Delivery Manager.");
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (args.Source != Page || DataContext is not ReadinessSampleViewModel vm) return;
        Request? request;
        try { request = JsonSerializer.Deserialize<Request>(args.WebMessageAsJson, ApiJson.Options); }
        catch (JsonException) { return; }
        if (request is null) return;

        object response;
        try
        {
            var result = await vm.HandleAsync(request.Action, request.State);
            response = new { request.Id, result };
        }
        catch (Exception ex) when (ex is ApiCallException or ServerUnavailableException or InvalidOperationException or JsonException)
        {
            response = new { request.Id, error = ex.Message };
        }
        if (!vm.IsClosed) Player.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(response, ApiJson.Options));
    }

    private void ShowError(string message)
    {
        Player.Visibility = Visibility.Hidden;
        LaunchPanel.Visibility = Visibility.Visible;
        LaunchActions.Visibility = Visibility.Visible;
        LaunchStatus.Text = message;
    }

    private async void Retry_Click(object sender, RoutedEventArgs args) => await OpenAsync();
    private async void Return_Click(object sender, RoutedEventArgs args)
    {
        if (DataContext is ReadinessSampleViewModel vm) await vm.HandleAsync("close", default);
    }

    private sealed record Request(int Id, string Action, JsonElement State);
}
