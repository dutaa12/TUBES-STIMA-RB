
using System;
using System.Collections.Generic;
using System.Drawing;
using Robocode.TankRoyale.BotApi;
using Robocode.TankRoyale.BotApi.Events;

public class PutraBot : Bot
{
    // =========================================================
    // CONSTANTS
    // =========================================================

    private const double WALL_MARGIN = 100.0;
    private const double DANGER_ENERGY_LOW = 25.0;

    private const double FIRE_RANGE_CLOSE = 120.0;
    private const double FIRE_RANGE_MID = 300.0;
    private const double FIRE_RANGE_FAR = 550.0;

    private const double ORBIT_RADIUS_TARGET = 220.0;
    private const double BULLET_SPEED_BASE = 20.0;

    private const int STALE_ENEMY_THRESHOLD = 25;
    private const int EARLY_GAME_TURNS = 100;
    private const int MID_GAME_TURNS = 300;

    // =========================================================
    // INTERNAL STATE
    // =========================================================

    private readonly Dictionary<int, EnemyData> _enemies = new();

    private readonly Random _random = new Random();

    private int _orbitDirection = 1;
    private int _orbitTurnCount = 0;

    private bool _hitByBullet = false;
    private bool _hitWall = false;

    private int _turnCount = 0;

    private int? _lockedTargetId = null;

    private int _movementSwitchCooldown = 0;

    private double _currentMoveDirection = 1;

    private double _lastEnemyHeading = 0;

    // =========================================================
    // PATROL ROUTE
    // =========================================================

    private int _currentWaypoint = 0;

    private readonly (double X, double Y)[] _waypoints =
    {
        (120,120),
        (120,480),
        (480,480),
        (480,120)
    };

    // =========================================================
    // ENTRY
    // =========================================================

    static void Main(string[] args)
    {
        new PutraBot().Start();
    }

    public PutraBot() : base(BotInfo.FromFile("PutraBot.json"))
    {
    }

    // =========================================================
    // MAIN LOOP
    // =========================================================

    public override void Run()
    {
        BodyColor = Color.DarkBlue;
        TurretColor = Color.Gold;
        RadarColor = Color.Blue;
        BulletColor = Color.Blue;
        ScanColor = Color.LightBlue;
        GunColor = Color.Silver;
        TracksColor = Color.Navy;

        while (IsRunning)
        {
            _turnCount++;
            _orbitTurnCount++;

            GamePhase phase = DetermineGamePhase();

            ExecuteRadarSweep();

            EnemyData target = SelectBestTarget(phase);

            if (target != null)
            {
                ExecuteMovement(target, phase);

                AimAtTarget(target);

                ExecuteFire(target, phase);
            }
            else
            {
                ExecutePatrolMovement();
            }

            // STUCK DETECTOR
            if (Math.Abs(Speed) < 0.1 &&
                Math.Abs(DistanceRemaining) > 20)
            {
                _orbitDirection *= -1;
                _currentMoveDirection *= -1;

                SetBack(100);
                SetTurnLeft(90);
            }

            if (_movementSwitchCooldown > 0)
                _movementSwitchCooldown--;

            _hitByBullet = false;

            if (DistanceRemaining == 0)
                _hitWall = false;

            Go();
        }
    }

    // =========================================================
    // GAME PHASE
    // =========================================================

    private enum GamePhase
    {
        Early,
        Mid,
        Late
    }

    private GamePhase DetermineGamePhase()
    {
        if (_turnCount < EARLY_GAME_TURNS || _enemies.Count >= 4)
            return GamePhase.Early;

        if (_turnCount < MID_GAME_TURNS || _enemies.Count >= 2)
            return GamePhase.Mid;

        return GamePhase.Late;
    }

    // =========================================================
    // RADAR
    // =========================================================

    private void ExecuteRadarSweep()
    {
        if (_lockedTargetId.HasValue &&
            _enemies.TryGetValue(_lockedTargetId.Value, out EnemyData target))
        {
            double absoluteBearing =
                Direction + target.Bearing;

            double radarTurn =
                NormalizeAngle(
                    absoluteBearing - RadarDirection);

            radarTurn += Math.Sign(radarTurn) * 25;

            SetTurnRadarLeft(radarTurn);
        }
        else
        {
            SetTurnRadarLeft(45);
        }
    }

    // =========================================================
    // EVENTS
    // =========================================================

