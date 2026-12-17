using System.Windows;
using ExamCenter.Desktop.ViewModels;
using ExamCenter.Desktop.Views;

namespace ExamCenter.Desktop.Services;

public enum Area { Am, Dm }

/// <summary>Creates windows for view models. View models never touch window types directly.</summary>
public sealed class DialogService
{
    public static Window? ActiveWindow =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? Application.Current.Windows.OfType<Window>().LastOrDefault(w => w.IsVisible);

    public void Info(Area area, string title, string message, DialogIcon icon = DialogIcon.Info, double maxWidth = 420) =>
        ShowMessage(area, new MessageViewModel { Title = title, Message = message, Icon = icon, MaxDialogWidth = maxWidth });

    public void Error(Area area, string title, Exception ex) =>
        Info(area, title, ex.Message, DialogIcon.Error);

    public bool Confirm(Area area, string title, string message, string okText = "OK", string cancelText = "Cancel", DialogIcon icon = DialogIcon.Question) =>
        ShowMessage(area, new MessageViewModel { Title = title, Message = message, Icon = icon, OkText = okText, CancelText = cancelText });

    public string? Prompt(Area area, string title, string message, string label, string okText)
    {
        var vm = new MessageViewModel { Title = title, Message = message, Icon = DialogIcon.None, InputLabel = label, OkText = okText, CancelText = "Cancel" };
        return ShowMessage(area, vm) ? vm.Input.Trim() : null;
    }

    public string? OpenFile(string title, string filter)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return dlg.ShowDialog(ActiveWindow) == true ? dlg.FileName : null;
    }

    public string? SaveFile(string title, string filter, string fileName)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = title, Filter = filter, FileName = fileName, OverwritePrompt = true };
        return dlg.ShowDialog(ActiveWindow) == true ? dlg.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return dlg.ShowDialog(ActiveWindow) == true ? dlg.FolderName : null;
    }

    public bool ShowMessage(Area area, MessageViewModel vm)
    {
        Window window = area == Area.Am ? new AmMessageWindow() : new DmMessageWindow();
        return ShowModal(window, vm);
    }

    public bool ShowModal(Window window, WindowViewModel vm, Window? owner = null)
    {
        vm.Attach(window, modal: true);
        owner ??= ActiveWindow;
        if (owner is not null && owner != window && owner.IsVisible) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true;
    }

    public void Show(Window window, WindowViewModel vm)
    {
        vm.Attach(window);
        window.Show();
        window.Activate();
    }
}
