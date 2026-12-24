using Jellyfin.Plugin.PhraseFilter.Matching;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>A short stretch of a movie to listen to, holding one or more subtitle entries with a phrase.</summary>
public sealed record SpeechClip(TimeSpan Start, TimeSpan End, IReadOnlyList<PhraseHit> Hits)
{
    // Subtitles often appear a little before or after the words.
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(1.5);

    // The speech model hears at most 30 seconds at a time.
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(28);

    /// <summary>
    /// Gets how many times the phrase must be heard. When several subtitle tracks report the same line, that is one phrase.
    /// </summary>
    public int Expected => Hits.GroupBy(h => h.Track).Max(g => g.Count());

    public static IReadOnlyList<SpeechClip> Plan(IEnumerable<PhraseHit> hits)
    {
        var clips = new List<SpeechClip>();
        foreach (var hit in hits.OrderBy(h => h.Start))
        {
            var start = hit.Start > Margin ? hit.Start - Margin : TimeSpan.Zero;
            var end = hit.End + Margin;
            if (clips.Count > 0 && start <= clips[^1].End && Later(end, clips[^1].End) - clips[^1].Start <= Longest)
            {
                clips[^1] = new SpeechClip(clips[^1].Start, Later(end, clips[^1].End), [.. clips[^1].Hits, hit]);
            }
            else
            {
                clips.Add(new SpeechClip(start, end, [hit]));
            }
        }

        return clips;
    }

    private static TimeSpan Later(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
