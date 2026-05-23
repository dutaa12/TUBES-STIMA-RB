// =============================================================================
//  CelvinBot.cs — Robocode Tank Royale | Greedy Strategy Bot
//  Author  : CelvinBot Team — ITERA Strategi Algoritma
//  Version : 1.1.0
//  Target  : Robocode.TankRoyale.BotApi 0.30.0
// =============================================================================
//
//  GREEDY STRATEGY OVERVIEW
//  ─────────────────────────
//  Setiap turn, bot mengevaluasi SEMUA musuh yang terdeteksi dan memilih
//  TARGET TERBAIK berdasarkan fungsi heuristik gabungan, kemudian mengeksekusi
//  aksi yang memaksimalkan expected score dalam satu langkah keputusan.
//
//  Fungsi Objektif (dimaksimalkan secara greedy per turn):
//    • Bullet damage   → tembak dengan firepower adaptif (rasio energi diri vs musuh)
//    • Survival score  → hindari dinding & peluru musuh
//    • Kill bonus      → prioritaskan musuh ber-energi rendah + kill-shot override
//    • Minimize miss   → iterative predictive aiming (konvergensi multi-step)
//    • Minimize heat   → cooldown awareness sebelum tembak
//    • Fire suppression→ tahan tembak jika alignment buruk pada jarak menengah-jauh
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using Robocode.TankRoyale.BotApi;
using Robocode.TankRoyale.BotApi.Events;

/// <summary>
/// CelvinBot — Bot kompetitif berbasis algoritma Greedy untuk Robocode Tank Royale.
/// Setiap turn memilih aksi terbaik menggunakan heuristik multi-faktor.
/// </summary>
public class CelvinBot : Bot
{
    // ─── Konstanta Strategi ────────────────────────────────────────────────────

    private const double WALL_MARGIN          = 80.0;   // jarak aman dari dinding
    private const double DANGER_ENERGY_LOW    = 30.0;   // energi diri dianggap rendah
    private const double ENERGY_AGGRESSIVE    = 70.0;   // energi diri untuk mode agresif
    private const double FIRE_RANGE_CLOSE     = 150.0;  // jarak dekat → firepower tinggi
    private const double FIRE_RANGE_MID       = 350.0;  // jarak menengah
    private const double FIRE_RANGE_FAR       = 600.0;  // jarak jauh → firepower rendah
    private const double RADAR_TURN_RATE      = 45.0;   // derajat radar per turn
    private const double STRAFE_AMPLITUDE     = 120.0;  // amplitudo gerakan strafe
    private const int    STRAFE_PERIOD        = 20;     // period turn untuk ganti arah
    private const double BULLET_SPEED_BASE    = 20.0;   // kecepatan peluru (aproksimasi)

    // ─── State Internal ────────────────────────────────────────────────────────

    // Menyimpan data musuh yang terakhir di-scan
    private readonly Dictionary<int, EnemyData> _enemies = new();

    // Arah strafe saat ini (+1 atau -1)
    private int    _strafeDirection = 1;
    // Counter turn untuk ganti arah strafe
    private int    _strafeTurnCount = 0;
    // Arah putaran radar (untuk sweep penuh)
    private double _radarDirection  = RADAR_TURN_RATE;
    // Apakah baru saja kena tembak (trigger evasion ekstra)
    private bool   _hitByBullet    = false;
    // Apakah baru saja menabrak dinding
    private bool   _hitWall        = false;
    // Apakah baru saja menabrak bot lain
    private bool   _hitBot         = false;
    // Akumulasi turn sejak game dimulai
    private int    _turnCount       = 0;

    // ─── Entry Point ───────────────────────────────────────────────────────────

    static void Main(string[] args)
    {
        new CelvinBot().Start();
    }

    CelvinBot() : base(BotInfo.FromFile("CelvinBot.json")) { }

    // ─── Run Loop Utama ────────────────────────────────────────────────────────

