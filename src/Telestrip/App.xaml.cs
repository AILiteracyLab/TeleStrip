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
        //   --play             start scrolling straight away
        //   <path.txt>         load a script file instead of the sample
        var args = e.Args;
        var hide = !args.Contains("--show-in-capture");
        var play = args.Contains("--play");
        var file = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));

        var text = file is not null && File.Exists(file) ? File.ReadAllText(file) : SampleScript.Text;
        var window = new StripWindow(Script.Parse(text), hide, play);
        MainWindow = window;
        window.Show();
    }
}
