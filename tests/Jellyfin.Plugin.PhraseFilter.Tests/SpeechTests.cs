using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Muting;
using Jellyfin.Plugin.PhraseFilter.Speech;

namespace Jellyfin.Plugin.PhraseFilter.Tests;

public class SpeechTests
{
    private static readonly PhraseFinder GodDamn = new(true, []);

    [Theory]
    [InlineData("I don't care what the 'Godam' sheriff says", "Godam")]
    [InlineData("Well, god am it, Bill", "god am it")]
    [InlineData("what they've gotdamn", "gotdamn")]
    [InlineData("Goddammit! Somebody", "Goddammit")]
    [InlineData("a goddamned fool", "goddamned")]
    [InlineData("that God d*** lie", "God d***")]
    public void FindsLooseSpellingsInSpeech(string heard, string expected)
    {
        var (index, length) = Assert.Single(GodDamn.FindSpoken(heard));
        Assert.Equal(expected, heard.Substring(index, length));
    }

    [Theory]
    [InlineData("a good damn day")]
    [InlineData("God made it so")]
    [InlineData("the game is on")]
    [InlineData("we got 'em now")]
    [InlineData("I got them all")]
    public void LeavesOtherSpeechAlone(string heard) => Assert.Empty(GodDamn.FindSpoken(heard));

    [Fact]
    public void LocatesFromTheWordBeforeToTheLastWord()
    {
        var window = Assert.Single(SpokenPhraseLocator.Locate(Words(("Well", 2.6), (",", 2.8), (" God", 3.0), (" damn", 3.3), (" it", 3.5), (",", 3.7), (" Bill", 4)), GodDamn)!);
        Assert.Equal(2.65, window.Start.TotalSeconds, 3);
        Assert.Equal(3.78, window.End.TotalSeconds, 3);
    }

    [Fact]
    public void DoesNotMuteALongPauseBeforeThePhrase()
    {
        var window = Assert.Single(SpokenPhraseLocator.Locate(Words(("Wait", 1), ("!", 1.1), (" Goddamn", 9)), GodDamn)!);
        Assert.InRange(window.Start.TotalSeconds, 7.5, 8.2);
    }

    [Fact]
    public void RejectsTimingThatMakesNoSense()
        => Assert.Null(SpokenPhraseLocator.Locate(Words(("Well", 1.98), (" God", 1.98), (" damn", 1.98), (" it", 1.98)), GodDamn));

    [Fact]
    public void FindsNothingWhenThePhraseIsNotHeard()
        => Assert.Empty(SpokenPhraseLocator.Locate(Words(("Hello", 1), (" there", 2)), GodDamn)!);

    [Fact]
    public void ClipsJoinNearbyLinesAndNeedEachLineOnce()
    {
        // The same line from two subtitle tracks, a second line soon after, and one much later.
        var clips = SpeechClip.Plan([Hit(10, 12, 1), Hit(10.1, 12.2, 2), Hit(13, 14, 1), Hit(60, 62, 1)]);

        Assert.Equal(2, clips.Count);
        Assert.Equal(8.5, clips[0].Start.TotalSeconds, 3);
        Assert.Equal(15.5, clips[0].End.TotalSeconds, 3);

        Assert.True(clips[0].IsExplainedBy([Window(10.5, 11), Window(13.2, 13.8)]));
        Assert.False(clips[0].IsExplainedBy([Window(10.5, 11)]));
        Assert.True(clips[1].IsExplainedBy([Window(61, 61.5)]));
    }

    [Fact]
    public void EveryLineNeedsItsOwnPhrase()
    {
        // Two tracks that each report a different line, and two phrases heard at the first line only.
        var clip = Assert.Single(SpeechClip.Plan([Hit(10, 12, 1), Hit(15, 17, 2)]));

        Assert.False(clip.IsExplainedBy([Window(10.5, 11)]));
        Assert.False(clip.IsExplainedBy([Window(10.2, 10.6), Window(11.2, 11.8)]));
        Assert.True(clip.IsExplainedBy([Window(10.5, 11), Window(15.5, 16)]));
    }

    [Fact]
    public void MutesTheWholeLineWhereThePhraseWasNotPinnedDown()
    {
        PhraseHit[] hits = [Hit(10, 12, 1), Hit(60, 62, 1)];
        var clips = SpeechClip.Plan(hits);
        var timings = new PhraseTimings("x", 1, [new(clips[0].Start, clips[0].End, [Window(11, 11.6)]), new(clips[1].Start, clips[1].End, null)]);

        Assert.Equal([Window(11, 11.6), Window(59.5, 62.5)], PhraseTimings.Choose(hits, timings, TimeSpan.FromSeconds(0.5)));
        Assert.Equal([Window(9.5, 12.5), Window(59.5, 62.5)], PhraseTimings.Choose(hits, null, TimeSpan.FromSeconds(0.5)));
    }

    private static SpokenWord[] Words(params (string Text, double End)[] words) => [.. words.Select(w => new SpokenWord(w.Text, w.End))];

    private static PhraseHit Hit(double start, double end, int track) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), "god damn", track);

    private static MuteWindow Window(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));
}
