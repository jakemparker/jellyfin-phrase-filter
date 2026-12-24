using Jellyfin.Plugin.PhraseFilter.Matching;

namespace Jellyfin.Plugin.PhraseFilter.Playback;

/// <summary>What the subtitles say about a movie.</summary>
/// <param name="HasSubtitles">False when there was nothing readable to check, so the movie's content is unknown.</param>
/// <param name="Hits">Where the phrases appear.</param>
public sealed record MovieScan(bool HasSubtitles, IReadOnlyList<PhraseHit> Hits);
