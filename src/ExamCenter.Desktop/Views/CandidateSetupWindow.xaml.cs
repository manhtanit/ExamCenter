using System.Globalization;
using System.Windows;
using ExamCenter.Contracts;

namespace ExamCenter.Desktop.Views;

public partial class CandidateSetupWindow
{
    public CandidateSetupWindow(string username, CreateCandidateAppointmentRequest candidate)
    {
        InitializeComponent();
        UserField.Text = username;
        FirstNameField.Text = candidate.FirstName;
        LastNameField.Text = candidate.LastName;
        PhoneField.Text = candidate.Phone;
        CcidField.Text = candidate.Ccid;
        RegIdField.Text = candidate.RegId;
        DateField.Text = candidate.Date;
        TimeField.Text = candidate.Time;
        RoomCodeField.Text = candidate.RoomCode;
    }

    public string Username => UserField.Text.Trim();
    public string Password => PasswordField.Password;
    public CreateCandidateAppointmentRequest Candidate => new(FirstNameField.Text.Trim(), LastNameField.Text.Trim(),
        PhoneField.Text.Trim(), CcidField.Text.Trim(), RegIdField.Text.Trim(),
        DateField.Text.Trim(), TimeField.Text.Trim(), RoomCodeField.Text.Trim().ToUpperInvariant());

    public void ClearPassword() => PasswordField.Clear();

    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Username))
        {
            ShowValidation("Enter a user name.");
            UserField.Focus();
        }
        else if (string.IsNullOrWhiteSpace(Password))
        {
            ShowValidation("Enter a password.");
            PasswordField.Focus();
        }
        else if (string.IsNullOrEmpty(Candidate.FirstName) || string.IsNullOrEmpty(Candidate.LastName) ||
                 string.IsNullOrEmpty(Candidate.RegId) || string.IsNullOrEmpty(Candidate.RoomCode))
        {
            ShowValidation("Enter FirstName, LastName, RegID and RoomCode.");
        }
        else if (!DateOnly.TryParseExact(Candidate.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            ShowValidation("Enter Date as YYYY-MM-DD.");
            DateField.Focus();
        }
        else if (!TimeOnly.TryParseExact(Candidate.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            ShowValidation("Enter Time as HH:MM in 24-hour format.");
            TimeField.Focus();
        }
        else
        {
            DialogResult = true;
        }
    }

    private void ShowValidation(string message)
    {
        ValidationMessage.Text = message;
        ValidationMessage.Visibility = Visibility.Visible;
    }
}
