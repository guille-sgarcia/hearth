using System;

namespace Hearth.Core.Sim;

/// <summary>Where a car is: its middle, and the way it points (a unit vector).</summary>
internal readonly record struct CarPose(double X, double Z, double Hx, double Hz)
{
    public double Yaw => JsTrig.Atan2(Hx, Hz);
}

/// <summary>
/// The road cars drive on. Cinder Lane runs from west to east. Cars keep right: eastward on the houses' north side,
/// westward on the south side. A car stands close to a kerb and drives nearer the middle, so one that drives has room
/// to go by one that stands without leaving its own half.
/// </summary>
internal static class Road
{
    /// <summary>
    /// Half a car. The ones that are drawn (art/fittings/street.py) are a little larger, with bumpers, trim and mirrors; the lines
    /// below are far enough from the kerbs and from each other for those too.
    /// </summary>
    public const double HALF_WIDTH = 0.58, HALF_LENGTH = 1.3;
    /// <summary>From the middle of the car to the rear axle, which is what follows the line in a bend.</summary>
    public const double AXLE = 0.78;
    public const double NORTH_KERB = -3.18, SOUTH_KERB = -9.5, WEST = -42, EAST = 120;
    public const double MIDDLE = (NORTH_KERB + SOUTH_KERB) / 2;
    /// <summary>How far from the middle of the road a car's middle is when it stands at a kerb, and when it drives.</summary>
    const double STAND = 2.29, DRIVE = 0.77;
    /// <summary>Where people wait for a car, and where they step out: on the pavement by its door, clear of the corners of one that pulls in.</summary>
    const double WAIT = 3.71;

    public static double StandZ(bool north) => north ? MIDDLE + STAND : MIDDLE - STAND;
    public static double DriveZ(bool north) => north ? MIDDLE + DRIVE : MIDDLE - DRIVE;
    public static double WaitZ(bool north) => north ? MIDDLE + WAIT : MIDDLE - WAIT;
    public static bool North(double z) => z > MIDDLE;
    /// <summary>+1 for a car that points east, as those at the north kerb do.</summary>
    static double Facing(bool north) => north ? 1 : -1;

    // From the kerb out to the driving line, or back in: two arcs, wide enough that the nose stays off the pavement.
    const double SWERVE_RADIUS = 10.6;
    static readonly double SwerveCos = 1 - (STAND - DRIVE) / (2 * SWERVE_RADIUS);
    static readonly double SwerveSin = Math.Sqrt(1 - SwerveCos * SwerveCos);
    static readonly double SwerveAngle = JsTrig.Atan2(SwerveSin, SwerveCos);
    /// <summary>What a swerve takes of the road's length, and the way driven in it.</summary>
    public static readonly double SwerveX = 2 * SWERVE_RADIUS * SwerveSin;
    static readonly double SwerveWay = 2 * SWERVE_RADIUS * SwerveAngle;
    // From standing at one kerb round to the driving line of the other side: half a circle, as tight as a town cab turns.
    const double TURN_RADIUS = (STAND + DRIVE) / 2;
    const double TURN_WAY = Math.PI * TURN_RADIUS;
    /// <summary>What the nose needs beyond the rear axle where it turns round.</summary>
    const double TURN_ROOM = 3.2;

    public const double SWERVE_SPEED = 4.6, TURN_SPEED = 3.1, PICK_UP = 3.6, BRAKE = 4.5;

