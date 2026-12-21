using System.Numerics;
using BepuPhysics;
using Meitou.Data.World;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The forces on a water vehicle's hull, one physics step at a time, after Kerner's water interaction model (Just Cause 3): its closed hull
/// (<see cref="HullShape"/>) is clipped at the water's surface each step (the sea's waves at the step's time, <see cref="HullSea.Water"/>), and
/// on each wet piece act: the water's pressure at its depth at its centre of pressure (it floats, rights itself and is pushed along a wave's
/// slope); the pressure of the water it moves into, and the pull of the water it leaves, by the square of its speed across it (what damps its
/// motion, holds it across and lifts a bow driven into a wave); the slam of the water a face crossing the surface strikes, harder the flatter
/// the face (an impact stops the hull but never throws it back: what the faces' pressure does in a step is bounded by what stops them); and
/// the waves its bobbing makes (radiation damping, linear: a settled hull stops bobbing). Its way along its length is resisted as the
/// water resists it on calm water (<see cref="Resistance"/>, which its top speed is worked out with), not by the faces' pressure, which its
/// way only lifts (a bow raised by its rake, a planing bottom trimmed up). The water moves with the waves (their rate of rising), so the hull is
/// carried on them, not held back. The water is taken as dense as floats the design mass at the draft (<see cref="HullShape.Density"/>). The
/// water it moves with it (<see cref="HullInertia.Added"/>) is worked out of its wet part each step.
/// The screw (<see cref="HullScrew"/>) pushes and brakes at its place by how deep it is in the water (<see cref="Immersed"/>): out of it,
/// nothing but the air holds a hull. In the water the screw pushes either way at once: a throttle or a brake against the way it goes is the
/// drive's push against it (on top of the resistance; astern <see cref="WaterHull.Astern"/> of it), so a hull stops under power and goes on the
/// other way with no coasting first. Its keel holds it across, and its rudder turns it (<see cref="Turn"/>). Aground, only the body's collision
/// holds it.
/// </summary>
internal static class HullDynamics
{
    /// <summary>
    /// The water's density for what is not the displacement fit (kg a unit³: 1000 kg/m³).
    /// </summary>
    const float Water = 1;
    /// <summary>
    /// The resistance law (<see cref="Resistance"/>): the share of the shaft power the empirical laws give that is the water's resistance
    /// times the speed (a working hull's propulsive efficiency); the Admiralty coefficient of a blunt hull and what a fine entrance adds to it
    /// (Δ^⅔ V³ / P, tonnes, knots, kW); Crouch's constant of a blunt hull and what a fine entrance adds (mph over √(hp / lb)); the hull speed
    /// over the root of the waterline length (knots, metres); and the wall: from <see cref="WallFrom"/> of the hull speed the power a
    /// displacing hull needs grows by <see cref="Wall"/> times the fourth power of the share past it. Calibrated on the stock hulls' targets and
    /// real craft (a 41 m, 600 t trawler on 1,190 kW at 13 kn; a 6 m, 1.7 t runabout on 149 kW at 40 kn; a 15 ft skiff; a 12.8 m, 12.8 t hull on
    /// 110 kW at 7.5 kn, 91% of its hull speed).
    /// </summary>
    const double Propulsive = 0.65, AdmiraltyBlunt = 110, AdmiraltyFine = 400, CrouchBlunt = 100, CrouchFine = 240, HullSpeed = 2.43,
        WallFrom = 0.7, Wall = 1000;
    /// <summary>
    /// Knots and miles an hour in metres a second, pounds in a kilogram and watts in a horsepower.
    /// </summary>
    const double Knot = 0.514444, Mile = 0.44704, Pounds = 2.20462, Horsepower = 745.7;
    /// <summary>
    /// A screw's response by the hull's design mass: the root of its tonnes in seconds, from <see cref="LeastResponse"/> to
    /// <see cref="MostResponse"/>; paddles answer in <see cref="PaddleResponse"/>.
    /// </summary>
    const float LeastResponse = 1, MostResponse = 15, PaddleResponse = 0.5f;
    /// <summary>
    /// A flat side's drag across (its full ½ρ on its lateral area) is a keel's <see cref="WaterHull.SideDrag"/> of this.
    /// </summary>
    const float FullSide = 40;
    /// <summary>
    /// The pressure on a face moving into the water and the pull on one leaving it, as shares of the water's dynamic pressure on its speed across
    /// the face (½ρv²).
    /// </summary>
    const float PressureDrag = 1, SuctionDrag = 0.4f;
    /// <summary>
    /// The radiation damping: the pressure on a face moving across at a speed, over ρ √(g T) times that speed (T the design draft).
    /// </summary>
    const float Radiation = 0.5f;
    /// <summary>
    /// The most a face crossing the surface is slammed, as a share of the water's dynamic pressure (a flat bottom's); a face at a deadrise β is
    /// slammed π / (2 tan β) of it (Wagner's wedge).
    /// </summary>
    const float MostSlam = 20;
    /// <summary>
    /// The speed from which the keel holds the hull at its pivot point in full (units per second; 0.5 m/s).
    /// </summary>
    const float PivotSpeed = 5;
    /// <summary>
    /// How fast the turn rate follows the steering (per second).
    /// </summary>
    const float TurnResponse = 3;
    /// <summary>
    /// How far from its middle the hull's pivot point lies (a share of its length), the throttle from which the screw's wash turns it
    /// in full, and the share of that wash going astern (the screw then pulls the water off the rudder).
    /// </summary>
    const float PivotShare = 0.25f, WashThrottle = 0.04f, AsternWash = 0.35f;
    /// <summary>
    /// The rudder's area as a share of the hull's lateral area under the water (its length by its draft), the most it lifts (its lift
    /// coefficient) and the least lever it turns the hull with, as a share of its length.
    /// </summary>
    const float RudderShare = 0.04f, RudderLift = 1.2f, LeastLever = 0.25f;
    /// <summary>
    /// The speed (units per second) above which the hull's way is its motion's direction, not its throttle's.
    /// </summary>
    const float MovingSpeed = 1;
    /// <summary>
    /// How fast the keel kills the sideways speed on top of the drag (per second).
    /// </summary>
    const float SideHold = 0.5f;
    /// <summary>
    /// The least <see cref="WaterHull.TurnLengths"/> the turn rate is worked out with.
    /// </summary>
    const float MinTurnLengths = 0.1f;
    /// <summary>
    /// How deep the stern's bottom must be in the water for its screw to push fully, as a share of the draft, and the least (units).
    /// </summary>
    const float ScrewShare = 0.5f, MinScrew = 0.5f;
    /// <summary>
    /// The least draft reckoned with (units), and the least area of a wet piece reckoned with (units²).
    /// </summary>
    const float MinDraft = 1, LeastArea = 1e-6f;
    /// <summary>
    /// A hull's hold on its place while nothing drives it (<see cref="Moor"/>): the period it swings about its place in (seconds), how damped
    /// that swing is (a share of critical) and the most the hold pulls (in g), which it reaches at <see cref="MoorReach"/>.
    /// </summary>
    const float MoorPeriod = 20, MoorDamping = 0.3f, MoorHold = 0.1f;
    /// <summary>
    /// For how long a hull let go under way runs on before it takes its place, and the speed under which it takes it at once (units per
    /// second).
    /// </summary>
    const float RunOn = 10, RunOnSpeed = 5;

