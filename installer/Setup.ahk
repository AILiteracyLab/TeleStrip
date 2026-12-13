#Requires AutoHotkey v2.0
#SingleInstance Force

/**
 * TeleStrip Setup. Same design and behaviour as the other AI Literacy Lab
 * installers (Popper, AI Text Tools, Simple Transcriber, Terminal Talk).
 * One file: the app (a self-contained .NET build, as build\Telestrip.zip), the
 * uninstaller and the icon are packed inside it with FileInstall. Installs for
 * the current user only, so it needs no administrator rights.
 *
 * Build with scripts\build-all.bat.
 */

;@Ahk2Exe-SetName TeleStrip Setup
;@Ahk2Exe-SetDescription TeleStrip Setup
;@Ahk2Exe-SetVersion 0.5.1
;@Ahk2Exe-SetCopyright Copyright (c) 2026 Jamie Bykov-Brett
;@Ahk2Exe-SetCompanyName Bykov-Brett Enterprises
;@Ahk2Exe-SetMainIcon ..\assets\telestrip.ico

DllCall("SetThreadDpiAwarenessContext", "ptr", -4, "ptr")

global APP_NAME := "TeleStrip"
global APP_VERSION := "0.5.1"
global PUBLISHER := "Jamie Bykov-Brett"
global UNINSTALL_KEY := "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Telestrip"
global RUN_KEY := "HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
global MANIFEST := "install-files.txt"
global ACCENT := "2563EB"

global InstallPath := DefaultInstallPath()
global MainGui := ""
global Steps := Map(1, [], 2, [], 3, [], 4, [])
global CurrentStep := 1
global InstallDone := false
global ExePath := ""
global Opts := {startup: true, startMenu: true, desktop: false, launch: true}

; "TeleStrip-Setup.exe /upgrade": no wizard, keep the existing choices, then open TeleStrip again.
global Upgrading := false
for arg in A_Args
    if RegExMatch(arg, "i)^[/-]{1,2}upgrade$")
        Upgrading := true

if Upgrading
    RunUpgrade()
else
    BuildGui()

RunUpgrade() {
    global MainGui, Opts
    Opts := {
        startup: RegValueExists(RUN_KEY, "Telestrip"),
        startMenu: FileExist(A_Programs "\TeleStrip.lnk") != "",
        desktop: FileExist(A_Desktop "\TeleStrip.lnk") != "",
        launch: true
    }
    MainGui := Gui("-MaximizeBox -MinimizeBox", "Updating " APP_NAME)
    MainGui.SetFont("s10 c1F2328", "Segoe UI")
    MainGui.BackColor := "FFFFFF"
    MainGui.SetFont("Bold s12")
    MainGui.Add("Text", "x20 y18 w360", "Updating TeleStrip to " APP_VERSION)
    MainGui.SetFont("Norm s10")
    MainGui.Add("Text", "x20 y50 w360 h40 vStatus", "Starting...")
    MainGui.Add("Progress", "x20 y95 w360 h18 vBar c" ACCENT, 0)
    MainGui.Add("Button", "x300 y125 w80 h28 Hidden vCancelBtn", "Close").OnEvent("Click", (*) => ExitApp())
    MainGui.OnEvent("Close", (*) => MainGui["CancelBtn"].Enabled ? ExitApp() : true)
    MainGui.Show("w400 h165")
    Install()
    if InstallDone {
        Sleep(800)
        CancelOrFinish()
    } else {
        MainGui["CancelBtn"].Visible := true
    }
}

RegValueExists(key, name) {
    try {
        RegRead(key, name)
        return true
    }
    return false
}

DefaultInstallPath() {
    ; Reuse the folder of an earlier install, so an upgrade lands in place.
    try {
        p := RegRead(UNINSTALL_KEY, "InstallLocation")
        if p != ""
            return p
    }
    return EnvGet("LOCALAPPDATA") "\Programs\Telestrip"
}

