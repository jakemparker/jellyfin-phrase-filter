using System.Diagnostics;
using System.Globalization;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>Reads sound and timing from a movie file with Jellyfin's own ffmpeg. The file is only read.</summary>
public sealed class MovieAudio(IMediaEncoder mediaEncoder)
{
    /// <summary>Picks the track to listen to: English first, then the default one.</summary>
    public static MediaStream? PickTrack(MediaSourceInfo source)
        => !IsPlainFile(source)
            ? null
            : source.MediaStreams
                .Where(s => s.Type == MediaStreamType.Audio && !s.IsExternal)
                .OrderByDescending(s => s.Language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true)
                .ThenByDescending(s => s.IsDefault)
                .ThenBy(s => s.Index)
                .FirstOrDefault();

    /// <summary>Reads a clip as 16 kHz mono samples.</summary>
    public async Task<float[]> ReadAsync(MediaSourceInfo source, MediaStream track, TimeSpan start, TimeSpan end, CancellationToken cancellationToken)
    {
        // In surround sound the voices are in the centre channel, away from most music and effects.
        var filter = (track.Channels is 6 or 8 ? "pan=mono|c0=FC," : string.Empty) + "aresample=async=1:first_pts=0";
        var bytes = await RunAsync(
            mediaEncoder.EncoderPath,
            [
                "-nostdin", "-v", "error", "-ss", Seconds(start), "-t", Seconds(end - start), "-i", "file:" + source.Path,
                "-map", "0:" + EncodingHelper.FindIndex(source.MediaStreams, track).ToString(CultureInfo.InvariantCulture),
                "-af", filter, "-ac", "1", "-ar", SpeechRecognizer.SampleRate.ToString(CultureInfo.InvariantCulture), "-f", "s16le", "-"
            ],
            cancellationToken).ConfigureAwait(false);

        var samples = new float[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (short)(bytes[i * 2] | (bytes[(i * 2) + 1] << 8)) / 32768f;
        }

        return samples;
    }

    /// <summary>Gets what the file's clock says at the first moment of the movie. Usually zero, but not in TV recordings.</summary>
    public async Task<TimeSpan> GetClockStartAsync(MediaSourceInfo source, CancellationToken cancellationToken)
    {
        if (!IsPlainFile(source))
        {
            return TimeSpan.Zero;
        }

        var bytes = await RunAsync(
            mediaEncoder.ProbePath,
            ["-v", "error", "-show_entries", "format=start_time", "-of", "csv=p=0", "file:" + source.Path],
            cancellationToken).ConfigureAwait(false);
        return double.TryParse(System.Text.Encoding.ASCII.GetString(bytes).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : TimeSpan.Zero;
    }

    // Not a web address, a disc image or a DVD or Blu-ray folder.
    private static bool IsPlainFile(MediaSourceInfo source)
        => source.Protocol == MediaProtocol.File && source.VideoType is null or VideoType.VideoFile;

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static async Task<byte[]> RunAsync(string program, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(program, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            }
        };
        process.Start();
        try
        {
            using var output = new MemoryStream();
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            var message = await errors.ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode == 0
                ? output.ToArray()
                : throw new InvalidOperationException($"{Path.GetFileName(program)} failed: {message}");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
    }
}
