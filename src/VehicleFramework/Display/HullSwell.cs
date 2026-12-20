using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// A hull's motion on the water's open waves (display only: the simulation's water is flat, so the hull's physics, its collisions and
/// its speed are untouched). Each frame the drawn surface (<see cref="ModContext.WaterSurface"/>) is read under nine points of the hull's
/// bottom; their mean is the water the hull floats in, and their difference along and across it the slope it lies on, so waves shorter
/// than the hull average out under it. The hull then follows as a floating body does: buoyancy by how much of its draft is in the water
/// (a rate of sqrt(g / draft): a skiff of a few centimetres' draft takes every wave, a deep ship only the long ones), never pulled
/// down harder than gravity, so a light hull leaves a crest it was thrown off and falls back. The water damps a heavy hull's motion
/// and hardly a light one's (<see cref="LightDamping"/>), which bounces and rocks on after each wave. Whoever is on the hull is drawn moved
/// with it (<see cref="ModContext.SetCarrierMotion"/>). A hull with its ramp down lies still: what stands on its open deck is in the world.
/// It takes the waves only as far as it has room for them (<see cref="VehicleSnapshot.Room"/>: the shore, a pier, another hull) and not at all
/// standing while it is boarded, eased in and out, so its drawn motion does not pass through what it lies against nor shake whoever steps on.
/// How deep its drawn stern is in the drawn water tells how much of its screw pushes (<see cref="Immersed"/>; the sound and the wake go by it).
/// </summary>
sealed class HullSwell(ModContext mod)
{
    /// <summary>
    /// The damping ratio of a hull of <see cref="LightMass"/> kilograms or less, what each tenfold of mass over it adds, and the most; how
    /// fast the roll follows next to the pitch.
    /// </summary>
    const float LightDamping = 0.25f, DampingPerDecade = 0.1f, MaxDamping = 0.5f, LightMass = 400, RollShare = 0.8f;
    /// <summary>
    /// The most of its draft's buoyancy a hull pushed under gets, for a light hull (a slap of 4 g) and what each tenfold of mass takes off it
    /// down to <see cref="MinSunk"/>; the least draft reckoned with (units), the largest tilt (radians) and how fast a hull in the air loses its turning (per second).
    /// </summary>
    const float LightSunk = 5, SunkPerDecade = 1.2f, MinSunk = 2, MinDraft = 1, MaxTilt = 0.4f, AirDrag = 3;
    /// <summary>
    /// The tilt: the least half span the water's slope is read over (units; the chop shorter than that does not rock a hull), the fastest it
    /// follows the slope (rad/s) and its damping ratio.
    /// </summary>
    const float MinSpan = 20, MaxTiltRate = 5, TiltDamping = 0.6f;
    /// <summary>
    /// The share of gravity a light hull above its float line falls back with (it hangs over a crest it left longer than it would: the
    /// feel of a boat thrown by the sea), and what each tenfold of mass adds, up to 1.
    /// </summary>
    const float LightFall = 0.55f, FallPerDecade = 0.25f;
    /// <summary>
    /// Planing: how much of its Froude number squared (its speed squared over g times its length) a hull's stiffness on the water grows by,
    /// so a short hull at speed takes the chop hard and leaves the crests, and the fastest a hull's heave follows the water (rad/s).
    /// </summary>
    const float Planing = 3, MaxRate = 20;
    /// <summary>
    /// How far over the water's level a hull's bottom may be and still be in the waves (units): a hull the simulation lifts a little
    /// (its bow up under power) stays in them.
    /// </summary>
    const float Clear = 6;
    /// <summary>
    /// The longest step of the motion (seconds), and the frame gap past which a hull is put on the surface at once.
    /// </summary>
    const float MaxStep = 1f / 120, Gap = 0.5f;
    /// <summary>
    /// Below these (units, units/s, radians) a hull on flat water is at rest and forgotten.
    /// </summary>
    const float RestHeave = 0.02f, RestTilt = 0.0005f;

