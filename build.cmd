@echo off
rem Builds XfiPanel.exe with the C# compiler that ships with Windows (.NET Framework 4.x). Nothing to install.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo C# compiler not found: %CSC%
    exit /b 1
)
if not exist bin mkdir bin
"%CSC%" /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ /win32icon:res\app.ico /win32manifest:res\app.manifest ^
    /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
    /out:bin\XfiPanel.exe src\XfiPanel.cs src\Native.cs src\Ui.cs src\AssemblyInfo.cs
if errorlevel 1 exit /b 1
echo Built: %~dp0bin\XfiPanel.exe