    public override void OnScannedBot(ScannedBotEvent e)
    {
        double bearing = BearingTo(e.X, e.Y);

        double distance = DistanceTo(e.X, e.Y);

        double danger =
            ComputeEnemyDanger(
                e.Energy,
                distance,
                e.Speed);

        if (_enemies.TryGetValue(e.ScannedBotId, out EnemyData existing))
        {
            double previousSpeed = existing.Speed;

            existing.Update(
                e.X,
                e.Y,
                e.Energy,
                e.Speed,
                e.Direction,
                bearing,
                distance,
                danger,
                TurnNumber);

            existing.Acceleration =
                e.Speed - previousSpeed;
        }
        else
        {
            _enemies[e.ScannedBotId] =
                new EnemyData(
                    e.ScannedBotId,
                    e.X,
                    e.Y,
                    e.Energy,
                    e.Speed,
                    e.Direction,
                    bearing,
                    distance,
                    danger,
                    TurnNumber);
        }

        _lastEnemyHeading = e.Direction;

        _lockedTargetId = e.ScannedBotId;
    }

    public override void OnHitByBullet(HitByBulletEvent e)
    {
        _hitByBullet = true;

        _orbitDirection *= -1;

        _orbitTurnCount = 0;

        _currentMoveDirection *= -1;
    }

    public override void OnHitWall(HitWallEvent e)
    {
        _hitWall = true;

        _orbitDirection *= -1;

        SetBack(120);

        SetTurnLeft(120 * _orbitDirection);

        SetForward(180);
    }

    public override void OnHitBot(HitBotEvent e)
    {
        if (e.IsRammed)
            SetBack(60);
        else
            SetBack(30);

        _currentMoveDirection *= -1;
    }

    public override void OnBotDeath(BotDeathEvent e)
    {
        _enemies.Remove(e.VictimId);

        if (_lockedTargetId == e.VictimId)
            _lockedTargetId = null;
    }

    // =========================================================
    // TARGET SELECTION
    // =========================================================

    private EnemyData SelectBestTarget(GamePhase phase)
    {
        if (_enemies.Count == 0)
            return null;

        List<int> staleIds = new();

        foreach (var kv in _enemies)
        {
            if (TurnNumber - kv.Value.LastSeenTurn >
                STALE_ENEMY_THRESHOLD)
            {
                staleIds.Add(kv.Key);
            }
        }

        foreach (int id in staleIds)
            _enemies.Remove(id);

        EnemyData bestTarget = null;

        double bestScore = double.MinValue;

        foreach (var kv in _enemies)
        {
            double score =
                ComputeTargetScore(kv.Value, phase);

            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = kv.Value;
            }
        }

