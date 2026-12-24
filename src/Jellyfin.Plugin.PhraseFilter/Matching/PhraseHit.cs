namespace Jellyfin.Plugin.PhraseFilter.Matching;

/// <summary>A place where a phrase appears, and the time range of the subtitle entries that hold it.</summary>
/// <param name="Start">Start of the first subtitle entry.</param>
/// <param name="End">End of the last subtitle entry.</param>
/// <param name="MatchedText">The text that matched.</param>
/// <param name="Track">The subtitle track it was found in.</param>
public sealed record PhraseHit(TimeSpan Start, TimeSpan End, string MatchedText, int Track = 0);