BuildGui() {
    global MainGui
    MainGui := Gui("-MaximizeBox -MinimizeBox", APP_NAME " Setup")
    MainGui.SetFont("s10", "Segoe UI")
    MainGui.BackColor := "FFFFFF"

    ; Sidebar, as in the other AI Literacy Lab installers
    MainGui.Add("Text", "x0 y0 w180 h400 Background" ACCENT)
    MainGui.SetFont("Bold s14 cFFFFFF")
    MainGui.Add("Text", "x15 y20 w150 BackgroundTrans", APP_NAME)
    MainGui.SetFont("Bold s9 cFFFFFF")
    MainGui.Add("Text", "x15 y45 w150 BackgroundTrans", "Bykov-Brett Enterprises")
    MainGui.SetFont("Norm s9 cFFFFFF")
    MainGui.Add("Text", "x15 y62 w150 BackgroundTrans", "Setup, version " APP_VERSION)
    MainGui.SetFont("s10 cFFFFFF")
    for i, label in ["1. Welcome", "2. Location", "3. Options", "4. Install"]
        MainGui.Add("Text", "x15 y" (70 + i * 30) " w150 BackgroundTrans vSide" i, label)
    MainGui.SetFont("Norm s10 c1F2328", "Segoe UI")

    BuildWelcome(), BuildLocation(), BuildOptions(), BuildInstall()

    MainGui.Add("Button", "x200 y355 w80 h30 vBackBtn", "< &Back").OnEvent("Click", (*) => Go(-1))
    MainGui.Add("Button", "x290 y355 w80 h30 vNextBtn Default", "&Next >").OnEvent("Click", (*) => Go(1))
    MainGui.Add("Button", "x450 y355 w80 h30 vCancelBtn", "Cancel").OnEvent("Click", (*) => CancelOrFinish())
    MainGui.OnEvent("Close", (*) => CancelOrFinish())
    MainGui.OnEvent("Escape", (*) => CancelOrFinish())

    ShowStep(1)
    MainGui.Show("w550 h400")
    ; Focus the tick box, or the notice box takes focus with all its text selected.
    MainGui["Accept"].Focus()
}

Add(step, type, opts, text := "") {
    ctrl := MainGui.Add(type, opts, text)
    Steps[step].Push(ctrl)
    return ctrl
}

Title(step, text) {
    MainGui.SetFont("Bold s14")
    Add(step, "Text", "x200 y25 w330", text)
    MainGui.SetFont("Norm s10")
}

BuildWelcome() {
    Title(1, "Welcome to " APP_NAME)
    Add(1, "Text", "x200 y60 w330", "TeleStrip puts your script in a strip right under your webcam. It follows your voice as you read, and stays out of your screen share.")
    notice := "
    (
LICENCE
TeleStrip is licensed under Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 International. You may share it unchanged, with credit, for non-commercial use. The full text is in LICENSE.txt in the install folder.

PROVIDED AS IS
TeleStrip comes with no warranty of any kind.

HIDDEN FROM SCREEN SHARING
TeleStrip asks Windows to leave the strip out of screen sharing, recordings and screenshots. Windows applies this to most capture tools, but TeleStrip cannot promise it for every app. Try it on a test call with your own call app before you rely on it.

YOUR MICROPHONE
While TeleStrip is listening, it uses your microphone to follow your reading. Speech recognition runs on this computer. Your voice is not recorded, stored or sent anywhere.

UPDATES
Once a week TeleStrip asks GitHub whether a newer version has been published. It sends nothing else. Turn this off in the tray menu.

POWERPOINT
With "Follow PowerPoint notes" on, TeleStrip reads the speaker notes of the presentation you have open. It never changes your presentation.

THIRD-PARTY SOFTWARE
TeleStrip includes Vosk, its English speech model, NAudio and the Microsoft .NET runtime, under their own licences (Apache 2.0 and MIT). The details are in THIRD_PARTY_NOTICES.txt in the install folder.
    )"
    Add(1, "Edit", "x200 y120 w330 h185 ReadOnly Multi -WantReturn", notice)
    cb := Add(1, "Checkbox", "x200 y315 w330 vAccept", "I accept the licence and these notices")
    cb.OnEvent("Click", (*) => MainGui["NextBtn"].Enabled := cb.Value)
}

BuildLocation() {
    Title(2, "Choose a folder")
    Add(2, "Text", "x200 y65 w330", "TeleStrip installs for your Windows account only, so it does not need administrator rights.")
    Add(2, "Edit", "x200 y115 w250 r1 vPathEdit", InstallPath)
    Add(2, "Button", "x460 y114 w70 h26", "Bro&wse...").OnEvent("Click", Browse)
    Add(2, "Text", "x200 y160 w330 c666666", "It needs about 260 MB, including its offline speech model. Your settings and last script stay in %AppData%\TeleStrip. Setup does not change them.")
}

