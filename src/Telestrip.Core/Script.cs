using System.Globalization;
using System.Text;

namespace Telestrip.Core;

/// <summary>One spoken word of the script, as shown and as matched.</summary>
/// <param name="Index">Position in the script's word list.</param>
/// <param name="Text">The word exactly as written, punctuation included.</param>
/// <param name="Norm">Lower-case letters and digits only; what speech is matched against. Empty for pure punctuation.</param>
/// <param name="Paragraph">Zero-based paragraph the word sits in.</param>
/// <param name="Sentence">Zero-based sentence the word sits in; a paragraph end also ends a sentence.</param>
/// <param name="Section">Zero-based section (a PowerPoint slide's notes; a plain script is one section).</param>
public sealed record ScriptWord(int Index, string Text, string Norm, int Paragraph, int Sentence, int Section);

/// <summary>A titled part of a script, e.g. one slide's speaker notes.</summary>
public sealed record ScriptSection(string Title, string Text);

public sealed class Script
{
    public IReadOnlyList<ScriptWord> Words { get; }
    public IReadOnlyList<string> SectionTitles { get; }
    public int ParagraphCount { get; }
    public int SentenceCount { get; }
    public int SectionCount => SectionTitles.Count;
    /// <summary>Where the text came from, for the UI ("Pasted", "Deck.pptx", ...).</summary>
    public string Source { get; private set; } = "";

    /// <summary>Labels where the script came from; returns the same script.</summary>
    public Script From(string source) { Source = source; return this; }

    private Script(IReadOnlyList<ScriptWord> words, IReadOnlyList<string> titles, int paragraphs)
    {
        Words = words;
        SectionTitles = titles;
        ParagraphCount = paragraphs;
        SentenceCount = words.Count == 0 ? 0 : words[^1].Sentence + 1;
    }

    /// <summary>Index of the first word of a sentence, or the word count past the end.</summary>
    public int FirstWordOfSentence(int sentence)
    {
        foreach (var w in Words) if (w.Sentence >= sentence) return w.Index;
        return Words.Count;
    }

    /// <summary>Index of the first word at or after a section (an empty section gives the next section's start).</summary>
    public int FirstWordOfSection(int section)
    {
        foreach (var w in Words) if (w.Section >= section) return w.Index;
        return Words.Count;
    }

    /// <summary>Plain text: one section, a blank line starts a new paragraph.</summary>
    public static Script Parse(string text) => FromSections(new[] { new ScriptSection("", text) });

    /// <summary>Several titled sections; each starts a new paragraph and sentence.</summary>
    public static Script FromSections(IEnumerable<ScriptSection> sections)
    {
        var words = new List<ScriptWord>();
        var titles = new List<string>();
        var paragraph = 0;
        var sentence = 0;
        var sawWordInParagraph = false;
        var sawWordInSentence = false;

        void EndParagraph()
        {
            if (sawWordInParagraph) { paragraph++; sawWordInParagraph = false; }
            if (sawWordInSentence) { sentence++; sawWordInSentence = false; }
        }

        foreach (var section in sections)
        {
            EndParagraph();
            var sectionIndex = titles.Count;
            titles.Add(section.Title);
            var lines = section.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) { EndParagraph(); continue; }
                foreach (var token in line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    words.Add(new ScriptWord(words.Count, token, Normalize(token), paragraph, sentence, sectionIndex));
                    sawWordInParagraph = true;
                    sawWordInSentence = true;
                    if (EndsSentence(token)) { sentence++; sawWordInSentence = false; }
                }
            }
        }
        return new Script(words, titles, sawWordInParagraph ? paragraph + 1 : paragraph);
    }

    /// <summary>True for a token ending in . ! or ?, allowing closing quotes or brackets after it.</summary>
    private static bool EndsSentence(string token)
    {
        var t = token.TrimEnd('"', '\'', '”', '’', ')', ']');
        return t.Length > 0 && t[^1] is '.' or '!' or '?';
    }

    /// <summary>Lower-cases, strips accents and keeps only letters and digits.</summary>
    public static string Normalize(string token)
    {
        var decomposed = token.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
        }
        return sb.ToString();
    }
}
