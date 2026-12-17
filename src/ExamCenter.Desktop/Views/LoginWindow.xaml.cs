using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ExamCenter.Desktop.Views;

public partial class LoginWindow
{
    public LoginWindow() => InitializeComponent();

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