    [ThreadStatic] static Vector3[]? t_points;
    [ThreadStatic] static float[]? t_depths, t_rates;
    [ThreadStatic] static List<HullShape.WetFace>? t_wet;

    /// <summary>
    /// One step of <paramref name="dt"/> seconds in <paramref name="water"/>: the water's forces on the hull's wet part (its buoyancy
    /// <paramref name="afloat"/> of it: a wreck's hull fills); then, with any of it under the water, the drive and the brake by the screw's
    /// immersion (<see cref="Vehicle.Immersion"/>), the resistance, the keel and the turn.
    /// </summary>
    public static void Step(Vehicle v, VehiclePhysics physics, DriveInput input, float watts, float dt, float afloat = 1, HullSea.Water water = default)
    {
        var d = v.Definition;
        var hull = d.Hull ?? new WaterHull();
        var shape = HullShape.Of(d);
        var body = physics.Simulation.Bodies[v.Body];
        var pose = body.Pose;
        var origin = pose.Position - Vector3.Transform(d.CentreOfMass, pose.Orientation);
        var wet = Wet(shape, pose, origin, water);
        // The water moved with the hull is carried by the water's own motion: with it, the hull rides a long wave as the water does.
        var moved = WaterMotion(shape, t_rates!);
        var carried = v.WaterWas is { } was ? moved - was : Vector3.Zero;
        v.WaterWas = moved;
        v.Immersion = Immersed(ScrewDepth(d, pose, origin, water), Draft(d, hull, v.Mass));
        if (wet.Count == 0)
        {
            v.Added = default;
            return;
        }

        var forward = Vector3.Transform(Vector3.UnitZ, pose.Orientation);
        var across = Vector3.Transform(Vector3.UnitX, pose.Orientation);
        var up = Vector3.Transform(Vector3.UnitY, pose.Orientation);
        var velocity = body.Velocity.Linear;
        var spin = body.Velocity.Angular;
        float along = Vector3.Dot(velocity, forward), yaw = Vector3.Dot(spin, up);
        float density = shape.Density, mass = v.Mass;
        float area = 0;
        foreach (var f in wet) area += f.Area.Length();

        // The most pressure a face may take in a step: what stops its share of the hull's mass, by its share of the hull's surface facing its
        // motion (half of it), never more (Kerner's stopping force): an impact stops the hull but never throws it back.
        float stops = 2 * mass / (dt * shape.Surface);
        float radiation = Radiation * density * MathF.Sqrt(VehiclePhysics.Gravity * MathF.Max(hull.Draft, MinDraft));
        var forces = new Forces();
        var middle = Vector3.Zero;
        float buoyancy = 0, depth = 0;
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var f in wet)
        {
            var vector = f.Area;
            float size = vector.Length();
            if (size < LeastArea) continue;

            var normal = vector / size;
            var centre = f.Middle;
            var r = centre - pose.Position;
            middle += centre * size;

            // The water's pressure at its depth, at its centre of pressure.
            var lift = -density * VehiclePhysics.Gravity * f.Depth * afloat * vector;
            buoyancy += lift.Y;
            forces.Add(lift, f.Pressure - pose.Position);

            // Its motion across the water, the water rising with the waves, less the hull's way along its length and its turn.
            var moving = velocity + Vector3.Cross(spin, r) - new Vector3(0, f.Rate, 0) - forward * along - Vector3.Cross(up * yaw, r);
            float into = Vector3.Dot(moving, normal);
            float dynamic = density * into * into / 2;
            float pressure = into > 0 ? PressureDrag * dynamic + (f.Crossing ? Slam(normal) * dynamic : 0) : -SuctionDrag * dynamic;
            pressure = Math.Clamp(pressure + radiation * into, -stops * MathF.Abs(into), stops * MathF.Abs(into));

            // The way lifts a face it drives into the water: a raked bow, a bottom trimmed up.
            float driven = along * Vector3.Dot(forward, normal);
            float planing = driven > 0 ? MathF.Min(PressureDrag * density * driven * driven / 2, stops * driven) : 0;
            forces.Add(-pressure * vector - new Vector3(0, planing * vector.Y, 0), r);

            var local = Vector3.Transform(centre - origin, Quaternion.Conjugate(pose.Orientation));
            (low, high) = (Vector3.Min(low, local), Vector3.Max(high, local));
            depth = MathF.Max(depth, MathF.Max(f.DepthA, MathF.Max(f.DepthB, f.DepthC)));
        }

