// =============================================================================
//  AlternatifBot.cs — Robocode Tank Royale | Survival Greedy Strategy Bot
//  Author  : AlternatifBot Team — ITERA Strategi Algoritma
//  Version : 1.0.0
//  Target  : Robocode.TankRoyale.BotApi 0.30.0
// =============================================================================
//
//  SURVIVAL GREEDY STRATEGY OVERVIEW
//  ───────────────────────────────────
//  Berbeda dari bot ofensif biasa, AlternatifBot mengutamakan BERTAHAN HIDUP
//  sebagai prioritas utama dalam setiap keputusan greedy-nya.
//
//  Hierarki Keputusan (dari prioritas tertinggi ke terendah):
//    1. SURVIVAL FIRST  — jika energi < 50, masuk full survival mode
//    2. WALL AVOIDANCE  — selalu jaga jarak dari dinding
//    3. SAFE DISTANCE   — jauhi musuh yang terlalu dekat (< SAFE_DISTANCE)
//    4. EMERGENCY EVADE — zig-zag tajam jika baru kena tembak
//    5. OPPORTUNISTIC   — tembak jika posisi aman & akurasi tinggi
//
//  Fungsi Objektif Greedy (dimodifikasi untuk survival):
//    • Survival score   → BOBOT TERTINGGI (hindari dinding, jaga energi)
//    • Safe distance    → jauhi musuh berbahaya secara proaktif
//    • Bullet damage    → tembak hanya jika aman & akurat
//    • Kill bonus       → prioritaskan musuh ber-energi rendah (less threat)
//    • Energy mgmt      → firepower hemat energi secara konsisten
// =============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using Robocode.TankRoyale.BotApi;
using Robocode.TankRoyale.BotApi.Events;

/// <summary>
/// AlternatifBot — Bot survival berbasis algoritma Greedy untuk Robocode Tank Royale.
/// Prioritas utama: bertahan hidup. Menyerang hanya bila kondisi aman.
/// </summary>
public class AlternatifBot : Bot
{
    // ─── Konstanta Strategi ────────────────────────────────────────────────────

    private const double WALL_MARGIN            = 120.0;  // [SURVIVAL] margin dinding lebih besar
    private const double DANGER_ENERGY_LOW      = 50.0;   // [SURVIVAL] threshold survival dinaikkan (dari 30 → 50)
    private const double DANGER_ENERGY_CRITICAL = 25.0;   // [SURVIVAL] mode kritikal: hanya kabur
    private const double ENERGY_AGGRESSIVE      = 85.0;   // [SURVIVAL] energi minimum untuk mode agresif (dari 70 → 85)
    private const double SAFE_DISTANCE          = 200.0;  // [SURVIVAL] jarak aman minimum dari musuh
    private const double RETREAT_DISTANCE       = 150.0;  // [SURVIVAL] jarak di bawah ini → langsung kabur
    private const double FIRE_RANGE_CLOSE       = 150.0;  // jarak dekat → firepower tinggi
    private const double FIRE_RANGE_MID         = 350.0;  // jarak menengah
    private const double FIRE_RANGE_FAR         = 600.0;  // jarak jauh → firepower rendah
    private const double RADAR_TURN_RATE        = 45.0;   // derajat radar per turn
    private const double STRAFE_AMPLITUDE       = 100.0;  // [SURVIVAL] amplitude strafe lebih kecil (lebih terkontrol)
    private const int    STRAFE_PERIOD          = 15;     // [SURVIVAL] ganti arah lebih cepat (dari 20 → 15)
    private const double BULLET_SPEED_BASE      = 20.0;   // kecepatan peluru (aproksimasi)

    // ─── State Internal ────────────────────────────────────────────────────────

    private readonly Dictionary<int, EnemyData> _enemies = new();

    private int    _strafeDirection  = 1;
    private int    _strafeTurnCount  = 0;
    private double _radarDirection   = RADAR_TURN_RATE;
    private bool   _hitByBullet      = false;
    private bool   _hitWall          = false;
    private bool   _hitBot           = false;
    private int    _turnCount        = 0;

