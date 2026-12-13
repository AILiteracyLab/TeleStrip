using System.IO.Compression;
using System.Text;
using Telestrip.Core;
using Xunit;

namespace Telestrip.Core.Tests;

public class ImportTests
{
    private const string Ns = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
                              "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
                              "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
    private const string RelNs = "xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"";
    private const string NotesType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide";

    private static string Zip(string ext, Dictionary<string, string> parts)
    {
        var path = Path.Combine(Path.GetTempPath(), $"telestrip-test-{Guid.NewGuid():N}{ext}");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, xml) in parts)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            w.Write(xml);
        }
        return path;
    }

    private static string Para(params string[] runs) =>
        "<a:p>" + string.Concat(runs.Select(r => r == "<br/>" ? "<a:br/>" : $"<a:r><a:t>{r}</a:t></a:r>")) + "</a:p>";

    /// <summary>Slide order comes from presentation.xml, NOT file names: slide2.xml is shown first here.</summary>
    private static string Deck() => Zip(".pptx", new()
    {
        ["ppt/presentation.xml"] = $"<p:presentation {Ns}><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId7\"/><p:sldId id=\"257\" r:id=\"rId3\"/><p:sldId id=\"258\" r:id=\"rId9\"/></p:sldIdLst></p:presentation>",
        ["ppt/_rels/presentation.xml.rels"] = $"<Relationships {RelNs}><Relationship Id=\"rId3\" Type=\"x/slide\" Target=\"slides/slide1.xml\"/><Relationship Id=\"rId7\" Type=\"x/slide\" Target=\"slides/slide2.xml\"/><Relationship Id=\"rId9\" Type=\"x/slide\" Target=\"/ppt/slides/slide3.xml\"/></Relationships>",
        ["ppt/slides/slide1.xml"] = $"<p:sld {Ns}/>",
        ["ppt/slides/slide2.xml"] = $"<p:sld {Ns}/>",
        ["ppt/slides/slide3.xml"] = $"<p:sld {Ns}/>",
        ["ppt/slides/_rels/slide2.xml.rels"] = $"<Relationships {RelNs}><Relationship Id=\"rId1\" Type=\"x/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/><Relationship Id=\"rId2\" Type=\"{NotesType}\" Target=\"../notesSlides/notesSlide9.xml\"/></Relationships>",
        ["ppt/slides/_rels/slide3.xml.rels"] = $"<Relationships {RelNs}><Relationship Id=\"rId2\" Type=\"{NotesType}\" Target=\"../notesSlides/notesSlide1.xml\"/></Relationships>",
        ["ppt/notesSlides/notesSlide9.xml"] = $"<p:notes {Ns}><p:cSld><p:spTree>" +
            "<p:sp><p:nvSpPr><p:nvPr><p:ph type=\"sldImg\"/></p:nvPr></p:nvSpPr><p:txBody>" + Para("IMAGE") + "</p:txBody></p:sp>" +
            "<p:sp><p:nvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:txBody>" +
            Para("Open with the ", "big number") + Para("") + Para("Then", "<br/>", "pause.") + "</p:txBody></p:sp>" +
            "<p:sp><p:nvSpPr><p:nvPr><p:ph type=\"sldNum\"/></p:nvPr></p:nvSpPr><p:txBody>" + Para("2") + "</p:txBody></p:sp>" +
            "</p:spTree></p:cSld></p:notes>",
        ["ppt/notesSlides/notesSlide1.xml"] = $"<p:notes {Ns}><p:cSld><p:spTree><p:sp><p:nvSpPr><p:nvPr><p:ph type=\"body\"/></p:nvPr></p:nvSpPr><p:txBody>" + Para("Close strong.") + "</p:txBody></p:sp></p:spTree></p:cSld></p:notes>",
    });

    [Fact]
    public void Pptx_notes_come_out_in_presentation_order_one_section_per_slide()
    {
        var notes = ScriptImport.SlideNotes(Deck());
        Assert.Equal(new[] { "Slide 1", "Slide 2", "Slide 3" }, notes.Select(n => n.Title));
        Assert.Equal("Open with the big number\n\nThen pause.", notes[0].Text);   // body only: no slide image or number text
        Assert.Equal("", notes[1].Text);                                        // slide without notes keeps its place
        Assert.Equal("Close strong.", notes[2].Text);                           // absolute target path
    }

    [Fact]
    public void Pptx_script_maps_slides_to_words()
    {
        var path = Deck();
        var script = ScriptImport.FromFile(path);
        Assert.Equal(3, script.SectionCount);
        Assert.Equal(Path.GetFileName(path), script.Source);
        Assert.Equal("Close", script.Words[script.FirstWordOfSection(2)].Text);
        Assert.Equal("Close", script.Words[script.FirstWordOfSection(1)].Text);  // empty slide: next notes
        // Notes paragraphs end sentences even without a full stop.
        Assert.NotEqual(script.Words.First(w => w.Text == "number").Sentence, script.Words.First(w => w.Text == "Then").Sentence);
    }

    [Fact]
    public void Docx_paragraphs_become_paragraphs()
    {
        const string w = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";
        var path = Zip(".docx", new()
        {
            ["word/document.xml"] = $"<w:document {w}><w:body>" +
                "<w:p><w:r><w:t>Hello </w:t></w:r><w:r><w:t>there.</w:t></w:r></w:p><w:p/>" +
                "<w:p><w:r><w:t>Second</w:t><w:tab/><w:t>line</w:t></w:r></w:p></w:body></w:document>",
        });
        Assert.Equal("Hello there.\n\nSecond line", ScriptImport.DocxText(path));
        Assert.Equal(2, ScriptImport.FromFile(path).ParagraphCount);
    }

    [Fact]
    public void Text_files_import_as_one_section()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telestrip-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "One. Two.");
        var s = ScriptImport.FromFile(path);
        Assert.Equal(1, s.SectionCount);
        Assert.Equal(2, s.SentenceCount);
    }

    [Fact]
    public void Follower_carries_on_across_slides_and_jumps_with_them()
    {
        var script = Script.FromSections(new[]
        {
            new ScriptSection("Slide 1", "Welcome everyone."),
            new ScriptSection("Slide 2", "Here are the numbers."),
        });
        var f = new VoiceFollower(script);
        f.AddFinal("welcome everyone here are");
        Assert.Equal(1, f.CurrentSentence);
        f.StartAt(script.FirstWordOfSection(0));       // presenter went back a slide
        Assert.Equal(0, f.CurrentSentence);
    }
}
