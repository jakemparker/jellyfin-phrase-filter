using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.PhraseFilter.Subtitles;

namespace Jellyfin.Plugin.PhraseFilter.Matching;

/// <summary>Finds phrases in subtitles, including phrases split across two entries.</summary>
public sealed partial class PhraseFinder
{
    // A phrase can only run on into the next entry if that entry follows closely.
    private static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(2);

    private readonly List<Regex> _patterns = [];

    public PhraseFinder(bool matchGodDamn, IEnumerable<string> extraPhrases)
    {
        if (matchGodDamn)
        {
            _patterns.Add(GodDamn());
        }

        foreach (var phrase in extraPhrases)
        {
            var words = Word().Matches(phrase).Select(m => Regex.Escape(m.Value)).ToArray();
            if (words.Length > 0)
            {
                _patterns.Add(new Regex(
                    @"(?<![\p{L}\p{N}])" + string.Join(@"[^\p{L}\p{N}]+", words) + @"(?![\p{L}\p{N}])",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                    TimeSpan.FromSeconds(1)));
            }
        }
    }

    public IReadOnlyList<PhraseHit> Find(IReadOnlyList<SubtitleCue> cues)
    {
        var hits = new List<PhraseHit>();
        for (var first = 0; first < cues.Count;)
        {
            // Join entries that follow each other closely and remember where each one starts.
            var text = new StringBuilder();
            var starts = new List<int>();
            var last = first;
            do
            {
                starts.Add(text.Length);
                text.Append(cues[last].Text).Append('\n');
                last++;
            }
            while (last < cues.Count && cues[last].Start - cues[last - 1].End <= MaxGap);

            var joined = text.ToString();
            foreach (var pattern in _patterns)
            {
                foreach (Match match in pattern.Matches(joined))
                {
                    var from = first + CueAt(starts, match.Index);
                    var to = first + CueAt(starts, match.Index + match.Length - 1);
                    hits.Add(new PhraseHit(cues[from].Start, cues[to].End, Whitespace().Replace(match.Value, " ")));
                }
            }

            first = last;
        }

        return hits.OrderBy(h => h.Start).ToList();
    }

    private static int CueAt(List<int> starts, int position)
    {
        var index = starts.BinarySearch(position);
        return index >= 0 ? index : ~index - 1;
    }

    // "God damn", "goddammit", "God-damned", "gawd damn", "G-d d*mn", "God d---" and so on. "Good damn" is not a match.
    [GeneratedRegex(
        @"(?<![\p{L}\p{N}])(?:g(?:o|0|aw|[*#@_\-]{1,3})d[^\p{L}\p{N}]*|gott?)d(?:(?:a|@|[*#_\-]{1,3})(?:m|[*#_\-])(?:n|m|[*#_\-])*(?:\s*it|ed(?:est|ly)?|ing|est|s)?|[*#_\-]{2,})(?![\p{L}\p{N}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        1000)]
    private static partial Regex GodDamn();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
