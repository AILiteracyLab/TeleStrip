#!/usr/bin/env bash
# Dev loop against a Windows PC over ssh (set TELESTRIP_WIN_HOST): sync | build | run [args] | stop | shot <name> | setup
set -euo pipefail
REPO="$(cd "$(dirname "$0")/.." && pwd)"
WIN_HOST="${TELESTRIP_WIN_HOST:?set TELESTRIP_WIN_HOST to the ssh name of your Windows PC}"
WIN='%USERPROFILE%\telestrip'
PS='powershell -NoProfile -ExecutionPolicy Bypass -Command'
b64() { printf '%s' "$1" | base64 -w0; }
put_text() {  # put_text <relative windows path> <text>
  ssh "$WIN_HOST" "$PS \"New-Item -ItemType Directory -Force -Path (Split-Path \\\"\$env:USERPROFILE\\telestrip\\$1\\\") | Out-Null; [IO.File]::WriteAllText(\\\"\$env:USERPROFILE\\telestrip\\$1\\\", [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('$(b64 "$2")')))\""
}
cmd="${1:-}"; shift || true
case "$cmd" in
  sync)
    dirs=(); for d in src scripts tests assets installer nuget.config THIRD_PARTY_NOTICES.txt LICENSE; do [ -e "$REPO/$d" ] && dirs+=("$d"); done
    tar -C "$REPO" --exclude=bin --exclude=obj -czf - "${dirs[@]}" \
      | ssh "$WIN_HOST" "(if not exist \"$WIN\" mkdir \"$WIN\") & tar -xzf - -C \"$WIN\"" ;;
  build)
    ssh "$WIN_HOST" "set DOTNET_CLI_TELEMETRY_OPTOUT=1&& cd /d \"$WIN\" && dotnet build src\\Telestrip\\Telestrip.csproj -nologo -v q -clp:NoSummary" ;;
  setup)
    ssh "$WIN_HOST" "powershell -NoProfile -ExecutionPolicy Bypass -File \"$WIN\\scripts\\win\\setup-tasks.ps1\"" ;;
  run)
    put_text '.dev\run-args.txt' "$*"
    ssh "$WIN_HOST" 'schtasks /Run /TN "Telestrip dev run"' >/dev/null
    sleep 3
    ssh "$WIN_HOST" "$PS \"@(Get-Process Telestrip -ErrorAction SilentlyContinue).Count\"" | tr -d '\r' | sed 's/^/running instances: /' ;;
  stop)
    ssh "$WIN_HOST" 'taskkill /IM Telestrip.exe /F >nul 2>&1 & exit 0' ;;
  shot)
    name="${1:?shot needs a name}"; mkdir -p "$REPO/shots"
    put_text '.dev\shot-name.txt' "$name"
    ssh "$WIN_HOST" "del /q \"$WIN\\.dev\\$name.png\" 2>nul & schtasks /Run /TN \"Telestrip dev shot\"" >/dev/null
    for _ in $(seq 1 20); do
      if ssh "$WIN_HOST" "if exist \"$WIN\\.dev\\$name.png\" (exit 0) else (exit 1)"; then break; fi; sleep 1
    done
    ssh "$WIN_HOST" "$PS \"[Convert]::ToBase64String([IO.File]::ReadAllBytes(\\\"\$env:USERPROFILE\\telestrip\\.dev\\$name.png\\\"))\"" \
      | tr -d '\r\n' | base64 -d > "$REPO/shots/$name.png"
    ssh "$WIN_HOST" "type \"$WIN\\.dev\\$name.txt\""; echo; echo "saved $REPO/shots/$name.png" ;;
  task)  # task <local steps.ps1>: run it in the desktop session, wait, print its output
    steps="${1:?task needs a .ps1 file}"
    put_text '.dev\steps.ps1' "$(cat "$steps")"
    ssh "$WIN_HOST" "del /q \"$WIN\\.dev\\steps.done\" \"$WIN\\.dev\\steps.out\" 2>nul & schtasks /Run /TN \"Telestrip dev task\"" >/dev/null
    for _ in $(seq 1 240); do
      if ssh "$WIN_HOST" "if exist \"$WIN\\.dev\\steps.done\" (exit 0) else (exit 1)"; then break; fi; sleep 1
    done
    ssh "$WIN_HOST" "type \"$WIN\\.dev\\steps.out\" 2>nul" ;;
  *) echo "usage: $0 sync|build|setup|run [args]|stop|shot <name>|task <steps.ps1>" >&2; exit 2 ;;
esac
