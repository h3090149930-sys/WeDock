@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Missing .NET Framework 4.x compiler.
  exit /b 1
)
if not exist bin mkdir bin
for %%F in ("%CSC%") do set "WPF=%%~dpFWPF"
set "OCR="
for /d %%D in ("%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\10.*") do if exist "%%~fD\Windows.winmd" set "META=%%~fD\Windows.winmd"
if defined META set OCR=/define:LOCAL_OCR /r:"%META%" /r:System.Runtime.WindowsRuntime.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll
"%CSC%" %OCR% /nologo /r:"%WPF%\UIAutomationClient.dll" /r:"%WPF%\UIAutomationTypes.dll" /r:"%WPF%\WindowsBase.dll" /target:winexe /optimize+ /codepage:65001 /out:bin\WeDock.exe src\*.cs
if errorlevel 1 exit /b 1
echo Built bin\WeDock.exe
if /i not "%~1"=="test" exit /b 0
start "" /wait "bin\WeDock.exe" --self-test
if errorlevel 1 exit /b 1
echo Self-test passed.
