using System.Text.Json;

namespace Telestrip.Core;

/// <summary>A published release: its version, its page, and its Setup.exe (with GitHub's SHA-256 of it, when given).</summary>
public sealed record ReleaseInfo(string Version, string PageUrl, string? SetupUrl, string? Sha256, long SetupSize);

/// <summary>Reads GitHub's "latest release" answer and compares versions. Same rules as Popper's updater.</summary>
public static class UpdateCheck
{
    /// <summary>The release in a GitHub /releases/latest reply, or null when it has no version tag.</summary>
    public static ReleaseInfo? ParseLatest(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = Text(root, "tag_name");
        var version = tag.TrimStart('v', 'V');
        if (version.Length == 0 || !char.IsDigit(version[0])) return null;

        string? url = null, sha = null;
        long size = 0;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = Text(asset, "name");
                if (!name.Contains("Setup", StringComparison.OrdinalIgnoreCase) ||
                    !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                url = Text(asset, "browser_download_url");
                size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                var digest = Text(asset, "digest");
                if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = digest[7..].ToLowerInvariant();
                break;
            }
        }
        return new ReleaseInfo(version, Text(root, "html_url"), string.IsNullOrEmpty(url) ? null : url, sha, size);
    }

    /// <summary>1 if a is newer than b, -1 if older, 0 if the same. "0.10.0" is newer than "0.9.1".</summary>
    public static int Compare(string a, string b)
    {
        var pa = Parts(a);
        var pb = Parts(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var x = i < pa.Length ? pa[i] : 0;
            var y = i < pb.Length ? pb[i] : 0;
            if (x != y) return x > y ? 1 : -1;
        }
        return 0;
    }

    private static int[] Parts(string version)
    {
        var v = version.TrimStart('v', 'V');
        var end = 0;
        while (end < v.Length && (char.IsDigit(v[end]) || v[end] == '.')) end++;   // "0.5.0-beta+abc" -> "0.5.0"
        return v[..end].Split('.', StringSplitOptions.RemoveEmptyEntries)
                       .Select(p => int.TryParse(p, out var n) ? n : 0).ToArray();
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
}
