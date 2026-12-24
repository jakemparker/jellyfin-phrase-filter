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
    private readonly bool _matchGodDamn;

    public PhraseFinder(bool matchGodDamn, IEnumerable<string> extraPhrases)
    {
        _matchGodDamn = matchGodDamn;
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

    /// <summary>
    /// Finds phrases in text written down by speech recognition, which spells them more freely ("god am", "gotdam").
    /// Only for places where the subtitles already say the phrase is spoken.
    /// </summary>
    public IReadOnlyList<(int Index, int Length)> FindSpoken(string text)
    {
        var found = new List<(int Index, int Length)>();
        IEnumerable<Regex> patterns = _matchGodDamn ? [SpokenGodDamn(), .. _patterns] : _patterns;
        foreach (var match in patterns.SelectMany(p => p.Matches(text)).OrderBy(m => m.Index))
        {
            if (found.Count > 0 && match.Index < found[^1].Index + found[^1].Length)
            {
                found[^1] = (found[^1].Index, Math.Max(found[^1].Index + found[^1].Length, match.Index + match.Length) - found[^1].Index);
            }
            else
            {
                found.Add((match.Index, match.Length));
            }
        }

        return found;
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

    [GeneratedRegex(@"\bg(?:o|a|aw)[dt]+\W*(?:[dt][ae]|a)m+[nb]*(?:it|ed(?:est|ly)?|ing|est|s)?\b(?:\W*it\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SpokenGodDamn();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
