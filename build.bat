@echo off
echo Building Microsoft Teams Rooms - Bootable USB OS ^& Recovery Media Studio v2.0 (x64)...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" ^
  /nologo ^
  /codepage:65001 ^
  /platform:x64 ^
  /target:exe ^
  /win32icon:"%~dp0TeamsRoomsUsbStudio.ico" ^
  /win32manifest:"%~dp0app.manifest" ^
  /out:"%~dp0TeamsRoomsUsbStudio.exe" ^
  /r:System.dll ^
  /r:System.Core.dll ^
  /r:System.Xml.dll ^
  /r:System.Drawing.dll ^
  /r:System.Windows.Forms.dll ^
  /r:System.Web.dll ^
  /r:System.Web.Extensions.dll ^
  /r:System.Net.Http.dll ^
  /r:System.IO.Compression.dll ^
  /r:System.IO.Compression.FileSystem.dll ^
  "%~dp0src\StudioModels.cs" ^
  "%~dp0src\DiagnosticsAndResilience.cs" ^
  "%~dp0src\PrerequisiteAndHostEngine.cs" ^
  "%~dp0src\UsbDiskEngine.cs" ^
  "%~dp0src\UsbImageBuilderEngine.cs" ^
  "%~dp0src\M365OnboardingEngine.cs" ^
  "%~dp0src\VerificationAndTestingEngine.cs" ^
  "%~dp0src\SleekControls.cs" ^
  "%~dp0src\StudioMainForm.cs" ^
  "%~dp0src\Program.cs"

if %ERRORLEVEL% EQU 0 (
    echo [SUCCESS] Built standalone x64 USB Studio v2.0 executable: %~dp0TeamsRoomsUsbStudio.exe
) else (
    echo [ERROR] Compilation failed with exit code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)
