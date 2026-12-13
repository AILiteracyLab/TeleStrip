# Registers the two dev tasks that run INSIDE the logged-on desktop session.
# A process started straight from ssh lives in a hidden window station: no window, no real screen.
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:USERPROFILE 'telestrip'
$user = (whoami)
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
foreach ($t in @(@{n='Telestrip dev run'; f='run.ps1'}, @{n='Telestrip dev shot'; f='shot.ps1'}, @{n='Telestrip dev task'; f='task.ps1'})) {
    # conhost --headless: on Windows 11 a plain powershell task opens a visible Windows Terminal window.
    $action = New-ScheduledTaskAction -Execute 'conhost.exe' `
        -Argument "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$root\scripts\win\$($t.f)`""
    Register-ScheduledTask -TaskName $t.n -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    "registered: $($t.n) as $user"
}
