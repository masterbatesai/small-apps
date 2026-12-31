@echo off
rem Builds SmallApps.exe with the C# compiler that ships with Windows (.NET Framework 4.8). Nothing to install.
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
cd /d "%~dp0"
"%CSC%" /nologo /target:winexe /optimize+ /win32manifest:app.manifest /win32icon:app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /out:SmallApps.exe Core.cs Ui.cs Program.cs
if errorlevel 1 (echo Build failed & if not defined CI pause & exit /b 1)
echo Built SmallApps.exe