    /// <summary>
    /// A hull's motion: its heave over the water's level and its tilts with their rates, and the surface it floated in a frame ago.
    /// </summary>
    internal record struct Ride(float Heave, float HeaveRate, float Pitch, float PitchRate, float Roll, float RollRate, float Surface);

    readonly Dictionary<VehicleId, Ride> _rides = [];

    /// <summary>
    /// How fast a hull's share of the waves follows where it lies (per second), and the speed (units/s) under which a hull being boarded lies
    /// still.
    /// </summary>
    const float ShareRate = 0.5f, BoardStill = VehicleExits.ExitSpeed;
    /// <summary>
    /// The room (<see cref="VehicleSnapshot.Room"/>) under which a hull lies still, as a share of the room it takes the waves fully in
    /// (<see cref="HullRoom.Open"/>).
    /// </summary>
    const float CalmShare = 0.2f;
    /// <summary>
    /// How deep the drawn stern's bottom must be in the drawn water for its screw to push fully, as a share of its draft, and the least (units).
    /// </summary>
    const float ScrewShare = 0.5f, MinScrew = 0.5f;

    /// <summary>
    /// Each hull's share of the waves now (0: it lies still, 1: it takes them fully).
    /// </summary>
    readonly Dictionary<VehicleId, float> _shares = [];

