#!/usr/bin/env python3
"""End-to-end check against a real Jellyfin server.

Starts a throwaway server with the plugin, creates a filtered and an unfiltered profile, plays two
generated movies as each of them, and listens for where the sound stops.

    python3 tests/integration/run.py --jellyfin <folder with the jellyfin program> --plugin <plugin dll>
"""
import argparse, hashlib, json, os, re, secrets, shutil, subprocess, sys, tempfile, time, urllib.error, urllib.request
from pathlib import Path

PORT = 18096
BASE = f"http://127.0.0.1:{PORT}"
PLUGIN_ID = "5c0a4b1e-7a53-4d0e-9a53-2f3d5b6f8e21"
SRT = """1
00:00:05,000 --> 00:00:07,000
Hello there.

2
00:00:20,000 --> 00:00:23,000
Well, God damn it, Bill.

3
00:01:10,000 --> 00:01:11,000
Oh, God

4
00:01:11,500 --> 00:01:13,000
damn you.

5
00:01:40,000 --> 00:01:42,000
That was a good damn day.
"""
EXPECTED = [(19.85, 23.15), (69.85, 73.15)]
# Claims to play the sample files as they are, so an unfiltered profile gets the original file.
DEVICE = {
    "MaxStreamingBitrate": 120000000,
    "DirectPlayProfiles": [{"Container": "mkv,mp4", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac"}],
    "TranscodingProfiles": [{"Container": "ts", "Type": "Video", "VideoCodec": "h264", "AudioCodec": "aac",
                             "Protocol": "hls", "Context": "Streaming", "MaxAudioChannels": "2"}],
    "CodecProfiles": [], "ContainerProfiles": [], "SubtitleProfiles": [{"Format": "srt", "Method": "External"}],
}
failures = []


def check(name, ok, detail=""):
    print(f"{'PASS' if ok else 'FAIL'}  {name}" + (f"  ({detail})" if detail else ""))
    if not ok:
        failures.append(name)


def call(method, path, body=None, token=None, device="setup"):
    auth = f'MediaBrowser Client="Test", Device="{device}", DeviceId="{device}", Version="1"'
    if token:
        auth += f', Token="{token}"'
    request = urllib.request.Request(BASE + path, method=method, headers={"Authorization": auth, "Content-Type": "application/json"},
                                     data=None if body is None else json.dumps(body).encode())
    with urllib.request.urlopen(request, timeout=30) as response:
        data = response.read()
    return json.loads(data) if data and "json" in response.headers.get("Content-Type", "") else data


def wait_for(what, probe, seconds=60):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            result = probe()
            if result:
                return result
        except (urllib.error.URLError, ConnectionError, TimeoutError):
            pass
        time.sleep(0.3)
    raise SystemExit(f"Timed out waiting for {what}")


def silences(url, seek=0):
    """Returns the silent stretches in movie time, or None if the stream does not play."""
    command = ["ffmpeg", "-hide_banner", "-nostdin"] + (["-ss", str(seek)] if seek else [])
    command += ["-i", url, "-vn", "-af", "silencedetect=noise=-50dB:d=0.2", "-f", "null", "-"]
    result = subprocess.run(command, capture_output=True, text=True, timeout=90)
    if result.returncode != 0:
        return None
    starts = [float(x) + seek for x in re.findall(r"silence_start: (-?[\d.]+)", result.stderr)]
    ends = [float(x) + seek for x in re.findall(r"silence_end: ([\d.]+)", result.stderr)]
    return list(zip(starts, ends))


def close(found, expected, tolerance=0.12):
    return found is not None and len(found) == len(expected) and all(
        abs(a - c) <= tolerance and abs(b - d) <= tolerance for (a, b), (c, d) in zip(found, expected))


def make_media(root):
    files = {}
    for name in ("Phrase Movie (2001)", "Clean Movie (2002)"):
        folder = root / name
        folder.mkdir(parents=True)
        files[name.split(" (")[0]] = folder / f"{name}.mkv"
    phrase, clean = files.values()
    subprocess.run(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "testsrc=size=640x360:rate=24:duration=120", "-f", "lavfi", "-i",
                    "sine=frequency=440:duration=120", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-g", "48",
                    "-c:a", "aac", "-ac", "2", str(phrase)], check=True)
    shutil.copy(phrase, clean)
    # The phrase at 20s is only in the second, shorter subtitle file.
    phrase.with_suffix(".en.srt").write_text(SRT.replace("God damn it", "Gosh darn it"))
    phrase.with_suffix(".en.sdh.srt").write_text("\n\n".join(SRT.split("\n\n")[1:2]) + "\n")
    clean.with_suffix(".en.srt").write_text(SRT.split("\n\n")[0] + "\n")
    # An unlabelled file in another language must not hide the English subtitles inside the movie.
    folder = root / "Foreign Movie (2003)"
    folder.mkdir()
    foreign = folder / "Foreign Movie (2003).mkv"
    subprocess.run(["ffmpeg", "-v", "error", "-i", str(phrase), "-i", "-", "-map", "0", "-map", "1", "-c", "copy", "-c:s", "srt",
                    "-metadata:s:s:0", "language=eng", str(foreign)], input=SRT, text=True, check=True)
    foreign.with_suffix(".srt").write_text("1\n00:00:20,000 --> 00:00:23,000\nMaldita sea, Bill.\n")
    files["Foreign Movie"] = foreign
    return files


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--jellyfin", type=Path, required=True)
    parser.add_argument("--plugin", type=Path, required=True)
    parser.add_argument("--keep", action="store_true", help="keep the test folder and print where it is")
    options = parser.parse_args()

    work = Path(tempfile.mkdtemp(prefix="phrase-filter-")).resolve()
    files = make_media(work / "movies")
    before = {p: hashlib.sha256(p.read_bytes()).hexdigest() for p in files.values()}
    data = work / "data"
    (data / "config").mkdir(parents=True)
    (data / "config" / "network.xml").write_text(
        f"<NetworkConfiguration><InternalHttpPort>{PORT}</InternalHttpPort><PublicHttpPort>{PORT}</PublicHttpPort>"
        "<LocalNetworkAddresses><string>127.0.0.1</string></LocalNetworkAddresses><AutoDiscovery>false</AutoDiscovery></NetworkConfiguration>")
    (data / "plugins" / "PhraseFilter").mkdir(parents=True)
    shutil.copy(options.plugin, data / "plugins" / "PhraseFilter")

    log = open(work / "server.log", "w")
    server = subprocess.Popen(
        [str(options.jellyfin / "jellyfin"), "--datadir", str(data), "--configdir", str(data / "config"), "--cachedir", str(work / "cache"),
         "--logdir", str(data / "log"), "--ffmpeg", shutil.which("ffmpeg"), "--webdir", str(options.jellyfin / "jellyfin-web")],
        stdout=log, stderr=subprocess.STDOUT)
    try:
        def running():
            if server.poll() is not None:
                raise SystemExit("Jellyfin stopped:\n" + (work / "server.log").read_text()[-4000:])
            answer = call("GET", "/System/Info/Public")
            return answer if isinstance(answer, dict) and "Version" in answer else None  # a holding page answers first

        info = wait_for("Jellyfin to start", running)
        wait_for("the setup page", lambda: call("GET", "/Startup/User"))
        password = secrets.token_urlsafe(16)
        call("POST", "/Startup/User", {"Name": "admin", "Password": password})
        call("POST", "/Startup/Complete")
        admin = call("POST", "/Users/AuthenticateByName", {"Username": "admin", "Pw": password})["AccessToken"]

        plugin = next((p for p in call("GET", "/Plugins", token=admin) if p["Id"].replace("-", "") == PLUGIN_ID.replace("-", "")), None)
        check(f"plugin loads in Jellyfin {info['Version']}", bool(plugin) and plugin["Status"] == "Active", str(plugin and plugin["Status"]))

        users = {}
        for name in ("filtered", "other"):
            user = call("POST", "/Users/New", {"Name": name, "Password": password}, admin)
            session = call("POST", "/Users/AuthenticateByName", {"Username": name, "Pw": password}, device=name)
            users[name] = (user["Id"], session["AccessToken"])
        call("POST", f"/Plugins/{PLUGIN_ID}/Configuration",
             {"FilteredUserIds": [users["filtered"][0]], "MuteGodDamn": True, "ExtraPhrases": [], "PaddingMs": 150}, admin)

        call("POST", "/Library/VirtualFolders?name=Movies&collectionType=movies&refreshLibrary=true", {"LibraryOptions": {
            "PathInfos": [{"Path": str(work / "movies")}],
            "TypeOptions": [{"Type": "Movie", "MetadataFetchers": [], "ImageFetchers": []}]}}, admin)

        def scanned():
            items = call("GET", "/Items?recursive=true&includeItemTypes=Movie&fields=MediaStreams", token=admin)["Items"]
            ready = [i for i in items if any(s["Type"] == "Subtitle" for s in i.get("MediaStreams", []))]
            return {i["Name"].split(" (")[0]: i["Id"] for i in ready} if len(ready) == len(files) else None

        movies = wait_for("the library scan", scanned)

        sessions = {}

        def play(user, movie, **extra):
            user_id, token = users[user]
            body = {"UserId": user_id, "DeviceProfile": DEVICE, "EnableDirectPlay": True, "EnableTranscoding": True, **extra}
            answer = call("POST", f"/Items/{movies[movie]}/PlaybackInfo", body, token, device=user)
            sessions[user] = answer["PlaySessionId"]
            return answer["MediaSources"][0]

        def stop(user):
            call("DELETE", f"/Videos/ActiveEncodings?deviceId={user}&playSessionId={sessions[user]}", token=users[user][1], device=user)

        source = play("filtered", "Phrase Movie")
        url = source.get("TranscodingUrl") or ""
        check("filtered profile is not given the original file", not source["SupportsDirectPlay"] and not source["SupportsDirectStream"] and bool(url))
        found = silences(BASE + url)
        check("filtered profile: only the phrases are silent", close(found, EXPECTED), str(found))
        stop("filtered")

        found = silences(BASE + play("filtered", "Phrase Movie")["TranscodingUrl"], seek=60)
        check("filtered profile: still right after skipping ahead", close(found, EXPECTED[1:]), str(found))
        stop("filtered")

        sneaky = re.sub(r"(?i)&allowAudioStreamCopy=false", "", play("filtered", "Phrase Movie")["TranscodingUrl"])
        check("filtered profile: refuses to play rather than play unmuted", silences(BASE + sneaky) is None)
        stop("filtered")

        source = play("filtered", "Foreign Movie")
        check("filtered profile: built-in English subtitles are used despite an unlabelled file", not source["SupportsDirectPlay"])

        source = play("filtered", "Clean Movie")
        check("filtered profile: movie without the phrase plays as the original file", source["SupportsDirectPlay"])

        subtitle = files["Clean Movie"].with_suffix(".en.srt")
        subtitle.rename(subtitle.with_suffix(".gone"))
        try:
            play("filtered", "Clean Movie")
            refused = False
        except urllib.error.HTTPError:
            refused = True
        check("filtered profile: unreadable subtitles stop playback", refused)

        source = play("other", "Phrase Movie")
        check("other profile: plays the original file", source["SupportsDirectPlay"])
        source = play("other", "Phrase Movie", EnableDirectPlay=False, AllowAudioStreamCopy=False)
        found = silences(BASE + source["TranscodingUrl"])
        check("other profile: nothing is muted even when converted", found == [], str(found))
        stop("other")

        commands = [json_line for p in (data / "log").glob("FFmpeg*.log") for json_line in p.read_text(errors="replace").splitlines() if "-codec:v:0" in json_line]
        muted = [c for c in commands if "volume=0:enable" in c]
        check("picture is copied, not converted, while muting", bool(muted) and all("-codec:v:0 copy" in c for c in muted), f"{len(muted)} streams")
        after = {p: hashlib.sha256(p.read_bytes()).hexdigest() for p in files.values()}
        check("movie files are unchanged", before == after)
    finally:
        server.terminate()
        try:
            server.wait(20)
        except subprocess.TimeoutExpired:
            server.kill()
        log.close()
        if options.keep or failures or sys.exc_info()[0]:
            print("Kept", work)
        else:
            shutil.rmtree(work)
    sys.exit(1 if failures else 0)


if __name__ == "__main__":
    main()
