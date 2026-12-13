using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Telestrip.Core;
using Telestrip.Native;
using Telestrip.Speech;

namespace Telestrip;

public partial class StripWindow : Window
{
    private static readonly Brush ReadText = Frozen(0x5F, 0x6B, 0x73);     // sentences already read
    private static readonly Brush NowText = Frozen(0xFF, 0xFF, 0xFF);      // the sentence being read
    private static readonly Brush AheadText = Frozen(0xB4, 0xB9, 0xBF);    // still to come
    private static readonly Brush ListeningDot = Frozen(0x3D, 0xDC, 0x84);
    private static readonly Brush IdleDot = Frozen(0x6B, 0x6B, 0x6B);

    /// <summary>Where the sentence being read sits, as a share of the strip's height from the top.</summary>
    private const double ReadingLine = 0.20;

    private readonly Script _script;
    private readonly StripOptions _options;
    private readonly List<Run> _runs = new();
    private readonly VoiceFollower _follower;
    private SpeechListener? _listener;
    private string? _voiceUnavailable;

    private bool _hideFromCapture;
    private bool _voiceMode;
    private bool _playing;
    private bool _hovered;
    private double _offset;              // pixels scrolled from the top of the script
    private double _speed = 36;          // pixels per second in fixed-speed mode
    private int _shownSentence = -1;
    private double? _sentenceTop;        // cached Y of the current sentence's first word
    private float _level;
    private TimeSpan _lastFrame = TimeSpan.Zero;

