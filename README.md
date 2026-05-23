# Robocode Tank Royale — Greedy Strategy Bots

## Deskripsi Project
Project ini berisi beberapa implementasi bot untuk permainan **Robocode Tank Royale** menggunakan bahasa **C#** dan library `Robocode.TankRoyale.BotApi`.

Setiap bot menggunakan pendekatan **Greedy Strategy**, yaitu mengambil keputusan terbaik pada setiap turn berdasarkan kondisi permainan saat itu.

Bot yang tersedia:

- `DutaBot`
- `CelvinBot`
- `AlternatifBot`
- `PutraBot`

---

# Teknologi yang Digunakan

- Bahasa: **C#**
- Framework: **.NET**
- Library: `Robocode.TankRoyale.BotApi`
- Environment: **Robocode Tank Royale**

---

# Struktur File

```bash
bot/
├── AlternatifBot.cs
├── CelvinBot.cs
├── DutaBot.cs
└── PutraBot.cs
```

---

# Cara Menjalankan

## 1. Install Robocode Tank Royale

Download Robocode Tank Royale melalui website resmi:

- https://robocode-dev.github.io/tank-royale/

---

## 2. Install .NET SDK

Pastikan sudah menginstall:

- .NET SDK 6 atau versi terbaru

Cek instalasi:

```bash
dotnet --version
```

---

## 3. Install Bot API

Install package berikut:

```bash
dotnet add package Robocode.TankRoyale.BotApi
```

---

## 4. Build Project

```bash
dotnet build
```

---

## 5. Jalankan Bot

Contoh menjalankan bot:

```bash
dotnet run
```

Lalu hubungkan bot ke server Robocode Tank Royale.

---

# Penjelasan Bot

## 1. DutaBot

### Konsep
`DutaBot` menggunakan strategi greedy multi-faktor untuk memilih target dan menentukan aksi terbaik pada setiap turn.

### Fitur Utama

- Predictive aiming
- Adaptive firepower
- Wall avoidance
- Strafing movement
- Energy management
- Enemy prioritization

### Strategi
Bot akan:

1. Scan semua musuh
2. Memilih target terbaik berdasarkan heuristik
3. Menghindari dinding
4. Melakukan strafing agar sulit ditembak
5. Menembak menggunakan prediksi posisi lawan

---

## 2. CelvinBot

### Konsep
`CelvinBot` merupakan pengembangan dari greedy bot dengan akurasi tembakan dan evaluasi target yang lebih agresif.

### Fitur Utama

- Iterative predictive aiming
- Fire suppression
- Cooldown awareness
- Kill-shot prioritization
- Adaptive aggressive mode
- Smart radar sweep

### Strategi
Bot mengevaluasi:

- Damage potensial
- Energi lawan
- Jarak lawan
- Peluang hit
- Risiko terhadap survival

Kemudian memilih aksi dengan skor terbaik.

---

## 3. AlternatifBot

### Konsep
`AlternatifBot` berfokus pada strategi **survival-first greedy algorithm**.

Prioritas utama bot ini adalah bertahan hidup dibanding menyerang.

### Fitur Utama

- Survival mode
- Emergency evade
- Safe distance system
- Aggression control
- Energy conservation
- Advanced wall avoidance

### Prioritas Keputusan

1. Survival first
2. Wall avoidance
3. Safe distance
4. Emergency evasion
5. Opportunistic attack

### Strategi
Jika energi rendah:

- Bot akan lebih defensif
- Menghindari kontak langsung
- Mengurangi firepower
- Menjaga jarak aman dari musuh

---

## 4. PutraBot

### Konsep
`PutraBot` menggunakan pendekatan orbit movement dan game phase adaptation.

### Fitur Utama

- Orbit movement
- Patrol waypoint system
- Dynamic target locking
- Game phase detection
- Smart movement switching
- Stuck detector

### Fase Permainan

#### Early Game
- Fokus scanning
- Hindari keramaian
- Cari posisi aman

#### Mid Game
- Mulai lebih agresif
- Orbit target
- Gunakan predictive aiming

#### Late Game
- Fokus duel 1v1
- Maksimalkan akurasi
- Gerakan lebih adaptif

---

# Algoritma Greedy

Semua bot menggunakan pendekatan greedy.

Artinya:

- Bot memilih aksi terbaik pada saat itu
- Tidak menghitung seluruh kemungkinan masa depan
- Menggunakan fungsi heuristik untuk menentukan keputusan

Contoh faktor heuristik:

- Jarak musuh
- Energi musuh
- Posisi terhadap dinding
- Peluang hit
- Risiko terkena peluru
- Kondisi energi bot

---

# Kelebihan Project

- Struktur kode cukup modular
- Menggunakan strategi berbeda pada tiap bot
- Memiliki sistem movement dan aiming yang adaptif
- Mudah dikembangkan untuk eksperimen AI game

---

# Kekurangan

- Belum menggunakan machine learning
- Belum memiliki pathfinding kompleks
- Masih berbasis heuristik lokal
- Belum optimal untuk semua map

---

# Pengembangan Selanjutnya

Beberapa ide pengembangan:

- Machine learning targeting
- Reinforcement learning
- Dynamic pathfinding
- Team strategy
- Bullet wave surfing
- Neural network prediction

---

# Author

Project dibuat untuk pembelajaran dan implementasi strategi algoritma pada Robocode Tank Royale.

Tim:

- Duta Akbar - 181
- Celvi Algani - 223
- Raka Putra Ariel - 033

---

# Lisensi

Project ini digunakan untuk keperluan pembelajaran dan praktikum.
