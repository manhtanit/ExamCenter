using System.Windows;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ExamCenter.Desktop.Services;

namespace ExamCenter.Desktop.ViewModels;

/// <summary>Signature Capture Pad. <c>save</c> uploads the PNG; the dialog stays open with the draft if it fails.</summary>
public sealed partial class SignaturePadViewModel : WindowViewModel
{
    public const double PadWidth = 420, PadHeight = 240; // ≈ 1.75 : 1

    private readonly ISignaturePad _pad;
    private readonly Func<byte[], Task> _save;

    public SignaturePadViewModel(string candidateName, ISignaturePad pad, Func<byte[], Task> save)
    {
        _pad = pad;
        _save = save;
        Name = $"Name: {candidateName}";
        Strokes.StrokesChanged += (_, _) => OkCommand.NotifyCanExecuteChanged();
        pad.StateChanged += (_, _) => Application.Current.Dispatcher.Invoke(UpdateState);
    }

    public string Name { get; }
    public StrokeCollection Strokes { get; } = [];
    public bool IsSimulated => _pad.IsSimulated;

    [ObservableProperty] private string _statusText = "Connecting to the signature pad…";
    [ObservableProperty] private bool _canSign;
    [ObservableProperty] private bool _showRetry;
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OkCommand))]
    private bool _matches;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OkCommand))]
    private bool _isSaving;

    protected override async void OnLoaded() => await _pad.ConnectAsync();

    private void UpdateState()
    {
        (StatusText, CanSign, ShowRetry) = _pad.State switch
        {
            PadState.Ready => ("Signature pad ready. Start signing.", true, false),
            PadState.NotReady => ("The signature pad is not ready. Check the pad, then select Retry.", false, true),
            PadState.Disconnected => ("The signature pad was disconnected. Reconnect it to continue.", false, true),
            _ => ("Connecting to the signature pad…", false, false),
        };
        OkCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanOk))]
    private async Task OkAsync()
    {
        IsSaving = true;
        ErrorText = "";
        try
        {
            await _save(Images.ToPng(Render()));
            Close(true);
        }
        catch (Exception ex)
        {
            ErrorText = $"The signature could not be saved. It is kept here; select OK to try again. ({ex.Message})";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool CanOk() => CanSign && Strokes.Count > 0 && Matches && !IsSaving;

    /// <summary>Clears the draft and the match confirmation only.</summary>
    [RelayCommand]
    private void Clear()
    {
        Strokes.Clear();
        Matches = false;
        ErrorText = "";
    }

    [RelayCommand]
    private void Cancel() => Close(false);

    [RelayCommand]
    private async Task RetryAsync() => await _pad.ConnectAsync();

    [RelayCommand]
    private void SimulateNotReady() { if (_pad.IsSimulated) _pad.SimulateNotReady(); }

    [RelayCommand]
    private void SimulateUnplug() { if (_pad.IsSimulated) _pad.SimulateUnplug(); }

    private BitmapSource Render()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, PadWidth, PadHeight));
            Strokes.Draw(dc);
        }
        var bmp = new RenderTargetBitmap((int)PadWidth, (int)PadHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}

public enum CameraMode { Live, Freeze }

/// <summary>
/// Capture Photo: Live shows the camera, Freeze holds the current frame for review, Use this photo saves it.
/// Change Device moves to the next camera and returns to Live. The camera stops when the dialog closes.
/// </summary>
public sealed partial class CapturePhotoViewModel : WindowViewModel
{
    private readonly ICameraCapture _camera;
    private readonly Func<byte[], Task> _save;
    private IReadOnlyList<CameraDevice> _devices = [];
    private CameraDevice? _device;
    private BitmapSource? _frozen;
    private TaskCompletionSource? _firstFrame;

    public CapturePhotoViewModel(ICameraCapture camera, Func<byte[], Task> save)
    {
        _camera = camera;
        _save = save;
        camera.FrameArrived += (_, frame) =>
        {
            if (Mode != CameraMode.Live) return;
            Frame = frame;
            HasFrame = true;
            _firstFrame?.TrySetResult();
            UsePhotoCommand.NotifyCanExecuteChanged();
        };
    }