    /// <summary>
    /// Loop utama bot — dipanggil setiap turn game.
    /// Urutan eksekusi: Scan → Pilih Target → Move → Aim → Fire → Go
    /// </summary>
    public override void Run()
    {
        // Konfigurasi awal warna (opsional, hanya kosmetik)
        // Konfigurasi warna ungu
BodyColor = Color.Purple;
TurretColor = Color.MediumPurple;
RadarColor = Color.Purple;
BulletColor = Color.Purple;
ScanColor = Color.Plum;
GunColor = Color.DarkViolet;
TracksColor = Color.Indigo;

        

        while (IsRunning)
        {
            _turnCount++;
            _strafeTurnCount++;

            // 1. Radar: selalu sweep agar tidak ada musuh yang luput
            ExecuteRadarSweep();

            // 2. Pilih target terbaik menggunakan fungsi heuristik greedy
            EnemyData target = SelectBestTarget();

            if (target != null)
            {
                // 3. Gerakan evasif & adaptif
                ExecuteMovement(target);

                // 4. Arahkan gun dengan predictive aiming
                AimAtTarget(target);

                // 5. Tentukan firepower & tembak jika memungkinkan
                ExecuteFire(target);
            }
            else
            {
                // Tidak ada target → tetap bergerak agar tidak statis
                ExecuteDefaultMovement();
            }

            // Reset flag event per turn
            _hitByBullet = false;
            _hitWall     = false;
            _hitBot      = false;

            // Eksekusi semua aksi yang di-set dalam turn ini
            Go();
        }
    }

    // =========================================================================
    //  RADAR
    // =========================================================================

    /// <summary>
    /// Radar sweep: rotasi penuh searah jarum jam / berlawanan secara bergantian.
    /// Jika ada target terkunci, sempitkan sweep ke arah target (lock-on).
    /// </summary>
    private void ExecuteRadarSweep()
    {
        EnemyData lockedTarget = SelectBestTarget();

        if (lockedTarget != null)
        {
            // Lock-on radar: hitung bearing radar ke musuh, lalu rotate ke sana
            // RadarDirection adalah sudut absolut radar; kita butuh bearing relatif radar
            double absoluteBearingToEnemy = Direction + lockedTarget.Bearing;
            double radarBearing = NormalizeRelativeAngle(absoluteBearingToEnemy - RadarDirection);
            // Overshoot sedikit agar musuh tetap di-scan terus
            double radarTurn = radarBearing + Math.Sign(radarBearing) * 15.0;
            SetTurnRadarLeft(radarTurn);
        }
        else
        {
            // Sweep penuh: rotasi konstan untuk scan semua penjuru
            SetTurnRadarLeft(_radarDirection);
            // Balik arah setiap 8 turn agar sweep lebih natural
            if (_turnCount % 8 == 0)
                _radarDirection = -_radarDirection;
        }
    }

    // =========================================================================
    //  EVENT HANDLERS
    // =========================================================================

    /// <summary>
    /// Dipanggil setiap kali radar mendeteksi musuh.
    /// Update data musuh di dictionary untuk digunakan saat pemilihan target.
    /// </summary>
    public override void OnScannedBot(ScannedBotEvent e)
    {
        // Hitung bearing relatif (sudut relatif terhadap arah body bot)
        double bearing = BearingTo(e.X, e.Y);
        double distance = DistanceTo(e.X, e.Y);

        // Hitung "danger score" musuh untuk heuristik
        double dangerScore = ComputeEnemyDanger(e.Energy, distance, e.Speed);

        if (_enemies.TryGetValue(e.ScannedBotId, out EnemyData existing))
        {
            // Update data yang sudah ada
            existing.Update(e.X, e.Y, e.Energy, e.Speed, e.Direction,
                            bearing, distance, dangerScore, TurnNumber);
        }
        else
        {
            // Tambahkan musuh baru
            _enemies[e.ScannedBotId] = new EnemyData(
                e.ScannedBotId, e.X, e.Y, e.Energy, e.Speed, e.Direction,
                bearing, distance, dangerScore, TurnNumber);
        }
    }

    /// <summary>
    /// Dipanggil ketika bot tertembak peluru musuh.
    /// Aktifkan flag evasion ekstra.
    /// </summary>
    public override void OnHitByBullet(HitByBulletEvent e)
    {
        _hitByBullet = true;
        // Segera ganti arah strafe untuk menghindar peluru berikutnya
        _strafeDirection = -_strafeDirection;
        _strafeTurnCount = 0;
    }

