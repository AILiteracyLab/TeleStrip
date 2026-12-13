# Runs the test steps staged in .dev\steps.ps1 inside the desktop session; output to .dev\steps.out.
$dev = Join-Path $env:USERPROFILE 'telestrip\.dev'
try { & "$dev\steps.ps1" *> "$dev\steps.out" } catch { $_ | Out-String | Add-Content "$dev\steps.out" }
Set-Content "$dev\steps.done" (Get-Date -Format o)
