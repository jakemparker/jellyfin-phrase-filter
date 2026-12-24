namespace Jellyfin.Plugin.PhraseFilter.Matching;

/// <summary>A place where a phrase appears, and the time range of the subtitle entries that hold it.</summary>
public sealed record PhraseHit(TimeSpan Start, TimeSpan End, string MatchedText);
