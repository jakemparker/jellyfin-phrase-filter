using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Muting;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>A short stretch of a movie to listen to, holding one or more subtitle entries with a phrase.</summary>
public sealed record SpeechClip(TimeSpan Start, TimeSpan End, IReadOnlyList<PhraseHit> Hits)
{
    // Subtitles often appear a little before or after the words.
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(1.5);

    // The speech model hears at most 30 seconds at a time.
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(28);

    /// <summary>
    /// Returns whether the phrases heard, in movie time, account for every subtitle entry in this clip.
    /// Entries that overlap in different subtitle tracks are the same line, so they need the phrase only once.
    /// </summary>
    public bool IsExplainedBy(IReadOnlyList<MuteWindow> heard)
    {
        var lines = new List<(TimeSpan Start, TimeSpan End, List<PhraseHit> Hits)>();
        foreach (var hit in Hits.OrderBy(h => h.Start))
        {
            if (lines.Count > 0 && hit.Start < lines[^1].End)
            {
                lines[^1].Hits.Add(hit);
                lines[^1] = (lines[^1].Start, Later(hit.End, lines[^1].End), lines[^1].Hits);
            }
            else
            {
                lines.Add((hit.Start, hit.End, [hit]));
            }
        }

        // Each phrase heard is used for one line only.
        var unused = heard.OrderBy(w => w.Start).ToList();
        foreach (var line in lines)
        {
            var needed = line.Hits.GroupBy(h => h.Track).Max(g => g.Count());
            var near = unused.Where(w => w.End > line.Start - Margin && w.Start < line.End + Margin).Take(needed).ToList();
            if (near.Count < needed)
            {
                return false;
            }

            unused.RemoveAll(near.Contains);
        }

        return true;
    }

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
