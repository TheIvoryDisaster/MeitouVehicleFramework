using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The open waves breaking on a hull (display only): for the hulls afloat nearest the camera, the drawn water (<see cref="ModContext.WaterAt"/>)
/// is read at points along the water line (its draft's, <see cref="HullDynamics.Draft"/>; <see cref="HullOutline"/>). A wave hits where the
/// water climbs the hull fast: a crest reaching it, the bow pitching down into the water. The climb is filtered over a fifth of a second (the
/// surface's fine ripples, crossed at speed, made a frame's climb mostly noise); it weighs more where the hull drives into the water (the bow
/// going ahead) and less on the side the waves come from behind (its lee: the hull's own rolling made the sheltered side throw as much).
/// While it is fast the hit lays foam in the water along the hull (<see cref="ModContext.LayWaterFoam"/>), so it takes the look of the sea's
/// own. Each time it rises past the spray's threshold the point throws sheets of spray out along the hull at the hit's peak
/// (<c>mod/vehicle_spray.pu</c>), and so do the points beside it the wave reaches too, each by its own hit: a wave strikes a stretch of hull,
/// hardest where it strikes first. Bigger the harder the hit and the sharper the crest (its fold); a point throws again only once its climb
/// has fallen back. Calm water and a hull riding a long swell with it make nothing. Few sheets and foam stamps are made a frame.
/// </summary>
sealed class HullSurf(ModContext mod)
{
    const string Spray = "vehicle_spray";
    /// <summary>
    /// How many hulls are read at once (the nearest to the camera) and how far from it (units).
    /// </summary>
    const int MaxHulls = 4;
    const float Reach = 2000;
    /// <summary>
    /// How long the climb is filtered over (seconds), and how much more a hit weighs where the point faces the way the hull goes (at its
    /// full speed ahead, by the share of its top speed).
    /// </summary>
    const float Filter = 0.2f, Drives = 0.5f;
    /// <summary>
    /// The weight of a hit on the hull's lee, and how far the point faces into the coming waves (the cosine) where it starts to grow from it and
    /// where it is whole.
    /// </summary>
    const float Lee = 0.15f, LeeFrom = -0.4f, LeeFull = 0.4f;
    /// <summary>
    /// A hit's speed (units per second the water climbs the hull, weighed) that lays foam and that lays it at its thickest; how far under the
    /// water line the water may still be and count as reaching the hull (units).
    /// </summary>
    const float FoamFrom = 4, FoamFull = 15, Touch = 3;
    /// <summary>
    /// A hit's speed that throws spray and that throws its largest; the share of the threshold the hit must fall back under before the point
    /// throws again; how much bigger the sharpest crest's sheet is (fold 1).
    /// </summary>
    const float SprayFrom = 10, SprayFull = 20, Rearm = 0.4f, SharpSheet = 0.3f;
    /// <summary>
    /// The share of the threshold a point beside a throwing one needs to throw with it, and how many points either way it spreads to.
    /// </summary>
    const float Spread = 0.5f;
    const int SpreadReach = 3;
    /// <summary>
    /// The foam along the hull: its radius in beams with its least and most (units), its strength at the least and the full hit.
    /// </summary>
    const float FoamRadius = 0.15f, MinFoamRadius = 3, MaxFoamRadius = 8, WeakFoam = 0.2f, FullFoam = 0.6f;
    /// <summary>
    /// The most foam stamps a frame (the engine takes 64, the wakes use some), the most sheets alive at once, how long a sheet lives (its
    /// particles' longest life; seconds), and the frame gap past which nothing is measured.
    /// </summary>
    const int MaxFoam = 32, MaxSheets = 40;
    const float SheetSeconds = 2, Gap = 0.25f;
    /// <summary>
    /// A sheet's size at the least and the full hit (its throw scales with it, so its height by the square), how far each sheet's own size
    /// strays from that either way (a share), the beam it is drawn for (units), with the least and most that scales it by, how far ahead
    /// of the point it starts by the hull's speed there (seconds), and the length of water line one sheet covers (units: a longer piece
    /// throws up to three side by side).
    /// </summary>
    const float WeakSheet = 0.8f, FullSheet = 1.5f, Stray = 0.25f, DrawnBeam = 30, MinBeamSize = 0.8f, MaxBeamSize = 1.3f, Lead = 0.15f;
    const float SheetSpan = 14;

