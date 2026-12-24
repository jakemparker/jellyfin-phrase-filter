using System.Diagnostics;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.PhraseFilter.Matching;
using Jellyfin.Plugin.PhraseFilter.Muting;
using Jellyfin.Plugin.PhraseFilter.Playback;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>
/// Overnight job that listens to each subtitle entry with a phrase and saves exactly when the phrase is spoken.
/// Until it has run for a movie, the whole subtitle entry is muted.
/// </summary>
public sealed class FindExactPhrasesTask(
    ILibraryManager libraryManager,
    IMediaSourceManager mediaSourceManager,
    PhraseScanner scanner,
    MovieAudio audio,
    PhraseTimingStore store,
    ILogger<FindExactPhrasesTask> logger) : IScheduledTask
{
    public string Name => "Find exact phrase times";

    public string Key => "PhraseFilterFindExactPhrases";

    public string Description => "Listens to the lines that contain a filtered phrase, so that only the phrase is muted and not the whole line.";

    public string Category => "Phrase Filter";

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3).Ticks,
            MaxRuntimeTicks = TimeSpan.FromHours(4).Ticks,
        };
    }

    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var configuration = PhraseScanner.Configuration;
        var model = string.IsNullOrWhiteSpace(configuration.SpeechModelPath)
            ? Path.Combine(store.Folder, "ggml-small.en.bin")
            : configuration.SpeechModelPath;
        if (configuration.FilteredUserIds.Length == 0)
        {
            return;
        }

        if (!File.Exists(model))
        {
            logger.LogWarning("There is no speech model at {Path}, so whole subtitle entries are muted", model);
            return;
        }

        var movies = libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            IsVirtualItem = false,
            Recursive = true,
        });

        // Loaded only when there is something to listen to, and released when the job ends.
        SpeechRecognizer? recognizer = null;
        try
        {
            for (var i = 0; i < movies.Count; i++)
            {
                foreach (var source in mediaSourceManager.GetStaticMediaSources(movies[i], false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        var scan = await scanner.ScanAsync(movies[i], source, cancellationToken).ConfigureAwait(false);
                        if (scan.Hits.Count == 0 || MovieAudio.PickTrack(source) is not { } track || store.Get(scan, source) is not null)
                        {
                            continue;
                        }

                        try
                        {
                            recognizer ??= new SpeechRecognizer(model);
                        }
                        catch (Exception ex)
                        {
                            logger.LogError(ex, "Speech recognition does not work on this server, so whole subtitle entries are muted");
                            return;
                        }

                        await ListenAsync(movies[i], source, track, scan, recognizer, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "Could not find exact phrase times in {Movie}, so whole subtitle entries are muted", movies[i].Name);
                    }
                }

                progress.Report(100.0 * (i + 1) / movies.Count);
            }
        }
        finally
        {
            recognizer?.Dispose();
        }
    }

    private async Task ListenAsync(
        BaseItem movie,
        MediaSourceInfo source,
        MediaStream track,
        MovieScan scan,
        SpeechRecognizer recognizer,
        CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var configuration = PhraseScanner.Configuration;
        var finder = new PhraseFinder(configuration.MuteGodDamn, configuration.ExtraPhrases);
        var results = new List<ClipTiming>();
        foreach (var clip in SpeechClip.Plan(scan.Hits))
        {
            var samples = await audio.ReadAsync(source, track, clip.Start, clip.End, cancellationToken).ConfigureAwait(false);
            var windows = await LocateAsync(samples, clip.Expected, finder, recognizer, cancellationToken).ConfigureAwait(false);
            results.Add(new ClipTiming(
                clip.Start,
                clip.End,
                windows?.Select(w => new MuteWindow(clip.Start + w.Start, clip.Start + w.End)).ToList()));
        }

        store.Save(source, new PhraseTimings(PhraseTimingStore.Fingerprint(scan, source), track.Index, results));
        logger.LogInformation(
            "Found exact phrase times for {Found} of {Total} moments in {Movie} in {Seconds:0} s",
            results.Count(r => r.Windows is not null),
            results.Count,
            movie.Name,
            watch.Elapsed.TotalSeconds);
    }

    private static async Task<IReadOnlyList<MuteWindow>?> LocateAsync(
        float[] samples,
        int expected,
        PhraseFinder finder,
        SpeechRecognizer recognizer,
        CancellationToken cancellationToken)
    {
        var words = await recognizer.ListenAsync(samples, cancellationToken).ConfigureAwait(false);
        var windows = SpokenPhraseLocator.Locate(words, finder);
        if (windows is null || windows.Count < expected)
        {
            return null;
        }

        // Listen again with the phrase silenced. If it can still be heard, the timing was wrong.
        var muted = (float[])samples.Clone();
        foreach (var window in windows)
        {
            var from = Math.Min(muted.Length, (int)(window.Start.TotalSeconds * SpeechRecognizer.SampleRate));
            var to = Math.Min(muted.Length, (int)(window.End.TotalSeconds * SpeechRecognizer.SampleRate));
            Array.Clear(muted, from, to - from);
        }

        var remaining = await recognizer.ListenAsync(muted, cancellationToken).ConfigureAwait(false);
        return finder.FindSpoken(string.Concat(remaining.Select(w => w.Text))).Count == 0 ? windows : null;
    }
}
