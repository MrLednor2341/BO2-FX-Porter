@echo off
rem Builds FxPorter.exe with the C# compiler that comes with Windows (.NET Framework 4.x).
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find csc.exe from .NET Framework 4.
  pause
  exit /b 1
)
set RES=
if exist logo.png set RES=/resource:logo.png,FxPorter.logo.png
if exist app.ico set RES=%RES% /win32icon:app.ico
if exist templates.gdt set RES=%RES% /resource:templates.gdt,FxPorter.templates.gdt
if exist fx_editor.html set RES=%RES% /resource:fx_editor.html,FxPorter.fx_editor.html
"%CSC%" /nologo %RES% /target:winexe /optimize+ /out:FxPorter.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.dll FxPorter.cs
if errorlevel 1 (
  echo.
  echo BUILD FAILED - copy the error lines above.
) else (
  echo.
  echo Built FxPorter.exe
)
pause
