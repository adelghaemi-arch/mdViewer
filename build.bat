@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion

echo ============================================================
echo   Building MD Viewer (.NET Framework 4.5 Windows App)
echo ============================================================

set "MSBUILD_EXE="

:: 1. Check Visual Studio 2022 / 2019 / 2017 via vswhere
if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" (
    for /f "usebackq tokens=*" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do (
        set "MSBUILD_EXE=%%i"
    )
)

:: 2. Fallback to built-in Windows .NET Framework 4.x MSBuild
if "%MSBUILD_EXE%"=="" (
    if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" (
        set "MSBUILD_EXE=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
    ) else if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe" (
        set "MSBUILD_EXE=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe"
    )
)

if "%MSBUILD_EXE%"=="" (
    echo [ERROR] MSBuild.exe was not found on this Windows machine.
    pause
    exit /b 1
)

echo Using MSBuild: "%MSBUILD_EXE%"
"%MSBUILD_EXE%" "%~dp0MdViewer.sln" /p:Configuration=Release /p:Platform="Any CPU" /v:minimal

if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [FAILED] Build failed with error code %ERRORLEVEL%.
    pause
    exit /b %ERRORLEVEL%
)

echo.
echo [SUCCESS] Build succeeded!
echo Executable is ready at: MdViewer\bin\Release\MdViewer.exe
echo.
pause