        return bestTarget;
    }

    private double ComputeTargetScore(
        EnemyData e,
        GamePhase phase)
    {
        double proximity =
            1000.0 / (e.Distance + 1);

        double kill =
            100.0 / (e.Energy + 5);

        double hitChance =
            ComputeHitChance(
                e.Distance,
                e.Speed);

        double danger =
            Energy < DANGER_ENERGY_LOW
            ? e.DangerScore * 2.5
            : e.DangerScore * 0.3;

        double wP;
        double wK;
        double wH;

        switch (phase)
        {
            case GamePhase.Early:
                wP = 1.0;
                wK = 3.5;
                wH = 2.0;
                break;

            case GamePhase.Mid:
                wP = 1.5;
                wK = 2.0;
                wH = 3.0;
                break;

            default:
                wP = 3.0;
                wK = 2.0;
                wH = 4.0;
                break;
        }

        return
            (proximity * wP) +
            (kill * wK) +
            (hitChance * wH) -
            danger;
    }

    private static double ComputeHitChance(
        double distance,
        double speed)
    {
        double timeToHit =
            distance / BULLET_SPEED_BASE;

        double evade =
            speed * timeToHit;

        double chance =
            Math.Max(0,
            1.0 - (evade / 120));

        return chance * 10;
    }

    private static double ComputeEnemyDanger(
        double energy,
        double distance,
        double speed)
    {
        return
            ((energy / 100.0) * 4.0) +
            ((1.0 / (distance + 1)) * 900.0) +
            ((speed / 8.0) * 1.0);
    }

    // =========================================================
    // MOVEMENT
    // =========================================================

    private void ExecuteMovement(
        EnemyData target,
        GamePhase phase)
    {
        bool nearWall =
            X < WALL_MARGIN ||
            X > ArenaWidth - WALL_MARGIN ||
            Y < WALL_MARGIN ||
            Y > ArenaHeight - WALL_MARGIN;

        bool willHitWall = PredictWallCollision();

        bool shouldReverse =
            _hitByBullet ||
            _orbitTurnCount > 20 ||
            _random.NextDouble() < 0.04;

        if (shouldReverse &&
            _movementSwitchCooldown <= 0)
        {
            _currentMoveDirection *= -1;

            _orbitDirection *= -1;

            _orbitTurnCount = 0;

            _movementSwitchCooldown = 18;
        }

        if (willHitWall)
        {
            double centerX = ArenaWidth / 2;
            double centerY = ArenaHeight / 2;

            double escapeBearing =
                BearingTo(centerX, centerY);

            escapeBearing +=
                40 * _orbitDirection;

            double turn =
                NormalizeAngle(escapeBearing);

            SetForward(0);

            SetTurnLeft(turn);

            if (Math.Abs(Speed) < 1)
            {
                SetBack(120);

                _orbitDirection *= -1;
                _currentMoveDirection *= -1;
            }
            else
            {
                SetForward(160);
            }

            return;
        }

        if (nearWall || _hitWall)
        {
            ExecuteWallSlide();
        }
        else
        {
            ExecuteDynamicOrbit(target, phase);
        }
    }

    // =========================================================
    // WALL PREDICTION
    // =========================================================

    private bool PredictWallCollision()
    {
        double predictTicks = 18;

        double headingRad =
            ToRadians(Direction);

        double futureX =
            X + Math.Sin(headingRad) * Speed * predictTicks;

        double futureY =
            Y + Math.Cos(headingRad) * Speed * predictTicks;

        return
            futureX < WALL_MARGIN ||
            futureX > ArenaWidth - WALL_MARGIN ||
            futureY < WALL_MARGIN ||
            futureY > ArenaHeight - WALL_MARGIN;
    }

    // =========================================================
    // ORBIT MOVEMENT
    // =========================================================

    private void ExecuteDynamicOrbit(
        EnemyData target,
        GamePhase phase)
    {
        double orbitRadius =
            phase == GamePhase.Late
            ? 170
            : ORBIT_RADIUS_TARGET;

        double orbitAngle =
            target.Bearing +
            (90 * _currentMoveDirection);

        orbitAngle +=
            Math.Sin(TurnNumber * 0.25) * 22;

        orbitAngle +=
            (_random.NextDouble() - 0.5) * 12;

        double turn =
            NormalizeAngle(orbitAngle);

        SetTurnLeft(turn);

        double distanceError =
            target.Distance - orbitRadius;

        double speed =
            80 +
            Math.Max(
                -45,
                Math.Min(
                    45,
                    distanceError * 0.45));

        if (_random.NextDouble() < 0.03)
        {
            speed *= 0.4;
        }

        SetForward(speed * _currentMoveDirection);
    }

    // =========================================================
    // WALL SLIDE
    // =========================================================

    private void ExecuteWallSlide()
    {
        double centerX = ArenaWidth / 2;
        double centerY = ArenaHeight / 2;

        double angleToCenter =
            BearingTo(centerX, centerY);

        angleToCenter +=
            35 * _orbitDirection;

        double turn =
            NormalizeAngle(angleToCenter);

        bool hardStuck =
            Math.Abs(Speed) < 0.2;

        SetForward(0);
        SetTurnLeft(0);

        SetTurnLeft(turn);

        if (hardStuck)
        {
            SetBack(140);

            _orbitDirection *= -1;
            _currentMoveDirection *= -1;
        }
        else
        {
            SetForward(180);
        }
    }

    // =========================================================
    // PATROL
    // =========================================================

    private void ExecutePatrolMovement()
    {
        var wp = _waypoints[_currentWaypoint];

        double bearing =
            BearingTo(wp.X, wp.Y);

        double distance =
            DistanceTo(wp.X, wp.Y);

        SetTurnLeft(NormalizeAngle(bearing));

        SetForward(Math.Min(150, distance));

        if (distance < 60)
        {
            _currentWaypoint++;

            if (_currentWaypoint >= _waypoints.Length)
                _currentWaypoint = 0;
        }
    }

    // =========================================================
    // AIMING (HIGH PRECISION)
// =========================================================

