using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.PhraseFilter.Subtitles;

/// <summary>Reads SubRip (.srt) text. Broken entries are skipped rather than failing the whole file.</summary>
public static partial class SrtParser
{
    public static IReadOnlyList<SubtitleCue> Parse(string content)
    {
        var lines = content.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n');
        var cues = new List<SubtitleCue>();

        for (var i = 0; i < lines.Length; i++)
        {
            var timing = TimingLine().Match(lines[i]);
            if (!timing.Success)
            {
                continue;
            }

            var text = new List<string>();
            for (i++; i < lines.Length && !TimingLine().IsMatch(lines[i]); i++)
            {
                text.Add(lines[i]);
            }

            // The next entry's number was read as text, so drop it. Blank lines inside an entry are kept as text.
            if (i < lines.Length)
            {
                i--;
                if (text.Count > 0 && int.TryParse(text[^1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                {
                    text.RemoveAt(text.Count - 1);
                }
            }

            var start = ReadTime(timing, 1);
            var end = ReadTime(timing, 5);
            var plain = Markup().Replace(string.Join('\n', text), string.Empty).Trim();
            if (end > start && plain.Length > 0)
            {
                cues.Add(new SubtitleCue(start, end, plain));
            }
        }

        return cues.OrderBy(c => c.Start).ToList();
    }

    private static TimeSpan ReadTime(Match match, int firstGroup)
    {
        int Part(int offset) => int.Parse(match.Groups[firstGroup + offset].ValueSpan, CultureInfo.InvariantCulture);
        var milliseconds = int.Parse(match.Groups[firstGroup + 3].Value.PadRight(3, '0'), CultureInfo.InvariantCulture);
        return new TimeSpan(0, Part(0), Part(1), Part(2), milliseconds);
    }

    [GeneratedRegex(@"^\s*(\d{1,2}):(\d{1,2}):(\d{1,2})[,.](\d{1,3})\s*-->\s*(\d{1,2}):(\d{1,2}):(\d{1,2})[,.](\d{1,3})")]
    private static partial Regex TimingLine();

    // <i>, <font ...> and ASS overrides such as {\an8}.
    [GeneratedRegex(@"</?[a-zA-Z][^>\n]*>|\{\\[^}\n]*\}")]
    private static partial Regex Markup();
}