    public StripWindow(Script script, StripOptions options)
    {
        InitializeComponent();
        _script = script;
        _options = options;
        _hideFromCapture = options.HideFromCapture;
        _follower = new VoiceFollower(script);
        _voiceMode = !options.Fixed;

        BuildText();
        SourceInitialized += (_, _) => ApplyWindowStyles();
        Loaded += (_, _) => { DockUnderCamera(); if (options.Play) SetPlaying(true); };
        Viewport.SizeChanged += (_, _) =>
        {
            ScriptText.Width = Viewport.ActualWidth;
            Viewport.OpacityMask = FadeMask(Viewport.ActualHeight);
            _sentenceTop = null;
        };
        ScriptText.SizeChanged += (_, _) => _sentenceTop = null;
        MouseEnter += (_, _) => _hovered = true;
        MouseLeave += (_, _) => _hovered = false;
        CompositionTarget.Rendering += OnFrame;
        ShowSentence(0);
        UpdateStateUi();
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// Fades text in at the top and out at the bottom. Absolute mapping on purpose: a relative brush
    /// stretches over the Canvas's whole content (the full script) and dims every visible line.
    /// </summary>
    private static Brush FadeMask(double height)
    {
        var mask = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, height) };
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.00));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.14));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.80));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1.00));
        mask.Freeze();
        return mask;
    }

    private void BuildText()
    {
        var inlines = ScriptText.Inlines;
        inlines.Clear();
        _runs.Clear();
        var paragraph = 0;
        foreach (var word in _script.Words)
        {
            if (word.Paragraph != paragraph)
            {
                inlines.Add(new LineBreak());
                inlines.Add(new LineBreak());
                paragraph = word.Paragraph;
            }
            var run = new Run(word.Text + " ");
            _runs.Add(run);
            inlines.Add(run);
        }
    }

    // ---- voice ---------------------------------------------------------------------------

    private bool EnsureListener()
    {
        if (_listener is not null) return true;
        if (_voiceUnavailable is not null) return false;
        var model = SpeechListener.FindModel(_options.ModelPath);
        if (model is null) { _voiceUnavailable = "Speech model not found"; return false; }
        try
        {
            _listener = new SpeechListener(model, _script.Words.Select(w => w.Text));
        }
        catch (Exception ex)
        {
            _voiceUnavailable = "Voice unavailable: " + ex.Message;
            return false;
        }
        _listener.Final += text => Dispatcher.BeginInvoke(() => { if (_follower.AddFinal(text)) ShowSentence(_follower.CurrentSentence, "final: " + text); });
        _listener.Partial += text => Dispatcher.BeginInvoke(() => { if (_follower.UpdatePartial(text)) ShowSentence(_follower.CurrentSentence, "partial: " + text); });
        _listener.Level += level => _level = level;
        return true;
    }

    private void ShowSentence(int sentence, string? heard = null)
    {
        if (sentence == _shownSentence) return;
        if (_options.LogPath is { } log && heard is not null)
            System.IO.File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss.fff} sentence {sentence} <- {heard}{Environment.NewLine}");
        _shownSentence = sentence;
        _sentenceTop = null;
        for (var i = 0; i < _runs.Count; i++)
        {
            var s = _script.Words[i].Sentence;
            _runs[i].Foreground = s < sentence ? ReadText : s == sentence ? NowText : AheadText;
        }
    }

    /// <summary>Jump to a sentence by hand; voice following carries on from there.</summary>
    private void JumpToSentence(int sentence)
    {
        sentence = Math.Clamp(sentence, 0, Math.Max(0, _script.SentenceCount - 1));
        _follower.StartAt(_script.FirstWordOfSentence(sentence));
        _shownSentence = -1;
        ShowSentence(_follower.CurrentSentence);
    }

    private double SentenceTop()
    {
        if (_sentenceTop is { } cached) return cached;
        var first = _script.FirstWordOfSentence(_shownSentence);
        if (first >= _runs.Count) return _offset;
        var rect = _runs[first].ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty) return _offset;
        _sentenceTop = rect.Top;
        return rect.Top;
    }

    // ---- window ----------------------------------------------------------------------------

    /// <summary>Top-centre of the primary screen: where a laptop webcam sits.</summary>
    private void DockUnderCamera()
    {
        Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
        Top = 0;
    }

    private void ApplyWindowStyles()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex |= Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));
        ApplyCaptureExclusion();
    }

    private void ApplyCaptureExclusion()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var ok = Win32.SetWindowDisplayAffinity(hwnd,
            _hideFromCapture ? Win32.WDA_EXCLUDEFROMCAPTURE : Win32.WDA_NONE);
        // Older Windows (before 10 2004) refuses the exclude flag: say so rather than pretend.
        if (!ok && _hideFromCapture)
        {
            _hideFromCapture = false;
            MessageBox.Show("This version of Windows can't hide windows from screen share. " +
                            "Telestrip will be visible to your audience.", "Telestrip");
        }
        UpdateStateUi();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        var dt = _lastFrame == TimeSpan.Zero ? 0 : (now - _lastFrame).TotalSeconds;
        _lastFrame = now;
        if (dt <= 0 || dt > 0.25) return;    // skip the first frame and long stalls

        if (_voiceMode)
        {
            // Ease towards the sentence being read; it reads as a glide, not a jump.
            var target = SentenceTop();
            _offset += (target - _offset) * (1 - Math.Exp(-dt * 7));
        }
        else if (_playing && !_hovered)
        {
            var max = Math.Max(0, ScriptText.ActualHeight - Viewport.ActualHeight * 0.5);
            _offset = Math.Min(max, _offset + _speed * dt);
            if (_offset >= max) SetPlaying(false);
        }
        Canvas.SetTop(ScriptText, Viewport.ActualHeight * ReadingLine - _offset);

        // The dot doubles as a mic meter while listening.
        var listening = _playing && _voiceMode;
        var size = listening ? 7 + 9 * Math.Min(1, _level) : 7;
        StateDot.Width = StateDot.Height = size;
    }

    private void SetPlaying(bool play)
    {
        if (play && _voiceMode)
        {
            if (!EnsureListener()) { _voiceMode = false; }
            else if (_options.AudioFile is { } wav) _listener!.StartFile(wav);
            else _listener!.StartMicrophone();
        }
        if (!play) _listener?.Stop();
        _playing = play;
        UpdateStateUi();
    }

    private void UpdateStateUi()
    {
        StateDot.Fill = _playing ? ListeningDot : IdleDot;
        PlayItem.Header = _playing ? (_voiceMode ? "Stop listening" : "Pause") : (_voiceMode ? "Start listening" : "Play");
        VoiceItem.IsChecked = _voiceMode;
        VoiceItem.IsEnabled = _voiceUnavailable is null;
        if (_voiceUnavailable is not null) VoiceItem.Header = _voiceUnavailable;
        HideItem.IsChecked = _hideFromCapture;
    }

    private void OnPlayClick(object sender, RoutedEventArgs e) => SetPlaying(!_playing);

    private void OnVoiceClick(object sender, RoutedEventArgs e)
    {
        var wasPlaying = _playing;
        SetPlaying(false);
        _voiceMode = VoiceItem.IsChecked;
        if (_voiceMode) JumpToSentence(_shownSentence < 0 ? 0 : _shownSentence);
        else ShowSentence(-1);
        if (wasPlaying) SetPlaying(true);
        UpdateStateUi();
    }

    private void OnRestartClick(object sender, RoutedEventArgs e) { _offset = 0; JumpToSentence(0); }
    private void OnHideClick(object sender, RoutedEventArgs e) { _hideFromCapture = HideItem.IsChecked; ApplyCaptureExclusion(); }
    private void OnQuitClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        // Voice mode: a wheel notch moves a sentence. Fixed mode: a manual nudge, like a trackpad.
        if (_voiceMode) JumpToSentence(_shownSentence + (e.Delta < 0 ? 1 : -1));
        else _offset = Math.Max(0, _offset - e.Delta * 0.4);
        base.OnMouseWheel(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrame;
        _listener?.Dispose();
        base.OnClosed(e);
    }
}
