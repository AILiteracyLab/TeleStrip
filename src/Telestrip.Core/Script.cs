using System.Globalization;
using System.Text;

namespace Telestrip.Core;

/// <summary>One spoken word of the script, as shown and as matched.</summary>
/// <param name="Index">Position in the script's word list.</param>
/// <param name="Text">The word exactly as written, punctuation included.</param>
/// <param name="Norm">Lower-case letters and digits only; what speech is matched against. Empty for pure punctuation.</param>
/// <param name="Paragraph">Zero-based paragraph the word sits in.</param>
/// <param name="Sentence">Zero-based sentence the word sits in; a paragraph end also ends a sentence.</param>
public sealed record ScriptWord(int Index, string Text, string Norm, int Paragraph, int Sentence);

public sealed class Script
{
    public IReadOnlyList<ScriptWord> Words { get; }
    public int ParagraphCount { get; }
    public int SentenceCount { get; }

    private Script(IReadOnlyList<ScriptWord> words, int paragraphs)
    {
        Words = words;
        ParagraphCount = paragraphs;
        SentenceCount = words.Count == 0 ? 0 : words[^1].Sentence + 1;
    }

    /// <summary>Index of the first word of a sentence, or the word count past the end.</summary>
    public int FirstWordOfSentence(int sentence)
    {
        foreach (var w in Words) if (w.Sentence >= sentence) return w.Index;
        return Words.Count;
    }

    /// <summary>Splits text into words; a blank line starts a new paragraph.</summary>
    public static Script Parse(string text)
    {
        var words = new List<ScriptWord>();
        var paragraph = 0;
        var sentence = 0;
        var sawWordInParagraph = false;
        var sawWordInSentence = false;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (sawWordInParagraph) { paragraph++; sawWordInParagraph = false; }
                if (sawWordInSentence) { sentence++; sawWordInSentence = false; }
                continue;
            }
            foreach (var token in line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new ScriptWord(words.Count, token, Normalize(token), paragraph, sentence));
                sawWordInParagraph = true;
                sawWordInSentence = true;
                if (EndsSentence(token)) { sentence++; sawWordInSentence = false; }
            }
        }
        return new Script(words, sawWordInParagraph ? paragraph + 1 : paragraph);
    }

    /// <summary>True for a token ending in . ! or ?, allowing closing quotes or brackets after it.</summary>
    private static bool EndsSentence(string token)
    {
        var t = token.TrimEnd('"', '\'', '\u201D', '\u2019', ')', ']');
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
