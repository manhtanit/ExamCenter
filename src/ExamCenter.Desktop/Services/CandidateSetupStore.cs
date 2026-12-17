using System.Text.Json;
using ExamCenter.Contracts;

namespace ExamCenter.Desktop.Services;

internal sealed record SavedCandidateSetup(string Key, string Username, string PasswordHash,
    CreateCandidateAppointmentRequest Appointment);

internal static class CandidateSetupStore
{
    private static string SetupPath => Path.Combine(AppSettings.DataRoot, "candidate-setup.json");

    public static SavedCandidateSetup? Load()
    {
        try
        {
            var setup = JsonSerializer.Deserialize<SavedCandidateSetup>(File.ReadAllText(SetupPath), ApiJson.Options);
            if (setup?.Appointment is null || string.IsNullOrWhiteSpace(setup.Key) ||
                string.IsNullOrWhiteSpace(setup.Username) || string.IsNullOrWhiteSpace(setup.PasswordHash))
                throw new JsonException("Saved Candidate setup is incomplete.");
            return setup;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public static void Save(SavedCandidateSetup setup)
    {
        Directory.CreateDirectory(AppSettings.DataRoot);
        var temporary = Path.Combine(AppSettings.DataRoot, $"candidate-setup-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(setup, ApiJson.Options));
            File.Move(temporary, SetupPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
