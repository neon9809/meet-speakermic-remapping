@echo off
setlocal
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo .NET Framework C# compiler not found: %CSC%
    exit /b 1
)
if not exist build mkdir build
"%CSC%" /nologo /optimize+ /platform:x64 /target:winexe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /out:"build\SpeakermicMapper.exe" Properties\AssemblyInfo.cs Program.cs MainForm.cs SpeakermicMapper.cs TrayService.cs
if errorlevel 1 exit /b 1
echo Built: %CD%\build\SpeakermicMapper.exe
