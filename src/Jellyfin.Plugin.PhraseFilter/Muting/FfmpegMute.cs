using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.PhraseFilter.Muting;

/// <summary>Adds muting to the ffmpeg command Jellyfin is about to run.</summary>
public static partial class FfmpegMute
{
    // With -noaccurate_seek a stream can begin up to a keyframe before the requested time, so its clock is only roughly known.
    private static readonly TimeSpan SeekUncertainty = TimeSpan.FromSeconds(10);

    // ffmpeg rejects an expression with more than about 100 terms.
    private const int WindowsPerFilter = 50;

    /// <summary>Returns the command with the windows silenced.</summary>
    /// <param name="arguments">The ffmpeg command.</param>
    /// <param name="windows">What to silence, in movie time.</param>
    /// <param name="startTime">Where in the movie playback starts.</param>
    /// <param name="clockStart">What the file's clock says at the first moment of the movie.</param>
    /// <exception cref="InvalidOperationException">The audio is being copied or is missing, so it cannot be muted.</exception>
    public static string Apply(string arguments, IReadOnlyList<MuteWindow> windows, TimeSpan startTime, TimeSpan clockStart = default)
    {
        if (windows.Count == 0)
        {
            return arguments;
        }

        var codec = AudioCodec().Match(arguments);
        if (!codec.Success || codec.Groups[1].Value == "copy")
        {
            throw new InvalidOperationException("The audio is not being re-encoded, so phrases cannot be muted.");
        }

        var filter = BuildFilter(arguments, windows, startTime, clockStart);
        if (filter.Length == 0)
        {
            return arguments;
        }

        // ffmpeg keeps only the last -af, so an existing one has to be extended. Muting goes first, because later filters may shift the clock.
        var existing = AudioFilter().Match(arguments);
        return existing.Success
            ? arguments.Insert(existing.Groups[1].Index, filter + ",")
            : arguments.Insert(codec.Index + codec.Length, $" -af \"{filter}\"");
    }

    private static string BuildFilter(string arguments, IReadOnlyList<MuteWindow> windows, TimeSpan startTime, TimeSpan clockStart)
    {
        // With -copyts ffmpeg's clock is the file's clock, which starts at clockStart unless -start_at_zero is given.
        // Without it, the clock restarts at the point playback began.
        var keepsMovieClock = CopyTimestamps().IsMatch(arguments);
        var offset = !keepsMovieClock ? startTime
            : arguments.Contains("-start_at_zero", StringComparison.Ordinal) ? TimeSpan.Zero
            : -clockStart;
        var slack = !keepsMovieClock && startTime > TimeSpan.Zero && arguments.Contains("-noaccurate_seek", StringComparison.Ordinal)
            ? SeekUncertainty
            : TimeSpan.Zero;

        var ranges = windows
            .Select(w => (Start: w.Start - offset, End: w.End - offset + slack))
            .Where(w => w.End > TimeSpan.Zero)
            .Select(w => string.Create(
                CultureInfo.InvariantCulture,
                $"between(t,{Math.Max(0, w.Start.TotalSeconds):0.###},{w.End.TotalSeconds:0.###})"))
            .ToArray();

        return string.Join(',', ranges.Chunk(WindowsPerFilter).Select(chunk => $"volume=0:enable='{string.Join('+', chunk)}'"));
    }

    [GeneratedRegex(@"(?<=^|\s)-(?:codec|c):a(?::0)?\s+(\S+)")]
    private static partial Regex AudioCodec();

    [GeneratedRegex(@"(?<=^|\s)-(?:af|filter:a(?::0)?)\s+""([^""]*)""")]
    private static partial Regex AudioFilter();

    [GeneratedRegex(@"(?<=^|\s)-copyts(?=\s|$)")]
    private static partial Regex CopyTimestamps();
}
