using System.Windows;
using System.Windows.Threading;

namespace ExamCenter.Desktop.Controls;

/// <summary>Small audio player (play/pause, seek, time). Pure view control: the source is a local file Uri.</summary>
public partial class AudioPlayer
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(Uri), typeof(AudioPlayer), new PropertyMetadata(null, (d, _) => ((AudioPlayer)d).Load()));

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private bool _playing;
    private bool _updating;

    public AudioPlayer()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => UpdatePosition();
        Unloaded += (_, _) => Stop();
    }

    public Uri? Source
    {
        get => (Uri?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    private void Load()
    {
        Stop();
        Media.Source = Source;
        PlayButton.IsEnabled = Source is not null;
        if (Source is not null) Media.Pause(); // Manual mode: opens the media so the duration is known before Play
        TimeText.Text = "0:00 / 0:00";
        Position.Value = 0;
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (Source is null) return;
        if (_playing)
        {
            Media.Pause();
            _playing = false;
            _timer.Stop();
        }
        else
        {
            Media.Play();
            _playing = true;
            _timer.Start();
        }
        PlayGlyph.Text = _playing ? "❚❚" : "▶";
        PlayButton.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, _playing ? "Pause recording" : "Play recording");
    }

    private void Stop()
    {
        Media.Stop();
        _playing = false;
        _timer.Stop();
        PlayGlyph.Text = "▶";
    }

    private void Media_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (Media.NaturalDuration.HasTimeSpan) Position.Maximum = Media.NaturalDuration.TimeSpan.TotalSeconds;
        UpdatePosition();
    }

    private void Media_MediaEnded(object sender, RoutedEventArgs e)
    {
        Stop();
        Media.Position = TimeSpan.Zero;
        UpdatePosition();
    }

    private void Media_MediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        Stop();
        TimeText.Text = "Recording unavailable";
        PlayButton.IsEnabled = false;
    }

    private void Position_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        Media.Position = TimeSpan.FromSeconds(e.NewValue);
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        _updating = true;
        Position.Value = Media.Position.TotalSeconds;
        _updating = false;
        var total = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan : TimeSpan.Zero;
        TimeText.Text = $"{Media.Position:m\\:ss} / {total:m\\:ss}";
    }
}
