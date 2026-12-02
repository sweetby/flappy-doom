@echo off
setlocal
cd /d "%~dp0"
title FLAPPY DOOM - Battleworld Fethi (C# Build)

if exist "FlappyDoom.exe" (
    start "" "FlappyDoom.exe"
    exit /b 0
)

set "CSC="
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" (
    set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
) else if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" (
    set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)

if defined CSC (
    echo [FLAPPY DOOM] C# derleniyor...
    "%CSC%" /nologo /target:winexe /optimize+ /out:"FlappyDoom.exe" /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "Program.cs" "SoundEngine.cs" "GameForm.cs"
    if exist "FlappyDoom.exe" (
        start "" "FlappyDoom.exe"
        exit /b 0
    )
)

where dotnet >nul 2>nul
if %errorlevel%==0 (
    echo [FLAPPY DOOM] dotnet run baslatiliyor...
    dotnet run --project "FlappyDoom.csproj" -c Release
    exit /b 0
)

echo HATA: C# derleyicisi bulunamadi. Visual Studio veya .NET SDK ile FlappyDoom.sln dosyasini acin.
pause
