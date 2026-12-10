using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace ExamCenter.Desktop.Services;

public sealed record CameraDevice(string Id, string Name, bool IsSimulated = false);

/// <summary>Camera failure whose message is shown to the proctor in Capture Photo.</summary>
public sealed class CameraException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Webcam used by Capture Photo.</summary>
public interface ICameraCapture : IAsyncDisposable
{
    Task<IReadOnlyList<CameraDevice>> ListAsync();
    /// <summary>Starts the live feed. Throws <see cref="CameraException"/> with a message for the proctor.</summary>
    Task StartAsync(CameraDevice device);
    Task StopAsync();
    /// <summary>Live frames, raised on the UI thread. The bitmap may be reused for the next frame: clone it to keep it.</summary>
    event EventHandler<BitmapSource>? FrameArrived;
}

/// <summary>
/// Real webcams through WinRT MediaCapture + MediaFrameReader. WPF has no preview control for MediaCapture,
/// so frames are copied as BGRA into one WriteableBitmap on the UI thread (at most one pending update).
/// </summary>
public sealed class MediaCaptureCamera : ICameraCapture
{
    private readonly object _gate = new();
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private MediaCapture? _capture;
    private MediaFrameReader? _reader;
    private byte[] _front = [];
    private byte[] _back = [];
    private int _width, _height;
    private int _updatePending;
    private WriteableBitmap? _bitmap;

    public event EventHandler<BitmapSource>? FrameArrived;

    public async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        var groups = await MediaFrameSourceGroup.FindAllAsync();
        return groups
            .Where(g => g.SourceInfos.Any(i => i.SourceKind == MediaFrameSourceKind.Color))
            .Select(g => new CameraDevice(g.Id, g.DisplayName))
            .ToList();
    }

    public async Task StartAsync(CameraDevice device)
    {
        await StopAsync();
        try
        {
            var group = await MediaFrameSourceGroup.FromIdAsync(device.Id)
                        ?? throw new CameraException($"{device.Name} is no longer connected. Select Change Device.");

            _capture = new MediaCapture();
            await _capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                StreamingCaptureMode = StreamingCaptureMode.Video,
            });

            var source = _capture.FrameSources.Values
                             .Where(s => s.Info.SourceKind == MediaFrameSourceKind.Color)
                             .OrderBy(s => s.Info.MediaStreamType == MediaStreamType.VideoPreview ? 0 : 1)
                             .FirstOrDefault()
                         ?? throw new CameraException($"{device.Name} has no colour video stream.");

            // Use the camera's negotiated format. Shared access does not allow changing it.
            _reader = await _capture.CreateFrameReaderAsync(source);
            _reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            _reader.FrameArrived += OnFrameArrived;
            var status = await _reader.StartAsync();
            if (status != MediaFrameReaderStartStatus.Success)
                throw new CameraException(status == MediaFrameReaderStartStatus.ExclusiveControlNotAvailable
                    ? $"{device.Name} is being used by another application. Close it and try again."
                    : $"{device.Name} could not start ({status}).");
        }
        catch (UnauthorizedAccessException ex)
        {
            await StopAsync();
            throw new CameraException(
                "Camera access is blocked. In Windows Settings → Privacy & security → Camera, turn on camera access " +
                "and \"Let desktop apps access your camera\", then select Change Device.", ex);
        }
        catch (CameraException)
        {
            await StopAsync();
            throw;
        }
        catch (Exception ex)
        {
            await StopAsync();
            throw new CameraException($"{device.Name} could not start (0x{ex.HResult:X8}): {ex.Message}", ex);
        }
    }

    public async Task StopAsync()
    {
        // Take both before awaiting so a second Stop (dialog close + dispose) cannot dispose them twice.
        var reader = _reader;
        var capture = _capture;
        lock (_gate)
        {
            _reader = null;
            _width = 0;
            _height = 0;
        }
        _capture = null;
        if (reader is not null)
        {
            reader.FrameArrived -= OnFrameArrived;
            try { await reader.StopAsync(); } catch (Exception) { /* device may already be gone */ }
            reader.Dispose();
        }
        capture?.Dispose();
    }

    public async ValueTask DisposeAsync() => await StopAsync();

    // Background thread: copy the frame, then schedule one UI update at a time (drops frames when the UI is busy).
    private void OnFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        try
        {
            using var frame = sender.TryAcquireLatestFrame();
            using var bitmap = frame?.VideoMediaFrame?.SoftwareBitmap;
            if (bitmap is null) return;

            using var converted = bitmap.BitmapPixelFormat == BitmapPixelFormat.Bgra8
                && bitmap.BitmapAlphaMode == BitmapAlphaMode.Premultiplied
                ? null
                : SoftwareBitmap.Convert(bitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            var image = converted ?? bitmap;
            int width = image.PixelWidth, height = image.PixelHeight, size = checked(width * height * 4);
            lock (_gate)
            {
                if (!ReferenceEquals(_reader, sender)) return;
                if (_back.Length != size) _back = new byte[size];
                image.CopyToBuffer(_back.AsBuffer());
                (_front, _back) = (_back, _front);
                _width = width;
                _height = height;
            }
        }
        catch (Exception ex) when (ex is COMException or ObjectDisposedException or ArgumentException)
        {
            // Windows can invalidate a frame while a device is being changed or disconnected.
            System.Diagnostics.Debug.WriteLine($"Camera frame unavailable (0x{ex.HResult:X8}).");
            return;
        }

        if (Interlocked.Exchange(ref _updatePending, 1) == 1) return;
        _dispatcher.BeginInvoke(DispatcherPriority.Render, PushFrame);
    }

    private void PushFrame()
    {
        Interlocked.Exchange(ref _updatePending, 0);
        if (_reader is null) return;
        lock (_gate)
        {
            if (_width == 0 || _height == 0) return;
            if (_bitmap is null || _bitmap.PixelWidth != _width || _bitmap.PixelHeight != _height)
                _bitmap = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Pbgra32, null);
            _bitmap.WritePixels(new Int32Rect(0, 0, _width, _height), _front, _width * 4, 0);
        }
        FrameArrived?.Invoke(this, _bitmap);
    }
}

