using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Jellyfin.Plugin.PhraseFilter.Speech;

/// <summary>Turns short audio clips into timed words, on this computer. Uses close to 1 GB of memory until disposed.</summary>
public sealed class SpeechRecognizer : IDisposable
{
    public const int SampleRate = 16000;

    private const int FullContext = 1500;
    private const int SamplesPerContextStep = 320;

    private readonly WhisperFactory _factory;

    public SpeechRecognizer(string modelPath)
    {
        // The speech library would crash the whole server on a processor without these.
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64 && !(Avx2.IsSupported && Fma.IsSupported))
        {
            throw new PlatformNotSupportedException("This processor is too old for the speech library (it has no AVX2).");
        }

        // Jellyfin's own folder is searched by default, but the library is in the plugin's.
        var folder = Path.GetDirectoryName(typeof(SpeechRecognizer).Assembly.Location)!;
        RuntimeOptions.LibraryPath = Path.Combine(folder, "whisper");
        LoadOpenMp(folder);

        _factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions
        {
            UseGpu = false,
            UseDtwTimeStamps = true,
            HeadsPreset = WhisperAlignmentHeadsPreset.SmallEn,
            UseFlashAttention = false, // word timing does not work with it
        });
    }

    public async Task<IReadOnlyList<SpokenWord>> ListenAsync(float[] samples, CancellationToken cancellationToken)
    {
        // No prompt: hinting at the expected words made the timing unusable in tests.
        var processor = _factory.CreateBuilder()
            .WithLanguage("en")
            .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 1, 4))
            .WithTokenTimestamps()
            .WithNoContext()
            .WithTemperatureInc(0) // one try: guessing again takes long, and muting the whole line is the better answer
            .WithAudioContextSize(Math.Min(FullContext, (samples.Length / SamplesPerContextStep) + 128)) // skip the empty rest of the 30 seconds
            .Build();
        await using (processor.ConfigureAwait(false))
        {
            var words = new List<SpokenWord>();
            await foreach (var segment in processor.ProcessAsync(samples, cancellationToken).ConfigureAwait(false))
            {
                words.AddRange(segment.Tokens
                    .Where(t => !string.IsNullOrEmpty(t.Text) && !t.Text.StartsWith("[_", StringComparison.Ordinal) && !t.Text.StartsWith("<|", StringComparison.Ordinal))
                    .Select(t => new SpokenWord(t.Text!, t.DtwTimestamp / 100.0)));
            }

            return words;
        }
    }

    public void Dispose() => _factory.Dispose();

    // The speech library needs libgomp, which Jellyfin's container does not have. Once loaded, it is found by name.
    private static void LoadOpenMp(string folder)
    {
        const string Name = "libgomp.so.1";
        if (OperatingSystem.IsLinux() && !NativeLibrary.TryLoad(Name, out _))
        {
            var architecture = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "linux-arm64" : "linux-x64";
            NativeLibrary.Load(Path.Combine(folder, "runtimes", architecture, Name));
        }
    }
}