    [ObservableProperty] private BitmapSource? _frame;
    [ObservableProperty] private bool _hasFrame;
    [ObservableProperty] private string _deviceName = "Starting camera…";
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UsePhotoCommand))]
    private CameraMode _mode = CameraMode.Live;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UsePhotoCommand), nameof(ChangeDeviceCommand))]
    private bool _isBusy;

    /// <summary>Freeze keeps a copy of the current frame (live frames reuse one bitmap).</summary>
    partial void OnModeChanged(CameraMode value)
    {
        if (value == CameraMode.Freeze && Frame is not null)
        {
            _frozen = Frame.IsFrozen ? Frame : (BitmapSource)Frame.GetCurrentValueAsFrozen();
            Frame = _frozen;
        }
        else
        {
            _frozen = null;
        }
    }

    protected override async void OnLoaded()
    {
        IsBusy = true;
        try
        {
            _devices = await _camera.ListAsync();
            if (_devices.Count == 0)
            {
                DeviceName = "No camera";
                ErrorText = "No camera was found. Connect a camera, then select Change Device.";
                return;
            }
            if (!IsClosed) await StartAsync(_devices[0]);
        }
        catch (Exception ex)
        {
            ErrorText = CameraListError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected override void OnClosed() => _firstFrame?.TrySetCanceled();

    [RelayCommand(CanExecute = nameof(CanChangeDevice))]
    private async Task ChangeDeviceAsync()
    {
        IsBusy = true;
        try
        {
            // Re-list so a camera plugged in after the dialog opened is found.
            _devices = await _camera.ListAsync();
            if (IsClosed) return;
            if (_devices.Count == 0)
            {
                await _camera.StopAsync();
                ResetPreview();
                _device = null;
                DeviceName = "No camera";
                ErrorText = "No camera was found. Connect a camera, then select Change Device.";
                return;
            }
            var i = _device is null ? -1 : _devices.ToList().FindIndex(d => d.Id == _device.Id);
            await StartAsync(_devices[(i + 1) % _devices.Count]);
        }
        catch (Exception ex)
        {
            ErrorText = CameraListError(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanChangeDevice() => !IsBusy;

    private async Task StartAsync(CameraDevice device)
    {
        _device = device;
        DeviceName = device.Name;
        ResetPreview();
        ErrorText = "";
        var firstFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _firstFrame = firstFrame;
        try
        {
            await _camera.StartAsync(device);
            await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(6));
            if (device.IsSimulated && _devices.All(d => d.IsSimulated))
                ErrorText = "No physical camera was found. Check the Windows camera settings, then select Change Device.";
        }
        catch (OperationCanceledException) when (IsClosed)
        {
        }
        catch (TimeoutException)
        {
            await _camera.StopAsync();
            ResetPreview();
            ErrorText = $"{device.Name} opened but sent no video. Test it in Windows Camera, then select Change Device.";
        }
        catch (CameraException ex)
        {
            ErrorText = ex.Message;
        }
        finally
        {
            _firstFrame = null;
        }
    }

    private void ResetPreview()
    {
        Mode = CameraMode.Live;
        Frame = null;
        HasFrame = false;
    }

    private static string CameraListError(Exception ex) =>
        ex is UnauthorizedAccessException
            ? "Windows denied camera access. In Settings → Privacy & security → Camera, allow desktop apps to use the camera."
            : $"The camera list could not be read (0x{ex.HResult:X8}): {ex.Message}";

    [RelayCommand(CanExecute = nameof(CanUsePhoto))]
    private async Task UsePhotoAsync()
    {
        IsBusy = true;
        ErrorText = "";
        try
        {
            var photo = _frozen!;
            const int MaxPhotoDimension = 1280;
            var longestSide = Math.Max(photo.PixelWidth, photo.PixelHeight);
            if (longestSide > MaxPhotoDimension)
            {
                var scale = (double)MaxPhotoDimension / longestSide;
                photo = new TransformedBitmap(photo, new ScaleTransform(scale, scale));
            }
            await _save(Images.ToPng(photo));
            Close(true);
        }
        catch (Exception ex)
        {
            ErrorText = $"The photo could not be saved. Select Use this photo to try again. ({ex.Message})";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanUsePhoto() => Mode == CameraMode.Freeze && _frozen is not null && !IsBusy;

    [RelayCommand]
    private void Cancel() => Close(false);
}
