using System.Collections.Concurrent;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Dto;
using Jellyfin.Plugin.PhraseFilter.Playback;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>Remembers exact phrase times between restarts, one small file for each movie file.</summary>
public sealed class PhraseTimingStore(IApplicationPaths paths, ILogger<PhraseTimingStore> logger)
{
    private readonly ConcurrentDictionary<string, PhraseTimings> _cache = new();

    /// <summary>Gets the plugin's data folder. The speech model goes here too.</summary>
    public string Folder { get; } = Path.Combine(paths.DataPath, "phrase-filter");

    public static string Fingerprint(MovieScan scan, MediaSourceInfo source)
    {
        var file = new FileInfo(source.Path);
        return $"1|{(file.Exists ? file.Length : 0)}|{(file.Exists ? file.LastWriteTimeUtc.Ticks : 0)}|{scan.Fingerprint}";
    }

    /// <summary>Returns the times found for this exact file, subtitles and settings, or null.</summary>
    public PhraseTimings? Get(MovieScan scan, MediaSourceInfo source)
    {
        if (!_cache.TryGetValue(source.Id, out var timings))
        {
            try
            {
                var file = FileFor(source);
                timings = File.Exists(file) ? JsonSerializer.Deserialize<PhraseTimings>(File.ReadAllText(file)) : null;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not read the saved phrase times of {Path}", source.Path);
            }

            if (timings is not null)
            {
                _cache[source.Id] = timings;
            }
        }

        return timings?.Fingerprint == Fingerprint(scan, source) ? timings : null;
    }

    public void Save(MediaSourceInfo source, PhraseTimings timings)
    {
        // Written beside the target and then moved, so an interruption cannot leave half a file.
        Directory.CreateDirectory(Path.Combine(Folder, "timings"));
        var file = FileFor(source);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(timings));
        File.Move(file + ".tmp", file, true);
        _cache[source.Id] = timings;
    }

    private string FileFor(MediaSourceInfo source)
        => Path.Combine(Folder, "timings", string.Concat(source.Id.Where(char.IsAsciiLetterOrDigit)) + ".json");
}
