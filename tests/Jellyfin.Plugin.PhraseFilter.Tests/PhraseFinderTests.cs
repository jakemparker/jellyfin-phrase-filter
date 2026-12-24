using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Subtitles;

namespace Jellyfin.Plugin.PhraseFilter.Tests;

public class PhraseFinderTests
{
    private static readonly PhraseFinder GodDamn = new(true, []);

    [Theory]
    [InlineData("God damn")]
    [InlineData("God damn it")]
    [InlineData("God damnit!")]
    [InlineData("God dammit")]
    [InlineData("Goddamn it")]
    [InlineData("Goddammit")]
    [InlineData("Goddamnit")]
    [InlineData("Goddamned")]
    [InlineData("God damned")]
    [InlineData("God-damn")]
    [InlineData("God, damn it")]
    [InlineData("GOD\nDAMN")]
    [InlineData("goddam")]
    [InlineData("Gawd damn")]
    [InlineData("gotdamn")]
    [InlineData("G-d d*mn")]
    [InlineData("God d**n")]
    [InlineData("God d---")]
    [InlineData("g*dd*mn")]
    [InlineData("goddamnedest")]
    [InlineData("goddamnedly")]
    [InlineData("God damns")]
    public void FindsEverySpelling(string phrase)
        => Assert.Single(GodDamn.Find([Cue(1, 3, $"Well, {phrase} now.")]));

    [Theory]
    [InlineData("Damn it, thank God.")]
    [InlineData("That's a good damn movie.")]
    [InlineData("Oh my God, Dan is here.")]
    [InlineData("God, dame Judi is great.")]
    [InlineData("God did it.")]
    [InlineData("God - don't.")]
    [InlineData("The dog, damn it.")]
    [InlineData("God damages nothing.")]
    public void LeavesOtherLinesAlone(string line) => Assert.Empty(GodDamn.Find([Cue(1, 3, line)]));

    [Fact]
    public void FindsAPhraseSplitAcrossEntries()
    {
        var hit = Assert.Single(GodDamn.Find([Cue(1, 2, "Oh, God"), Cue(2.5, 4, "damn it, Bill."), Cue(4, 6, "What?")]));

        Assert.Equal(TimeSpan.FromSeconds(1), hit.Start);
        Assert.Equal(TimeSpan.FromSeconds(4), hit.End);
    }

    [Fact]
    public void DoesNotJoinEntriesThatAreFarApart()
        => Assert.Empty(GodDamn.Find([Cue(1, 2, "Oh, God"), Cue(30, 31, "Damn it.")]));

    [Fact]
    public void FindsSeveralInOneEntry()
        => Assert.Equal(2, GodDamn.Find([Cue(1, 5, "Goddamn it! God damn you!")]).Count);

    [Fact]
    public void ExtraPhrasesMatchWholeWordsOnly()
    {
        var finder = new PhraseFinder(false, ["son of a gun", " ", "heck"]);

        Assert.Equal(2, finder.Find([Cue(1, 2, "Son of\na gun, what the HECK"), Cue(9, 10, "Heckler. God damn.")]).Count);
    }

    private static SubtitleCue Cue(double start, double end, string text)
        => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), text);
}