BuildOptions() {
    Title(3, "Options")
    Add(3, "Checkbox", "x200 y70 w330 vStartup Checked", "Start TeleStrip when I sign in to Windows")
    Add(3, "Text", "x218 y92 w312 c666666", "It waits in the tray, by the clock, with the strip hidden. Ctrl+Alt+T shows it, and an open PowerPoint deck fills it with your notes.")
    Add(3, "Checkbox", "x200 y150 w330 vStartMenu Checked", "Add TeleStrip to the Start menu")
    Add(3, "Checkbox", "x200 y175 w330 vDesktop", "Add a desktop shortcut")
    Add(3, "Checkbox", "x200 y200 w330 vLaunch Checked", "Open TeleStrip when setup finishes")
    Add(3, "Text", "x200 y245 w330 c666666", "You can change the startup option later from TeleStrip's tray menu.")
}

BuildInstall() {
    Title(4, "Installing")
    Add(4, "Text", "x200 y65 w330 h60 vStatus", "Ready to install.")
    Add(4, "Progress", "x200 y135 w330 h20 vBar c" ACCENT, 0)
}

ShowStep(n) {
    global CurrentStep := n
    for step, ctrls in Steps
        for ctrl in ctrls
            ctrl.Visible := (step = n)
    loop 4
        MainGui["Side" A_Index].SetFont(A_Index = n ? "Bold" : "Norm")
    MainGui["BackBtn"].Enabled := n > 1 && n < 4
    MainGui["NextBtn"].Text := n = 3 ? "&Install" : "&Next >"
    MainGui["NextBtn"].Enabled := n = 1 ? MainGui["Accept"].Value : n < 4
}