/// <summary>Synthetic feed (backdrop, silhouette, clock) for demos on machines without a webcam.</summary>
public sealed class SimulatedCamera : ICameraCapture
{
    public static readonly CameraDevice Device = new("simulated", "Simulated Camera (demo)", IsSimulated: true);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private int _tick;

    public SimulatedCamera() => _timer.Tick += (_, _) => Render();

    public event EventHandler<BitmapSource>? FrameArrived;

    public Task<IReadOnlyList<CameraDevice>> ListAsync() => Task.FromResult<IReadOnlyList<CameraDevice>>([Device]);

    public Task StartAsync(CameraDevice device)
    {
        _timer.Start();
        Render();
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        _timer.Stop();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _timer.Stop();
        return ValueTask.CompletedTask;
    }

    private void Render()
    {
        _tick++;
        const int w = 640, h = 480;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(226, 222, 214), Color.FromRgb(188, 182, 170), 90), null, new Rect(0, 0, w, h));
            var sway = Math.Sin(_tick / 9.0) * 4;
            var skin = new SolidColorBrush(Color.FromRgb(176, 138, 112));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(58, 62, 92)), null, new Point(w / 2 + sway, 470), 190, 120);
            dc.DrawRectangle(skin, null, new Rect(w / 2 - 28 + sway, 280, 56, 70));
            dc.DrawEllipse(skin, null, new Point(w / 2 + sway, 220), 72, 92);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(40, 30, 26)), null, new Point(w / 2 + sway, 160), 82, 50);
            var label = new FormattedText($"Simulated camera  {DateTime.Now:HH:mm:ss}", CultureInfo.InvariantCulture,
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

/// <summary>
/// What Capture Photo uses: every real webcam, plus the simulated one in demo mode (so a demo still works
/// on a machine without a camera). Change Device cycles through this list.
/// </summary>
public sealed class CameraSelector(AppSettings settings) : ICameraCapture
{
    private readonly MediaCaptureCamera _real = new();
    private readonly SimulatedCamera _simulated = new();
    private readonly SemaphoreSlim _lifecycle = new(1);
    private ICameraCapture? _active;
    private bool _disposed;

    public event EventHandler<BitmapSource>? FrameArrived;

    public async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        var list = new List<CameraDevice>();
        try { list.AddRange(await _real.ListAsync()); }
        catch (Exception ex) when (settings.Demo && (ex is COMException or UnauthorizedAccessException))
        {
            System.Diagnostics.Debug.WriteLine($"Physical camera enumeration failed (0x{ex.HResult:X8}).");
        }
        if (settings.Demo) list.Add(SimulatedCamera.Device);
        return list;
    }

    public async Task StartAsync(CameraDevice device)
    {
        await _lifecycle.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await StopActiveAsync();
            _active = device.IsSimulated ? _simulated : _real;
            _active.FrameArrived += Forward;
            try
            {
                await _active.StartAsync(device);
            }
            catch
            {
                await StopActiveAsync();
                throw;
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycle.WaitAsync();
        try { await StopActiveAsync(); }
        finally { _lifecycle.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync();
        try
        {
            if (_disposed) return;
            _disposed = true;
            await StopActiveAsync();
            await _real.DisposeAsync();
            await _simulated.DisposeAsync();
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    private async Task StopActiveAsync()
    {
        var active = _active;
        _active = null;
        if (active is null) return;
        active.FrameArrived -= Forward;
        await active.StopAsync();
    }

    private void Forward(object? sender, BitmapSource frame) => FrameArrived?.Invoke(this, frame);
}
