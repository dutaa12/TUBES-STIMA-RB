@echo off
:: =============================================================================
::  PutraBot.cmd — Skrip startup untuk Windows
::  Robocode Tank Royale | PutraBot v1.0.0
:: =============================================================================
::
::  Cara penggunaan:
::    1. Pastikan .NET 6 SDK sudah terpasang (https://dotnet.microsoft.com)
::    2. Jalankan file ini dengan klik dua kali atau lewat Command Prompt
::    3. Bot akan terhubung ke Robocode server secara otomatis
::
::  Environment Variables (opsional, override default):
::    SERVER_URL       — URL server Robocode (default: ws://localhost:7654)
::    SERVER_SECRET    — Secret key server (jika diperlukan)
:: =============================================================================

title PutraBot v1.0.0

echo ============================================================
echo   PutraBot v1.0.0 -- Dynamic Weighted Strategy Bot
echo   ITERA Strategi Algoritma -- Robocode Tank Royale
echo ============================================================
echo.

:: ─── Cek .NET Runtime ────────────────────────────────────────────────────────
where dotnet >nul 2>&1
if %ERRORLEVEL% NEQ 0 (
    echo [ERROR] .NET Runtime tidak ditemukan.
    echo         Silakan install .NET 6 dari https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

for /f "tokens=*" %%v in ('dotnet --version 2^>nul') do set DOTNET_VERSION=%%v
echo [INFO] .NET versi: %DOTNET_VERSION%
echo.

:: ─── Pindah ke direktori script ──────────────────────────────────────────────
cd /d "%~dp0"

:: ─── Build jika binary belum ada ─────────────────────────────────────────────
if not exist "bin\Release\net6.0\PutraBot.dll" (
    echo [INFO] Building PutraBot...
    dotnet build -c Release --nologo -v quiet
    if %ERRORLEVEL% NEQ 0 (
        echo [ERROR] Build gagal. Periksa kode sumber.
        pause
        exit /b 1
    )
    echo [OK]   Build berhasil.
    echo.
)

:: ─── Jalankan bot ────────────────────────────────────────────────────────────
echo [INFO] Menjalankan PutraBot...
if defined SERVER_URL (
    echo [INFO] Server: %SERVER_URL%
) else (
    echo [INFO] Server: ws://localhost:7654
)
echo.

dotnet run --project PutraBot.csproj -c Release --no-build

if %ERRORLEVEL% EQU 0 (
    echo.
    echo [INFO] PutraBot selesai dengan normal.
) else (
    echo.
    echo [WARN] PutraBot berhenti dengan kode: %ERRORLEVEL%
)

pause
