using Telestrip.Core;
using Xunit;

namespace Telestrip.Core.Tests;

public class VoiceFollowerTests
{
    // Same script as NERV's teleprompter.test.ts, so the ported rules are checked against the originals.
    private const string Nerv = "AI builds an answer one word at a time. People still decide whether that answer is useful. Human judgement remains essential.";

    private static VoiceFollower Follow(string script, string heard)
    {
        var f = new VoiceFollower(Script.Parse(script));
        f.AddFinal(heard);
        return f;
    }

    [Fact] public void Splits_into_sentences() => Assert.Equal(3, Script.Parse(Nerv).SentenceCount);

    [Fact] public void Advances_after_the_first_sentence_is_spoken() =>
        Assert.Equal(1, Follow(Nerv, "AI builds an answer one word at a time people still").CurrentSentence);

    [Fact] public void Tolerates_one_missed_recognition_word() =>
        Assert.True(VoiceFollower.AlignedWords(VoiceFollower.Tokens(Nerv), VoiceFollower.Tokens("AI builds answer one word at a time")) >= 7);

    [Fact] public void One_isolated_later_word_does_not_jump() =>
        Assert.Equal(0, Follow(Nerv, "judgement").CurrentSentence);

    [Fact] public void Moves_on_as_the_last_word_of_a_sentence_starts()
    {
        // All but the last word matched: NERV's rule moves on now, not a beat late.
        Assert.Equal(1, Follow(Nerv, "AI builds an answer one word at a").CurrentSentence);
        Assert.Equal(0, Follow(Nerv, "AI builds an answer one word").CurrentSentence);
    }

    [Fact] public void Never_slides_back_when_a_partial_is_revised()
    {
        var f = new VoiceFollower(Script.Parse(Nerv));
        f.UpdatePartial("AI builds an answer one word at a time people");
        Assert.Equal(1, f.CurrentSentence);
        f.UpdatePartial("AI builds");                    // engine revised its guess downwards
        Assert.Equal(1, f.CurrentSentence);
    }

    [Fact] public void Catches_up_when_a_sentence_is_skipped() =>
        // Reader jumps straight to the third sentence.
        Assert.Equal(2, Follow(Nerv, "AI builds an answer human judgement remains essential").CurrentSentence);

    [Fact] public void Does_not_catch_up_on_an_ambiguous_repeat()
    {
        const string script = "We start here today. Then the plan is simple. Later the plan is simple again.";
        Assert.Equal(0, Follow(script, "the plan is simple").CurrentSentence);
    }

    [Fact] public void Punctuation_only_tokens_are_not_waited_for() =>
        Assert.Equal(1, Follow("One two three four — five. Six seven.", "one two three four five six").CurrentSentence);

    [Fact] public void Paragraph_end_also_ends_a_sentence()
    {
        var s = Script.Parse("No full stop here\n\nNext paragraph starts.");
        Assert.Equal(2, s.SentenceCount);
        Assert.Equal(1, Follow("No full stop here\n\nNext paragraph starts.", "no full stop here next").CurrentSentence);
    }

    [Fact] public void Start_at_follows_from_a_manual_jump()
    {
        var script = Script.Parse(Nerv);
        var f = new VoiceFollower(script);
        f.StartAt(script.FirstWordOfSentence(1));
        Assert.Equal(1, f.CurrentSentence);
        f.AddFinal("people still decide whether that answer is");
        Assert.Equal(2, f.CurrentSentence);
    }

    [Fact] public void Case_accents_and_apostrophes_do_not_matter() =>
        Assert.Equal(1, Follow("Don't panic, Zoë. Next one.", "dont panic zoe next").CurrentSentence);
}
