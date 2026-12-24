# Phrase Filter for Jellyfin

A Jellyfin server plugin that silences chosen phrases for chosen profiles while they watch. Other profiles hear the
original, and movie files are never edited or copied.

**Status: early development, not ready to install.** Muting works in tests against Jellyfin 12.4, but the safeguards
below are not built yet.

## How it works

1. When a filtered profile plays a movie, the plugin reads the movie's English subtitles and finds the phrases.
2. If there are any, Jellyfin is told to stream the movie instead of sending the original file.
3. The plugin adds the silent moments to the audio of that stream. The plugin itself does not change the picture.
4. Overnight, the plugin listens to the lines it found and works out exactly when the phrase is spoken. After that only
   the phrase is silent. Until then, and wherever it cannot be sure, the whole subtitle entry is silent.

Listening happens on the server. No audio is sent anywhere.

Movies without a match play as they normally would.

## What works now

- Every common spelling of "God damn", including "goddammit", "God-damned", "G-d d*mn" and a phrase split across two
  subtitle entries. Other phrases can be added.
- Muting for selected profiles only, including after skipping ahead.
- Muting only the phrase, about a second instead of the whole line, once the overnight job has run.
- If the audio of a stream with a match cannot be muted, the stream fails instead of playing.

## Not built yet

- Hiding movies that have no usable subtitles. For now they play unmuted.
- Blocking apps that ignore the server's answer and open the original file.
- Removing the phrase from on-screen subtitles.
- A settings page, and an install link for Jellyfin's plugin catalog.

The plugin relies on subtitles, so it misses anything they leave out or time wrongly.

## Speech recognition

The overnight job uses [Whisper.net](https://github.com/sandrohanea/whisper.net) and the `ggml-small.en.bin` model
(488 MB) from [whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp). The model is not included. Put it in the
`phrase-filter` folder inside Jellyfin's data folder, or set `SpeechModelPath`.

The job runs at 3 a.m. and can be started from Scheduled Tasks in the dashboard. It uses close to 1 GB of memory while it
runs. Intel and AMD processors need AVX2, which most have had since about 2013. Without the model or AVX2, the plugin still
works but mutes whole lines.

The complete plugin folder is the `plugin` artifact of the Test workflow. It includes `libgomp` from Debian (GPL-3.0 with
the GCC Runtime Library Exception), which Jellyfin's container does not have.

## Development

Needs the .NET 10 SDK. The end-to-end test also needs Python 3, `ffmpeg` and an unpacked Jellyfin 12.4 server.

```bash
dotnet test    # also puts the plugin in artifacts/PhraseFilter
python3 tests/integration/run.py --jellyfin <folder with the jellyfin program> \
  --plugin artifacts/PhraseFilter --model <path to ggml-small.en.bin>
```

## License

[GPL-3.0](LICENSE), like Jellyfin.
