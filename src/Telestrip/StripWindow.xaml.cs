using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Telestrip.Core;
using Telestrip.Native;
using Telestrip.Speech;

namespace Telestrip;

public partial class StripWindow : Window
{
    private static readonly Brush ReadText = Frozen(0x5F, 0x6B, 0x73);     // sentences already read
    private static readonly Brush NowText = Frozen(0xFF, 0xFF, 0xFF);      // the sentence being read
    private static readonly Brush AheadText = Frozen(0xB4, 0xB9, 0xBF);    // still to come
    private static readonly Brush LabelText = Frozen(0x4F, 0xA3, 0xD9);    // "Slide 3" markers
    private static readonly Brush ListeningDot = Frozen(0x3D, 0xDC, 0x84);
    private static readonly Brush IdleDot = Frozen(0x6B, 0x6B, 0x6B);

    /// <summary>Where the sentence being read sits, as a share of the strip's height from the top.</summary>
    private const double ReadingLine = 0.20;

    private readonly Settings _settings;
    private readonly StripOptions _options;
    private readonly List<Run> _runs = new();          // one per script word
    private readonly List<Run> _labels = new();        // one per section, when there is more than one
    private readonly PowerPointWatcher _powerPoint = new();
    private Script _script = Script.Parse("");
    private VoiceFollower _follower;
    private SpeechListener? _listener;
    private Hotkeys? _hotkeys;
    private TrayIcon? _tray;
    public Updater Updates { get; }
    private string? _voiceUnavailable;

    private bool _voiceMode;
    private bool _playing;
    private bool _hovered;
    private double _offset;              // pixels scrolled from the top of the script
    private double _speed = 36;          // pixels per second in fixed-speed mode
    private int _shownSentence = -1;
    private Run? _pinned;                // a slide without notes: show its label instead of a sentence
    private double? _targetTop;          // cached Y of what the reading line should sit on
    private float _level;
    private TimeSpan _lastFrame = TimeSpan.Zero;

    public StripWindow(Settings settings, StripOptions options)
    {
        InitializeComponent();
        _settings = settings;
        _options = options;
        _voiceMode = settings.VoiceMode && !options.Fixed;
        _follower = new VoiceFollower(_script);
        Updates = new Updater(settings, options.UpdateAs);

        LoadStartupScript();
        SourceInitialized += (_, _) => { ApplyWindowStyles(); RegisterHotkeys(); };
        Loaded += (_, _) =>
        {
            DockUnderCamera();
            _tray = new TrayIcon(this);
            if (FollowPowerPoint) _powerPoint.Start();
            if (options.Play) SetPlaying(true);
            if (options.UpdateAs is not null) Updater.RunAfter(TimeSpan.FromSeconds(2), () => _ = Updates.CheckAsync(manual: true));
            else Updates.ScheduleAutoCheck();
        };
        Viewport.SizeChanged += (_, _) =>
        {
            ScriptText.Width = Viewport.ActualWidth;
            Viewport.OpacityMask = FadeMask(Viewport.ActualHeight);
            _targetTop = null;
        };
        ScriptText.SizeChanged += (_, _) => _targetTop = null;
        MouseEnter += (_, _) => _hovered = true;
        MouseLeave += (_, _) => _hovered = false;
        DragOver += OnDragOver;
        Drop += OnDrop;
        _powerPoint.DeckLoaded += (script, sections) =>
            LoadScript(script, sections, $"Following {script.Source} · {script.SectionCount} slides", remember: false);
        _powerPoint.SlideChanged += JumpToSection;
        CompositionTarget.Rendering += OnFrame;
        UpdateStateUi();
    }

    // ---- what the tray and hotkeys drive ----------------------------------------------------

    public bool IsListening => _playing && _voiceMode;
    public bool VoiceAvailable => _voiceUnavailable is null;
    public string SourceLabel => _script.Source.Length > 0 ? _script.Source : "Sample script";

    public bool HideFromCapture
    {
        get => _settings.HideFromCapture && !_options.ShowInCapture;
        set { _settings.HideFromCapture = value; _settings.Save(); ApplyCaptureExclusion(); }
    }