    // [SURVIVAL] counter berapa kali kena tembak berturut-turut
    private int    _consecutiveHits  = 0;
    // [SURVIVAL] turn terakhir kena tembak
    private int    _lastHitTurn      = 0;

    // ─── Entry Point ───────────────────────────────────────────────────────────

    static void Main(string[] args)
    {
        new AlternatifBot().Start();
    }

    AlternatifBot() : base(BotInfo.FromFile("AlternatifBot.json")) { }

    // ─── Run Loop Utama ────────────────────────────────────────────────────────

    /// <summary>
    /// Loop utama bot — dipanggil setiap turn game.
    /// Urutan eksekusi Survival Greedy: Scan → Evaluasi Bahaya → Move (Survive) → Aim → Fire → Go
    /// </summary>
    public override void Run()
    {
        // Warna AlternatifBot — biru/hijau menandakan survival mode
        BodyColor    = Color.DarkGreen;
        TurretColor  = Color.Teal;
        RadarColor   = Color.Green;
        BulletColor  = Color.LimeGreen;
        ScanColor    = Color.DarkSeaGreen;
        GunColor     = Color.SeaGreen;
        TracksColor  = Color.ForestGreen;

        while (IsRunning)
        {
            _turnCount++;
            _strafeTurnCount++;

            // 1. Radar: scan semua musuh
            ExecuteRadarSweep();

            // 2. Pilih target terbaik (dengan bobot survival)
            EnemyData target = SelectBestTarget();

            if (target != null)
            {
                // 3. [SURVIVAL FIRST] Gerakan defensif & adaptif
                ExecuteMovement(target);

                // 4. Arahkan gun (hanya jika kondisi aman untuk tembak)
                if (IsSafeToFire(target))
                {
                    AimAtTarget(target);
                    ExecuteFire(target);
                }
                else
                {
                    // Tetap arahkan gun tapi jangan tembak dulu
                    AimAtTarget(target);
                }
            }
            else
            {
                // Tidak ada target → bergerak ke tengah arena (posisi aman)
                ExecuteSafeDefaultMovement();
            }

            // Reset flag event per turn
            _hitByBullet = false;
            _hitWall     = false;
            _hitBot      = false;

            Go();
        }
    }

    // =========================================================================
    //  RADAR
    // =========================================================================

    /// <summary>
    /// Radar sweep: rotasi penuh untuk deteksi semua musuh.
    /// Jika ada target terkunci, lock-on untuk update data terus-menerus.
    /// </summary>
    private void ExecuteRadarSweep()
    {
        EnemyData lockedTarget = SelectBestTarget();

        if (lockedTarget != null)
        {
            double absoluteBearingToEnemy = Direction + lockedTarget.Bearing;
            double radarBearing = NormalizeRelativeAngle(absoluteBearingToEnemy - RadarDirection);
            double radarTurn = radarBearing + Math.Sign(radarBearing) * 15.0;
            SetTurnRadarLeft(radarTurn);
        }
        else
        {
            SetTurnRadarLeft(_radarDirection);
            if (_turnCount % 8 == 0)
                _radarDirection = -_radarDirection;
        }
    }

    // =========================================================================
    //  EVENT HANDLERS
    // =========================================================================

    /// <summary>
    /// Update data musuh setiap kali radar mendeteksi.
    /// </summary>
    public override void OnScannedBot(ScannedBotEvent e)
    {
        double bearing     = BearingTo(e.X, e.Y);
        double distance    = DistanceTo(e.X, e.Y);
        double dangerScore = ComputeEnemyDanger(e.Energy, distance, e.Speed);

        if (_enemies.TryGetValue(e.ScannedBotId, out EnemyData existing))
        {
            existing.Update(e.X, e.Y, e.Energy, e.Speed, e.Direction,
                            bearing, distance, dangerScore, TurnNumber);
        }
        else
        {
            _enemies[e.ScannedBotId] = new EnemyData(
                e.ScannedBotId, e.X, e.Y, e.Energy, e.Speed, e.Direction,
                bearing, distance, dangerScore, TurnNumber);
        }
    }