private void AimAtTarget(EnemyData target)
{
    double firePower =
        GetAdaptiveFirepower(target);

    double bulletSpeed =
        20 - (3 * firePower);

    double predictedX = target.X;
    double predictedY = target.Y;

    double enemyHeading =
        ToRadians(target.Heading);

    double enemyVelocity =
        target.Speed;

    double deltaHeading =
        ToRadians(target.Acceleration * 2.0);

    double time = 0;

    while ((++time) * bulletSpeed <
           DistanceTo(predictedX, predictedY))
    {
        predictedX +=
            Math.Sin(enemyHeading) *
            enemyVelocity;

        predictedY +=
            Math.Cos(enemyHeading) *
            enemyVelocity;

        enemyHeading += deltaHeading;

        predictedX =
            Math.Max(
                18,
                Math.Min(
                    ArenaWidth - 18,
                    predictedX));

        predictedY =
            Math.Max(
                18,
                Math.Min(
                    ArenaHeight - 18,
                    predictedY));
    }

    double absoluteBearing =
        BearingTo(predictedX, predictedY);

    double gunTurn =
        NormalizeAngle(
            absoluteBearing -
            (GunDirection - Direction));

    gunTurn *= 0.92;

    SetTurnGunLeft(gunTurn);
}

    // =========================================================
    // FIRE
    // =========================================================

    private void ExecuteFire(
        EnemyData target,
        GamePhase phase)
    {
        if (GunHeat > 0)
            return;

        double firepower =
            GetAdaptiveFirepower(target);

        double gunTurn =
            Math.Abs(GunTurnRemaining);

        double aimPrecision =
            Math.Abs(GunTurnRemaining);

        bool burst =
            target.Distance < FIRE_RANGE_CLOSE &&
            gunTurn < 5 &&
            phase != GamePhase.Early;

        if (burst)
        {
            if (aimPrecision < 2.5)
            {
                SetFire(Math.Min(1.5, firepower));
            }
        }
        else if (gunTurn < 5)
        {
            SetFire(firepower);
        }
        else if (
            gunTurn < 10 &&
            target.Distance < FIRE_RANGE_CLOSE)
        {
            SetFire(Math.Min(firepower, 1.2));
        }
    }

    private double GetAdaptiveFirepower(
        EnemyData target)
    {
        double firepower;

        if (target.Distance < FIRE_RANGE_CLOSE)
            firepower = 3;
        else if (target.Distance < FIRE_RANGE_MID)
            firepower = 2;
        else if (target.Distance < FIRE_RANGE_FAR)
            firepower = 1.5;
        else
            firepower = 0.8;

        if (target.Energy < 12)
        {
            firepower =
                Math.Min(3, firepower + 1.2);
        }

        if (Energy < DANGER_ENERGY_LOW)
        {
            firepower =
                Math.Max(0.5, firepower - 1);
        }

        return firepower;
    }

    // =========================================================
    // UTILS
    // =========================================================

    private static double ToRadians(double degrees)
    {
        return degrees * Math.PI / 180.0;
    }

    private static double NormalizeAngle(double angle)
    {
        angle %= 360;

        if (angle > 180)
            angle -= 360;

        if (angle < -180)
            angle += 360;

        return angle;
    }

    // =========================================================
    // ENEMY DATA
    // =========================================================

    private sealed class EnemyData
    {
        public int Id { get; private set; }

        public double X { get; private set; }

        public double Y { get; private set; }

        public double Energy { get; private set; }

        public double Speed { get; private set; }

        public double Heading { get; private set; }

        public double Bearing { get; private set; }

        public double Distance { get; private set; }

        public double DangerScore { get; private set; }

        public int LastSeenTurn { get; private set; }

        public double Acceleration { get; set; }

        public EnemyData(
            int id,
            double x,
            double y,
            double energy,
            double speed,
            double heading,
            double bearing,
            double distance,
            double dangerScore,
            int turn)
        {
            Id = id;

            Update(
                x,
                y,
                energy,
                speed,
                heading,
                bearing,
                distance,
                dangerScore,
                turn);
        }

        public void Update(
            double x,
            double y,
            double energy,
            double speed,
            double heading,
            double bearing,
            double distance,
            double dangerScore,
            int turn)
        {
            X = x;
            Y = y;
            Energy = energy;
            Speed = speed;
            Heading = heading;
            Bearing = bearing;
            Distance = distance;
            DangerScore = dangerScore;
            LastSeenTurn = turn;
        }
    }
}

