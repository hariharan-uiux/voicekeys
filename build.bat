@echo off
setlocal

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the .NET Framework C# compiler.
  echo Install .NET Framework 4.8, or use: dotnet build -c Release
  pause
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /out:VoiceKeys.exe /win32icon:app.ico ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll ^
  /r:System.Windows.Forms.dll /r:System.Speech.dll Program.cs Ui.cs Actions.cs VoiceRing.cs

if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)

echo Built VoiceKeys.exe
pause
