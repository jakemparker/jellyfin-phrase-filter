using System.Globalization;
using Jellyfin.Plugin.PhraseFilter.Muting;

namespace Jellyfin.Plugin.PhraseFilter.Tests;

public class FfmpegMuteTests
{
    private static readonly MuteWindow[] Windows = [Window(20, 22.5), Window(70, 71)];

    [Fact]
    public void AddsAFilterAfterTheAudioCodec()
        => Assert.Equal(
            "-ss 10 -i \"a.mkv\" -codec:v:0 copy -codec:a:0 aac -af \"volume=0:enable='between(t,20,22.5)+between(t,70,71)'\" -ac 2 -copyts -y \"o\"",
            FfmpegMute.Apply("-ss 10 -i \"a.mkv\" -codec:v:0 copy -codec:a:0 aac -ac 2 -copyts -y \"o\"", Windows, TimeSpan.FromSeconds(10)));

    [Fact]
    public void MutesBeforeAnExistingFilter()
        => Assert.Contains(
            "-af \"volume=0:enable='between(t,20,22.5)+between(t,70,71)',volume=2\" -copyts",
            FfmpegMute.Apply("-codec:a:0 libfdk_aac -ac 2 -af \"volume=2\" -copyts", Windows, TimeSpan.Zero),
            StringComparison.Ordinal);

    [Fact]
    public void ShiftsTimesWhenTheClockRestarts()
        => Assert.Contains(
            "enable='between(t,0,1.5)+between(t,49,50)'",
            FfmpegMute.Apply("-codec:a:0 aac -y", Windows, TimeSpan.FromSeconds(21)),
            StringComparison.Ordinal);

    [Fact]
    public void WidensWhenTheSeekIsInexact()
        => Assert.Contains(
            "between(t,49,60)",
            FfmpegMute.Apply("-noaccurate_seek -codec:a:0 aac -y", Windows, TimeSpan.FromSeconds(21)),
            StringComparison.Ordinal);

    [Theory]
    [InlineData("-codec:v:0 copy -codec:a:0 copy -y")]
    [InlineData("-codec:v:0 copy -an")]
    public void RefusesAudioItCannotMute(string arguments)
        => Assert.Throws<InvalidOperationException>(() => FfmpegMute.Apply(arguments, Windows, TimeSpan.Zero));

    [Fact]
    public void WritesNumbersTheSameInEveryLanguage()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.Contains("between(t,20,22.5)", FfmpegMute.Apply("-codec:a:0 aac", Windows, TimeSpan.Zero), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void SplitsManyWindowsOverSeveralFilters()
    {
        var many = Enumerable.Range(0, 120).Select(i => Window(i * 10, (i * 10) + 1)).ToArray();
        var filters = FfmpegMute.Apply("-codec:a:0 aac", many, TimeSpan.Zero).Split("volume=0:enable=")[1..];
        Assert.Equal([50, 50, 20], filters.Select(f => f.Split("between(").Length - 1));
    }

    [Theory]
    [InlineData("-codec:a:0 aac -copyts", "between(t,50,52.5)")]
    [InlineData("-codec:a:0 aac -copyts -start_at_zero", "between(t,20,22.5)")]
    [InlineData("-codec:a:0 aac", "between(t,20,22.5)")]
    public void FollowsAFileClockThatDoesNotStartAtZero(string arguments, string expected)
        => Assert.Contains(expected, FfmpegMute.Apply(arguments, Windows, TimeSpan.Zero, TimeSpan.FromSeconds(30)), StringComparison.Ordinal);

    [Fact]
    public void MergePadsAndJoinsWindows()
        => Assert.Equal(
            [Window(0, 3.5), Window(9.5, 12.5)],
            MuteWindow.Merge([Window(10, 12), Window(0.2, 2), Window(1, 3)], TimeSpan.FromSeconds(0.5)));

    private static MuteWindow Window(double start, double end) => new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end));
}
