using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Muting;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>What was heard for one clip. Windows is null when the phrase could not be pinned down.</summary>
public sealed record ClipTiming(TimeSpan Start, TimeSpan End, IReadOnlyList<MuteWindow>? Windows);

/// <summary>The exact phrase times found for one movie file.</summary>
/// <param name="Fingerprint">Changes when the movie, its subtitles or the settings change.</param>
/// <param name="AudioIndex">The audio track that was listened to.</param>
/// <param name="Clips">One entry for each clip.</param>
public sealed record PhraseTimings(string Fingerprint, int AudioIndex, IReadOnlyList<ClipTiming> Clips)
{
    /// <summary>Returns what to mute: just the phrase where it was heard, and the whole subtitle entry everywhere else.</summary>
    public static IReadOnlyList<MuteWindow> Choose(IReadOnlyList<PhraseHit> hits, PhraseTimings? timings, TimeSpan linePadding)
    {
        var windows = new List<MuteWindow>();
        foreach (var clip in SpeechClip.Plan(hits))
        {
            var heard = timings?.Clips.FirstOrDefault(c => c.Start == clip.Start && c.End == clip.End)?.Windows;
            windows.AddRange(heard ?? MuteWindow.Merge(clip.Hits.Select(h => new MuteWindow(h.Start, h.End)), linePadding));
        }

        return MuteWindow.Merge(windows, TimeSpan.Zero);
    }
}
