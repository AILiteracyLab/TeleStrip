#!/usr/bin/env bash
# Runs Uninstall.ahk's real file-removal block against a COPY of the installed folder on the Windows PC,
# with an extra user file that must survive. Never touches the live install, registry or shortcuts.
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
WIN_HOST="${TELESTRIP_WIN_HOST:?set TELESTRIP_WIN_HOST to the ssh name of your Windows PC}"
block=$(awk '/--- remove installed files/{f=1;next} /--- end remove installed files/{f=0} f' "$REPO/installer/Uninstall.ahk")
harness=$(cat <<AHK
#Requires AutoHotkey v2.0
InstallDir := EnvGet("TEMP") "\\ts-uninstall-test\\Telestrip"
MANIFEST := "install-files.txt"
$block
left := 0
loop files InstallDir "\\*.*", "R"
    left += 1
FileAppend("kept: " (FileExist(InstallDir "\\keep-me.txt") ? "yes" : "NO") "  files left: " left "  models dir left: " (DirExist(InstallDir "\\models") ? "YES" : "no") "\`n", EnvGet("TEMP") "\\ts-uninstall-test\\result.txt")
AHK
)
printf '%s' "$harness" | ssh "$WIN_HOST" 'powershell -NoProfile -Command "$t=\"$env:TEMP\ts-uninstall-test\"; Remove-Item $t -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $t | Out-Null; [IO.File]::WriteAllText(\"$t\harness.ahk\", [Console]::In.ReadToEnd()); Copy-Item \"$env:LOCALAPPDATA\Programs\Telestrip\" \"$t\Telestrip\" -Recurse; Set-Content \"$t\Telestrip\keep-me.txt\" mine; \"copied: $((Get-ChildItem $t\Telestrip -Recurse -File).Count) files\"; & \"C:\Program Files\AutoHotkey\v2\AutoHotkey64.exe\" /ErrorStdOut \"$t\harness.ahk\" | Out-Null; Get-Content \"$t\result.txt\"; Remove-Item $t -Recurse -Force"'
