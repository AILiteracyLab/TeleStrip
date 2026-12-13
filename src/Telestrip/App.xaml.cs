using System.Windows;

namespace Telestrip;

public partial class App : Application
{
    private const string InstanceName = @"Local\Telestrip.SingleInstance";
    private const string ShowSignalName = @"Local\Telestrip.Show";
    private Mutex? _instance;
    private EventWaitHandle? _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // One Telestrip at a time: opening it again (Start menu, a second click) shows the strip that's running.
        _instance = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            try { using var signal = EventWaitHandle.OpenExisting(ShowSignalName); signal.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            Shutdown();
            return;
        }

        // Flags (the tray menu covers everyday use):
        //   /startup           start in the tray with the strip hidden (Windows sign-in; same flag as Popper)
        //   --show-in-capture  let screen share and screenshots see the strip (testing)
        //   --play             start straight away (listening, or scrolling in fixed mode)
        //   --fixed            fixed-speed scrolling instead of following your voice
        //   --audio <wav>      feed a 16 kHz mono WAV instead of the microphone (testing)
        //   --model <dir>      Vosk model folder
        //   --log <file>       append each sentence change, with what was heard (testing)
        //   --update-as <ver>  check for updates at once, as if this were version <ver> (testing)
        //   <file>             load a .txt, .md, .docx or .pptx
        var options = StripOptions.Parse(e.Args);
        var window = new StripWindow(Settings.Load(), options);
        MainWindow = window;
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        ThreadPool.RegisterWaitForSingleObject(_showSignal,
            (_, _) => Dispatcher.BeginInvoke(window.ShowStrip), null, Timeout.Infinite, executeOnlyOnce: false);

        if (e.Args.Any(a => a.Equals("/startup", StringComparison.OrdinalIgnoreCase))) window.StartInTray();
        else window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _showSignal?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }
}

public sealed record StripOptions(bool ShowInCapture, bool Play, bool Fixed, string? AudioFile, string? ModelPath, string? ScriptPath, string? LogPath, string? UpdateAs)
{
    public static StripOptions Parse(string[] args)
    {
        string? Value(string flag)
        {
            var i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var script = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !a.StartsWith('/')
                                          && (i == 0 || args[i - 1] is not ("--audio" or "--model" or "--log" or "--update-as")))
                         .FirstOrDefault();
        return new StripOptions(args.Contains("--show-in-capture"), args.Contains("--play"), args.Contains("--fixed"),
                                Value("--audio"), Value("--model"), script, Value("--log"), Value("--update-as"));
    }
}
