#Requires AutoHotkey v2.0
; Test driver: full uninstall, then a fresh install through the wizard, clicking buttons by their text.
SetTitleMatchMode(3)
global Dev := EnvGet("USERPROFILE") "\telestrip\.dev"
global InstallDir := EnvGet("LOCALAPPDATA") "\Programs\Telestrip"
global Setup := EnvGet("USERPROFILE") "\telestrip\build\Telestrip-Setup.exe"

Log(msg) => FileAppend(FormatTime(, "HH:mm:ss") " " msg "`n", Dev "\driver.log")
Shot(title, name) => RunWait('powershell -NoProfile -ExecutionPolicy Bypass -File "' EnvGet("USERPROFILE") '\telestrip\scripts\win\shot-window.ps1" "' title '" ' name, , "Hide")
Fail(msg) {
    Log("FAIL " msg)
    ExitApp(1)
}

; ---- uninstall ----
Run('"' InstallDir '\Uninstall.exe"')
if !WinWait("Uninstall Telestrip", , 15)
    Fail("uninstall window did not open")
Sleep(800)
Shot("Uninstall Telestrip", "u1-uninstall")
ControlClick("&Uninstall", "Uninstall Telestrip")
if !WinWait("Uninstall Telestrip", "has been removed", 30)
    Fail("no 'removed' message")
Log("uninstall: removed message shown")
ControlClick("OK", "Uninstall Telestrip", "has been removed")
Sleep(6000)
Log("after uninstall: folder=" (DirExist(InstallDir) ? "STILL THERE" : "gone") " running=" (ProcessExist("Telestrip.exe") ? "YES" : "no"))

; ---- install ----
Run('"' Setup '"')
if !WinWait("Telestrip Setup", , 20)
    Fail("setup window did not open")
Sleep(800)
Shot("Telestrip Setup", "s1-welcome")
Log("next enabled before accepting: " ControlGetEnabled("&Next >", "Telestrip Setup"))
ControlClick("I accept the licence and these notices", "Telestrip Setup")
Sleep(400)
Log("next enabled after accepting: " ControlGetEnabled("&Next >", "Telestrip Setup"))
ControlClick("&Next >", "Telestrip Setup")
Sleep(600)
Shot("Telestrip Setup", "s2-location")
ControlClick("&Next >", "Telestrip Setup")
Sleep(600)
Shot("Telestrip Setup", "s3-options")
ControlClick("&Install", "Telestrip Setup")
finished := false
loop 180 {
    try {
        if ControlGetEnabled("&Finish", "Telestrip Setup") {
            finished := true
            break
        }
    }
    Sleep(1000)
}
if !finished
    Fail("install did not finish")
Sleep(500)
Shot("Telestrip Setup", "s4-done")
ControlClick("&Finish", "Telestrip Setup")
Sleep(4000)
Log("after install: running=" (ProcessExist("Telestrip.exe") ? "yes" : "NO"))
ExitApp(0)
