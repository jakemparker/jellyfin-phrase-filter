using System.Collections.Concurrent;
using System.Text;
using Jellyfin.Plugin.PhraseFilter.Configuration;
using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Subtitles;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhraseFilter.Playback;

/// <summary>Checks a movie's English text subtitles for the configured phrases and remembers the answer.</summary>
public sealed class PhraseScanner(ISubtitleEncoder subtitleEncoder, ILogger<PhraseScanner> logger)
{
    private readonly ConcurrentDictionary<string, (string Fingerprint, MovieScan Scan)> _cache = new();

    public static PluginConfiguration Configuration => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    public static bool IsFiltered(Guid userId)
        => userId != Guid.Empty && Configuration.FilteredUserIds.Contains(userId);

    public async Task<MovieScan> ScanAsync(BaseItem item, MediaSourceInfo source, CancellationToken cancellationToken)
    {
        var subtitles = source.MediaStreams
            .Where(s => s.Type == MediaStreamType.Subtitle && s.IsTextSubtitleStream && !s.IsForced && IsEnglishOrUnknown(s.Language))
            .OrderByDescending(s => s.IsExternal)
            .ToList();

        // Reading tracks inside the movie file is slow, so they are skipped when a subtitle file is labelled English.
        // A file with no label may be in another language.
        if (subtitles.Any(s => s.IsExternal && s.Language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true))
        {
            subtitles.RemoveAll(s => !s.IsExternal);
        }

        var configuration = Configuration;
        var fingerprint = Fingerprint(configuration, source, subtitles);
        if (_cache.TryGetValue(source.Id, out var cached) && cached.Fingerprint == fingerprint)
        {
            return cached.Scan;
        }

        // Every track is used, because one may be censored or incomplete.
        var finder = new PhraseFinder(configuration.MuteGodDamn, configuration.ExtraPhrases);
        var hits = new List<PhraseHit>();
        var entries = 0;
        Exception? failure = null;
        foreach (var subtitle in subtitles)
        {
            try
            {
                var stream = await subtitleEncoder
                    .GetSubtitles(item, source.Id, subtitle.Index, "srt", 0, 0, true, cancellationToken)
                    .ConfigureAwait(false);
                await using (stream.ConfigureAwait(false))
                {
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    var cues = SrtParser.Parse(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
                    entries += cues.Count;
                    hits.AddRange(finder.Find(cues).Select(h => h with { Track = subtitle.Index }));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failure = ex;
                logger.LogWarning(ex, "Could not read subtitle track {Index} of {Movie}", subtitle.Index, item.Name);
            }
        }

        // Not being able to check is different from finding nothing, so it must not look like a clean movie.
        if (failure is not null && entries == 0)
        {
            throw new InvalidOperationException($"None of the subtitles of {item.Name} could be read.", failure);
        }

        var scan = new MovieScan(entries > 0, hits.OrderBy(h => h.Start).ToList(), fingerprint);
        logger.LogInformation(
            "Checked {Movie}: {Cues} subtitle entries, {Hits} phrase matches",
            item.Name,
            entries,
            scan.Hits.Count);

        // A read failure may be temporary, so that answer is not remembered.
        if (failure is null)
        {
            _cache[source.Id] = (fingerprint, scan);
        }

        return scan;
    }

    private static bool IsEnglishOrUnknown(string? language)
        => string.IsNullOrEmpty(language)
            || language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
            || string.Equals(language, "und", StringComparison.OrdinalIgnoreCase);

    private static string Fingerprint(PluginConfiguration configuration, MediaSourceInfo source, IEnumerable<MediaStream> subtitles)
    {
        var parts = new List<string> { configuration.MuteGodDamn.ToString(), string.Join('\n', configuration.ExtraPhrases) };
        foreach (var subtitle in subtitles)
        {
            var path = subtitle.IsExternal ? subtitle.Path : source.Path;
            var file = string.IsNullOrEmpty(path) ? null : new FileInfo(path);
            parts.Add(file is { Exists: true }
                ? $"{subtitle.Index}|{path}|{file.Length}|{file.LastWriteTimeUtc.Ticks}"
                : $"{subtitle.Index}|{path}");
        }

        return string.Join('\u001f', parts);
    }
}
