namespace Jellyfin.Plugin.PhraseFilter.Muting;

/// <summary>A stretch of a movie, measured from its beginning, that plays silently.</summary>
public readonly record struct MuteWindow(TimeSpan Start, TimeSpan End)
{
    /// <summary>Adds padding, puts windows in order and joins the ones that touch.</summary>
    public static IReadOnlyList<MuteWindow> Merge(IEnumerable<MuteWindow> windows, TimeSpan padding)
    {
        var merged = new List<MuteWindow>();
        foreach (var window in windows.OrderBy(w => w.Start))
        {
            var start = window.Start > padding ? window.Start - padding : TimeSpan.Zero;
            var end = window.End + padding;
            if (merged.Count > 0 && start <= merged[^1].End)
            {
                merged[^1] = merged[^1] with { End = end > merged[^1].End ? end : merged[^1].End };
            }
            else
            {
                merged.Add(new MuteWindow(start, end));
            }
        }

        return merged;
    }
}
