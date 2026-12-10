using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace ExamCenter.Desktop.Controls;

/// <summary>View-only helpers attached in XAML.</summary>
public static class Behaviors
{
    /// <summary>Scrolls the element into view whenever the bound value becomes true (selected Schedule hour).</summary>
    public static readonly DependencyProperty BringIntoViewWhenProperty = DependencyProperty.RegisterAttached(
        "BringIntoViewWhen", typeof(bool), typeof(Behaviors),
        new PropertyMetadata(false, (d, e) =>
        {
            if (e.NewValue is true && d is FrameworkElement fe)
                fe.Dispatcher.BeginInvoke(() => fe.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        }));

    public static void SetBringIntoViewWhen(DependencyObject d, bool value) => d.SetValue(BringIntoViewWhenProperty, value);
    public static bool GetBringIntoViewWhen(DependencyObject d) => (bool)d.GetValue(BringIntoViewWhenProperty);

    /// <summary>Keeps the selected DataGrid row visible after the list reloads.</summary>
    public static readonly DependencyProperty ScrollSelectionIntoViewProperty = DependencyProperty.RegisterAttached(
        "ScrollSelectionIntoView", typeof(bool), typeof(Behaviors),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not DataGrid grid || e.NewValue is not true) return;
            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedItem is { } item) grid.Dispatcher.BeginInvoke(() => grid.ScrollIntoView(item));
            };
        }));

    public static void SetScrollSelectionIntoView(DependencyObject d, bool value) => d.SetValue(ScrollSelectionIntoViewProperty, value);
    public static bool GetScrollSelectionIntoView(DependencyObject d) => (bool)d.GetValue(ScrollSelectionIntoViewProperty);

    /// <summary>Focuses the element when the bound value becomes true.</summary>
    public static readonly DependencyProperty FocusWhenProperty = DependencyProperty.RegisterAttached(
        "FocusWhen", typeof(bool), typeof(Behaviors),
        new PropertyMetadata(false, (d, e) =>
        {
            if (e.NewValue is true && d is UIElement el)
                el.Dispatcher.BeginInvoke(() => el.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }));

    public static void SetFocusWhen(DependencyObject d, bool value) => d.SetValue(FocusWhenProperty, value);
    public static bool GetFocusWhen(DependencyObject d) => (bool)d.GetValue(FocusWhenProperty);
}