    /// <summary>
    /// A hull's probes and what each read: the water over its point of the water line a frame ago (units), the filtered climb, where the
    /// point was, whether it may throw (the climb fell back since its last sheet), and the peak of a hit rising past the threshold (0: none);
    /// this frame's surface there, the way out, the point's motion, the crest's fold and the weighed hit (0: none).
    /// </summary>
    sealed class Hull(Vector3 size, HullOutline.Probe[] probes)
    {
        public readonly Vector3 Size = size;
        public readonly HullOutline.Probe[] Probes = probes;
        public readonly float[] Over = new float[probes.Length];
        public readonly float[] Climb = new float[probes.Length];
        public readonly Vector3[] At = new Vector3[probes.Length];
        public readonly bool[] Armed = new bool[probes.Length];
        public readonly float[] Peak = new float[probes.Length];
        public readonly Vector3[] Surface = new Vector3[probes.Length];
        public readonly Vector3[] Outward = new Vector3[probes.Length];
        public readonly Vector3[] Motion = new Vector3[probes.Length];
        public readonly float[] Fold = new float[probes.Length];
        public readonly float[] Hit = new float[probes.Length];
        public bool Known;
    }

    readonly List<(VehicleSnapshot Vehicle, Vector3 Position, Quaternion Rotation, float Line, float Distance)> _offered = [];
    readonly Dictionary<VehicleId, Hull> _hulls = [];
    readonly HashSet<VehicleId> _read = [];
    /// <summary>
    /// When each live sheet ends (game seconds).
    /// </summary>
    readonly List<float> _sheets = [];
    float _clock;
    int _stamps;
    /// <summary>
    /// The points that threw this frame, with their hits' shares.
    /// </summary>
    readonly List<(int Probe, float Share)> _thrown = [];

    internal void Offer(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 camera)
    {
        if (v.RampLowered > 0) return;

        float d2 = Vector3.DistanceSquared(position, camera);
        var d = v.Definition;
        if (d2 <= Reach * Reach) _offered.Add((v, position, rotation, HullDynamics.Draft(d, d.Hull ?? new WaterHull(), d.Mass + v.Load) - d.Size.Y / 2, d2));
    }

    /// <summary>
    /// After the frame's offers, <paramref name="seconds"/> of game time after the last: the nearest hulls read, the others forgotten.
    /// </summary>
    internal void Show(float seconds)
    {
        _read.Clear();
        if (seconds > 0)
        {
            _clock += seconds;
            _stamps = 0;
            _sheets.RemoveAll(end => end <= _clock);
            _offered.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < _offered.Count && i < MaxHulls; i++)
            {
                var (v, position, rotation, line, _) = _offered[i];
                Read(v, position, rotation, line, seconds);
                _read.Add(v.Id);
            }
        }
        else foreach (var o in _offered) _read.Add(o.Vehicle.Id);