    /// <summary>
    /// The pose a vehicle is drawn at after <paramref name="seconds"/> of game time: a hull afloat rides the waves, any other is as it was; its
    /// motion off its simulated pose, and how much of its screw is in the water.
    /// </summary>
    internal (Vector3 Position, Quaternion Rotation, HullMotion Motion, float Screw) Pose(VehicleSnapshot v, Vector3 position, Quaternion rotation,
        float seconds)
    {
        bool known = _rides.TryGetValue(v.Id, out var ride);
        bool afloat = !v.Destroyed && v.Definition.Medium == VehicleMedium.Water && position.Y - v.Definition.Size.Y / 2 < WorldWater.Height + Clear;
        if (!afloat && !known) return (position, rotation, HullMotion.None, 1);

        float share = afloat ? Share(v, seconds) : 0;
        // Out of the waves (lifted out, wrecked, its ramp down, lying close to something) it comes to rest rather than snapping back: flat
        // water under it.
        var (surface, pitch, roll) = afloat && v.RampLowered <= 0 && share > 0 ? Water(v.Definition, position, rotation) : default;
        if (share < 1) (surface, pitch, roll) = (surface * share, pitch * share, roll * share);
        bool flat = surface == 0 && pitch == 0 && roll == 0;
        if (!known && flat) return (position, rotation, HullMotion.None, 1);

        ride = known && seconds <= Gap ? Moved(ride, v.Definition, v.Load, v.Speed, surface, pitch, roll, seconds) : new Ride(surface, 0, pitch, 0, roll, 0, surface);
        if (flat && AtRest(ride))
        {
            _rides.Remove(v.Id);
            return (position, rotation, HullMotion.None, 1);
        }

        _rides[v.Id] = ride;
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, ride.Pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, ride.Roll);
        var motion = new HullMotion(position, new Vector3(0, ride.Heave, 0), rotation * tilt * Quaternion.Conjugate(rotation));
        mod.SetCarrierMotion(v.Id.Carrier, motion.Pivot, motion.Offset, motion.Turn);
        var drawn = rotation * tilt;
        return (motion.Moved(position), drawn, motion, afloat ? Screw(v, motion.Moved(position), drawn) : 1);
    }

    /// <summary>
    /// The hull's share of the waves after <paramref name="seconds"/>: following where it lies at <see cref="ShareRate"/>, at once for one first seen.
    /// </summary>
    float Share(VehicleSnapshot v, float seconds)
    {
        float wanted = Openness(v.Room, HullRoom.Open(v.Definition), v.Boarding && MathF.Abs(v.Speed) < BoardStill);
        float share = _shares.TryGetValue(v.Id, out float was) && seconds <= Gap ? was + Math.Clamp(wanted - was, -ShareRate * seconds, ShareRate * seconds) : wanted;
        _shares[v.Id] = share;
        return share;
    }

    /// <summary>
    /// The share of the waves a hull with <paramref name="room"/> round it takes, of the <paramref name="open"/> room it takes them fully in:
    /// none close to something (<see cref="CalmShare"/> of it or less) or <paramref name="boarded"/> standing, all in open water, eased between.
    /// </summary>
    internal static float Openness(float room, float open, bool boarded)
    {
        if (boarded) return 0;
        if (!(room < open)) return 1;

        float x = Math.Clamp((room / open - CalmShare) / (1 - CalmShare), 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>
    /// How much of the hull's screw is in the drawn water, drawn at <paramref name="position"/> and <paramref name="rotation"/>: by how deep its
    /// stern's bottom is in it (<see cref="Immersed"/>).
    /// </summary>
    float Screw(VehicleSnapshot v, Vector3 position, Quaternion rotation)
    {
        var d = v.Definition;
        var stern = position + Vector3.Transform(new Vector3(0, -d.Size.Y / 2, -d.Size.Z / 2), rotation);
        return Immersed(mod.WaterSurface(stern) - stern.Y, Draft(d, v.Load));
    }

    /// <summary>
    /// How much of a screw under a stern <paramref name="depth"/> units deep in the water pushes, for a hull of <paramref name="draft"/>: all of it
    /// from <see cref="ScrewShare"/> of the draft down, none out of the water, in a straight line between.
    /// </summary>
    internal static float Immersed(float depth, float draft) => Math.Clamp(depth / MathF.Max(MinScrew, ScrewShare * draft), 0, 1);

    /// <summary>
    /// How deep a hull of <paramref name="d"/> carrying <paramref name="load"/> kilograms floats (units).
    /// </summary>
    static float Draft(VehicleDefinition d, float load) => MathF.Max((d.Hull ?? new WaterHull()).Draft * (d.Mass + load) / MathF.Max(d.DesignMass, 1), MinDraft);

    /// <summary>
    /// The water under the hull: the mean lift of the surface over the water's level under nine points of its bottom, and the tilts
    /// (about its x and z, radians) that lay it on the surface's slope along and across it.
    /// </summary>
    (float Surface, float Pitch, float Roll) Water(VehicleDefinition d, Vector3 position, Quaternion rotation)
    {
        float sum = 0, front = 0, back = 0, right = 0, left = 0;
        float across = MathF.Max(d.Size.X / 2, MinSpan), along = MathF.Max(d.Size.Z / 2, MinSpan);
        for (int i = -1; i <= 1; i++)
        {
            for (int k = -1; k <= 1; k++)
            {
                var at = position + Vector3.Transform(new Vector3(i * across, 0, k * along), rotation);
                float lift = mod.WaterSurface(at) - WorldWater.Height;
                sum += lift;
                if (k > 0) front += lift;
                if (k < 0) back += lift;
                if (i > 0) right += lift;
                if (i < 0) left += lift;
            }
        }

        // A hull smaller than the span its slope is read over floats in the water under itself, chop and all.
        float under = across > d.Size.X / 2 || along > d.Size.Z / 2 ? Under(d, position, rotation) : sum / 9;
        return (under, -MathF.Atan((front - back) / (6 * along)), MathF.Atan((right - left) / (6 * across)));
    }

    /// <summary>
    /// The mean lift of the surface under the hull's middle and the middles of its bottom's four edges.
    /// </summary>
    float Under(VehicleDefinition d, Vector3 position, Quaternion rotation)
    {
        float sum = mod.WaterSurface(position);
        foreach (var (x, z) in (ReadOnlySpan<(int, int)>)[(-1, 0), (1, 0), (0, -1), (0, 1)])
            sum += mod.WaterSurface(position + Vector3.Transform(new Vector3(x * d.Size.X / 2, 0, z * d.Size.Z / 2), rotation));

        return sum / 5 - WorldWater.Height;
    }

    /// <summary>
    /// The motion of a hull of <paramref name="d"/> carrying <paramref name="load"/> kilograms at <paramref name="speed"/> after
    /// <paramref name="seconds"/> in water that came to <paramref name="surface"/> with the slopes' tilts.
    /// </summary>
    internal static Ride Moved(Ride r, VehicleDefinition d, float load, float speed, float surface, float pitch, float roll, float seconds)
    {
        if (seconds <= 0) return r;

        float draft = Draft(d, load);
        float froude = speed * speed / (VehiclePhysics.Gravity * MathF.Max(d.Size.Z, 1));
        float rate = MathF.Min(MathF.Sqrt(VehiclePhysics.Gravity / draft * (1 + Planing * froude)), MaxRate), rising = (surface - r.Surface) / seconds;
        float held = VehiclePhysics.Gravity / (rate * rate), tilting = MathF.Min(rate, MaxTiltRate);
        float decades = MathF.Max(0, MathF.Log10((d.Mass + load) / LightMass));
        float fall = MathF.Min(LightFall + FallPerDecade * decades, 1);
        float damping = MathF.Min(LightDamping + DampingPerDecade * decades, MaxDamping), most = MathF.Max(LightSunk - SunkPerDecade * decades, MinSunk);
        int steps = (int)MathF.Ceiling(seconds / MaxStep);
        float dt = seconds / steps;
        for (int i = 1; i <= steps; i++)
        {
            float water = r.Surface + (surface - r.Surface) * i / steps;
            float sunk = Math.Clamp(1 + (water - r.Heave) / held, 0, most);
            bool wet = sunk > 0;
            float lift = VehiclePhysics.Gravity * (sunk - 1) * (sunk < 1 ? fall : 1);
            r.HeaveRate += (lift - (wet ? 2 * damping * rate * (r.HeaveRate - rising) : 0)) * dt;
            r.Heave += r.HeaveRate * dt;
            if (wet) r.PitchRate += (tilting * tilting * (pitch - r.Pitch) - 2 * TiltDamping * tilting * r.PitchRate) * dt;
            if (wet) r.RollRate += RollShare * (RollShare * tilting * tilting * (roll - r.Roll) - 2 * TiltDamping * tilting * r.RollRate) * dt;
            // In the air nothing turns it, and what it turned with dies away.
            if (!wet) (r.PitchRate, r.RollRate) = (r.PitchRate * (1 - AirDrag * dt), r.RollRate * (1 - AirDrag * dt));
            r.Pitch = Math.Clamp(r.Pitch + r.PitchRate * dt, -MaxTilt, MaxTilt);
            r.Roll = Math.Clamp(r.Roll + r.RollRate * dt, -MaxTilt, MaxTilt);
        }

        return r with { Surface = surface };
    }

    /// <summary>
    /// Whether the hull rides the waves now.
    /// </summary>
    internal bool Riding(VehicleId id) => _rides.ContainsKey(id);

    /// <summary>
    /// The height of a hull's water line in its frame as drawn at <paramref name="drawn"/>: where the simulation floats it on the flat water,
    /// carried with its heave.
    /// </summary>
    internal float Line(VehicleId id, Vector3 drawn) => WorldWater.Height - (drawn.Y - (_rides.TryGetValue(id, out var ride) ? ride.Heave : 0));

    internal static bool AtRest(Ride r) =>
        MathF.Abs(r.Heave) < RestHeave && MathF.Abs(r.HeaveRate) < RestHeave && MathF.Abs(r.Pitch) < RestTilt && MathF.Abs(r.Roll) < RestTilt;

    internal void Forget(IReadOnlyList<VehicleSnapshot> now)
    {
        foreach (var id in _rides.Keys.Where(id => !now.Any(v => v.Id == id)).ToArray()) _rides.Remove(id);
        foreach (var id in _shares.Keys.Where(id => !now.Any(v => v.Id == id)).ToArray()) _shares.Remove(id);
    }
}
