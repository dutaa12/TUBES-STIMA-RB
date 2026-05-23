@echo off
:: =============================================================================
::  AlternatifBot.cmd — Skrip startup untuk Windows
::  Robocode Tank Royale | AlternatifBot v1.0.0
:: =============================================================================
::
::  Cara penggunaan:
::    1. Pastikan .NET 6 SDK sudah terpasang (https://dotnet.microsoft.com)
::    2. Klik dua kali file ini, atau jalankan dari Command Prompt
::    3. Bot akan terhubung ke Robocode server secara otomatis
::
::  Environment Variables (opsional, override default):
::    SERVER_URL       — URL server Robocode (default: ws://localhost:7654)
::    SERVER_SECRET    — Secret key server (jika diperlukan)
:: =============================================================================

title AlternatifBot v1.0.0 — Survival Greedy Bot

echo ============================================================
echo   AlternatifBot v1.0.0 - Survival Greedy Strategy Bot
echo   ITERA Strategi Algoritma - Robocode Tank Royale
echo ============================================================
echo.

:: Pindah ke direktori script
cd /d "%~dp0"

:: Cek .NET Runtime
where dotnet >nul 2>&1
if %ERRORLEVEL% neq 0 (
    echo [ERROR] .NET Runtime tidak ditemukan.
    echo         Silakan install .NET 6 dari https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

for /f "tokens=*" %%i in ('dotnet --version 2^>nul') do set DOTNET_VER=%%i
echo [INFO] .NET versi: %DOTNET_VER%
echo.

:: Build jika binary belum ada
if not exist "bin\Release\net6.0\AlternatifBot.dll" (
    echo [INFO] Building AlternatifBot...
    dotnet build -c Release --nologo -v quiet
    if %ERRORLEVEL% neq 0 (
        echo [ERROR] Build gagal. Periksa kode sumber.
        pause
        exit /b 1
    )
    echo [OK]   Build berhasil.
    echo.
)

:: Tampilkan URL server
if "%SERVER_URL%"=="" (
    echo [INFO] Server: ws://localhost:7654
) else (
    echo [INFO] Server: %SERVER_URL%
)
echo.

:: Jalankan bot
echo [INFO] Menjalankan AlternatifBot...
dotnet run --project AlternatifBot.csproj -c Release --no-build

if %ERRORLEVEL% equ 0 (
    echo.
    echo [INFO] AlternatifBot selesai dengan normal.
) else (
    echo.
    echo [WARN] AlternatifBot berhenti dengan kode: %ERRORLEVEL%
)

pause
