# Changelog

## [0.5.1] - 2026-12-13

### Changed
- The app shows its name as TeleStrip: the tray and its menu, dialogs, the installer, the Windows apps list, the Start menu and the Setup file (`TeleStrip-Setup.exe`). The program file, install folder, settings folder and registry entries keep the name Telestrip, so 0.5.0 upgrades in place
- Setup replaces the old `Telestrip.lnk` shortcuts so they take the new spelling

## [0.5.0] - 2026-12-13

### Added
- Updates from GitHub releases, the same way as Popper: a weekly check a minute after start (can be turned off in the tray), "Check for updates" in the tray, and an "Install TeleStrip x.y.z" tray item when a new version is out
- Installing an update downloads the release's Setup, checks it against the SHA-256 GitHub publishes for it, refuses a file that does not match, and runs it with `/upgrade`, which keeps your choices and reopens the app
- The installer's notice explains the weekly check

### Fixed
- Download links are accepted in any letter case, so the repo rename to TeleStrip does not break updates

## [0.4.1] - 2026-12-13

First public release.

### Added
- Strip under the webcam, docked top centre, hidden from screen sharing, recordings and screenshots through Windows' capture exclusion
- Follows your voice offline with Vosk and its small English model: the strip moves on when all but the last word of a sentence is heard, never slides back on its own, and catches up when you skip ahead
- Live PowerPoint link: shows the speaker notes of the current slide, in the slide show or the editing view, without changing the deck
- Paste a script (Ctrl+Alt+P), drop a file on the strip, or open a .txt, .md, .docx or .pptx (speaker notes, in slide order)
- Global shortcuts: Ctrl+Alt+T show or hide, Ctrl+Alt+Space listen, Ctrl+Alt+PgUp / PgDn move a sentence
- Tray menu, one copy at a time, settings and last script kept in `%APPDATA%\Telestrip`
- Installer: one Setup file, per-user, no administrator rights, in the wizard style of the other AI Literacy Lab apps; start with Windows on by default; `/upgrade` mode
- Uninstaller in Settings > Apps that removes only the files Setup installed, and keeps settings unless asked
- `scripts\build-all.bat` and `scripts\build-installer.bat`
- Licensed CC BY-NC-ND 4.0, with third-party notices for Vosk, NAudio and the .NET runtime
