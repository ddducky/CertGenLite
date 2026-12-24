@echo off
setlocal
cd /d "%~dp0"
for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "builder=%%i"
for /d %%i in ("%ProgramFiles(x86)%\Windows Kits\10\UnionMetadata\10.*") do if exist "%%i\Windows.winmd" set "meta=%%i\Windows.winmd"
if not defined builder exit /b 2
if not defined meta exit /b 3
"%builder%" CertGenLite.csproj /nologo /p:Configuration=Release /p:WinMD="%meta%" /v:minimal
exit /b %errorlevel%
