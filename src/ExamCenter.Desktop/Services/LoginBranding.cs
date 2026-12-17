using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ExamCenter.Desktop.Services;

internal static class LoginBranding
{
    private static string LogoPath => Path.Combine(AppSettings.DataRoot, "branding", "login-logo");
    private const long MaximumLogoBytes = 8 * 1024 * 1024;

    public static ImageSource AppIcon { get; } = Resource("app-icon.png");
    public static ImageSource Background { get; } = Resource("login-background.png");
    public static ImageSource DefaultLogo { get; } = CropDefaultLogo();

    public static ImageSource LoadLogo()
    {
        try { return File.Exists(LogoPath) ? ReadLogo(File.ReadAllBytes(LogoPath)) : DefaultLogo; }
        catch (Exception ex) when (IsImageFileError(ex)) { return DefaultLogo; }
    }

    public static ImageSource ReplaceLogo(string source)
    {
        using var input = File.OpenRead(source);
        if (input.Length is 0 or > MaximumLogoBytes)
            throw new IOException("Choose an image up to 8 MB.");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        var image = ReadLogo(bytes);
        var folder = Path.GetDirectoryName(LogoPath)!;
        Directory.CreateDirectory(folder);
        var temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, LogoPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return image;
    }

    public static void ResetLogo()
    {
        if (Directory.Exists(Path.GetDirectoryName(LogoPath))) File.Delete(LogoPath);
    }

    public static bool IsImageFileError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException;

    private static BitmapImage Resource(string name)
    {
        var image = new BitmapImage(new Uri("pack://application:,,,/Assets/Branding/" + name));
        image.Freeze();
        return image;
    }

    private static ImageSource CropDefaultLogo()
    {
        var logo = new CroppedBitmap(Resource("login-logo.png"), new Int32Rect(145, 250, 1055, 255));
        logo.Freeze();
        return logo;
    }

    private static ImageSource ReadLogo(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 640;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
