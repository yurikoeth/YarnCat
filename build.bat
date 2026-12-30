@echo off
rem Builds YarnCat.exe with the C# compiler that ships with Windows (no SDK needed).
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
taskkill /im YarnCat.exe /f >nul 2>&1
"%CSC%" /nologo /target:winexe /optimize+ /out:YarnCat.exe /win32icon:app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /recurse:src\*.cs > build.log 2>&1
if errorlevel 1 (
  type build.log
  echo.
  echo Build failed - details saved to build.log
  pause
  exit /b 1
)
echo Built YarnCat.exe - starting it. Double-click the yarn ball in the system tray for settings.
start "" YarnCat.exe
timeout /t 4 >nul