    public bool FollowPowerPoint
    {
        get => _settings.FollowPowerPoint && _options.ScriptPath is null;
        set
        {
            _settings.FollowPowerPoint = value;
            _settings.Save();
            if (value) _powerPoint.Start(); else _powerPoint.Stop();
            UpdateStateUi();
        }
    }

    public void ToggleListening() => SetPlaying(!_playing);

    public void ToggleStrip()
    {
        if (IsVisible) Hide(); else ShowStrip();
    }

    public void ShowStrip()
    {
        Show();
        DockUnderCamera();
    }

    /// <summary>Started with Windows: tray, hotkeys and PowerPoint following are live; the strip waits for Ctrl+Alt+T.</summary>
    public void StartInTray()
    {
        // The window needs a handle for hotkeys and the tray needs Loaded: show it once, invisibly, then hide.
        Opacity = 0;
        Show();
        Hide();
        Opacity = 1;
    }

    /// <summary>Clipboard text becomes the script; a copied .pptx/.docx/.txt file is imported.</summary>
    public void PasteScript()
    {
        if (Clipboard.ContainsFileDropList())
        {
            var file = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(ScriptImport.CanImport);
            if (file is not null) { LoadFile(file); return; }
        }
        var text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        if (string.IsNullOrWhiteSpace(text)) { Flash("Nothing to paste: copy your script first"); return; }
        var sections = new[] { new ScriptSection("", text) };
        LoadByHand(Script.FromSections(sections).From("Pasted script"), sections);
    }