        middle /= area;
        float share = MathF.Min(1, area / MathF.Max(shape.WetArea, LeastArea));
        var inertia = body.LocalInertia.InverseInertiaTensor;
        v.Added = HullInertia.Added(high.Z - low.Z, high.X - low.X, depth, buoyancy / VehiclePhysics.Gravity, density, inertia.ZZ > 0 ? 1 / inertia.ZZ : 0);

        // The keel holds the hull at its pivot point, a quarter of its length toward the end it moves to, not at its middle: turning,
        // the other end swings out, as a ship's stern does.
        float way = MathF.Abs(along) > MovingSpeed ? MathF.Sign(along) : MathF.Sign(input.Throttle);
        var pivot = forward * (PivotShare * d.Size.Z * Math.Clamp(MathF.Abs(along) / PivotSpeed, MathF.Abs(input.Throttle), 1) * way);
        float side = Vector3.Dot(velocity + Vector3.Cross(spin, pivot), across);
        float screwing = Follow(v, d, input, along, dt);
        float push = Drive(d, hull, screwing, along, watts) * v.Immersion;

        // The driver's brake beyond the screw: the least the definition gives (all of it with the engine stopped), never past a stop.
        if (input.Brake > 0 && MathF.Abs(along) > 0 && !(v.Adrift > 0))
        {
            float against = MathF.Max(0, -push * MathF.Sign(along)), least = input.Brake * d.Braking * mass * v.Immersion;
            if (least > against) push -= MathF.Sign(along) * MathF.Min(least - against, MathF.Abs(along) / dt * HullInertia.Along(mass));
        }

