using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ExamCenter.Desktop.Services;

/// <summary>Webcam used by Capture Photo. Swap <see cref="SimulatedCamera"/> for a MediaCapture-based one on real hardware.</summary>
public interface ICameraCapture : IDisposable
{
    IReadOnlyList<string> Devices { get; }
    string CurrentDevice { get; }
    /// <summary>Raised on the UI thread for every live frame.</summary>
    event EventHandler<BitmapSource>? FrameArrived;
    void Start(string device);
    void Stop();
}

public enum PadState { Connecting, Ready, NotReady, Disconnected }

/// <summary>
/// Signature pad. The vendor SDK decides the real implementation; <see cref="SimulatedSignaturePad"/> uses the mouse/pen
/// on the on-screen area and can simulate faults (Ctrl+Shift+N: not ready, Ctrl+Shift+D: unplug/replug).
/// </summary>
public interface ISignaturePad : IDisposable
{
    PadState State { get; }
    event EventHandler? StateChanged;
    Task ConnectAsync();
    bool IsSimulated { get; }
    void SimulateNotReady();
    void SimulateUnplug();
}

public static class Images
{
    public static byte[] ToPng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    public static BitmapImage? FromBytes(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        var img = new BitmapImage();
        using var ms = new MemoryStream(bytes);
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }
}

/// <summary>Draws a synthetic 640×480 camera feed (backdrop, silhouette, device name and clock) at ~12 fps.</summary>
public sealed class SimulatedCamera : ICameraCapture
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private int _tick;

    public SimulatedCamera() => _timer.Tick += (_, _) => Render();

    public IReadOnlyList<string> Devices { get; } = ["Simulated Camera 1", "Simulated Camera 2"];
    public string CurrentDevice { get; private set; } = "Simulated Camera 1";
    public event EventHandler<BitmapSource>? FrameArrived;

    public void Start(string device)
    {
        CurrentDevice = device;
        _timer.Start();
        Render();
    }

    public void Stop() => _timer.Stop();

    public void Dispose() => Stop();

    private void Render()
    {
        _tick++;
        const int w = 640, h = 480;
        var second = CurrentDevice.EndsWith('2');
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var back = new LinearGradientBrush(second ? Color.FromRgb(196, 206, 214) : Color.FromRgb(226, 222, 214),
                                               second ? Color.FromRgb(150, 164, 176) : Color.FromRgb(188, 182, 170), 90);
            dc.DrawRectangle(back, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(160, 176, 160)), null, new Rect(0, 140, 90, 340));
            var sway = Math.Sin(_tick / 9.0) * 4;
            var body = new SolidColorBrush(Color.FromRgb(58, 62, 92));
            var skin = new SolidColorBrush(Color.FromRgb(176, 138, 112));
            dc.DrawEllipse(body, null, new Point(w / 2 + sway, 470), 190, 120);
            dc.DrawRectangle(skin, null, new Rect(w / 2 - 28 + sway, 280, 56, 70));
            dc.DrawEllipse(skin, null, new Point(w / 2 + sway, 220), 72, 92);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(40, 30, 26)), null, new Point(w / 2 + sway, 160), 82, 50);
            var label = new FormattedText($"{CurrentDevice}  {DateTime.Now:HH:mm:ss}", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 14, Brushes.White, 1.0);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, new Rect(8, 8, label.Width + 12, label.Height + 6));
            dc.DrawText(label, new Point(14, 11));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        FrameArrived?.Invoke(this, bmp);
    }
}

public sealed class SimulatedSignaturePad : ISignaturePad
{
    public PadState State { get; private set; } = PadState.Connecting;
    public event EventHandler? StateChanged;
    public bool IsSimulated => true;

    public async Task ConnectAsync()
    {
        Set(PadState.Connecting);
        await Task.Delay(400);
        Set(PadState.Ready);
    }

    public void SimulateNotReady() => Set(PadState.NotReady);

    public void SimulateUnplug()
    {
        if (State == PadState.Disconnected)
        {
            _ = ConnectAsync();
            return;
        }
        Set(PadState.Disconnected);
    }

    public void Dispose() { }

    private void Set(PadState state)
    {
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
