using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ExamCenter.Desktop.Services;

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
