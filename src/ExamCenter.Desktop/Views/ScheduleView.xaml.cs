using System.Windows.Controls;
using System.Windows.Threading;
using ExamCenter.Desktop.ViewModels;

namespace ExamCenter.Desktop.Views;

public partial class ScheduleView
{
    public ScheduleView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ScheduleViewModel oldSchedule) oldSchedule.InitialAppointmentSelected -= FocusAppointment;
            if (e.NewValue is ScheduleViewModel newSchedule) newSchedule.InitialAppointmentSelected += FocusAppointment;
        };
    }

    private void FocusAppointment(ScheduleRow row)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!IsVisible || !ReferenceEquals(AppointmentsGrid.SelectedItem, row)) return;

            AppointmentsGrid.ScrollIntoView(row);
            AppointmentsGrid.UpdateLayout();
            AppointmentsGrid.CurrentCell = new DataGridCellInfo(row, AppointmentsGrid.Columns[0]);
            if (AppointmentsGrid.ItemContainerGenerator.ContainerFromItem(row) is not DataGridRow container || !container.Focus())
                AppointmentsGrid.Focus();
        }, DispatcherPriority.Loaded);
    }
}