        var screw = Vector3.Transform(HullScrew.Position(d) - d.CentreOfMass, pose.Orientation);
        forces.Add(forward * push, screw);
        // On the hull's middle plane: at the heeled wet centroid it yawed the hull into its heel, and a fast hull wove ever wider.
        var drag = middle - pose.Position;
        // Resisted in full while half its wetted surface is in: a planing hull runs on a part of it, which its resistance law already counts.
        forces.Add(-forward * (Resistance(d, MathF.Abs(along), mass) * MathF.Sign(along) * MathF.Min(1, 2 * share)), drag - across * Vector3.Dot(drag, across));
        float keel = hull.SideDrag / FullSide * Water * d.Size.Z * hull.Draft / 2;
        forces.Add(across * ((-keel * side * MathF.Abs(side) - side * mass * SideHold) * share), pivot);

        if (v.Anchor is { } anchor) forces.Add(Held(anchor, pose.Position, velocity, mass), Vector3.Zero);

        HullInertia.Apply(body, forces.Force, forces.Torque, v.Added, dt, carried);
        Turn(v, body, d, hull, input with { Throttle = screwing }, push, dt);
    }

    /// <summary>
    /// Whether a hull holds its place (<see cref="Vehicle.Anchor"/>): while nothing drives it (no order, no direct control, no fight, not carried,
    /// not a wreck) it holds the place where it was let go, and a place pulled further than the hold reaches (<see cref="MoorReach"/>: a coast,
    /// a shove) drags after it, as an anchor does; driven, it lets go. Left to the water, a parked hull wandered off on the waves by hundreds of
    /// metres in minutes, and onto the shore; taken only once it came to rest, a light boat at sea never did. One let go under way (its
    /// driver gone, its order dropped) first runs on for <see cref="RunOn"/> seconds or until it is slow, with no screw, brake or hold
    /// (<see cref="Vehicle.Adrift"/>; decided by the user: held at once, a ship stopped within a second), and takes the place it has got to.
    /// </summary>
    public static void Moor(Vehicle v, float dt)
    {
        var route = v.Route;
        bool driven = route.Goal is not null || route.Final is not null || route.Tactic is not null || route.Steering;
        var at = new Vector2(v.Position.X, v.Position.Z);
        if (driven || v.Destroyed || v.Carrier is not null) (v.Anchor, v.Adrift) = (null, 0);
        else if (v.Anchor is not { } anchor)
        {
            if (v.GroundSpeed > RunOnSpeed && v.Adrift < RunOn) v.Adrift += dt;
            else (v.Anchor, v.Adrift) = (at, 0);
        }
        else if (Vector2.Distance(at, anchor) is var off && off > MoorReach) v.Anchor = at + (anchor - at) * (MoorReach / off);
    }

    /// <summary>
    /// How far off its place a hull's hold pulls it with all it has (units): past it, the place drags.
    /// </summary>
    static float MoorReach => MoorHold * VehiclePhysics.Gravity / (2 * MathF.PI / MoorPeriod * (2 * MathF.PI / MoorPeriod));

    /// <summary>
    /// The hold of a hull of <paramref name="mass"/> kilograms at <paramref name="at"/> going <paramref name="velocity"/> on its place
    /// <paramref name="anchor"/>, across the water only: a soft, damped spring (a swing of <see cref="MoorPeriod"/>), no more than
    /// <see cref="MoorHold"/> g, which takes the waves' drift and lets the hull ride them.
    /// </summary>
    static Vector3 Held(Vector2 anchor, Vector3 at, Vector3 velocity, float mass)
    {
        float rate = 2 * MathF.PI / MoorPeriod;
        var off = new Vector2(at.X, at.Z) - anchor;
        var pull = -mass * (rate * rate * off + 2 * MoorDamping * rate * new Vector2(velocity.X, velocity.Z));
        float most = MoorHold * VehiclePhysics.Gravity * mass, length = pull.Length();
        if (length > most) pull *= most / length;
        return new Vector3(pull.X, 0, pull.Y);
    }

    /// <summary>
    /// The wet pieces of <paramref name="shape"/> where the body stands in <paramref name="water"/>, in the world.
    /// </summary>
    static List<HullShape.WetFace> Wet(HullShape shape, RigidPose pose, Vector3 origin, HullSea.Water water)
    {
        int count = shape.Vertices.Length;
        if (t_points is null || t_points.Length < count) (t_points, t_depths, t_rates) = (new Vector3[count], new float[count], new float[count]);
        t_wet ??= [];
        var (points, depths, rates) = (t_points, t_depths!, t_rates!);
        for (int i = 0; i < count; i++)
        {
            var point = origin + Vector3.Transform(shape.Vertices[i], pose.Orientation);
            var (surface, rate) = water.At(point.X, point.Z);
            (points[i], depths[i], rates[i]) = (point, surface - point.Y, rate);
        }

        HullShape.Clip(points, shape.Triangles, depths, rates, t_wet);
        return t_wet;
    }

    /// <summary>
    /// How the water under <paramref name="shape"/> moves, from how fast it rises under each of its corners (<paramref name="rates"/>): its
    /// surface's pitch rate about the hull's x, its rise (units a second) and its roll rate about the hull's z (radians a second), the rise's
    /// mean and its slopes along and across the hull fitted by least squares.
    /// </summary>
    static Vector3 WaterMotion(HullShape shape, float[] rates)
    {
        var corners = shape.Vertices;
        int count = corners.Length;
        float rise = 0, x = 0, z = 0;
        for (int i = 0; i < count; i++) (rise, x, z) = (rise + rates[i], x + corners[i].X, z + corners[i].Z);
        (rise, x, z) = (rise / count, x / count, z / count);
        float alongRise = 0, along = 0, acrossRise = 0, across = 0;
        for (int i = 0; i < count; i++)
        {
            float dz = corners[i].Z - z, dx = corners[i].X - x, r = rates[i] - rise;
            (alongRise, along, acrossRise, across) = (alongRise + dz * r, along + dz * dz, acrossRise + dx * r, across + dx * dx);
        }

        // Its bow rising turns it about -x, its +x side rising about +z.
        return new Vector3(along > 0 ? -alongRise / along : 0, rise, across > 0 ? acrossRise / across : 0);
    }

    /// <summary>
    /// How hard a face with outward <paramref name="normal"/> crossing the surface is slammed going into the water, as a share of the water's
    /// dynamic pressure: a face looking down by its deadrise (π / (2 tan β), no more than <see cref="MostSlam"/>); none looking sideways or up.
    /// </summary>
    static float Slam(Vector3 normal)
    {
        if (!(normal.Y < 0)) return 0;

        float flat = -normal.Y, steep = MathF.Sqrt(MathF.Max(0, 1 - flat * flat));
        return steep * MostSlam < MathF.PI / 2 * flat ? MostSlam : MathF.PI / 2 * flat / steep;
    }

    /// <summary>
    /// The water's forces on a hull for one step, summed: the force and its torque about the centre of mass (world axes).
    /// </summary>
    struct Forces
    {
        public Vector3 Force, Torque;

        /// <summary>
        /// <paramref name="force"/> at <paramref name="offset"/> from the centre of mass.
        /// </summary>
        public void Add(Vector3 force, Vector3 offset)
        {
            Force += force;
            Torque += Vector3.Cross(offset, force);
        }
    }

    /// <summary>
    /// How deep the screw of <paramref name="d"/> lies in the water (units; below 0 out of it).
    /// </summary>
    static float ScrewDepth(VehicleDefinition d, RigidPose pose, Vector3 origin, HullSea.Water water)
    {
        var point = origin + Vector3.Transform(HullScrew.Position(d), pose.Orientation);
        return water.At(point.X, point.Z).Height - point.Y;
    }

    /// <summary>
    /// The screw's share of its full push now (<see cref="Vehicle.ScrewShare"/>, signed: ahead or astern), moved for one step toward what its
    /// driver asks (<see cref="Asked"/>) at its response's rate (<see cref="ResponseOf"/>): to go the other way it first comes back to idle,
    /// where its gear is shifted. With the engine stopped it runs down to idle.
    /// </summary>
    static float Follow(Vehicle v, VehicleDefinition d, DriveInput input, float along, float dt)
    {
        float asked = v.EngineRuns || d.Power.Source == PowerSource.Manual ? Asked(input, along, v.Anchor is not null || v.Adrift > 0) : 0;
        float now = v.ScrewShare, step = dt / ResponseOf(d);
        float toward = now * asked < 0 ? 0 : asked;
        now = now < toward ? MathF.Min(toward, now + step) : MathF.Max(toward, now - step);
        return v.ScrewShare = now;
    }

    /// <summary>
    /// What a driver's <paramref name="input"/> asks of the screw on a hull going <paramref name="along"/>: its throttle, else its brake as the
    /// screw turned against its way. A hull that is <paramref name="moored"/> (<see cref="Moor"/>, or running on to its place) leaves that to its hold and its least
    /// brake, and idles its screw: braked by it against every surge of the waves, a parked hull's engine worked to and fro with them.
    /// </summary>
    static float Asked(DriveInput input, float along, bool moored)
    {
        if (input.Throttle != 0) return Math.Clamp(input.Throttle, -1, 1);

        return input.Brake > 0 && !moored && MathF.Abs(along) > MovingSpeed ? -MathF.Sign(along) * MathF.Min(1, input.Brake) : 0;
    }

    /// <summary>
    /// How long <paramref name="d"/>'s screw takes from idle to full (seconds): its <see cref="WaterHull.Response"/>, else by its size, the root
    /// of its design mass in tonnes (a skiff's second, a 600 t ship's fifteen); paddles answer at once.
    /// </summary>
    public static float ResponseOf(VehicleDefinition d)
    {
        if (d.Hull?.Response is { } response) return response;
        if (d.Power.Source == PowerSource.Manual) return PaddleResponse;

        return Math.Clamp(MathF.Sqrt(d.DesignMass / 1000), LeastResponse, MostResponse);
    }

    /// <summary>
    /// The drive: the screw's push at <paramref name="share"/> of it (<see cref="HullScrew"/>; astern <see cref="WaterHull.Astern"/> of it),
    /// whichever way the hull goes (against its way, its push from rest). Nothing holds it to the top speed: the water does. Paddlers keep the
    /// pace given them (a paddled hull's <see cref="VehicleDefinition.TopSpeed"/>, and <see cref="TopSpeeds.Astern"/> astern).
    /// </summary>
    static float Drive(VehicleDefinition d, WaterHull hull, float share, float along, float watts)
    {
        if (share == 0) return 0;
        float scale = share * (share < 0 ? hull.Astern : 1);
        if (along * share < 0) return scale * HullScrew.Thrust(d, watts, 0);
        if (d.Power.Source == PowerSource.Manual && MathF.Abs(along) > (share < 0 ? TopSpeeds.Astern(d) : d.TopSpeed)) return 0;

        return scale * HullScrew.Thrust(d, watts, MathF.Abs(along));
    }

    /// <summary>
    /// The water's resistance to a hull of <paramref name="d"/> weighing <paramref name="mass"/> kilograms going <paramref name="speed"/> units a
    /// second along its length on calm water (a force in the world's units), from what it is: its displacement, its waterline length and its
    /// form's entrance (<see cref="HullForm.Entrance"/>: a fine bow is the better hull), times its <see cref="WaterHull.Drag"/>. Whichever of two
    /// laws needs the less power: displacing, the Admiralty relation (power as its displacement to the ⅔ and the speed's cube) with a wall
    /// near its hull speed (2.43 √L knots), set by its length; planing, Crouch's (power as its weight and the speed's square), which a light,
    /// powerful hull reaches past the hump between them. Each law gives the shaft power, of which <see cref="Propulsive"/> is the water's.
    /// </summary>
    public static float Resistance(VehicleDefinition d, float speed, float mass)
    {
        if (!(speed > 0 && mass > 0)) return 0;

        var hull = d.Hull ?? new WaterHull();
        double entrance = Math.Clamp((hull.Form ?? new HullForm()).Entrance, 0, 1);
        double metres = speed / 10.0, knots = metres / Knot, length = Math.Max(HullShape.Of(d).Length / 10.0, 0.1);
        double past = Math.Max(0, knots / (HullSpeed * Math.Sqrt(length)) - WallFrom);
        double displacing = Math.Pow(mass / 1000.0, 2.0 / 3) * knots * knots * knots / (AdmiraltyBlunt + AdmiraltyFine * entrance)
            * (1 + Wall * past * past * past * past) * 1000;
        double crouch = metres / Mile / (CrouchBlunt + CrouchFine * entrance), planing = mass * Pounds * crouch * crouch * Horsepower;
        return (float)(Propulsive * Math.Min(displacing, planing) / metres * 10 * hull.Drag);
    }

    /// <summary>
    /// The least deceleration (units per second squared) a hull of <paramref name="mass"/> kilograms on <paramref name="watts"/> stops
    /// from any speed up to its top speed going <paramref name="way"/> (1 ahead, -1 astern) with its brake full on: its screw's push from rest
    /// against that way, with the water it moves along with it, the least at the end of the stop where the resistance is gone; no less than its
    /// <see cref="VehicleDefinition.Braking"/>. Its screw comes to it only after <see cref="StopLag"/>. What the drivers plan its stops by.
    /// </summary>
    public static float Stopping(VehicleDefinition d, float mass, float watts, float way)
    {
        var hull = d.Hull ?? new WaterHull();
        if (!(watts > 0 && mass > 0)) return d.Braking;

        return MathF.Max(d.Braking, HullScrew.Thrust(d, watts, 0) * (way > 0 ? hull.Astern : 1) / HullInertia.Along(mass));
    }

    /// <summary>
    /// The seconds a hull of <paramref name="d"/> under way loses to its screw before it stops at <see cref="Stopping"/>: back to idle from full
    /// and on to full the other way, as much as it goes on at its speed (half the second leg's).
    /// </summary>
    public static float StopLag(VehicleDefinition d) => 1.5f * ResponseOf(d);

    /// <summary>
    /// How much of a screw under a stern <paramref name="depth"/> units deep in the water pushes, for a hull of <paramref name="draft"/>: all of it
    /// from <see cref="ScrewShare"/> of the draft down, none out of the water, in a straight line between.
    /// </summary>
    internal static float Immersed(float depth, float draft) => Math.Clamp(depth / MathF.Max(MinScrew, ScrewShare * draft), 0, 1);

    /// <summary>
    /// How deep a hull of <paramref name="d"/> weighing <paramref name="mass"/> kilograms floats (units).
    /// </summary>
    internal static float Draft(VehicleDefinition d, WaterHull hull, float mass) => MathF.Max(hull.Draft * mass / MathF.Max(d.DesignMass, 1), MinDraft);

    /// <summary>
    /// The screw's share of its full push now, signed by the way it pushes the hull (1: full ahead, -1: full astern;
    /// <see cref="Vehicle.ScrewShare"/>, following its driver at its response's rate). What its engine's work and sound go by.
    /// </summary>
    public static float Screw(Vehicle v) => v.ScrewShare;

    /// <summary>
    /// The rudder turns the hull by the water that passes it: the hull's own way through the water (the turn rate that keeps its arc's radius
    /// at <see cref="WaterHull.TurnLengths"/> body lengths, no more than its turn rate), or the screw's wash on it while the engine pushes
    /// (<see cref="WaterHull.Wash"/> of its turn rate from <see cref="WashThrottle"/> on, a third of that astern), whichever is more: a ship
    /// turns short with a kick of the engine, slowly, and not at all lying still with it idle. Positive steering swings the nose toward the
    /// hull's +x going ahead and the other way going astern. The turn rate asked is followed at <see cref="TurnResponse"/>, but no faster
    /// than the rudder's moment turns the hull with the water it moves (its lift on the water passing it, the way and the screw's wash, at its
    /// lever from the centre of mass): a ship takes seconds to start and stop a turn, a boat swings at once. The spin about the other axes is kept.
    /// </summary>
    static void Turn(Vehicle v, BodyReference body, VehicleDefinition d, WaterHull hull, DriveInput input, float push, float dt)
    {
        var up = Vector3.Transform(Vector3.UnitY, body.Pose.Orientation);
        var forward = Vector3.Transform(Vector3.UnitZ, body.Pose.Orientation);
        float along = Vector3.Dot(body.Velocity.Linear, forward);
        float way = MathF.Abs(along) > MovingSpeed ? MathF.Sign(along) : MathF.Sign(input.Throttle);
        var spin = body.Velocity.Angular;
        float now = Vector3.Dot(spin, up);
        float flow = MathF.Min(hull.TurnRate, MathF.Abs(along) / (MathF.Max(hull.TurnLengths, MinTurnLengths) * d.Size.Z));
        float wash = hull.TurnRate * hull.Wash * MathF.Min(1, MathF.Abs(input.Throttle) / WashThrottle) * (input.Throttle < 0 ? AsternWash : 1);
        float wanted = Math.Clamp(input.Steer, -1, 1) * way * MathF.Max(flow, wash);
        float change = (wanted - now) * MathF.Min(1, TurnResponse * dt);

        float swept = HullScrew.Wash(d, MathF.Max(push, 0), MathF.Abs(along)) / 10;
        float rudder = RudderShare * d.Size.Z * hull.Draft / 100, lever = MathF.Max(MathF.Abs(HullScrew.Position(d).Z - d.CentreOfMass.Z), LeastLever * d.Size.Z) / 10;
        float moment = 1000 * Water * rudder * RudderLift * swept * swept / 2 * lever * 100;
        float inverse = body.LocalInertia.InverseInertiaTensor.YY;
        float turning = inverse > 0 ? 1 / inverse + v.Added.Angular.Y : 0;
        if (turning > 0) change = Math.Clamp(change, -moment / turning * dt, moment / turning * dt);
        body.Velocity.Angular = spin + up * change;
    }

    /// <summary>
    /// The speed the hull makes at full throttle on <paramref name="watts"/> weighing <paramref name="mass"/> kilograms (units per second): where
    /// its drive meets the water's resistance (<see cref="TopSpeeds.Hull"/>). An engine's top speed is that very speed on its full power with
    /// its design mass; a paddled hull's is the pace given it, which its paddlers may not reach and never pass.
    /// </summary>
    public static float Attainable(VehicleDefinition d, float watts, float mass)
    {
        float makes = TopSpeeds.Hull(d, watts, mass: mass);
        return d.Power.Source == PowerSource.Manual ? MathF.Min(makes, d.TopSpeed) : makes;
    }
}
