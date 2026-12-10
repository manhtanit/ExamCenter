using System.Windows;

namespace ExamCenter.Desktop.Themes;

/// <summary>Caption buttons of the DM window template (view-only behaviour).</summary>
public partial class DmTheme
{
    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow((DependencyObject)sender) is { } w) w.WindowState = WindowState.Minimized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Window.GetWindow((DependencyObject)sender)?.Close();
}
