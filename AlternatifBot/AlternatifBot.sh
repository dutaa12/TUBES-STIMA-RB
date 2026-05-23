#!/usr/bin/env bash
# =============================================================================
#  AlternatifBot.sh — Skrip startup untuk Linux / macOS
#  Robocode Tank Royale | AlternatifBot v1.0.0
# =============================================================================
#
#  Cara penggunaan:
#    1. Pastikan .NET 6 SDK sudah terpasang (https://dotnet.microsoft.com)
#    2. Beri izin eksekusi: chmod +x AlternatifBot.sh
#    3. Jalankan: ./AlternatifBot.sh
#    4. Bot akan terhubung ke Robocode server secara otomatis
#
#  Environment Variables (opsional, override default):
#    SERVER_URL       — URL server Robocode (default: ws://localhost:7654)
#    SERVER_SECRET    — Secret key server (jika diperlukan)
# =============================================================================

set -euo pipefail

# Pindah ke direktori script
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

# ─── Banner ───────────────────────────────────────────────────────────────────
echo "============================================================"
echo "  AlternatifBot v1.0.0 — Survival Greedy Strategy Bot"
echo "  ITERA Strategi Algoritma — Robocode Tank Royale"
echo "============================================================"
echo ""

# ─── Cek .NET Runtime ─────────────────────────────────────────────────────────
if ! command -v dotnet &>/dev/null; then
    echo "[ERROR] .NET Runtime tidak ditemukan."
    echo "        Silakan install .NET 6 dari https://dotnet.microsoft.com/download"
    exit 1
fi

DOTNET_VERSION=$(dotnet --version 2>/dev/null)
echo "[INFO] .NET versi: $DOTNET_VERSION"
echo ""

# ─── Build jika binary belum ada ──────────────────────────────────────────────
BINARY_PATH="bin/Release/net6.0/AlternatifBot"
if [[ ! -f "$BINARY_PATH" && ! -f "${BINARY_PATH}.dll" ]]; then
    echo "[INFO] Building AlternatifBot..."
    dotnet build -c Release --nologo -v quiet
    if [[ $? -ne 0 ]]; then
        echo "[ERROR] Build gagal. Periksa kode sumber."
        exit 1
    fi
    echo "[OK]   Build berhasil."
    echo ""
fi

# ─── Jalankan bot ─────────────────────────────────────────────────────────────
echo "[INFO] Menjalankan AlternatifBot..."
echo "[INFO] Server: ${SERVER_URL:-ws://localhost:7654}"
echo ""

dotnet run --project AlternatifBot.csproj -c Release --no-build

EXIT_CODE=$?
echo ""
if [[ $EXIT_CODE -eq 0 ]]; then
    echo "[INFO] AlternatifBot selesai dengan normal."
else
    echo "[WARN] AlternatifBot berhenti dengan kode: $EXIT_CODE"
fi
