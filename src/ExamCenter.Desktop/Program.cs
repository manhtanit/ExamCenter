using Velopack;

namespace ExamCenter.Desktop;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Handles install/uninstall/update hooks of the Setup.exe built with Velopack (vpk); no-op under `dotnet run`.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