Go(delta) {
    n := CurrentStep + delta
    if delta > 0 && CurrentStep = 2 {
        p := Trim(MainGui["PathEdit"].Value)
        if p = "" || !RegExMatch(p, "^[A-Za-z]:\\") {
            Warn("Choose a full folder path, such as " DefaultInstallPath() ".")
            return
        }
        global InstallPath := RTrim(p, "\")
    }
    ShowStep(n)
    if n = 4 {
        global Opts := {
            startup: MainGui["Startup"].Value = 1,
            startMenu: MainGui["StartMenu"].Value = 1,
            desktop: MainGui["Desktop"].Value = 1,
            launch: MainGui["Launch"].Value = 1
        }
        Install()
    }
}

Browse(*) {
    MainGui.Opt("+OwnDialogs")
    dir := DirSelect("*" MainGui["PathEdit"].Value, 3, "Choose where to install TeleStrip")
    if dir != ""
        MainGui["PathEdit"].Value := RegExReplace(dir, "\\Telestrip$") "\Telestrip"
}

Warn(msg) {
    MainGui.Opt("+OwnDialogs")
    MsgBox(msg, APP_NAME " Setup", "Icon!")
}

Status(text, pct) {
    MainGui["Status"].Value := text
    MainGui["Bar"].Value := pct
}

; TeleStrip runs as Telestrip.exe once installed. Ask it to close (WM_CLOSE to
; its strip window exits the app), then make sure it has gone.
CloseTeleStrip() {
    if !ProcessExist("Telestrip.exe")
        return true
    MainGui.Opt("+OwnDialogs")
    if !Upgrading && MsgBox("TeleStrip is running. Setup will close it and open it again afterwards.", APP_NAME " Setup", "OKCancel Icon!") != "OK"
        return false
    DetectHiddenWindows(true)
    for hwnd in WinGetList("ahk_exe Telestrip.exe")
        try PostMessage(0x0010, 0, 0, , "ahk_id " hwnd)
    if !ProcessWaitClose("Telestrip.exe", 8)
        ProcessClose("Telestrip.exe")
    Sleep(500)
    return !ProcessExist("Telestrip.exe")
}

; An upgrade removes the previous version's files first, so nothing stale is left behind.
RemoveOldFiles() {
    list := InstallPath "\" MANIFEST
    if !FileExist(list)
        return
    loop parse FileRead(list), "`n", "`r" {
        rel := RegExReplace(Trim(A_LoopField), "^\./")
        if rel != "" && SubStr(rel, -1) != "/"
            try FileDelete(InstallPath "\" StrReplace(rel, "/", "\"))
    }
}

Install() {
    global ExePath, InstallDone
    MainGui["CancelBtn"].Enabled := false
    try {
        Status("Closing TeleStrip if it is running...", 5)
        if !CloseTeleStrip() {
            Status("Setup stopped. TeleStrip is still running.", 0)
            MainGui["CancelBtn"].Enabled := true
            return
        }

        Status("Unpacking files...", 15)
        DirCreate(InstallPath)
        RemoveOldFiles()
        payload := A_Temp "\Telestrip-payload.zip"
        ; FileInstall paths are relative to this script when it is compiled.
        FileInstall("..\build\Telestrip.zip", payload, true)
        FileInstall("..\build\Uninstall.exe", InstallPath "\Uninstall.exe", true)

        Status("Copying files (about 260 MB)...", 35)
        ; tar.exe ships with Windows 10 and 11 and reads zip files.
        if RunWait('tar.exe -xf "' payload '" -C "' InstallPath '"', A_Temp, "Hide") != 0
            throw Error("The files could not be unpacked into " InstallPath ".")
        RunWait(A_ComSpec ' /c tar.exe -tf "' payload '" > "' InstallPath "\" MANIFEST '"', A_Temp, "Hide")
        try FileDelete(payload)
        ExePath := InstallPath "\Telestrip.exe"
        if !FileExist(ExePath)
            throw Error("Telestrip.exe is missing after unpacking.")

        Status("Adding shortcuts...", 70)
        startMenu := A_Programs "\TeleStrip.lnk"
        desktop := A_Desktop "\TeleStrip.lnk"
        ; Remove first: an overwritten shortcut keeps its old name's letter case (Telestrip before 0.5.1).
        try FileDelete(startMenu)
        try FileDelete(desktop)
        if Opts.startMenu
            FileCreateShortcut(ExePath, startMenu, InstallPath, , "Teleprompter strip under your webcam", ExePath)
        if Opts.desktop
            FileCreateShortcut(ExePath, desktop, InstallPath, , "Teleprompter strip under your webcam", ExePath)

        Status("Registering with Windows...", 85)
        if Opts.startup
            RegWrite('"' ExePath '" /startup', "REG_SZ", RUN_KEY, "Telestrip")
        else
            try RegDelete(RUN_KEY, "Telestrip")

        sizeKb := 0
        loop files InstallPath "\*.*", "R"
            sizeKb += A_LoopFileSizeKB
        RegWrite(APP_NAME, "REG_SZ", UNINSTALL_KEY, "DisplayName")
        RegWrite(APP_VERSION, "REG_SZ", UNINSTALL_KEY, "DisplayVersion")
        RegWrite(PUBLISHER, "REG_SZ", UNINSTALL_KEY, "Publisher")
        RegWrite(InstallPath, "REG_SZ", UNINSTALL_KEY, "InstallLocation")
        RegWrite(ExePath, "REG_SZ", UNINSTALL_KEY, "DisplayIcon")
        RegWrite('"' InstallPath '\Uninstall.exe"', "REG_SZ", UNINSTALL_KEY, "UninstallString")
        RegWrite(sizeKb, "REG_DWORD", UNINSTALL_KEY, "EstimatedSize")
        RegWrite(1, "REG_DWORD", UNINSTALL_KEY, "NoModify")
        RegWrite(1, "REG_DWORD", UNINSTALL_KEY, "NoRepair")

        InstallDone := true
        if Upgrading {
            Status("TeleStrip is up to date. Opening it again...", 100)
            return
        }
        Status("TeleStrip is installed in " InstallPath ".`n`nIt lives in the tray, by the clock. Ctrl+Alt+T shows the strip, Ctrl+Alt+P pastes a script, and an open PowerPoint deck fills it with your speaker notes.", 100)
        MainGui["Status"].Move(, , , 120)
        MainGui["Bar"].Move(, 195)
        MainGui["CancelBtn"].Text := "&Finish"
        MainGui["CancelBtn"].Enabled := true
        MainGui["CancelBtn"].Focus()
    } catch as e {
        Status("Setup could not finish.", 0)
        Warn("Setup could not finish:`n`n" e.Message (e.Extra != "" ? "`n" e.Extra : ""))
        MainGui["CancelBtn"].Enabled := true
    }
}

CancelOrFinish() {
    if InstallDone {
        if Opts.launch
            try Run('"' ExePath '"', InstallPath)
        ExitApp()
    }
    if CurrentStep = 4 && !MainGui["CancelBtn"].Enabled
        return true  ; installing: ignore close
    ExitApp()
}
