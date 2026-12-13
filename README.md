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

## Dev loop (edit on Linux or macOS, build and run on a Windows PC over ssh)

```bash
scripts/dev-win.sh setup            # once: register the two interactive-session tasks
scripts/dev-win.sh sync && scripts/dev-win.sh build
scripts/dev-win.sh run [--show-in-capture] [--play] [script.txt]
scripts/dev-win.sh shot <name>      # top-centre band only -> shots/<name>.png
scripts/dev-win.sh stop
scripts/dev-win.sh task steps.ps1   # run test steps inside the desktop session
```

Apps started straight from ssh land in a hidden window station, so `run` and `shot`
go through scheduled tasks that run inside the logged-on desktop session.
