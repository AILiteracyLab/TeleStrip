using System.IO.Compression;
using System.Xml.Linq;

namespace Telestrip.Core;

/// <summary>Turns files into scripts: .txt/.md as text, .docx paragraphs, .pptx speaker notes (one section per slide).</summary>
public static class ScriptImport
{
    private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static readonly string[] Extensions = { ".txt", ".md", ".docx", ".pptx" };

    public static bool CanImport(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static Script FromFile(string path) =>
        Script.FromSections(SectionsFromFile(path)).From(Path.GetFileName(path));

    /// <summary>A .pptx gives one section per slide; anything else is one untitled section.</summary>
    public static IReadOnlyList<ScriptSection> SectionsFromFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pptx" => SlideNotes(path),
            ".docx" => new[] { new ScriptSection("", DocxText(path)) },
            _ => new[] { new ScriptSection("", File.ReadAllText(path)) },
        };

    /// <summary>Speaker notes per slide, in presentation order. Slides without notes give an empty section.</summary>
    public static IReadOnlyList<ScriptSection> SlideNotes(string pptxPath)
    {
        using var zip = ZipFile.OpenRead(pptxPath);
        var presentation = Load(zip, "ppt/presentation.xml") ?? throw new InvalidDataException("Not a PowerPoint file");
        var presRels = Relationships(zip, "ppt/presentation.xml");
        var sections = new List<ScriptSection>();
        var slideIds = presentation.Descendants(P + "sldId").ToList();
        for (var i = 0; i < slideIds.Count; i++)
        {
            var rid = (string?)slideIds[i].Attribute(R + "id");
            var notes = "";
            if (rid is not null && presRels.TryGetValue(rid, out var slideTarget))
            {
                var slidePath = Resolve("ppt/presentation.xml", slideTarget.Target);
                var notesRel = Relationships(zip, slidePath).Values.FirstOrDefault(r => r.Type.EndsWith("/notesSlide", StringComparison.Ordinal));
                if (notesRel is not null && Load(zip, Resolve(slidePath, notesRel.Target)) is { } notesXml)
                    notes = NotesBody(notesXml);
            }
            sections.Add(new ScriptSection($"Slide {i + 1}", notes));
        }
        return sections;
    }

    /// <summary>Text of the notes placeholder (type "body"); each notes paragraph becomes its own paragraph.</summary>
    public static string NotesBody(XDocument notesSlide)
    {
        var body = notesSlide.Descendants(P + "sp").FirstOrDefault(sp =>
            sp.Descendants(P + "ph").Any(ph => (string?)ph.Attribute("type") == "body"));
        return body is null ? "" : Paragraphs(body.Descendants(A + "p"), A);
    }

    public static string DocxText(string docxPath)
    {
        using var zip = ZipFile.OpenRead(docxPath);
        var doc = Load(zip, "word/document.xml") ?? throw new InvalidDataException("Not a Word file");
        return Paragraphs(doc.Descendants(W + "p"), W);
    }

    private static string Paragraphs(IEnumerable<XElement> paragraphs, XNamespace ns)
    {
        var lines = paragraphs.Select(p => string.Concat(p.Descendants().Select(e =>
                e.Name == ns + "t" ? e.Value :
                e.Name == ns + "tab" || e.Name == ns + "br" ? " " : "")).Trim())
            .Where(l => l.Length > 0);
        return string.Join("\n\n", lines);
    }

    private sealed record Relationship(string Type, string Target);

    private static Dictionary<string, Relationship> Relationships(ZipArchive zip, string partPath)
    {
        var dir = Path.GetDirectoryName(partPath)!.Replace('\\', '/');
        var relsPath = $"{dir}/_rels/{Path.GetFileName(partPath)}.rels";
        var xml = Load(zip, relsPath);
        return xml is null ? new() : xml.Descendants(Rel + "Relationship").ToDictionary(
            r => (string)r.Attribute("Id")!,
            r => new Relationship((string?)r.Attribute("Type") ?? "", (string?)r.Attribute("Target") ?? ""));
    }

    /// <summary>Resolves a relationship target relative to the part that owns it.</summary>
    private static string Resolve(string fromPart, string target)
    {
        if (target.StartsWith('/')) return target.TrimStart('/');
        var parts = Path.GetDirectoryName(fromPart)!.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var seg in target.Split('/'))
        {
            if (seg == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (seg != ".") parts.Add(seg);
        }
        return string.Join('/', parts);
    }

    private static XDocument? Load(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path);
        if (entry is null) return null;
        using var s = entry.Open();
        return XDocument.Load(s);
    }
}
