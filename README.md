# Telestrip

A teleprompter strip for Windows that sits right under your webcam, follows your voice,
and stays hidden from screen share, recordings and screenshots.

## Dev loop (edit on Linux or macOS, build and run on a Windows PC over ssh)

```bash
scripts/dev-win.sh setup            # once: register the two interactive-session tasks
scripts/dev-win.sh sync && scripts/dev-win.sh build
scripts/dev-win.sh run [--show-in-capture] [--play] [script.txt]
scripts/dev-win.sh shot <name>      # top-centre band only -> shots/<name>.png
scripts/dev-win.sh stop
```

Apps started straight from ssh land in a hidden window station, so `run` and `shot`
go through scheduled tasks that run inside the logged-on desktop session.
