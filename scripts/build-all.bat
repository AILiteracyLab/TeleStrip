@echo off
setlocal

echo ========================================
echo Telestrip - Build All
echo ========================================

set "PROJECT_ROOT=%~dp0.."
set "BUILD_DIR=%PROJECT_ROOT%\build"
set "APP_DIR=%BUILD_DIR%\app"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
if "%TELESTRIP_MODEL%"=="" set "TELESTRIP_MODEL=%LOCALAPPDATA%\Telestrip\models\vosk-model-small-en-us-0.15"

if not exist "%TELESTRIP_MODEL%\am" (
    echo ERROR: speech model not found at %TELESTRIP_MODEL%
    echo Set TELESTRIP_MODEL to the vosk-model-small-en-us-0.15 folder.
    exit /b 1
)

if exist "%APP_DIR%" rmdir /s /q "%APP_DIR%"
echo Publishing Telestrip (self-contained, win-x64)...
dotnet publish "%PROJECT_ROOT%\src\Telestrip\Telestrip.csproj" -c Release -r win-x64 --self-contained true -o "%APP_DIR%" -nologo -v q
if errorlevel 1 (
    echo ERROR: publish failed
    exit /b 1
)
del /q "%APP_DIR%\*.pdb" 2>nul

echo Adding the speech model and licences...
xcopy "%TELESTRIP_MODEL%" "%APP_DIR%\models\vosk-model-small-en-us-0.15\" /E /I /Q /Y >nul
if errorlevel 1 (
    echo ERROR: could not copy the speech model
    exit /b 1
)
copy /y "%PROJECT_ROOT%\THIRD_PARTY_NOTICES.txt" "%APP_DIR%\" >nul
copy /y "%PROJECT_ROOT%\LICENSE" "%APP_DIR%\LICENSE.txt" >nul
mkdir "%APP_DIR%\licenses"
set "NUGET=%USERPROFILE%\.nuget\packages"
for /d %%D in ("%NUGET%\microsoft.netcore.app.runtime.win-x64\8.*") do set "RUNTIME_PACK=%%D"
for /d %%D in ("%NUGET%\microsoft.windowsdesktop.app.runtime.win-x64\8.*") do set "DESKTOP_PACK=%%D"
copy /y "%RUNTIME_PACK%\LICENSE.TXT" "%APP_DIR%\licenses\dotnet-LICENSE.txt" >nul
copy /y "%RUNTIME_PACK%\THIRD-PARTY-NOTICES.TXT" "%APP_DIR%\licenses\dotnet-THIRD-PARTY-NOTICES.txt" >nul
copy /y "%DESKTOP_PACK%\LICENSE" "%APP_DIR%\licenses\windowsdesktop-LICENSE.txt" >nul
if not exist "%APP_DIR%\licenses\windowsdesktop-LICENSE.txt" (
    echo ERROR: .NET licence files not found in %NUGET%
    exit /b 1
)

echo Packing the app...
if exist "%BUILD_DIR%\Telestrip.zip" del "%BUILD_DIR%\Telestrip.zip"
tar.exe -a -c -f "%BUILD_DIR%\Telestrip.zip" -C "%APP_DIR%" .
if errorlevel 1 (
    echo ERROR: could not pack the app
    exit /b 1
)

call "%~dp0build-installer.bat"
exit /b %errorlevel%
