namespace Telestrip.Core;

/// <summary>
/// Works out where in the script the reader is from what speech recognition heard.
/// The matching rule is a port of NERV's voice-record teleprompter
/// (circlechat web/src/lib/teleprompter.ts, 7 Aug 2026): walk the heard words in order,
/// allow recognition to drop or invent a word or two, never reorder.
/// Two additions: the position never slides back on its own (recognisers revise partial
/// results), and a run of words heard further ahead re-anchors the follower (a skipped line).
/// </summary>
public sealed class VoiceFollower
{
    /// <summary>Consecutive heard words that must match further ahead before the follower jumps there.</summary>
    public const int CatchUpRun = 4;
    /// <summary>How far ahead (in spoken words) a catch-up may jump.</summary>
    public const int CatchUpWindow = 80;

    private readonly Script _script;
    private readonly int[] _spoken;         // script word indexes that are actually spoken (punctuation-only tokens dropped)
    private readonly string[] _norms;       // their normalised text, same order
    private readonly List<string> _finalHeard = new();
    private int _anchor;                    // position in _spoken where the current alignment starts

    public VoiceFollower(Script script)
    {
        _script = script;
        var spoken = script.Words.Where(w => w.Norm.Length > 0).ToArray();
        _spoken = spoken.Select(w => w.Index).ToArray();
        _norms = spoken.Select(w => w.Norm).ToArray();
        StartAt(0);
    }

    /// <summary>Spoken words matched so far; the next word expected is at this position.</summary>
    public int Position { get; private set; }

    /// <summary>The sentence being read now.</summary>
    public int CurrentSentence { get; private set; }

    /// <summary>Script word index of the next word expected, or the word count at the end.</summary>
    public int NextWordIndex => Position < _spoken.Length ? _spoken[Position] : _script.Words.Count;

    /// <summary>Start following from a script word (manual jump, restart). Forgets what was heard.</summary>
    public void StartAt(int scriptWordIndex)
    {
        _finalHeard.Clear();
        var p = Array.FindIndex(_spoken, i => i >= scriptWordIndex);
        _anchor = p < 0 ? _spoken.Length : p;
        Position = _anchor;
        CurrentSentence = SentenceAt(_anchor);
    }

    /// <summary>Recognised text the engine has committed to.</summary>
    public bool AddFinal(string text)
    {
        _finalHeard.AddRange(Tokens(text));
        return Recompute(Array.Empty<string>());
    }

    /// <summary>The engine's current guess for words still being spoken. Returns true if the sentence changed.</summary>
    public bool UpdatePartial(string text) => Recompute(Tokens(text));

    private bool Recompute(IReadOnlyList<string> partial)
    {
        var before = CurrentSentence;
        var heard = partial.Count == 0 ? _finalHeard : _finalHeard.Concat(partial).ToList();
        var expected = new ArraySegment<string>(_norms, _anchor, _norms.Length - _anchor);
        var aligned = AlignedWords(expected, heard);

        var position = _anchor + aligned;
        if (TryCatchUp(heard, position) is { } jump)
        {
            // Re-anchor just past the run we found; what was heard before it is spent.
            _finalHeard.Clear();
            _anchor = jump;
            position = jump;
        }

        Position = Math.Max(Position, position);
        CurrentSentence = Math.Max(CurrentSentence, ActiveSentence(_anchor, Position));
        return CurrentSentence != before;
    }

    /// <summary>
    /// NERV's sentence rule: stay on a sentence until all but its last word are matched,
    /// so the strip moves on as the reader finishes, not a beat late.
    /// </summary>
    private int ActiveSentence(int from, int position)
    {
        if (_spoken.Length == 0) return 0;
        var aligned = position - from;
        var count = 0;
        var sentence = SentenceAt(from);
        for (var i = from; i < _spoken.Length; i++)
        {
            var s = _script.Words[_spoken[i]].Sentence;
            if (s != sentence)
            {
                if (aligned < Math.Max(1, count - 1)) return sentence;
                sentence = s;
            }
            count++;
        }
        return sentence;
    }

    /// <summary>The last few heard words appear once, further ahead: the reader skipped. Returns the new position.</summary>
    private int? TryCatchUp(IReadOnlyList<string> heard, int position)
    {
        if (heard.Count < CatchUpRun) return null;
        var tail = heard.Skip(heard.Count - CatchUpRun).ToArray();
        int? found = null;
        var end = Math.Min(_norms.Length - CatchUpRun, position + CatchUpWindow);
        for (var p = position + 1; p <= end; p++)
        {
            var match = true;
            for (var k = 0; k < CatchUpRun && match; k++) match = _norms[p + k] == tail[k];
            if (!match) continue;
            if (found is not null) return null;      // ambiguous: a repeated phrase, don't guess
            found = p + CatchUpRun;
        }
        return found;
    }

    private int SentenceAt(int spokenPosition) =>
        spokenPosition < _spoken.Length ? _script.Words[_spoken[spokenPosition]].Sentence
        : Math.Max(0, _script.SentenceCount - 1);

    /// <summary>Greedy in-order alignment; returns how many expected words are covered.</summary>
    public static int AlignedWords(IReadOnlyList<string> expected, IReadOnlyList<string> heard)
    {
        if (expected.Count == 0 || heard.Count == 0) return 0;
        var ei = 0;
        for (var hi = 0; hi < heard.Count && ei < expected.Count; hi++)
        {
            if (heard[hi] == expected[ei]) { ei++; continue; }
            var skipExpected = IndexWithin(expected, ei + 1, 3, heard[hi]);
            if (skipExpected >= 0) { ei += skipExpected + 2; continue; }   // recognition missed a word or two
            var skipHeard = IndexWithin(heard, hi + 1, 2, expected[ei]);
            if (skipHeard >= 0) hi += skipHeard;                           // recognition invented a word
        }
        return Math.Min(ei, expected.Count);
    }

    private static int IndexWithin(IReadOnlyList<string> list, int start, int length, string value)
    {
        for (var i = 0; i < length && start + i < list.Count; i++)
            if (list[start + i] == value) return i;
        return -1;
    }

    public static IReadOnlyList<string> Tokens(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Script.Normalize).Where(t => t.Length > 0).ToArray();
}
