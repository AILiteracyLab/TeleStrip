using System.Globalization;
using System.Text;

namespace Telestrip.Core;

/// <summary>One spoken word of the script, as shown and as matched.</summary>
/// <param name="Index">Position in the script's word list.</param>
/// <param name="Text">The word exactly as written, punctuation included.</param>
/// <param name="Norm">Lower-case letters and digits only; what speech is matched against. Empty for pure punctuation.</param>
/// <param name="Paragraph">Zero-based paragraph the word sits in.</param>
public sealed record ScriptWord(int Index, string Text, string Norm, int Paragraph);

public sealed class Script
{
    public IReadOnlyList<ScriptWord> Words { get; }
    public int ParagraphCount { get; }

    private Script(IReadOnlyList<ScriptWord> words, int paragraphs)
    {
        Words = words;
        ParagraphCount = paragraphs;
    }

    /// <summary>Splits text into words; a blank line starts a new paragraph.</summary>
    public static Script Parse(string text)
    {
        var words = new List<ScriptWord>();
        var paragraph = 0;
        var sawWordInParagraph = false;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (sawWordInParagraph) { paragraph++; sawWordInParagraph = false; }
                continue;
            }
            foreach (var token in line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new ScriptWord(words.Count, token, Normalize(token), paragraph));
                sawWordInParagraph = true;
            }
        }
        return new Script(words, sawWordInParagraph ? paragraph + 1 : paragraph);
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
