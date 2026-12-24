using Jellyfin.Plugin.PhraseFilter.Muting;
using Jellyfin.Plugin.PhraseFilter.Speech;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Streaming;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.PhraseFilter.Playback;

/// <summary>Passes everything through to Jellyfin's own transcode manager, adding muting for filtered profiles.</summary>
public sealed class MutingTranscodeManager(
    ITranscodeManager inner,
    PhraseScanner scanner,
    PhraseTimingStore timingStore,
    MovieAudio audio,
    ILibraryManager libraryManager,
    ILogger<MutingTranscodeManager> logger) : ITranscodeManager, IDisposable
{
    public async Task<TranscodingJob> StartFfMpeg(
        StreamState state,
        string outputPath,
        string commandLineArguments,
        Guid userId,
        TranscodingJobType transcodingJobType,
        CancellationTokenSource cancellationTokenSource,
        string? workingDirectory = null)
    {
        if (PhraseScanner.IsFiltered(userId))
        {
            commandLineArguments = await MuteAsync(state, commandLineArguments, cancellationTokenSource.Token).ConfigureAwait(false);
        }

        return await inner.StartFfMpeg(
            state,
            outputPath,
            commandLineArguments,
            userId,
            transcodingJobType,
            cancellationTokenSource,
            workingDirectory).ConfigureAwait(false);
    }

    public TranscodingJob? GetTranscodingJob(string playSessionId) => inner.GetTranscodingJob(playSessionId);

    public TranscodingJob? GetTranscodingJob(string path, TranscodingJobType type) => inner.GetTranscodingJob(path, type);

    public void PingTranscodingJob(string playSessionId, bool? isUserPaused) => inner.PingTranscodingJob(playSessionId, isUserPaused);

    public Task KillTranscodingJobs(string deviceId, string? playSessionId, Func<string, bool> deleteFiles)
        => inner.KillTranscodingJobs(deviceId, playSessionId, deleteFiles);

    public void ReportTranscodingProgress(
        TranscodingJob job,
        StreamState state,
        TimeSpan? transcodingPosition,
        float? framerate,
        double? percentComplete,
        long? bytesTranscoded,
        int? bitRate)
        => inner.ReportTranscodingProgress(job, state, transcodingPosition, framerate, percentComplete, bytesTranscoded, bitRate);

    public TranscodingJob? OnTranscodeBeginRequest(string path, TranscodingJobType type) => inner.OnTranscodeBeginRequest(path, type);

    public void OnTranscodeEndRequest(TranscodingJob job) => inner.OnTranscodeEndRequest(job);

    public ValueTask<IDisposable> LockAsync(string outputPath, CancellationToken cancellationToken)
        => inner.LockAsync(outputPath, cancellationToken);

    public void Dispose() => (inner as IDisposable)?.Dispose();

    // Any failure here stops playback, so the phrase is never played by mistake.
    private async Task<string> MuteAsync(StreamState state, string arguments, CancellationToken cancellationToken)
    {
        var item = libraryManager.GetItemById(state.Request.Id)
            ?? throw new InvalidOperationException("The movie was not found, so its phrases cannot be muted.");

        var scan = await scanner.ScanAsync(item, state.MediaSource, cancellationToken).ConfigureAwait(false);
        if (scan.Hits.Count == 0)
        {
            return arguments;
        }

        // Exact times only fit the audio track they were found in.
        var timings = timingStore.Get(scan, state.MediaSource);
        if (timings?.AudioIndex != state.AudioStream?.Index)
        {
            timings = null;
        }

        var windows = PhraseTimings.Choose(
            scan.Hits,
            timings,
            TimeSpan.FromMilliseconds(Math.Max(0, PhraseScanner.Configuration.PaddingMs)));
        var clockStart = await audio.GetClockStartAsync(state.MediaSource, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Muting {Count} moments in {Movie} ({Kind})", windows.Count, item.Name, timings is null ? "whole lines" : "exact times");
        return FfmpegMute.Apply(arguments, windows, TimeSpan.FromTicks(state.StartTimeTicks ?? 0), clockStart);
    }
}