        _offered.Clear();
        if (_hulls.Count > _read.Count)
            foreach (var id in _hulls.Keys.Where(id => !_read.Contains(id)).ToArray()) _hulls.Remove(id);
    }

    void Read(VehicleSnapshot v, Vector3 position, Quaternion rotation, float line, float seconds)
    {
        var size = v.Definition.Size;
        if (!_hulls.TryGetValue(v.Id, out var hull) || hull.Size != size) _hulls[v.Id] = hull = new Hull(size, HullOutline.Probes(size));

        bool measured = hull.Known && seconds <= Gap;
        hull.Known = true;
        var ahead = Flat(Vector3.Transform(Vector3.UnitZ * MathF.Sign(v.Speed), rotation));
        float going = Math.Clamp(MathF.Abs(v.Speed) / MathF.Max(v.Definition.TopSpeed, 1), 0, 1);
        _thrown.Clear();
        for (int i = 0; i < hull.Probes.Length; i++)
        {
            var at = position + Vector3.Transform(new Vector3(hull.Probes[i].At.X, line, hull.Probes[i].At.Y), rotation);
            if (Measure(hull, i, at, rotation, measured, seconds, ahead, going) is { } share) _thrown.Add((i, share));
        }

        foreach (var (i, share) in _thrown)
        {
            Throw(hull, i, share);
            SpreadFrom(hull, i, -1);
            SpreadFrom(hull, i, 1);
        }
    }

    /// <summary>
    /// Reads point <paramref name="i"/> of the water line, now at <paramref name="at"/>: its filtered climb and weighed hit, the foam a fast one
    /// lays; the share of a hit past its peak that throws (null: none).
    /// </summary>
    float? Measure(Hull hull, int i, Vector3 at, Quaternion rotation, bool measured, float seconds, Vector3 ahead, float going)
    {
        var probe = hull.Probes[i];
        var water = mod.WaterAt(at);
        float over = water.Height - at.Y;
        var (wasOver, wasAt) = (hull.Over[i], hull.At[i]);
        (hull.Over[i], hull.At[i], hull.Hit[i]) = (over, at, 0);
        if (!measured)
        {
            (hull.Climb[i], hull.Armed[i], hull.Peak[i]) = (0, true, 0);
            return null;
        }

        var outward = Flat(Vector3.Transform(new Vector3(probe.Out.X, 0, probe.Out.Y), rotation));
        hull.Climb[i] += ((over - wasOver) / seconds - hull.Climb[i]) * (1 - MathF.Exp(-seconds / Filter));
        float hit = hull.Climb[i] * Weight(outward, ahead, going, water.Heading);
        if (hit < SprayFrom * Rearm) hull.Armed[i] = true;
        if (over < -Touch) return null;

        hull.Hit[i] = hit;
        (hull.Surface[i], hull.Outward[i], hull.Motion[i], hull.Fold[i]) = (at with { Y = water.Height }, outward, (at - wasAt) / seconds, water.Fold);
        if (hit >= FoamFrom) Foam(hull.Surface[i], outward, probe.Length, hull.Size.X, Share(hit, FoamFrom, FoamFull));
        return Peaked(hull, i, hit);
    }

    /// <summary>
    /// What a hit weighs at a point facing <paramref name="outward"/>: more where the hull drives into the water, less on its lee from waves
    /// travelling along <paramref name="heading"/> (none: no lee).
    /// </summary>
    static float Weight(Vector3 outward, Vector3 ahead, float going, Vector2 heading)
    {
        float drives = 1 + Drives * going * MathF.Max(0, Vector3.Dot(outward, ahead));
        if (heading == Vector2.Zero) return drives;

        float facing = -(outward.X * heading.X + outward.Z * heading.Y);
        float t = Math.Clamp((facing - LeeFrom) / (LeeFull - LeeFrom), 0, 1);
        return drives * (Lee + (1 - Lee) * t * t * (3 - 2 * t));
    }

    /// <summary>
    /// A hit past the threshold throws once, at its peak: the peak's share when it has just passed (null: not now).
    /// </summary>
    static float? Peaked(Hull hull, int i, float hit)
    {
        if (hull.Armed[i] && hit >= SprayFrom) hull.Peak[i] = MathF.Max(hull.Peak[i], hit);
        if (hull.Peak[i] <= 0 || hit >= hull.Peak[i]) return null;

        float share = Share(hull.Peak[i], SprayFrom, SprayFull);
        (hull.Peak[i], hull.Armed[i]) = (0, false);
        return share;
    }

    /// <summary>
    /// The points beside a throwing one, going <paramref name="way"/> along the water line, that the wave reaches too throw with it, each by its
    /// own hit, until one it does not.
    /// </summary>
    void SpreadFrom(Hull hull, int from, int way)
    {
        for (int k = 1; k <= SpreadReach; k++)
        {
            int j = from + way * k;
            if (j < 0 || j >= hull.Probes.Length || hull.Hit[j] < SprayFrom * Spread) return;
            if (!hull.Armed[j]) continue;

            (hull.Peak[j], hull.Armed[j]) = (0, false);
            Throw(hull, j, Share(hull.Hit[j], SprayFrom * Spread, SprayFull));
        }
    }

    /// <summary>
    /// Point <paramref name="i"/> throws: sheets side by side along the piece of water line it stands for.
    /// </summary>
    void Throw(Hull hull, int i, float share)
    {
        float length = hull.Probes[i].Length;
        int sheets = Math.Clamp((int)MathF.Round(length / SheetSpan), 1, 3);
        var along = Vector3.Cross(Vector3.UnitY, hull.Outward[i]);
        for (int s = 0; s < sheets; s++)
        {
            var at = hull.Surface[i] + along * (((s + 0.5f) / sheets - 0.5f) * length);
            Sheet(at, hull.Outward[i], hull.Motion[i], hull.Size.X, share, MathF.Max(0, hull.Fold[i]));
        }
    }

    /// <summary>
    /// Foam along the hull at a hit: a band the length of water line the probe stands for, just outside it.
    /// </summary>
    void Foam(Vector3 at, Vector3 outward, float length, float beam, float share)
    {
        if (_stamps >= MaxFoam) return;

        float radius = Math.Clamp(FoamRadius * beam, MinFoamRadius, MaxFoamRadius);
        var middle = at + outward * (radius * 0.3f);
        var reach = Vector3.Cross(Vector3.UnitY, outward) * (length / 2);
        if (mod.LayWaterFoam(middle - reach, middle + reach, radius, WeakFoam + (FullFoam - WeakFoam) * share)) _stamps++;
    }

    /// <summary>
    /// A sheet of spray thrown out from the hull at <paramref name="at"/>, ahead by the point's motion, bigger on a sharper crest
    /// (<paramref name="fold"/>); true when it plays.
    /// </summary>
    bool Sheet(Vector3 at, Vector3 outward, Vector3 velocity, float beam, float share, float fold)
    {
        if (_sheets.Count >= MaxSheets) return false;

        var point = at + (velocity with { Y = 0 }) * Lead;
        // The system's +z turned to the way out, its x along the hull.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(outward.X, outward.Z));
        float size = (WeakSheet + (FullSheet - WeakSheet) * share) * Math.Clamp(MathF.Pow(beam / DrawnBeam, 0.25f), MinBeamSize, MaxBeamSize)
            * (1 + SharpSheet * MathF.Min(1, fold)) * (1 + Stray * (2 * Random.Shared.NextSingle() - 1));
        if (!mod.PlayEffect(Spray, EffectAnchor.At(point, turn).Sized(size).LitTranslucent().AtFullResolution(), SheetSeconds)) return false;

        _sheets.Add(_clock + SheetSeconds);
        return true;
    }

    /// <summary>
    /// How far <paramref name="value"/> is from <paramref name="from"/> to <paramref name="full"/>, 0 to 1.
    /// </summary>
    static float Share(float value, float from, float full) => Math.Clamp((value - from) / (full - from), 0, 1);

    /// <summary>
    /// The horizontal direction of <paramref name="v"/> (zero when it has none).
    /// </summary>
    static Vector3 Flat(Vector3 v)
    {
        var flat = v with { Y = 0 };
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
    }
}
