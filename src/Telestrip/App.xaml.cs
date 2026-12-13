using System.IO;
using System.Windows;
using Telestrip.Core;

namespace Telestrip;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Dev flags until the settings window exists:
        //   --show-in-capture  let screen share and screenshots see the strip
        //   --play             start straight away (listening, or scrolling in fixed mode)
        //   --fixed            fixed-speed scrolling instead of following your voice
        //   --audio <wav>      feed a 16 kHz mono WAV instead of the microphone (testing)
        //   --model <dir>      Vosk model folder
        //   --log <file>       append each sentence change, with what was heard (testing)
        //   <path.txt>         load a script file instead of the sample
        var options = StripOptions.Parse(e.Args);
        var text = options.ScriptPath is { } path && File.Exists(path) ? File.ReadAllText(path) : SampleScript.Text;
        var window = new StripWindow(Script.Parse(text), options);
        MainWindow = window;
        window.Show();
    }
}

public sealed record StripOptions(bool HideFromCapture, bool Play, bool Fixed, string? AudioFile, string? ModelPath, string? ScriptPath, string? LogPath)
{
    public static StripOptions Parse(string[] args)
    {
        string? Value(string flag)
        {
            var i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        var audio = Value("--audio");
        var model = Value("--model");
        var log = Value("--log");
        var script = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal)
                                          && (i == 0 || args[i - 1] is not ("--audio" or "--model" or "--log")))
                         .FirstOrDefault();
        return new StripOptions(!args.Contains("--show-in-capture"), args.Contains("--play"),
                                args.Contains("--fixed"), audio, model, script, log);
    }
}
