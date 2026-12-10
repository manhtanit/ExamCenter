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

/// <summary>Capture Photo: Live shows the camera, Freeze holds a frame for review, Use this photo saves it.</summary>
public sealed partial class CapturePhotoViewModel : WindowViewModel
{
    private readonly ICameraCapture _camera;
    private readonly Func<byte[], Task> _save;

    public CapturePhotoViewModel(ICameraCapture camera, Func<byte[], Task> save)
    {
        _camera = camera;
        _save = save;
        camera.FrameArrived += (_, frame) => { if (Mode == CameraMode.Live) Frame = frame; };
    }

    [ObservableProperty] private BitmapSource? _frame;
    [ObservableProperty] private string _deviceName = "";
    [ObservableProperty] private string _errorText = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UsePhotoCommand))]
    private CameraMode _mode = CameraMode.Live;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UsePhotoCommand))]
    private bool _isSaving;

    protected override void OnLoaded()
    {
        DeviceName = _camera.Devices[0];
        _camera.Start(DeviceName);
    }

    protected override void OnClosed() => _camera.Stop();

    [RelayCommand]
    private void ChangeDevice()
    {
        _camera.Stop();
        var i = _camera.Devices.ToList().IndexOf(DeviceName);
        DeviceName = _camera.Devices[(i + 1) % _camera.Devices.Count];
        Mode = CameraMode.Live;
        _camera.Start(DeviceName);
    }

    [RelayCommand(CanExecute = nameof(CanUsePhoto))]
    private async Task UsePhotoAsync()
    {
        IsSaving = true;
        ErrorText = "";
        try
        {
            await _save(Images.ToPng(Frame!));
            Close(true);
        }
        catch (Exception ex)
        {
            ErrorText = $"The photo could not be saved. Select Use this photo to try again. ({ex.Message})";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool CanUsePhoto() => Mode == CameraMode.Freeze && Frame is not null && !IsSaving;

    [RelayCommand]
    private void Cancel() => Close(false);
}
