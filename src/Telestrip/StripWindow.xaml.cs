using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Telestrip.Core;
using Telestrip.Native;

namespace Telestrip;

public partial class StripWindow : Window
{
    private static readonly Brush PlayingDot = new SolidColorBrush(Color.FromRgb(0x3D, 0xDC, 0x84));
    private static readonly Brush PausedDot = new SolidColorBrush(Color.FromRgb(0x6B, 0x6B, 0x6B));

    private readonly Script _script;
    private bool _hideFromCapture;
    private bool _playing;
    private bool _hovered;
    private double _offset;            // pixels scrolled from the top of the script
    private double _speed = 36;        // pixels per second in fixed-speed mode
    private TimeSpan _lastFrame = TimeSpan.Zero;

    public StripWindow(Script script, bool hideFromCapture, bool autoplay)
    {
        InitializeComponent();
        _script = script;
        _hideFromCapture = hideFromCapture;
        _playing = autoplay;

        BuildText();
        SourceInitialized += (_, _) => ApplyWindowStyles();
        Loaded += (_, _) => DockUnderCamera();
        Viewport.SizeChanged += (_, _) =>
        {
            ScriptText.Width = Viewport.ActualWidth;
            Viewport.OpacityMask = FadeMask(Viewport.ActualHeight);
        };
        MouseEnter += (_, _) => _hovered = true;
        MouseLeave += (_, _) => _hovered = false;
        CompositionTarget.Rendering += OnFrame;
        UpdateStateUi();
    }

    /// <summary>
    /// Fades text in at the top and out at the bottom. Absolute mapping on purpose: a relative brush
    /// stretches over the Canvas's whole content (the full script) and dims every visible line.
    /// </summary>
    private static Brush FadeMask(double height)
    {
        var mask = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, height) };
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.00));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.18));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.80));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1.00));
        mask.Freeze();
        return mask;
    }

    private void BuildText()
    {
        var inlines = ScriptText.Inlines;
        inlines.Clear();
        var paragraph = 0;
        foreach (var word in _script.Words)
        {
            if (word.Paragraph != paragraph)
            {
                inlines.Add(new LineBreak());
                inlines.Add(new LineBreak());
                paragraph = word.Paragraph;
            }
            inlines.Add(new Run(word.Text + " "));
        }
    }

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

        if (_playing && !_hovered)
        {
            var max = Math.Max(0, ScriptText.ActualHeight - Viewport.ActualHeight * 0.5);
            _offset = Math.Min(max, _offset + _speed * dt);
            if (_offset >= max) { _playing = false; UpdateStateUi(); }
        }
        Canvas.SetTop(ScriptText, Viewport.ActualHeight * 0.30 - _offset);
    }

    private void UpdateStateUi()
    {
        StateDot.Fill = _playing ? PlayingDot : PausedDot;
        PlayItem.Header = _playing ? "Pause" : "Play";
        HideItem.IsChecked = _hideFromCapture;
    }

    private void OnPlayClick(object sender, RoutedEventArgs e) { _playing = !_playing; UpdateStateUi(); }
    private void OnRestartClick(object sender, RoutedEventArgs e) { _offset = 0; }
    private void OnHideClick(object sender, RoutedEventArgs e) { _hideFromCapture = HideItem.IsChecked; ApplyCaptureExclusion(); }
    private void OnQuitClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _offset = Math.Max(0, _offset - e.Delta * 0.4);   // manual nudge, like a trackpad scroll
        base.OnMouseWheel(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrame;
        base.OnClosed(e);
    }
}