    /// <summary>
    /// Dipanggil ketika bot menabrak dinding.
    /// Paksakan gerakan menjauh dari dinding.
    /// </summary>
    public override void OnHitWall(HitWallEvent e)
    {
        _hitWall = true;
        // Balik arah dan mundur
        SetBack(50);
        _strafeDirection = -_strafeDirection;
    }

    /// <summary>
    /// Dipanggil ketika bot bertabrakan dengan bot lain.
    /// Segera mundur untuk menghindari kerusakan lebih lanjut.
    /// </summary>
    public override void OnHitBot(HitBotEvent e)
    {
        _hitBot = true;
        // Jika musuh masih punya energi, mundur
        if (e.IsRammed)
        {
            SetBack(40);
        }
    }

    // =========================================================================
    //  GREEDY TARGET SELECTION
    // =========================================================================

    /// <summary>
    /// Memilih target terbaik menggunakan fungsi heuristik greedy.
    ///
    /// Heuristik = w1*(1/distance) + w2*(1/enemy_energy) + w3*hit_chance
    ///           - w4*danger_score
    ///
    /// Bot memilih musuh dengan SKOR HEURISTIK TERTINGGI (locally optimal).
    /// Ini adalah keputusan greedy: tanpa melihat ke depan, pilih yang terbaik SEKARANG.
    /// </summary>
    private EnemyData SelectBestTarget()
    {
        if (_enemies.Count == 0) return null;

        EnemyData bestTarget = null;
        double bestScore = double.MinValue;

        // Hapus musuh yang sudah terlalu lama tidak di-scan (mungkin sudah kalah)
        var staleIds = new List<int>();
        foreach (var kv in _enemies)
        {
            if (TurnNumber - kv.Value.LastSeenTurn > 30)
                staleIds.Add(kv.Key);
        }
        foreach (var id in staleIds) _enemies.Remove(id);

        foreach (var kv in _enemies)
        {
            EnemyData e = kv.Value;
            double score = ComputeTargetScore(e);
            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = e;
            }
        }

