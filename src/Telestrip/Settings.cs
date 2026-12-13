using System.IO;
using System.Text.Json;
using Telestrip.Core;

namespace Telestrip;

/// <summary>What Telestrip remembers between runs, in %APPDATA%\Telestrip.</summary>
public sealed class Settings
{
    public bool HideFromCapture { get; set; } = true;
    public bool VoiceMode { get; set; } = true;
    public bool FollowPowerPoint { get; set; } = true;
    public List<ScriptSection> LastScript { get; set; } = new();
    public string LastSource { get; set; } = "";
    public bool CheckForUpdates { get; set; } = true;
    public DateTime? LastUpdateCheck { get; set; }

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Telestrip");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
        catch { return new Settings(); }   // missing or damaged: start fresh rather than refuse to open
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    public void Remember(Script script, IReadOnlyList<ScriptSection> sections)
    {
        LastScript = sections.ToList();
        LastSource = script.Source;
        Save();
    }

    public Script? RestoreScript() =>
        LastScript.Count == 0 ? null : Script.FromSections(LastScript).From(LastSource);
}