    /// <summary>One way from kerb to kerb. Worked out from its two ends alone, so a save keeps only those and how far along the car is.</summary>
    internal readonly struct Route
    {
        readonly double _dir, _rear0, _rear1, _a, _cruise;
        readonly bool _north0, _north1, _turn0, _turn1;
        /// <summary>The end of pulling out, the start of pulling in, and the end of the way, in metres driven.</summary>
        public readonly double Out, In, Length;
        public readonly bool Fits;

        public Route(double fromX, bool fromNorth, double toX, bool toNorth)
        {
            _dir = toX >= fromX ? 1 : -1;
            (_north0, _north1) = (fromNorth, toNorth);
            _rear0 = fromX - Facing(fromNorth) * AXLE;
            _rear1 = toX - Facing(toNorth) * AXLE;
            _turn0 = Facing(fromNorth) != _dir;
            _turn1 = Facing(toNorth) != _dir;
            _a = _turn0 ? _rear0 : _rear0 + _dir * SwerveX;
            var b = _turn1 ? _rear1 : _rear1 - _dir * SwerveX;
            _cruise = (b - _a) * _dir;
            Out = _turn0 ? TURN_WAY : SwerveWay;
            In = Out + _cruise;
            Length = In + (_turn1 ? 2 * SwerveWay + TURN_WAY : SwerveWay);
            Fits = _cruise >= 0;
        }

        /// <summary>The kerb side whose lane the car drives in between its two ends.</summary>
        public bool Lane => _dir > 0;
        public double Way => _dir;
        public bool TurnsRound => _turn1;
        /// <summary>Turning out of where it stood, right round to the other lane.</summary>
        public bool TurnsOut(double s) => _turn0 && s < Out;

        public CarPose At(double s)
        {
            if (s <= Out) return _turn0 ? Turn(_rear0, _north0, s) : Swerve(_rear0, StandZ(Lane), DriveZ(Lane), _dir, s);
            if (s <= In) return Middle(_a + _dir * (s - Out), DriveZ(Lane), _dir, 0);
            s = Math.Min(s, Length) - In;
            var x = _a + _dir * _cruise;
            if (!_turn1) return Swerve(x, DriveZ(Lane), StandZ(Lane), _dir, s);
            if (s <= SwerveWay) return Swerve(x, DriveZ(Lane), StandZ(Lane), _dir, s);
            x += _dir * SwerveX;
            s -= SwerveWay;
            if (s <= TURN_WAY) return Turn(x, Lane, s);
            return Swerve(x, DriveZ(_north1), StandZ(_north1), -_dir, s - TURN_WAY);
        }

        static CarPose Middle(double x, double z, double hx, double hz) => new(x + hx * AXLE, z + hz * AXLE, hx, hz);

        static CarPose Swerve(double x, double fromZ, double toZ, double dir, double s)
        {
            var side = toZ > fromZ ? 1 : -1;
            var late = s > SwerveWay / 2;
            var angle = (late ? Math.Max(0, SwerveWay - s) : s) / SWERVE_RADIUS;
            var (sin, cos) = (JsTrig.Sin(angle), JsTrig.Cos(angle));
            var along = late ? SwerveX - SWERVE_RADIUS * sin : SWERVE_RADIUS * sin;
            var over = SWERVE_RADIUS * (1 - cos);
            return Middle(x + dir * along, late ? toZ - side * over : fromZ + side * over, dir * cos, side * sin);
        }

        static CarPose Turn(double x, bool north, double s)
        {
            var (dir, side) = (Facing(north), north ? -1 : 1);
            var angle = Math.Min(Math.PI, s / TURN_RADIUS);
            var (sin, cos) = (JsTrig.Sin(angle), JsTrig.Cos(angle));
            return Middle(x + dir * TURN_RADIUS * sin, StandZ(north) + side * TURN_RADIUS * (1 - cos), dir * cos, side * sin);
        }

        /// <summary>The fastest a car may go here and still be slow enough for what comes next, and stand at the end.</summary>
        public double Limit(double s)
        {
            var most = Math.Min(Actions.RIDE_SPEED, Math.Sqrt(2 * BRAKE * Math.Max(0, Length - s)));
            if (s < Out) return Math.Min(most, _turn0 ? TURN_SPEED : SWERVE_SPEED);
            most = Slow(most, s, In, SWERVE_SPEED);
            if (!_turn1) return most;
            var round = In + SwerveWay;
            return s <= round + TURN_WAY ? Slow(most, s, round, TURN_SPEED) : Math.Min(most, SWERVE_SPEED);
        }

        static double Slow(double most, double s, double from, double speed) =>
            Math.Min(most, Math.Sqrt(speed * speed + 2 * BRAKE * Math.Max(0, from - s)));

        /// <summary>
        /// How far ahead the car lays claim to the road: where it could stop, and the whole of any pulling out, turning or
        /// pulling in that it has begun or could no longer stop before.
        /// </summary>
        public double Claim(double s, double speed)
        {
            var end = Math.Min(Length, s + speed * speed / (2 * BRAKE));
            if (end > 1e-9 && s < Out) end = Math.Max(end, Out);
            if (end > In + 1e-9) end = Length;
            return end;
        }

        /// <summary>About how long it takes, in seconds, with a moment for the others on the road.</summary>
        public double Seconds => 2.5 + Actions.GET_IN + Actions.GET_OUT + Out / (_turn0 ? TURN_SPEED : SWERVE_SPEED) + _cruise / Actions.RIDE_SPEED +
            (_turn1 ? 2 * SwerveWay / SWERVE_SPEED + TURN_WAY / TURN_SPEED : SwerveWay / SWERVE_SPEED);
    }

