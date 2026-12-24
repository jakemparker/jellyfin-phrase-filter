using Jellyfin.Plugin.PhraseFilter.Subtitles;

namespace Jellyfin.Plugin.PhraseFilter.Tests;

public class SrtParserTests
{
    [Fact]
    public void ReadsTimesAndRemovesMarkup()
    {
        var cues = SrtParser.Parse("\uFEFF1\r\n00:00:01,500 --> 00:00:03,000\r\n{\\an8}<i>Hello</i>\r\nthere\r\n\r\n2\r\n01:02:03.4 --> 01:02:05,006 X1:0\r\nBye\r\n");

        Assert.Equal(2, cues.Count);
        Assert.Equal(new SubtitleCue(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(3), "Hello\nthere"), cues[0]);
        Assert.Equal(new TimeSpan(0, 1, 2, 3, 400), cues[1].Start);
        Assert.Equal(new TimeSpan(0, 1, 2, 5, 6), cues[1].End);
    }

    [Fact]
    public void KeepsGoodEntriesWhenOthersAreBroken()
    {
        var cues = SrtParser.Parse("1\nnot a time\nx\n\n2\n00:00:05,000 --> 00:00:04,000\nbackwards\n\n3\n00:00:06,000 --> 00:00:07,000\nfirst\n\nafter a blank line\n00:00:08,000 --> 00:00:09,000\nno number");

        Assert.Equal(["first\n\nafter a blank line", "no number"], cues.Select(c => c.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("WEBVTT")]
    public void UnusableTextGivesNothing(string content) => Assert.Empty(SrtParser.Parse(content));
}
