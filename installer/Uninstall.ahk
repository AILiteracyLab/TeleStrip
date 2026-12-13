#Requires AutoHotkey v2.0
#SingleInstance Force

/**
 * TeleStrip uninstaller. Setup copies it into the install folder, and Windows
 * runs it from Settings > Apps. It removes only the files Setup installed (the
 * list Setup wrote to install-files.txt), so a folder the user also keeps other
 * things in is never emptied.
 */

;@Ahk2Exe-SetName TeleStrip Uninstall
;@Ahk2Exe-SetDescription Removes TeleStrip
;@Ahk2Exe-SetVersion 0.5.1
;@Ahk2Exe-SetCopyright Copyright (c) 2026 Jamie Bykov-Brett
;@Ahk2Exe-SetCompanyName Bykov-Brett Enterprises
;@Ahk2Exe-SetMainIcon ..\assets\telestrip.ico

DllCall("SetThreadDpiAwarenessContext", "ptr", -4, "ptr")

global UNINSTALL_KEY := "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Telestrip"
global RUN_KEY := "HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
global InstallDir := A_ScriptDir
global SettingsDir := A_AppData "\Telestrip"
global MANIFEST := "install-files.txt"

g := Gui("-MaximizeBox -MinimizeBox", "Uninstall TeleStrip")
g.SetFont("s10", "Segoe UI")
g.BackColor := "FFFFFF"
g.SetFont("Bold s14")
g.Add("Text", "x20 y20 w420", "Uninstall TeleStrip")
g.SetFont("Norm s10 c1F2328")
g.Add("Text", "x20 y58 w420", "This removes TeleStrip from this computer, along with its shortcuts and its entry in your Windows startup list.")
g.Add("Text", "x20 y110 w420", "Your settings and last script are kept, in:")
g.Add("Edit", "x20 y132 w420 r1 ReadOnly -Wrap", SettingsDir)
cb := g.Add("Checkbox", "x20 y175 w420", "Also remove my settings and last script")
g.Add("Text", "x38 y198 w402 c666666", "Leave this off if you plan to install TeleStrip again.")
g.Add("Button", "x250 y240 w95 h30 Default", "&Uninstall").OnEvent("Click", (*) => Uninstall(g, cb.Value))
g.Add("Button", "x350 y240 w90 h30", "Cancel").OnEvent("Click", (*) => ExitApp())
g.OnEvent("Close", (*) => ExitApp())
g.OnEvent("Escape", (*) => ExitApp())
g.Show("w460 h290")

CloseTeleStrip() {
    if !ProcessExist("Telestrip.exe")
        return
    DetectHiddenWindows(true)
    for hwnd in WinGetList("ahk_exe Telestrip.exe")
        try PostMessage(0x0010, 0, 0, , "ahk_id " hwnd)  ; WM_CLOSE to the strip exits TeleStrip
    if !ProcessWaitClose("Telestrip.exe", 8)
        ProcessClose("Telestrip.exe")
    Sleep(500)
}

Uninstall(g, removeSettings) {
    g.Opt("+OwnDialogs")
    try {
        CloseTeleStrip()
        if ProcessExist("Telestrip.exe")
            throw Error("TeleStrip is still running. Quit it from the tray and try again.")

        try RegDelete(RUN_KEY, "Telestrip")
        try FileDelete(A_Programs "\TeleStrip.lnk")
        try FileDelete(A_Desktop "\TeleStrip.lnk")

        ; Files first, then the folders Setup created, deepest first. DirDelete
        ; without recursion only removes a folder that is now empty.
        ; --- remove installed files (scripts\test-uninstall-files.sh runs this block on a copy) ---
        dirs := []
        list := InstallDir "\" MANIFEST
        if FileExist(list) {
            loop parse FileRead(list), "`n", "`r" {
                rel := RegExReplace(Trim(A_LoopField), "^\./")
                if rel = ""
                    continue
                path := InstallDir "\" StrReplace(RTrim(rel, "/"), "/", "\")
                if SubStr(rel, -1) = "/"
                    dirs.Push(path)
                else
                    try FileDelete(path)
            }
            try FileDelete(list)
        }
        loop dirs.Length {
            try DirDelete(dirs[dirs.Length - A_Index + 1], false)
        }
        ; --- end remove installed files ---

        if removeSettings && DirExist(SettingsDir)
            DirDelete(SettingsDir, true)

        try RegDeleteKey(UNINSTALL_KEY)
    } catch as e {
        MsgBox("TeleStrip could not be fully removed:`n`n" e.Message, "Uninstall TeleStrip", "IconX")
        return
    }

    ; This file is still running, so a short-lived cmd removes it, then the
    ; folder. rmdir without /s only removes a folder that is now empty.
    cmd := 'ping -n 3 127.0.0.1 >nul & del /f /q "' A_ScriptFullPath '" & rmdir "' InstallDir '"'
    if A_IsCompiled
        Run(A_ComSpec ' /c "' cmd '"', A_Temp, "Hide")

    MsgBox("TeleStrip has been removed.", "Uninstall TeleStrip", "Iconi")
    ExitApp()
}
