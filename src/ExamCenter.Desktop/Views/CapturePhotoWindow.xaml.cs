using System.Windows;

namespace ExamCenter.Desktop.Views;

public partial class CapturePhotoWindow
{
    public CapturePhotoWindow()
    {
        InitializeComponent();
        // View-only placement: lower and to the right of the owner so the step instructions and thumbnail stay visible.
        ContentRendered += (_, _) =>
        {
            if (Owner is null) return;
            var area = SystemParameters.WorkArea;
            var ownerLeft = Owner.WindowState == WindowState.Maximized ? area.Left : Owner.Left;
            var ownerTop = Owner.WindowState == WindowState.Maximized ? area.Top : Owner.Top;
            var ownerWidth = Owner.WindowState == WindowState.Maximized ? area.Width : Owner.ActualWidth;
            var ownerHeight = Owner.WindowState == WindowState.Maximized ? area.Height : Owner.ActualHeight;
            Left = Math.Min(ownerLeft + ownerWidth * 0.42, area.Right - ActualWidth);
            Top = Math.Min(ownerTop + ownerHeight * 0.30, area.Bottom - ActualHeight);
        };
        Left = SystemParameters.WorkArea.Width / 2;
        Top = SystemParameters.WorkArea.Height / 3;
    }
}
