namespace Jellyfin.Plugin.PhraseFilter.Subtitles;

/// <summary>One timed subtitle entry.</summary>
public sealed record SubtitleCue(TimeSpan Start, TimeSpan End, string Text);
