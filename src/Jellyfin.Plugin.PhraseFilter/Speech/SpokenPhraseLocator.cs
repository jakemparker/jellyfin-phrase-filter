using System.Text;
using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Muting;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>Works out where a phrase starts and ends from the words heard in a clip.</summary>
public static class SpokenPhraseLocator
{
    // Measured against speech with known timing: starts were up to 0.14 s late and ends up to 0.26 s early.
    private const double ExtraBefore = 0.15;
    private const double ExtraAfter = 0.28;

    // Shorter than anyone can say it, so the timing is not usable.
    private const double ShortestPhrase = 0.15;

    /// <summary>Returns the phrases heard, in seconds from the start of the clip, or null if the timing makes no sense.</summary>
    public static IReadOnlyList<MuteWindow>? Locate(IReadOnlyList<SpokenWord> words, PhraseFinder finder)
    {
        var text = new StringBuilder();
        var starts = new List<int>();
        foreach (var word in words)
        {
            starts.Add(text.Length);
            text.Append(word.Text);
        }

        var windows = new List<MuteWindow>();
        foreach (var (index, length) in finder.FindSpoken(text.ToString()))
        {
            var first = WordAt(starts, index);
            var last = WordAt(starts, index + length - 1);

            // Only the end of each word is known, so the phrase starts where the word before it ended.
            // After a pause that would be too early, so the first word is given a longest believable length.
            var longest = 0.3 + (0.1 * words[first].Text.Trim().Length);
            var start = words[first].End - longest;
            if (first > 0)
            {
                start = Math.Max(start, words[first - 1].End);
            }

            var end = words[last].End;
            if (end - start < ShortestPhrase || (first > 0 && words[first].End < words[first - 1].End))
            {
                return null;
            }

            windows.Add(new MuteWindow(
                TimeSpan.FromSeconds(Math.Max(0, start - ExtraBefore)),
                TimeSpan.FromSeconds(end + ExtraAfter)));
        }

        return windows;
    }

    private static int WordAt(List<int> starts, int position)
    {
        var index = starts.BinarySearch(position);
        return index >= 0 ? index : ~index - 1;
    }
}
