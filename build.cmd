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
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:bin\WeDock.exe src\WeDock.cs
if errorlevel 1 exit /b 1
echo Built bin\WeDock.exe
if /i not "%~1"=="test" exit /b 0
start "" /wait "bin\WeDock.exe" --self-test
if errorlevel 1 exit /b 1
echo Self-test passed.
