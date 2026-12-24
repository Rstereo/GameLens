@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "REF=/r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:netstandard.dll /r:lib\Microsoft.ML.OnnxRuntime.dll /r:lib\System.Memory.dll /r:lib\System.Buffers.dll /r:lib\System.Numerics.Vectors.dll /r:lib\System.Runtime.CompilerServices.Unsafe.dll"
set "FLAGS=/nologo /codepage:65001 /optimize+ /unsafe /platform:x64 /win32manifest:src\app.manifest /win32icon:src\GameLens.ico"
if /i "%~1"=="test" goto test
"%CSC%" %FLAGS% %REF% /target:winexe /out:GameLens.exe /main:GameLens.Program src\*.cs
exit /b %errorlevel%
:test
"%CSC%" %FLAGS% %REF% /target:exe /out:Check.exe /main:GameLens.Check src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
copy /y GameLens.exe.config Check.exe.config >nul
Check.exe %2 %3
exit /b %errorlevel%

