using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Telestrip.Core;

namespace Telestrip;

/// <summary>
/// Checks the GitHub releases of AILiteracyLab/TeleStrip for a newer version, the way Popper does.
/// Installing downloads that release's Telestrip-Setup.exe to %TEMP%, checks it against the SHA-256
/// GitHub publishes for it, and runs it with /upgrade: Setup closes Telestrip, replaces the files in
/// place and opens Telestrip again. The automatic check runs at most once a week, a minute after
/// start, and sends nothing but a plain request for the latest release.
/// </summary>
public sealed class Updater
{
    private const string Repo = "AILiteracyLab/TeleStrip";
    private const string ReleasesPage = "https://github.com/" + Repo + "/releases";
    private const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";

    private readonly Settings _settings;
    private readonly string _current;
    private bool _busy;

    /// <summary>A newer release, once a check has found one.</summary>
    public ReleaseInfo? Available { get; private set; }

    /// <summary>Raised when a check finds a newer release (the tray adds an Install item).</summary>
    public event Action<ReleaseInfo>? Found;

    /// <summary>Short notices for the tray balloon.</summary>
    public event Action<string>? Notice;

    public Updater(Settings settings, string? pretendVersion)
    {
        _settings = settings;
        _current = pretendVersion ?? CurrentVersion;   // --update-as: test the whole update path against a real release
    }

    public static string CurrentVersion
    {
        get
        {
            var v = typeof(Updater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var plus = v.IndexOf('+');
            return plus >= 0 ? v[..plus] : v;
        }
    }

    public bool AutoCheck
    {
        get => _settings.CheckForUpdates;
        set { _settings.CheckForUpdates = value; _settings.Save(); }
    }

    public void ScheduleAutoCheck()
    {
        if (!AutoCheck || !Startup.Installed) return;   // a dev build has nothing to update
        if (_settings.LastUpdateCheck is { } last && DateTime.UtcNow - last < TimeSpan.FromDays(7)) return;
        RunAfter(TimeSpan.FromMinutes(1), () => _ = CheckAsync(manual: false));
    }

    public static void RunAfter(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    /// <summary>Asks GitHub for the latest release. manual=true reports every outcome and offers the update.</summary>
    public async Task CheckAsync(bool manual)
    {
        if (_busy) return;
        _busy = true;
        ReleaseInfo? latest = null;
        string? problem = null;
        try
        {
            using var client = Client(TimeSpan.FromSeconds(15));
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var reply = await client.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (reply.StatusCode == HttpStatusCode.NotFound) problem = "No releases have been published yet.";
            else if (!reply.IsSuccessStatusCode) problem = $"GitHub answered with HTTP {(int)reply.StatusCode}.";
            else latest = UpdateCheck.ParseLatest(await reply.Content.ReadAsStringAsync());
            _settings.LastUpdateCheck = DateTime.UtcNow;
            _settings.Save();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            problem = "No connection to GitHub.";
        }
        catch (JsonException)
        {
            problem = "GitHub sent a reply TeleStrip could not read.";
        }
        finally { _busy = false; }

        if (problem is not null)
        {
            if (manual) Show($"TeleStrip could not check for updates.\n\n{problem}", MessageBoxImage.Warning);
            return;
        }
        if (latest is null || UpdateCheck.Compare(latest.Version, _current) <= 0)
        {
            Available = null;
            if (manual) Show($"You have the latest version of TeleStrip ({CurrentVersion}).", MessageBoxImage.Information);
            return;
        }
        Available = latest;
        Found?.Invoke(latest);
        if (manual) await OfferAsync();
        else Notice?.Invoke($"TeleStrip {latest.Version} is available. Choose \"Install TeleStrip {latest.Version}\" in the tray menu.");
    }

    public async Task OfferAsync()
    {
        if (Available is not { } release) return;
        var answer = MessageBox.Show(
            $"TeleStrip {release.Version} is available. You have {CurrentVersion}.\n\nInstall it now? TeleStrip closes and opens again.",
            "TeleStrip", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer == MessageBoxResult.Yes) await InstallAsync();
    }

    private async Task InstallAsync()
    {
        if (Available is not { } release || _busy) return;
        if (Application.Current.MainWindow is StripWindow { IsListening: true })
        {
            Show("TeleStrip is listening. Stop listening, then install the update.", MessageBoxImage.Warning);
            return;
        }
        // Running from a build folder, or the release has no installer: the releases page is the way.
        if (!Startup.Installed || release.SetupUrl is not { } url || !url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase))
        {
            OpenPage(release);
            return;
        }

        _busy = true;
        var path = Path.Combine(Path.GetTempPath(), $"Telestrip-Setup-{release.Version}.exe");
        string? problem;
        try
        {
            Notice?.Invoke($"Downloading TeleStrip {release.Version}…");
            problem = await DownloadAsync(url, path, release);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            problem = "The download did not finish.";
        }
        finally { _busy = false; }

        if (problem is not null)
        {
            try { File.Delete(path); } catch (IOException) { }
            if (MessageBox.Show($"{problem}\n\nOpen the releases page to download it yourself?", "TeleStrip",
                                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                OpenPage(release);
            return;
        }

        Process.Start(new ProcessStartInfo(path, "/upgrade") { UseShellExecute = true });
        Application.Current.MainWindow?.Close();   // closing the strip quits Telestrip; Setup waits for that
    }

    /// <summary>Downloads Setup and checks it. Returns null when it is good, or what is wrong with it.</summary>
    private static async Task<string?> DownloadAsync(string url, string path, ReleaseInfo release)
    {
        using var client = Client(TimeSpan.FromMinutes(10));
        using (var source = await client.GetStreamAsync(url))
        await using (var file = File.Create(path))
            await source.CopyToAsync(file);

        var info = new FileInfo(path);
        if (info.Length < 500_000 || (release.SetupSize > 0 && info.Length != release.SetupSize))
            return "The download was incomplete.";
        await using var read = File.OpenRead(path);
        var head = new byte[2];
        if (await read.ReadAsync(head) != 2 || head[0] != 'M' || head[1] != 'Z')
            return "The download is not a Windows program.";
        if (release.Sha256 is { } expected)
        {
            read.Position = 0;
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(read)).ToLowerInvariant();
            if (actual != expected) return "The download does not match the file GitHub published, so TeleStrip will not run it.";
        }
        return null;
    }

    private static void OpenPage(ReleaseInfo release) =>
        Process.Start(new ProcessStartInfo(release.PageUrl.StartsWith("https://github.com/" + Repo, StringComparison.OrdinalIgnoreCase)
                                               ? release.PageUrl : ReleasesPage) { UseShellExecute = true });

    private static HttpClient Client(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Telestrip/{CurrentVersion}");
        return client;
    }

    private static void Show(string text, MessageBoxImage icon) =>
        MessageBox.Show(text, "TeleStrip", MessageBoxButton.OK, icon);
}
