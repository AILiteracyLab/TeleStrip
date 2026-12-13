# Telestrip

A teleprompter strip for Windows that sits right under your webcam, follows your voice,
and stays hidden from screen share, recordings and screenshots.

## Getting your words in

- **PowerPoint notes, live:** with "Follow PowerPoint notes" on (the default), open your deck in
  PowerPoint. The strip loads every slide's speaker notes and jumps with the slide you're showing or
  editing. Telestrip only reads: it never starts PowerPoint or changes a deck.
- **Paste:** copy your script anywhere, press **Ctrl+Alt+P**.
- **Drop or open a file:** drag a `.pptx`, `.docx`, `.txt` or `.md` onto the strip, or use
  "Open script file…" in the tray menu. Doing either turns PowerPoint following off.

## Shortcuts (work from any app)

| Keys | Does |
|---|---|
| Ctrl+Alt+Space | Start / stop listening |
| Ctrl+Alt+P | Paste the clipboard as the script |
| Ctrl+Alt+T | Show / hide the strip |
| Ctrl+Alt+PgUp / PgDn | Back / forward a sentence |

The tray icon (by the clock) has everything else. Settings live in `%APPDATA%\Telestrip`.

## Installer

Same design and behaviour as the other AI Literacy Lab installers (Popper, AI Text Tools, Simple
Transcriber, Terminal Talk): AutoHotkey v2 `installer/Setup.ahk` + `installer/Uninstall.ahk`, four
steps, per-user install to `%LOCALAPPDATA%\Programs\Telestrip`, no admin rights, `/upgrade` mode.

On the Windows PC (needs AutoHotkey v2 and the .NET 8 SDK):

```bat
scripts\build-all.bat        :: self-contained publish + speech model + licences -> build\Telestrip.zip,
                             :: then build-installer.bat -> build\Telestrip-Setup.exe and build\Uninstall.exe
```

The app ships as one zip inside Setup (about 470 files); Setup records what it unpacked in
`install-files.txt`, and Uninstall removes exactly those files and nothing else.
`scripts/test-uninstall-files.sh` checks that removal on a copy of the installed folder.

## Updates

Like Popper, Telestrip checks this repo's latest GitHub release once a week, a minute after it
starts (installed copies only; "Check for updates every week" in the tray turns it off), and
"Check for updates" in the tray checks now. A newer version adds "Install Telestrip x.y.z" to the
tray. Installing downloads that release's `Telestrip-Setup.exe`, checks it against the SHA-256
GitHub publishes for it, and runs it with `/upgrade`, which closes Telestrip, replaces its files in
place and opens it again. Settings and the last script are kept.

To publish an update: bump `<Version>` in `src/Telestrip/Telestrip.csproj` and `APP_VERSION` in
`installer/Setup.ahk`, run `scripts\build-all.bat`, then create a GitHub release tagged with the
version (for example `0.5.0`) and attach `build\Telestrip-Setup.exe`.

## Dev loop (edit on Linux or macOS, build and run on a Windows PC over ssh)

```bash
export TELESTRIP_WIN_HOST=my-windows-pc   # the ssh name of the Windows PC
scripts/dev-win.sh setup            # once: register the two interactive-session tasks
scripts/dev-win.sh sync && scripts/dev-win.sh build
scripts/dev-win.sh run [--show-in-capture] [--play] [script.txt]
scripts/dev-win.sh shot <name>      # top-centre band only -> shots/<name>.png
scripts/dev-win.sh stop
scripts/dev-win.sh task steps.ps1   # run test steps inside the desktop session
```

Apps started straight from ssh land in a hidden window station, so `run` and `shot`
go through scheduled tasks that run inside the logged-on desktop session.

## Licence

CC BY-NC-ND 4.0 (Creative Commons Attribution-NonCommercial-NoDerivatives). See [LICENSE](LICENSE).

Third-party parts (Vosk and its English model, NAudio, the .NET runtime) keep their own licences:
see [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt).

## Developer

(c) 2026 Jamie Bykov-Brett - [Bykov-Brett Enterprises](https://bykovbrett.net/)