        return bestTarget;
    }

    /// <summary>
    /// Fungsi heuristik untuk menilai seberapa "layak" musuh dijadikan target.
    /// Skor tinggi = target prioritas utama.
    /// </summary>
    private double ComputeTargetScore(EnemyData e)
    {
        // ── Faktor 1: Kedekatan (semakin dekat → semakin mudah kena) ──────────
        // Normalisasi: 1000 = jarak referensi arena
        double proximityScore = 1000.0 / (e.Distance + 1.0);

        // ── Faktor 2: Energi musuh rendah → mudah dibunuh (kill bonus) ────────
        // Inverse energy: musuh hampir mati → score tinggi
        double killabilityScore = 100.0 / (e.Energy + 5.0);

        // ── Faktor 3: Hit chance — estimasi peluang peluru mengenai ───────────
        // Semakin lambat musuh dan semakin dekat, hit chance lebih tinggi
        double hitChance = ComputeHitChance(e.Distance, e.Speed);

        // ── Faktor 4: Danger penalty — musuh berbahaya dikurangi prioritasnya ─
        // Jika energi diri rendah, kita justru lebih menghindari musuh berbahaya
        double dangerPenalty = (Energy < DANGER_ENERGY_LOW)
                               ? e.DangerScore * 2.0
                               : e.DangerScore * 0.5;

        // ── Faktor 5: Freshness bonus — data scan masih segar ─────────────────
        double ageTurns = TurnNumber - e.LastSeenTurn;
        double freshnessScore = Math.Max(0, 10.0 - ageTurns);

        // ── Fungsi Objektif Greedy ─────────────────────────────────────────────
        // Bobot disesuaikan untuk memaksimalkan bullet damage & kill
        double totalScore = (proximityScore   * 1.5)
                          + (killabilityScore * 2.0)
                          + (hitChance        * 3.0)
                          + (freshnessScore   * 0.5)
                          - dangerPenalty;

        return totalScore;
    }

    /// <summary>
    /// Estimasi peluang peluru mengenai musuh berdasarkan jarak dan kecepatan musuh.
    /// Semakin dekat dan lambat musuh → hit chance tinggi.
    /// </summary>
    private static double ComputeHitChance(double distance, double speed)
    {
        double timeToHit = distance / BULLET_SPEED_BASE;
        // Estimasi seberapa jauh musuh bisa bergerak sebelum peluru tiba
        double maxEvadeDistance = speed * timeToHit;
        // Normalisasi: jika evade < 20 piksel → hampir pasti kena
        double hitChance = Math.Max(0, 1.0 - (maxEvadeDistance / 150.0));
        return hitChance * 10.0; // scale to [0, 10]
    }

    /// <summary>
    /// Hitung danger score musuh: musuh dengan energi tinggi dan
    /// dekat lebih berbahaya.
    /// </summary>
    private static double ComputeEnemyDanger(double energy, double distance, double speed)
    {
        double energyFactor   = energy / 100.0;         // [0, 1]
        double distanceFactor = 1.0 / (distance + 1.0); // semakin dekat → lebih berbahaya
        double speedFactor    = speed / 8.0;             // kecepatan kontribusi kecil
        return (energyFactor * 5.0) + (distanceFactor * 800.0) + (speedFactor * 0.5);
    }

    // =========================================================================
    //  MOVEMENT
    // =========================================================================

    /// <summary>
    /// Gerakan evasif adaptif berdasarkan kondisi battle saat ini.
    ///
    /// Greedy movement decision:
    ///   IF energi rendah → prioritaskan kabur dari musuh terdekat
    ///   ELSE IF kena tembak → zig-zag agresif
    ///   ELSE → strafe orbital di sekitar target
    /// </summary>
    private void ExecuteMovement(EnemyData target)
    {
        double arenaW = ArenaWidth;
        double arenaH = ArenaHeight;

        // ── Deteksi apakah terlalu dekat ke dinding ───────────────────────────
        bool nearWallLeft   = X < WALL_MARGIN;
        bool nearWallRight  = X > arenaW - WALL_MARGIN;
        bool nearWallTop    = Y > arenaH - WALL_MARGIN;
        bool nearWallBottom = Y < WALL_MARGIN;
        bool nearAnyWall    = nearWallLeft || nearWallRight || nearWallTop || nearWallBottom;

        // ── Ganti arah strafe secara periodik ─────────────────────────────────
        if (_strafeTurnCount >= STRAFE_PERIOD || _hitByBullet)
        {
            _strafeDirection  = -_strafeDirection;
            _strafeTurnCount  = 0;
        }

        // ── Pilih strategi gerakan berdasarkan kondisi (Greedy Decision) ──────
        if (Energy < DANGER_ENERGY_LOW)
        {
            // MODE: SURVIVAL — jauh dari musuh, hindari semua ancaman
            ExecuteSurvivalMovement(target, nearAnyWall);
        }
        else if (nearAnyWall || _hitWall)
        {
            // MODE: WALL AVOIDANCE — putar menuju tengah arena
            ExecuteWallAvoidance(arenaW, arenaH);
        }
        else if (_hitByBullet)
        {
            // MODE: EMERGENCY EVADE — zig-zag tajam setelah kena tembak
            ExecuteEmergencyEvade();
        }
        else if (Energy > ENERGY_AGGRESSIVE)
        {
            // MODE: AGGRESSIVE STRAFE — orbital strafe dekat ke target
            ExecuteAggressiveStrafe(target);
        }
        else
        {
            // MODE: NORMAL STRAFE — zig-zag standar sambil mempertahankan jarak
            ExecuteNormalStrafe(target);
        }
    }

    /// <summary>
    /// Mode survival: mundur dari musuh, tetap di tengah arena.
    /// </summary>
    private void ExecuteSurvivalMovement(EnemyData target, bool nearAnyWall)
    {
        // Putar badan MEMBELAKANGI musuh dan lari
        double escapeAngle = NormalizeRelativeAngle(target.Bearing + 180);
        SetTurnLeft(escapeAngle);
        SetForward(nearAnyWall ? -100 : 150);
    }

    /// <summary>
    /// Mode wall avoidance: arahkan ke titik tengah arena dan maju.
    /// </summary>
    private void ExecuteWallAvoidance(double arenaW, double arenaH)
    {
        double centerX = arenaW / 2.0;
        double centerY = arenaH / 2.0;
        double bearingToCenter = BearingTo(centerX, centerY);
        SetTurnLeft(bearingToCenter);
        SetForward(80);
    }

    /// <summary>
    /// Mode emergency evade: gerakan lateral tajam untuk menghindari peluru.
    /// </summary>
    private void ExecuteEmergencyEvade()
    {
        // Berbelok 90 derajat dan sprint
        SetTurnLeft(_strafeDirection * 90);
        SetForward(100);
    }

    /// <summary>
    /// Mode agresif: strafe melingkar dekat ke target untuk tekanan maksimal.
    /// </summary>
    private void ExecuteAggressiveStrafe(EnemyData target)
    {
        // Perpendikular terhadap musuh (strafe kiri/kanan relatif ke musuh)
        double perpendicularAngle = NormalizeRelativeAngle(target.Bearing + (_strafeDirection * 90));
        SetTurnLeft(perpendicularAngle);
        SetForward(STRAFE_AMPLITUDE);
    }

    /// <summary>
    /// Mode normal: strafe sambil menjaga jarak optimal dari target.
    /// </summary>
    private void ExecuteNormalStrafe(EnemyData target)
    {
        double optimalDistance = 250.0;
        double distDiff = target.Distance - optimalDistance;

        // Komponen lateral (strafe)
        double lateralAngle = NormalizeRelativeAngle(target.Bearing + (_strafeDirection * 75));
        SetTurnLeft(lateralAngle);

        // Komponen radial: maju jika terlalu jauh, mundur jika terlalu dekat
        double moveDistance = Math.Max(-80, Math.Min(80, distDiff * 0.5));
        SetForward(moveDistance + (_strafeDirection * 40));
    }

    /// <summary>
    /// Gerakan default ketika tidak ada target terdeteksi.
    /// Bergerak melingkar di tengah arena.
    /// </summary>
    private void ExecuteDefaultMovement()
    {
        SetTurnLeft(15 * _strafeDirection);
        SetForward(60);
    }

    // =========================================================================
    //  AIMING — ITERATIVE PREDICTIVE
    // =========================================================================

    /// <summary>
    /// Predictive aiming berbasis iterasi konvergen (lebih akurat dari 1-step linear).
    ///
    /// Algoritma:
    ///   1. Mulai dengan estimasi awal timeToTarget = distance / bulletSpeed
    ///   2. Prediksi posisi musuh di waktu t
    ///   3. Hitung ulang jarak baru dari CelvinBot ke posisi prediksi
    ///   4. Update timeToTarget berdasarkan jarak baru → ulangi hingga konvergen
    ///   Max iterasi = 10 (cukup untuk akurasi optimal tanpa overhead)
    ///
    /// Ini meningkatkan akurasi secara signifikan terutama pada musuh
    /// yang bergerak menyamping (lateral) terhadap CelvinBot.
    /// </summary>
    private void AimAtTarget(EnemyData target)
    {
        double bulletPower = GetAdaptiveFirepower(target);
        double bulletSpeed = 20.0 - (3.0 * bulletPower); // sesuai formula Robocode

        // ── Iterative convergence untuk prediksi posisi yang akurat ──────────
        double predictedX = target.X;
        double predictedY = target.Y;
        double timeToTarget = target.Distance / bulletSpeed; // estimasi awal

        const int MAX_ITERATIONS = 10;
        for (int i = 0; i < MAX_ITERATIONS; i++)
        {
            // Prediksi posisi musuh di waktu t berdasarkan heading & speed saat ini
            predictedX = target.X + Math.Sin(ToRadians(target.Heading)) * target.Speed * timeToTarget;
            predictedY = target.Y + Math.Cos(ToRadians(target.Heading)) * target.Speed * timeToTarget;

            // Clamp agar prediksi tidak keluar arena (musuh akan berbalik di dinding)
            predictedX = Math.Max(18, Math.Min(ArenaWidth  - 18, predictedX));
            predictedY = Math.Max(18, Math.Min(ArenaHeight - 18, predictedY));

            // Hitung jarak CelvinBot ke posisi prediksi (bukan posisi asli musuh)
            double dx = predictedX - X;
            double dy = predictedY - Y;
            double newDistance = Math.Sqrt(dx * dx + dy * dy);

            // Update timeToTarget — jika perubahan < 0.5 tick → konvergen, hentikan
            double newTime = newDistance / bulletSpeed;
            if (Math.Abs(newTime - timeToTarget) < 0.5) break;
            timeToTarget = newTime;
        }

        // ── Hitung sudut gun ke posisi prediksi hasil iterasi ─────────────────
        double bearingToTarget   = BearingTo(predictedX, predictedY);
        double gunOffsetFromBody = NormalizeRelativeAngle(GunDirection - Direction);
        double gunBearing        = NormalizeRelativeAngle(bearingToTarget - gunOffsetFromBody);

        SetTurnGunLeft(gunBearing);
    }

    // =========================================================================
    //  FIRING — ADAPTIVE FIREPOWER
    // =========================================================================

    // =========================================================================
    //  FIRING — ADAPTIVE FIREPOWER
    // =========================================================================

    /// <summary>
    /// Tembak dengan firepower adaptif dan toleransi dinamis berdasarkan konteks.
    ///
    /// Greedy fire decision (balanced offense-defense):
    ///   • Jangan tembak jika gun masih panas → hemat energi, hindari cooldown panjang
    ///   • Toleransi sudut gun disesuaikan jarak → dekat lebih longgar, jauh lebih ketat
    ///   • Fire suppression jika alignment buruk pada jarak menengah-jauh → kurangi miss
    ///   • Kill-shot override → paksa tembak jika musuh hampir mati (walau alignment kurang)
    ///   • Cooldown awareness → pilih firepower yang tidak menghasilkan GunHeat berlebih
    /// </summary>
    private void ExecuteFire(EnemyData target)
    {
        // Tidak tembak jika gun masih panas
        if (GunHeat > 0) return;

        double firepower       = GetAdaptiveFirepower(target);
        double gunTurnLeft     = Math.Abs(GunTurnRemaining);

        // ── Toleransi sudut gun dinamis berdasarkan jarak ─────────────────────
        // Dekat: kita bisa tembak walau sudut belum sempurna (spread kecil masih kena)
        // Jauh: harus lebih akurat karena setiap derajat berarti miss beberapa piksel
        double fireTolerance;
        if (target.Distance < FIRE_RANGE_CLOSE)
            fireTolerance = 15.0; // dekat: toleransi longgar
        else if (target.Distance < FIRE_RANGE_MID)
            fireTolerance = 8.0;  // menengah: toleransi sedang
        else
            fireTolerance = 4.0;  // jauh: toleransi ketat

        // ── Kill-shot override — paksa tembak jika musuh hampir mati ──────────
        // Bahkan bila alignment kurang ideal, kerugian miss lebih kecil dari
        // kehilangan kesempatan membunuh musuh berenergi rendah
        bool isKillShot = target.Energy <= firepower * 4.0; // 1 tembak bisa bunuh
        if (isKillShot && gunTurnLeft < 25.0)
        {
            SetFire(Math.Min(firepower, target.Energy / 3.5));
            return;
        }

        // ── Normal fire decision dengan toleransi dinamis ─────────────────────
        if (gunTurnLeft <= fireTolerance)
        {
            // ── Cooldown awareness: cek apakah firepower menyebabkan GunHeat berlebih ──
            // GunHeat setelah tembak = 1 + (firepower / 5). Cooling rate = 0.1/turn.
            // Jika GunHeat prediksi terlalu tinggi → turunkan firepower sedikit
            double predictedHeat = 1.0 + (firepower / 5.0);
            if (predictedHeat > 1.4 && Energy < ENERGY_AGGRESSIVE)
            {
                // Mode balanced: kurangi firepower agar cooldown lebih singkat
                firepower = Math.Max(0.5, firepower - 0.5);
            }

            SetFire(firepower);
        }
        else if (gunTurnLeft < fireTolerance * 2.0 && target.Distance < FIRE_RANGE_CLOSE)
        {
            // Jarak sangat dekat tapi alignment masih kurang → tembak dengan firepower dikurangi
            // Tradeoff: lebih baik damage kecil daripada tidak sama sekali pada jarak dekat
            SetFire(Math.Min(1.5, firepower * 0.7));
        }
        // Else: gun belum cukup terarah → tahan, tunggu turn berikutnya (fire suppression)
    }

    /// <summary>
    /// Tentukan firepower secara adaptif berdasarkan:
    ///   • Jarak musuh (dekat → tinggi, jauh → rendah)
    ///   • Energi musuh (hampir mati → boost untuk kill)
    ///   • Rasio energi diri vs musuh (balanced: tidak over-invest jika musuh kuat)
    ///   • Mode survival (energi diri sangat rendah → hemat ekstrem)
    /// </summary>
    private double GetAdaptiveFirepower(EnemyData target)
    {
        double firepower;

        // ── Firepower dasar berdasarkan jarak ────────────────────────────────
        if (target.Distance < FIRE_RANGE_CLOSE)
            firepower = 3.0;   // dekat: firepower maksimal
        else if (target.Distance < FIRE_RANGE_MID)
            firepower = 2.0;   // menengah
        else if (target.Distance < FIRE_RANGE_FAR)
            firepower = 1.5;   // agak jauh
        else
            firepower = 1.0;   // jauh: hemat energi

        // ── Boost kill jika musuh hampir mati ────────────────────────────────
        if (target.Energy < 15.0)
            firepower = Math.Min(3.0, firepower + 1.0);

        // ── Balanced adjustment: rasio energi diri vs musuh ──────────────────
        // Jika musuh jauh lebih kuat dari kita → hemat (tidak boros untuk damage kecil)
        // Jika kita lebih kuat → bisa lebih agresif (tapi tidak berlebihan)
        double energyRatio = Energy / Math.Max(target.Energy, 1.0);
        if (energyRatio < 0.6 && Energy < ENERGY_AGGRESSIVE)
        {
            // Kita lebih lemah → kurangi firepower untuk menjaga keseimbangan survival
            firepower = Math.Max(0.5, firepower - 0.5);
        }
        else if (energyRatio > 1.5 && Energy > ENERGY_AGGRESSIVE)
        {
            // Kita lebih kuat → sedikit lebih agresif tapi tetap terkontrol
            firepower = Math.Min(3.0, firepower + 0.3);
        }

        // ── Survival mode: energi diri sangat rendah → hemat ekstrem ─────────
        if (Energy < DANGER_ENERGY_LOW)
            firepower = Math.Max(0.5, firepower - 1.0);

        return firepower;
    }

    // =========================================================================
    //  UTILITY
    // =========================================================================

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>
    /// Normalisasi sudut ke rentang [-180, 180].
    /// </summary>
    private static double NormalizeRelativeAngle(double angle)
    {
        angle %= 360.0;
        if (angle > 180.0)  angle -= 360.0;
        if (angle < -180.0) angle += 360.0;
        return angle;
    }

    // =========================================================================
    //  INNER CLASS: EnemyData
    // =========================================================================

    /// <summary>
    /// Menyimpan data snapshot musuh dari hasil scan terakhir.
    /// Digunakan oleh heuristik greedy untuk pemilihan target dan predictive aiming.
    /// </summary>
    private sealed class EnemyData
    {
        public int    Id            { get; private set; }
        public double X             { get; private set; }
        public double Y             { get; private set; }
        public double Energy        { get; private set; }
        public double Speed         { get; private set; }
        public double Heading       { get; private set; }  // arah gerak musuh (degrees)
        public double Bearing       { get; private set; }  // bearing relatif dari CelvinBot
        public double Distance      { get; private set; }
        public double DangerScore   { get; private set; }
        public int    LastSeenTurn  { get; private set; }

        public EnemyData(int id, double x, double y, double energy, double speed,
                         double heading, double bearing, double distance,
                         double dangerScore, int turn)
        {
            Id          = id;
            Update(x, y, energy, speed, heading, bearing, distance, dangerScore, turn);
        }

        public void Update(double x, double y, double energy, double speed,
                           double heading, double bearing, double distance,
                           double dangerScore, int turn)
        {
            X            = x;
            Y            = y;
            Energy       = energy;
            Speed        = speed;
            Heading      = heading;
            Bearing      = bearing;
            Distance     = distance;
            DangerScore  = dangerScore;
            LastSeenTurn = turn;
        }
    }
}