    /// <summary>The nearest place along a kerb where a car can stand and get away again, whichever way it goes.</summary>
    public static double PickUpX(double x) => Math.Clamp(x, WEST + 3, EAST - 3);

    /// <summary>The nearest place along a kerb where a car that comes from there can pull in.</summary>
    public static double SetDownX(double fromX, double x, bool north)
    {
        x = Math.Clamp(x, WEST + 3, EAST - 3);
        var dir = x >= fromX ? 1 : -1;
        if (Facing(north) == dir) return x;
        var room = SwerveX + TURN_ROOM + AXLE;
        return Math.Clamp(x, WEST + room, EAST - room);
    }

    /// <summary>
    /// The way of somebody already out on the road (from a save made before cars kept to it): as if they had pulled out
    /// far enough back to be on the driving line here.
    /// </summary>
    public static (double FromX, bool FromNorth, double Along) Under(double x, double toX)
    {
        var dir = toX >= x ? 1 : -1;
        return (x - dir * SwerveX, dir > 0, SwerveWay);
    }

    /// <summary>On the carriageway, not on a pavement.</summary>
    public static bool On(double x, double z) => z > SOUTH_KERB && z < NORTH_KERB && x > WEST && x < EAST;

    /// <summary>Of a straight step on foot, the metres that go along the road and the metres that go across it.</summary>
    public static (double Along, double Across) OnFoot(double ax, double az, double bx, double bz)
    {
        var across = Math.Max(0, Math.Min(Math.Max(az, bz), NORTH_KERB) - Math.Max(Math.Min(az, bz), SOUTH_KERB));
        var wide = Math.Abs(bz - az);
        if (wide < 1e-9) return (az > SOUTH_KERB && az < NORTH_KERB ? Math.Abs(bx - ax) : 0, 0);
        return (Math.Abs(bx - ax) * across / wide, across);
    }

    /// <summary>How far along the road somebody who crosses it may end up: nearly straight over.</summary>
    public static double Slant(double across) => 0.25 * across + 0.1;

    /// <summary>Two cars nearer each other than they may be: room in front, behind and beside is counted in.</summary>
    public static bool TooNear(in CarPose a, in CarPose b, double ends, double sides)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z;
        double l = HALF_LENGTH + ends / 2, w = HALF_WIDTH + sides / 2;
        if (dx * dx + dz * dz >= 4 * (l * l + w * w)) return false;
        var cos = Math.Abs(a.Hx * b.Hx + a.Hz * b.Hz);
        var sin = Math.Abs(a.Hx * b.Hz - a.Hz * b.Hx);
        double alongs = l + l * cos + w * sin, across = w + w * cos + l * sin;
        return Math.Abs(dx * a.Hx + dz * a.Hz) < alongs && Math.Abs(dx * a.Hz - dz * a.Hx) < across &&
            Math.Abs(dx * b.Hx + dz * b.Hz) < alongs && Math.Abs(dx * b.Hz - dz * b.Hx) < across;
    }

    /// <summary>How far somebody is from the car's body: 0 inside it.</summary>
    public static double Distance(in CarPose car, double x, double z)
    {
        double dx = x - car.X, dz = z - car.Z;
        var along = Math.Max(0, Math.Abs(dx * car.Hx + dz * car.Hz) - HALF_LENGTH);
        var across = Math.Max(0, Math.Abs(dx * car.Hz - dz * car.Hx) - HALF_WIDTH);
        return Math.Sqrt(along * along + across * across);
    }
}