    /// <summary>
    /// [SURVIVAL] Ketika kena tembak — lacak frekuensi tembakan untuk
    /// meningkatkan responsivitas evasion jika musuh terus menembak.
    /// </summary>
    public override void OnHitByBullet(HitByBulletEvent e)
    {
        _hitByBullet = true;
        _strafeDirection = -_strafeDirection;
        _strafeTurnCount = 0;

        // Lacak serangan beruntun untuk evasion lebih agresif
        if (TurnNumber - _lastHitTurn <= 10)
            _consecutiveHits++;
        else
            _consecutiveHits = 1;

        _lastHitTurn = TurnNumber;
    }

    /// <summary>
    /// Ketika menabrak dinding — mundur dan pindah ke tengah.
    /// </summary>
    public override void OnHitWall(HitWallEvent e)
    {
        _hitWall = true;
        SetBack(60);   // [SURVIVAL] mundur lebih jauh (dari 50 → 60)
        _strafeDirection = -_strafeDirection;
    }

    /// <summary>
    /// Ketika menabrak bot lain — segera mundur karena tabrakan menguras energi.
    /// </summary>
    public override void OnHitBot(HitBotEvent e)
    {
        _hitBot = true;
        // [SURVIVAL] selalu mundur saat tabrakan, bukan hanya saat di-ram
        SetBack(60);
        _strafeDirection = -_strafeDirection;
    }

    // =========================================================================
    //  GREEDY TARGET SELECTION — SURVIVAL WEIGHTED
    // =========================================================================

