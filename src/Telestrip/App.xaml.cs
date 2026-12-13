using System.Windows;

namespace Telestrip;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Dev flags (the tray menu covers everyday use):
        //   --show-in-capture  let screen share and screenshots see the strip (testing)
        //   --play             start straight away (listening, or scrolling in fixed mode)
        //   --fixed            fixed-speed scrolling instead of following your voice
        //   --audio <wav>      feed a 16 kHz mono WAV instead of the microphone (testing)
        //   --model <dir>      Vosk model folder
        //   --log <file>       append each sentence change, with what was heard (testing)
        //   <file>             load a .txt, .md, .docx or .pptx
        var options = StripOptions.Parse(e.Args);
        var window = new StripWindow(Settings.Load(), options);
        MainWindow = window;
        window.Show();
    }
}

public sealed record StripOptions(bool ShowInCapture, bool Play, bool Fixed, string? AudioFile, string? ModelPath, string? ScriptPath, string? LogPath)
{
    public static StripOptions Parse(string[] args)
    {
        string? Value(string flag)
        {
            var i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var script = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal)
                                          && (i == 0 || args[i - 1] is not ("--audio" or "--model" or "--log")))
                         .FirstOrDefault();
        return new StripOptions(args.Contains("--show-in-capture"), args.Contains("--play"), args.Contains("--fixed"),
                                Value("--audio"), Value("--model"), script, Value("--log"));
    }
}
