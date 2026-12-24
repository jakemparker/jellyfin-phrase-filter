# Phrase Filter for Jellyfin

A Jellyfin server plugin that silences chosen phrases for chosen profiles while they watch. Other profiles hear the
original, and movie files are never edited or copied.

**Status: early development, not ready to install.** Muting works in tests against Jellyfin 12.4, but the safeguards
below are not built yet.

## How it works

1. When a filtered profile plays a movie, the plugin reads the movie's English subtitles and finds the phrases.
2. If there are any, Jellyfin is told to stream the movie instead of sending the original file.
3. The plugin adds the silent moments to the audio of that stream. The plugin itself does not change the picture.

Movies without a match play as they normally would.

## What works now

- Every common spelling of "God damn", including "goddammit", "God-damned", "G-d d*mn" and a phrase split across two
  subtitle entries. Other phrases can be added.
- Muting for selected profiles only, including after skipping ahead.
- If the audio of a stream with a match cannot be muted, the stream fails instead of playing.

## Not built yet

- Muting only the phrase. For now the whole subtitle entry is silent.
- Hiding movies that have no usable subtitles. For now they play unmuted.
- Blocking apps that ignore the server's answer and open the original file.
- Removing the phrase from on-screen subtitles.
- A settings page, and an install link for Jellyfin's plugin catalog.

The plugin relies on subtitles, so it misses anything they leave out or time wrongly.

## Development

Needs the .NET 10 SDK. The end-to-end test also needs Python 3, `ffmpeg` and an unpacked Jellyfin 12.4 server.

```bash
dotnet test
python3 tests/integration/run.py --jellyfin <folder with the jellyfin program> \
  --plugin src/Jellyfin.Plugin.PhraseFilter/bin/Debug/net10.0/Jellyfin.Plugin.PhraseFilter.dll
```

## License

[GPL-3.0](LICENSE), like Jellyfin.