    public void OpenScriptFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open a script for Telestrip",
            Filter = "Scripts (*.txt;*.md;*.docx;*.pptx)|*.txt;*.md;*.docx;*.pptx|All files|*.*",
        };
        if (dialog.ShowDialog() == true) LoadFile(dialog.FileName);
    }

    // ---- loading scripts ----------------------------------------------------------------------

    private void LoadStartupScript()
    {
        if (_options.ScriptPath is { } path && File.Exists(path)) { LoadFile(path, remember: false); return; }
        if (_settings.RestoreScript() is { } last) { LoadScript(last, _settings.LastScript, null, remember: false); return; }
        var sample = new[] { new ScriptSection("", SampleScript.Text) };
        LoadScript(Script.FromSections(sample), sample, null, remember: false);
    }

    private void LoadFile(string path, bool remember = true)
    {
        try
        {
            var sections = ScriptImport.SectionsFromFile(path);
            var script = Script.FromSections(sections).From(Path.GetFileName(path));
            if (remember) LoadByHand(script, sections);
            else LoadScript(script, sections, null, remember: false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            Flash($"Couldn't read {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    /// <summary>Paste, drop or open: the person chose this script, so PowerPoint stops overriding it.</summary>
    private void LoadByHand(Script script, IReadOnlyList<ScriptSection> sections)
    {
        var wasFollowing = _settings.FollowPowerPoint && _powerPoint.IsRunning;
        if (wasFollowing) FollowPowerPoint = false;
        var slides = script.SectionCount > 1 ? $" · {script.SectionCount} slides" : "";
        LoadScript(script, sections, $"Loaded {script.Source}{slides}{(wasFollowing ? " · PowerPoint follow off" : "")}", remember: true);
    }

    private void LoadScript(Script script, IReadOnlyList<ScriptSection> sections, string? notice, bool remember)
    {
        if (script.Words.Count == 0 && script.SectionCount <= 1 && notice is not null && _script.Words.Count > 0)
        {
            Flash("That script has no words in it");
            return;
        }
        _script = script;
        BuildText();
        _follower = new VoiceFollower(script);
        _listener?.SetVocabulary(script.Words.Select(w => w.Text));
        _offset = 0;
        _pinned = null;
        _shownSentence = -1;
        ShowSentence(0);
        if (remember) _settings.Remember(script, sections);
        if (notice is not null) Flash(notice);
    }

    private void BuildText()
    {
        var inlines = ScriptText.Inlines;
        inlines.Clear();
        _runs.Clear();
        _labels.Clear();
        var titled = _script.SectionCount > 1;
        var bySection = _script.Words.GroupBy(w => w.Section).ToDictionary(g => g.Key, g => g.ToList());

        for (var s = 0; s < Math.Max(1, _script.SectionCount); s++)
        {
            var words = bySection.GetValueOrDefault(s) ?? new List<ScriptWord>();
            if (inlines.Count > 0) inlines.Add(new LineBreak());
            if (titled)
            {
                var label = new Run(words.Count > 0 ? $"{_script.SectionTitles[s]}  " : $"{_script.SectionTitles[s]} · no notes")
                { FontSize = 14, FontWeight = FontWeights.Normal, Foreground = LabelText };
                _labels.Add(label);
                inlines.Add(label);
            }
            var paragraph = words.Count > 0 ? words[0].Paragraph : 0;
            foreach (var word in words)
            {
                if (word.Paragraph != paragraph) { inlines.Add(new LineBreak()); paragraph = word.Paragraph; }
                var run = new Run(word.Text + " ");
                _runs.Add(run);
                inlines.Add(run);
            }
        }
    }

    // ---- following ----------------------------------------------------------------------------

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
        _listener.Final += text => Dispatcher.BeginInvoke(() => Heard(_follower.AddFinal(text), "final: " + text));
        _listener.Partial += text => Dispatcher.BeginInvoke(() => Heard(_follower.UpdatePartial(text), "partial: " + text));
        _listener.Level += level => _level = level;
        return true;
    }

    private void Heard(bool moved, string heard)
    {
        if (!moved) return;
        _pinned = null;
        ShowSentence(_follower.CurrentSentence, heard);
    }

    private void ShowSentence(int sentence, string? heard = null)
    {
        if (sentence == _shownSentence) return;
        if (_options.LogPath is { } log && heard is not null)
            File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss.fff} sentence {sentence} <- {heard}{Environment.NewLine}");
        _shownSentence = sentence;
        _targetTop = null;
        // On a slide without notes nothing is "now": the next slide's notes wait in grey.
        var now = _pinned is null ? NowText : AheadText;
        for (var i = 0; i < _runs.Count; i++)
        {
            var s = _script.Words[i].Sentence;
            _runs[i].Foreground = s < sentence ? ReadText : s == sentence ? now : AheadText;
        }
    }

    /// <summary>Jump to a sentence by hand; voice following carries on from there.</summary>
    private void JumpToSentence(int sentence)
    {
        if (_script.SentenceCount == 0) return;
        sentence = Math.Clamp(sentence, 0, _script.SentenceCount - 1);
        _follower.StartAt(_script.FirstWordOfSentence(sentence));
        _pinned = null;
        _shownSentence = -1;
        ShowSentence(_follower.CurrentSentence);
    }

    /// <summary>PowerPoint moved to a slide: show its notes (or its "no notes" label).</summary>
    private void JumpToSection(int section)
    {
        if (section < 0 || section >= _script.SectionCount) return;
        var first = _script.FirstWordOfSection(section);
        _follower.StartAt(first);
        var hasNotes = first < _script.Words.Count && _script.Words[first].Section == section;
        _pinned = !hasNotes && section < _labels.Count ? _labels[section] : null;
        _shownSentence = -1;
        ShowSentence(hasNotes ? _follower.CurrentSentence : _script.Words.Count > 0 && first < _script.Words.Count ? _script.Words[first].Sentence : _script.SentenceCount);
        _targetTop = null;
    }

    private double TargetTop()
    {
        if (_targetTop is { } cached) return cached;
        Inline? anchor = _pinned;
        if (anchor is null)
        {
            var first = _script.FirstWordOfSentence(_shownSentence);
            if (first >= _runs.Count) return _offset;
            var word = _script.Words[first];
            // First sentence of a titled section: aim at its label so "Slide 3" stays in view.
            anchor = _labels.Count > word.Section && _script.FirstWordOfSection(word.Section) == first
                ? _labels[word.Section] : _runs[first];
        }
        var rect = anchor.ContentStart.GetCharacterRect(LogicalDirection.Forward);
        if (rect.IsEmpty) return _offset;
        _targetTop = rect.Top;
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

    private void RegisterHotkeys()
    {
        _hotkeys = new Hotkeys(new WindowInteropHelper(this).Handle);
        var taken = new List<string>();
        void Add(uint vk, string name, Action action) { if (!_hotkeys.Add(vk, action)) taken.Add(name); }
        Add(0x20, "Ctrl+Alt+Space", ToggleListening);
        Add(0x50, "Ctrl+Alt+P", PasteScript);
        Add(0x54, "Ctrl+Alt+T", ToggleStrip);
        Add(0x21, "Ctrl+Alt+PgUp", () => JumpToSentence(_shownSentence - 1));
        Add(0x22, "Ctrl+Alt+PgDn", () => JumpToSentence(_shownSentence + 1));
        if (taken.Count > 0) Flash($"In use by another app: {string.Join(", ", taken)}");
    }

    private void ApplyCaptureExclusion()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var hide = HideFromCapture;
        var ok = Win32.SetWindowDisplayAffinity(hwnd, hide ? Win32.WDA_EXCLUDEFROMCAPTURE : Win32.WDA_NONE);
        // Older Windows (before 10 2004) refuses the exclude flag: say so rather than pretend.
        if (!ok && hide)
        {
            _settings.HideFromCapture = false;
            MessageBox.Show("This version of Windows can't hide windows from screen share. " +
                            "Telestrip will be visible to your audience.", "Telestrip");
        }
        UpdateStateUi();
    }

    private void Flash(string message)
    {
        Notice.Text = message;
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3200))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3800))));
        Notice.BeginAnimation(OpacityProperty, fade);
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
            _offset += (TargetTop() - _offset) * (1 - Math.Exp(-dt * 7));
        }
        else if (_playing && !_hovered)
        {
            var max = Math.Max(0, ScriptText.ActualHeight - Viewport.ActualHeight * 0.5);
            _offset = Math.Min(max, _offset + _speed * dt);
            if (_offset >= max) SetPlaying(false);
        }
        Canvas.SetTop(ScriptText, Viewport.ActualHeight * ReadingLine - _offset);

        // The dot doubles as a mic meter while listening.
        StateDot.Width = StateDot.Height = IsListening ? 7 + 9 * Math.Min(1, _level) : 7;
    }

    private void SetPlaying(bool play)
    {
        if (play && _voiceMode)
        {
            if (!EnsureListener()) { _voiceMode = false; Flash(_voiceUnavailable ?? "Voice unavailable"); }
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
        HideItem.IsChecked = HideFromCapture;
        PowerPointItem.IsChecked = FollowPowerPoint;
    }

    // ---- menu, mouse, drop ------------------------------------------------------------------

    private void OnPlayClick(object sender, RoutedEventArgs e) => ToggleListening();

    private void OnVoiceClick(object sender, RoutedEventArgs e)
    {
        var wasPlaying = _playing;
        SetPlaying(false);
        _voiceMode = VoiceItem.IsChecked;
        _settings.VoiceMode = _voiceMode;
        _settings.Save();
        if (_voiceMode) JumpToSentence(Math.Max(0, _shownSentence));
        else ShowSentence(-1);
        if (wasPlaying) SetPlaying(true);
        UpdateStateUi();
    }

    private void OnRestartClick(object sender, RoutedEventArgs e) { _offset = 0; JumpToSentence(0); }
    private void OnPasteClick(object sender, RoutedEventArgs e) => PasteScript();
    private void OnOpenClick(object sender, RoutedEventArgs e) => OpenScriptFile();
    private void OnPowerPointClick(object sender, RoutedEventArgs e) => FollowPowerPoint = PowerPointItem.IsChecked;
    private void OnHideClick(object sender, RoutedEventArgs e) => HideFromCapture = HideItem.IsChecked;
    private void OnHideStripClick(object sender, RoutedEventArgs e) => ToggleStrip();
    private void OnQuitClick(object sender, RoutedEventArgs e) => Close();

    private static string? DroppedFile(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop)
            ? ((string[])data.GetData(DataFormats.FileDrop)).FirstOrDefault(ScriptImport.CanImport)
            : null;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedFile(e.Data) is not null || e.Data.GetDataPresent(DataFormats.UnicodeText)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DroppedFile(e.Data) is { } file) { LoadFile(file); return; }
        if (e.Data.GetData(DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
        {
            var sections = new[] { new ScriptSection("", text) };
            LoadByHand(Script.FromSections(sections).From("Dropped text"), sections);
        }
    }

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
        _powerPoint.Dispose();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _listener?.Dispose();
        base.OnClosed(e);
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
}