    /// <summary>
    /// Memilih target terbaik dengan bobot survival.
    ///
    /// [SURVIVAL MODIFICATION] Heuristik dimodifikasi:
    ///   • Danger penalty JAUH lebih besar dari versi ofensif
    ///   • Musuh yang terlalu dekat mendapat penalty tambahan
    ///   • Prioritaskan musuh ber-energi rendah (less threat, easier kill)
    ///   • Musuh di luar SAFE_DISTANCE mendapat bonus (aman ditembak dari jauh)
    /// </summary>
    private EnemyData SelectBestTarget()
    {
        if (_enemies.Count == 0) return null;

        EnemyData bestTarget = null;
        double    bestScore  = double.MinValue;

        // Hapus data musuh yang sudah terlalu lama tidak di-scan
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
                bestScore  = score;
                bestTarget = e;
            }
        }

        return bestTarget;
    }

    /// <summary>
    /// Fungsi heuristik target — dimodifikasi untuk survival greedy.
    /// </summary>
    private double ComputeTargetScore(EnemyData e)
    {
        // ── Faktor 1: Musuh ber-energi rendah → ancaman lebih kecil, mudah dibunuh ──
        double killabilityScore = 200.0 / (e.Energy + 5.0);  // [SURVIVAL] bobot naik

        // ── Faktor 2: Hit chance ──────────────────────────────────────────────────
        double hitChance = ComputeHitChance(e.Distance, e.Speed);

        // ── Faktor 3: Freshness bonus ─────────────────────────────────────────────
        double ageTurns      = TurnNumber - e.LastSeenTurn;
        double freshnessScore = Math.Max(0, 10.0 - ageTurns);

        // ── Faktor 4: [SURVIVAL] Safe distance bonus ──────────────────────────────
        // Musuh yang berada di jarak aman (tidak terlalu dekat) lebih diprioritaskan
        // karena kita bisa tembak tanpa risiko terkena damage balik yang besar
        double safeDistanceBonus = (e.Distance >= SAFE_DISTANCE) ? 30.0 : -50.0;

        // ── Faktor 5: [SURVIVAL] Danger penalty — BOBOT TINGGI ───────────────────
        // Musuh berbahaya jauh lebih dihindari dibanding versi ofensif
        double dangerMultiplier;
        if (Energy < DANGER_ENERGY_CRITICAL)
            dangerMultiplier = 5.0;   // kritikal: sangat hindari musuh kuat
        else if (Energy < DANGER_ENERGY_LOW)
            dangerMultiplier = 3.0;   // survival: hindari musuh kuat
        else
            dangerMultiplier = 1.0;   // normal: penalti standar

        double dangerPenalty = e.DangerScore * dangerMultiplier;

        // ── Fungsi Objektif Greedy (Survival-weighted) ────────────────────────────
        // Catatan: proximityScore dihapus dari versi ofensif, diganti safe distance bonus
        // Kita tidak mau prioritaskan musuh yang "dekat" — itu justru berbahaya!
        double totalScore = (killabilityScore * 2.0)
                          + (hitChance        * 2.0)
                          + (freshnessScore   * 0.5)
                          + safeDistanceBonus
                          - dangerPenalty;

        return totalScore;
    }

    /// <summary>
    /// Estimasi peluang peluru mengenai musuh.
    /// </summary>
    private static double ComputeHitChance(double distance, double speed)
    {
        double timeToHit       = distance / BULLET_SPEED_BASE;
        double maxEvadeDistance = speed * timeToHit;
        double hitChance       = Math.Max(0, 1.0 - (maxEvadeDistance / 150.0));
        return hitChance * 10.0;
    }

    /// <summary>
    /// Hitung danger score musuh: energi tinggi + dekat = sangat berbahaya.
    /// [SURVIVAL] Faktor energi musuh diberi bobot lebih tinggi.
    /// </summary>
    private static double ComputeEnemyDanger(double energy, double distance, double speed)
    {
        double energyFactor   = energy / 100.0;
        double distanceFactor = 1.0 / (distance + 1.0);
        double speedFactor    = speed / 8.0;
        // [SURVIVAL] bobot energy factor dinaikkan (dari 5.0 → 8.0)
        return (energyFactor * 8.0) + (distanceFactor * 800.0) + (speedFactor * 0.5);
    }

    // =========================================================================
    //  SURVIVAL CHECK — apakah aman untuk menembak?
    // =========================================================================

    /// <summary>
    /// [SURVIVAL] Cek apakah kondisi aman untuk menembak.
    /// Tidak menembak jika:
    ///   • Energi kita terlalu rendah (< DANGER_ENERGY_CRITICAL)
    ///   • Musuh terlalu dekat (< RETREAT_DISTANCE) — fokus kabur dulu
    ///   • Baru saja kena banyak tembakan beruntun (prioritaskan evasion)
    ///   • Sedang dekat dinding (butuh manuver, jangan tembak)
    /// </summary>
    private bool IsSafeToFire(EnemyData target)
    {
        // Jangan tembak jika energi kritikal
        if (Energy < DANGER_ENERGY_CRITICAL)
            return false;

        // Jangan tembak jika musuh terlalu dekat (kabur dulu)
        if (target.Distance < RETREAT_DISTANCE)
            return false;

        // Jangan tembak jika baru kena banyak tembakan beruntun
        if (_consecutiveHits >= 3 && TurnNumber - _lastHitTurn <= 15)
            return false;

        // Jangan tembak jika dekat dinding
        bool nearWall = X < WALL_MARGIN || X > ArenaWidth - WALL_MARGIN
                     || Y < WALL_MARGIN || Y > ArenaHeight - WALL_MARGIN;
        if (nearWall && Energy < DANGER_ENERGY_LOW)
            return false;

        return true;
    }

    // =========================================================================
    //  MOVEMENT — SURVIVAL GREEDY
    // =========================================================================

    /// <summary>
    /// Gerakan evasif adaptif dengan prioritas survival.
    ///
    /// [SURVIVAL GREEDY HIERARCHY]:
    ///   1. Energi kritikal          → kabur total, lupakan serangan
    ///   2. Musuh terlalu dekat      → retreat segera
    ///   3. Dekat dinding / tabrak   → wall avoidance ke tengah
    ///   4. Kena tembak beruntun     → emergency evade intensif
    ///   5. Energi rendah (survival) → survival movement
    ///   6. Energi tinggi (aman)     → agresif strafe, tapi tetap jaga jarak
    ///   7. Normal                   → defensive strafe dengan safe distance
    /// </summary>
    private void ExecuteMovement(EnemyData target)
    {
        double arenaW = ArenaWidth;
        double arenaH = ArenaHeight;

        bool nearWallLeft   = X < WALL_MARGIN;
        bool nearWallRight  = X > arenaW - WALL_MARGIN;
        bool nearWallTop    = Y > arenaH - WALL_MARGIN;
        bool nearWallBottom = Y < WALL_MARGIN;
        bool nearAnyWall    = nearWallLeft || nearWallRight || nearWallTop || nearWallBottom;

        // Ganti arah strafe secara periodik
        if (_strafeTurnCount >= STRAFE_PERIOD || _hitByBullet)
        {
            _strafeDirection = -_strafeDirection;
            _strafeTurnCount = 0;
        }

        // ── Hierarki Keputusan Survival Greedy ───────────────────────────────

        if (Energy < DANGER_ENERGY_CRITICAL)
        {
            // LEVEL 1: MODE KRITIKAL — kabur total, prioritas tertinggi
            ExecuteCriticalEscape(target, arenaW, arenaH);
        }
        else if (target.Distance < RETREAT_DISTANCE)
        {
            // LEVEL 2: RETREAT — musuh terlalu dekat, mundur segera
            ExecuteRetreat(target);
        }
        else if (nearAnyWall || _hitWall)
        {
            // LEVEL 3: WALL AVOIDANCE — manuver ke tengah arena
            ExecuteWallAvoidance(arenaW, arenaH);
        }
        else if (_consecutiveHits >= 2 && TurnNumber - _lastHitTurn <= 10)
        {
            // LEVEL 4: EMERGENCY EVADE INTENSIF — kena tembak beruntun
            ExecuteIntensiveEvade();
        }
        else if (_hitByBullet)
        {
            // LEVEL 4b: EMERGENCY EVADE NORMAL
            ExecuteEmergencyEvade();
        }
        else if (Energy < DANGER_ENERGY_LOW)
        {
            // LEVEL 5: SURVIVAL MOVEMENT — jaga jarak, hindari musuh
            ExecuteSurvivalMovement(target, nearAnyWall);
        }
        else if (Energy > ENERGY_AGGRESSIVE)
        {
            // LEVEL 6: AGRESIF (hanya jika energi tinggi & musuh di jarak aman)
            if (target.Distance >= SAFE_DISTANCE)
                ExecuteAggressiveStrafe(target);
            else
                ExecuteDefensiveStrafe(target);  // terlalu dekat → defensif dulu
        }
        else
        {
            // LEVEL 7: DEFENSIVE STRAFE — zig-zag sambil jaga jarak aman
            ExecuteDefensiveStrafe(target);
        }
    }

    /// <summary>
    /// [SURVIVAL] Mode kritikal: kabur ke sudut terjauh dari musuh.
    /// Tidak memikirkan serangan sama sekali.
    /// </summary>
    private void ExecuteCriticalEscape(EnemyData target, double arenaW, double arenaH)
    {
        // Cari titik di arena yang paling jauh dari musuh
        double centerX = arenaW / 2.0;
        double centerY = arenaH / 2.0;

        // Kabur ke tengah arena dulu sebagai titik aman
        double bearingToCenter = BearingTo(centerX, centerY);
        SetTurnLeft(bearingToCenter);
        SetForward(160);   // sprint maksimal ke tengah

        // Putar badan membelakangi musuh jika tengah tidak aman
        if (DistanceTo(centerX, centerY) < 100)
        {
            double escapeAngle = NormalizeRelativeAngle(target.Bearing + 180);
            SetTurnLeft(escapeAngle);
            SetForward(180);
        }
    }

    /// <summary>
    /// [SURVIVAL] Retreat: musuh terlalu dekat, mundur sambil berbalik.
    /// </summary>
    private void ExecuteRetreat(EnemyData target)
    {
        double escapeAngle = NormalizeRelativeAngle(target.Bearing + 180);
        SetTurnLeft(escapeAngle);
        SetForward(120);  // sprint menjauh
    }

    /// <summary>
    /// Wall avoidance: arahkan ke tengah arena.
    /// </summary>
    private void ExecuteWallAvoidance(double arenaW, double arenaH)
    {
        double centerX       = arenaW / 2.0;
        double centerY       = arenaH / 2.0;
        double bearingToCenter = BearingTo(centerX, centerY);
        SetTurnLeft(bearingToCenter);
        SetForward(80);
    }

    /// <summary>
    /// [SURVIVAL] Emergency evade intensif: zig-zag sangat tajam.
    /// Dipakai saat kena tembak beruntun (musuh sudah lock-on kita).
    /// </summary>
    private void ExecuteIntensiveEvade()
    {
        // Ganti arah lebih tajam dan sprint lebih jauh
        SetTurnLeft(_strafeDirection * 120);
        SetForward(140);
        // Paksa ganti arah di turn berikutnya juga
        _strafeTurnCount = STRAFE_PERIOD;
    }

    /// <summary>
    /// Emergency evade normal: zig-zag setelah kena tembak sekali.
    /// </summary>
    private void ExecuteEmergencyEvade()
    {
        SetTurnLeft(_strafeDirection * 90);
        SetForward(100);
    }

    /// <summary>
    /// Survival movement: menjaga jarak aman dari musuh.
    /// </summary>
    private void ExecuteSurvivalMovement(EnemyData target, bool nearAnyWall)
    {
        double escapeAngle = NormalizeRelativeAngle(target.Bearing + 180);
        SetTurnLeft(escapeAngle);
        SetForward(nearAnyWall ? -100 : 150);
    }

    /// <summary>
    /// [SURVIVAL] Defensive strafe: zig-zag sambil mempertahankan SAFE_DISTANCE.
    /// Jika terlalu dekat → mundur, jika terlalu jauh → boleh sedikit mendekat.
    /// </summary>
    private void ExecuteDefensiveStrafe(EnemyData target)
    {
        double safeDistanceDiff = target.Distance - SAFE_DISTANCE;

        // Arah gerakan: perpendikular ke musuh (strafe)
        double lateralAngle = NormalizeRelativeAngle(target.Bearing + (_strafeDirection * 80));
        SetTurnLeft(lateralAngle);

        if (safeDistanceDiff < -50)
        {
            // Terlalu dekat: mundur
            SetForward(-80);
        }
        else if (safeDistanceDiff > 150)
        {
            // Terlalu jauh: boleh sedikit mendekat tapi tetap strafe
            SetForward(STRAFE_AMPLITUDE * 0.6 + (_strafeDirection * 30));
        }
        else
        {
            // Dalam zona aman: strafe normal
            SetForward(STRAFE_AMPLITUDE * 0.5 * _strafeDirection);
        }
    }

    /// <summary>
    /// Aggressive strafe: dipakai hanya jika energi tinggi dan musuh di jarak aman.
    /// </summary>
    private void ExecuteAggressiveStrafe(EnemyData target)
    {
        double perpendicularAngle = NormalizeRelativeAngle(target.Bearing + (_strafeDirection * 90));
        SetTurnLeft(perpendicularAngle);
        SetForward(STRAFE_AMPLITUDE);
    }

    /// <summary>
    /// [SURVIVAL] Gerakan default (tanpa target): bergerak ke tengah arena.
    /// Posisi tengah = paling aman, field of view radar terluas.
    /// </summary>
    private void ExecuteSafeDefaultMovement()
    {
        double centerX = ArenaWidth / 2.0;
        double centerY = ArenaHeight / 2.0;
        double distToCenter = DistanceTo(centerX, centerY);

        if (distToCenter > 100)
        {
            // Maju ke tengah arena
            double bearingToCenter = BearingTo(centerX, centerY);
            SetTurnLeft(bearingToCenter);
            SetForward(distToCenter * 0.5);
        }
        else
        {
            // Sudah di tengah → berputar pelan untuk scan
            SetTurnLeft(20 * _strafeDirection);
            SetForward(40);
        }
    }

    // =========================================================================
    //  AIMING — PREDICTIVE
    // =========================================================================

    /// <summary>
    /// Predictive aiming: prediksi posisi musuh saat peluru tiba.
    /// </summary>
    private void AimAtTarget(EnemyData target)
    {
        double bulletPower  = GetAdaptiveFirepower(target);
        double bulletSpeed  = 20.0 - (3.0 * bulletPower);
        double timeToTarget = target.Distance / bulletSpeed;

        double predictedX = target.X + Math.Sin(ToRadians(target.Heading)) * target.Speed * timeToTarget;
        double predictedY = target.Y + Math.Cos(ToRadians(target.Heading)) * target.Speed * timeToTarget;

        predictedX = Math.Max(18, Math.Min(ArenaWidth  - 18, predictedX));
        predictedY = Math.Max(18, Math.Min(ArenaHeight - 18, predictedY));

        double bearingToTarget   = BearingTo(predictedX, predictedY);
        double gunOffsetFromBody = NormalizeRelativeAngle(GunDirection - Direction);
        double gunBearing        = NormalizeRelativeAngle(bearingToTarget - gunOffsetFromBody);

        SetTurnGunLeft(gunBearing);
    }

    // =========================================================================
    //  FIRING — SURVIVAL-ADAPTIVE FIREPOWER
    // =========================================================================

    /// <summary>
    /// Tembak dengan firepower adaptif.
    /// [SURVIVAL] Toleransi akurasi lebih ketat — tidak boleh boros energi karena miss.
    /// </summary>
    private void ExecuteFire(EnemyData target)
    {
        if (GunHeat > 0) return;

        double firepower        = GetAdaptiveFirepower(target);
        double gunTurnRemaining = Math.Abs(GunTurnRemaining);

        // [SURVIVAL] Toleransi akurasi diperketat (dari 10° → 8°)
        if (gunTurnRemaining < 8.0)
        {
            SetFire(firepower);
        }
        else if (gunTurnRemaining < 15.0 && target.Distance < FIRE_RANGE_CLOSE && Energy > DANGER_ENERGY_LOW)
        {
            // Hanya tembak di jarak dekat jika energi masih cukup
            SetFire(Math.Min(firepower, 1.0));  // [SURVIVAL] dikurangi dari 1.5 → 1.0
        }
        // [SURVIVAL] Tidak ada fallback tembak sembarangan
    }

    /// <summary>
    /// Firepower adaptif dengan penekanan survival.
    ///
    /// [SURVIVAL MODIFICATION]:
    ///   • Firepower default lebih rendah untuk hemat energi
    ///   • Survival threshold lebih tinggi → lebih cepat masuk mode hemat
    ///   • Tidak pernah tembak > 2.5 kecuali kill shot yang nyaris pasti
    /// </summary>
    private double GetAdaptiveFirepower(EnemyData target)
    {
        double firepower;

        // [SURVIVAL] Firepower dasar lebih konservatif
        if (target.Distance < FIRE_RANGE_CLOSE)
            firepower = 2.5;   // dekat: sedikit dikurangi dari 3.0 → 2.5
        else if (target.Distance < FIRE_RANGE_MID)
            firepower = 1.5;   // menengah: dikurangi dari 2.0 → 1.5
        else if (target.Distance < FIRE_RANGE_FAR)
            firepower = 1.0;   // jauh: dikurangi dari 1.5 → 1.0
        else
            firepower = 0.5;   // sangat jauh: minimum

        // Kill shot: boost jika musuh hampir mati (hemat energi, pasti kill)
        if (target.Energy < 10.0)
            firepower = Math.Min(2.5, firepower + 1.0);

        // [SURVIVAL] Kurangi firepower bertahap berdasarkan energi diri
        if (Energy < DANGER_ENERGY_CRITICAL)
            firepower = Math.Max(0.5, firepower * 0.3);  // kritikal: sangat hemat
        else if (Energy < DANGER_ENERGY_LOW)
            firepower = Math.Max(0.5, firepower * 0.6);  // survival: cukup hemat

        return firepower;
    }

    // =========================================================================
    //  UTILITY
    // =========================================================================

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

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
    /// Data snapshot musuh dari scan terakhir.
    /// </summary>
    private sealed class EnemyData
    {
        public int    Id            { get; private set; }
        public double X             { get; private set; }
        public double Y             { get; private set; }
        public double Energy        { get; private set; }
        public double Speed         { get; private set; }
        public double Heading       { get; private set; }
        public double Bearing       { get; private set; }
        public double Distance      { get; private set; }
        public double DangerScore   { get; private set; }
        public int    LastSeenTurn  { get; private set; }

        public EnemyData(int id, double x, double y, double energy, double speed,
                         double heading, double bearing, double distance,
                         double dangerScore, int turn)
        {
            Id = id;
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
