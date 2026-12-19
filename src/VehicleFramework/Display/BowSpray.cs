using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The white water a hull under way throws off its bow (display only): for the hulls nearest the camera that are afloat and going ahead,
/// spray kept up on both cheeks of the bow (<c>mod/vehicle_spray.pu</c>), by the hull's Froude number (its speed over √(g × its length)):
/// none below <see cref="From"/>, where a bow wave stays smooth, full from <see cref="Full"/>, where it breaks. So a short hull sprays at a
/// low speed and a long one only near its top. The spray leaves the stem and its particles stay in the bow's frame (the systems'
/// <c>keep_local</c>): thrown in the world, they fell behind a fast hull and the spray seemed to start half way along it. Seen from the hull
/// it flies out and aft, the further aft the faster the hull goes. One of three systems by rate, picked by the strength; on tracked points
/// renewed each frame.
/// </summary>
sealed class BowSpray(ModContext mod)
{
    const string Effect = "vehicle_bow_spray_";
    /// <summary>
    /// How many hulls throw spray at once (the nearest to the camera) and how far from it (units).
    /// </summary>
    const int MaxHulls = 4;
    const float Reach = 2500;
    /// <summary>
    /// The Froude numbers the spray starts and is full at.
    /// </summary>
    const float From = 0.25f, Full = 0.45f;
    /// <summary>
    /// Where the spray leaves, aft of the stem along the water line (beams). Only there: spray kept up along the side, in spots or end to
    /// end, showed as separate clouds riding with the hull.
    /// </summary>
    const float StemAft = 0.03f;
    /// <summary>
    /// The throw's speed out from the hull (units per second, the systems') and the share of the hull's speed it is aimed aft by.
    /// </summary>
    const float Throw = 16, Sweep = 0.3f;
    /// <summary>
    /// The spray's size at its start and at full, the beam it is drawn for (units) with the least and most that scales it by, and how long a
    /// kept system emits past its last renewal (seconds).
    /// </summary>
    const float WeakSize = 0.5f, FullSize = 0.9f, DrawnBeam = 30, MinBeamSize = 0.7f, MaxBeamSize = 1.4f, Renewal = 0.3f;
    static readonly int[] Sides = [-1, 1];

    readonly List<(VehicleSnapshot Vehicle, Vector3 Position, Quaternion Rotation, float Froude, float Distance)> _offered = [];
    /// <summary>
    /// The system each hull keeps on each side of its bow.
    /// </summary>
    readonly Dictionary<(VehicleId Vehicle, int Side), string> _kept = [];
    readonly HashSet<(VehicleId, int)> _wanted = [];

    internal void Offer(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 camera)
    {
        if (v.Speed <= 0 || v.RampLowered > 0 || !WakeEffects.Afloat(v, position)) return;

        float froude = v.Speed / MathF.Sqrt(VehiclePhysics.Gravity * MathF.Max(v.Definition.Size.Z, 1));
        float d2 = Vector3.DistanceSquared(position, camera);
        if (froude > From && d2 <= Reach * Reach) _offered.Add((v, position, rotation, froude, d2));
    }

    /// <summary>
    /// After the frame's offers: the nearest hulls' spray kept, the others' stopped.
    /// </summary>
    internal void Show()
    {
        _wanted.Clear();
        if (_offered.Count > 0 && mod.HasEffect(Effect + "1"))
        {
            _offered.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < _offered.Count && i < MaxHulls; i++) Throws(_offered[i].Vehicle, _offered[i].Position, _offered[i].Rotation, _offered[i].Froude);
        }

        _offered.Clear();
        if (_kept.Count == _wanted.Count) return;

        foreach (var key in _kept.Keys.Where(k => !_wanted.Contains(k)).ToArray())
        {
            mod.StopEffect(_kept[key], Anchor(key.Vehicle, key.Side, default, default));
            _kept.Remove(key);
        }
    }

    void Throws(VehicleSnapshot v, Vector3 position, Quaternion rotation, float froude)
    {
        var size = v.Definition.Size;
        float strength = Math.Clamp((froude - From) / (Full - From), 0, 1);
        float scale = (WeakSize + (FullSize - WeakSize) * strength) * Math.Clamp(MathF.Pow(size.X / DrawnBeam, 0.25f), MinBeamSize, MaxBeamSize);
        int rate = strength < 1f / 3 ? 1 : strength < 2f / 3 ? 2 : 3;
        var ahead = Vector3.Transform(Vector3.UnitZ, rotation) with { Y = 0 };
        foreach (int side in Sides) Spray(v, position, rotation, ahead, side, StemAft * size.X, Effect + rate, scale);
    }

    /// <summary>
    /// Keeps <paramref name="name"/> at <paramref name="aft"/> units aft of the stem along the water line on <paramref name="side"/>, thrown out
    /// from the hull and aft by its speed.
    /// </summary>
    void Spray(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 ahead, int side, float aft, string name, float scale)
    {
        var (at, outward) = HullOutline.FromStem(v.Definition.Size, side, aft);
        var point = position + Vector3.Transform(new Vector3(at.X, 0, at.Y), rotation);
        var away = (Vector3.Transform(new Vector3(outward.X, 0, outward.Y), rotation) with { Y = 0 }) * Throw - ahead * (Sweep * v.Speed);
        // The system's +z turned to the way the spray goes, its x along the hull.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(away.X, away.Z));
        var anchor = Anchor(v.Id, side, point with { Y = mod.WaterSurface(point) }, turn);
        Keep((v.Id, side), name, anchor.Sized(scale).LitTranslucent().AtFullResolution());
    }

    /// <summary>
    /// Keeps <paramref name="name"/> on a hull's side (another rate's stopped first).
    /// </summary>
    void Keep((VehicleId, int) key, string name, EffectAnchor anchor)
    {
        if (_kept.TryGetValue(key, out var playing) && playing != name)
        {
            mod.StopEffect(playing, anchor);
            _kept.Remove(key);
        }

        if (mod.KeepEffect(name, anchor, Renewal)) _kept[key] = name;
        _wanted.Add(key);
    }

    static EffectAnchor Anchor(VehicleId id, int side, Vector3 at, Quaternion turn) =>
        EffectAnchor.Tracked(string.Create(CultureInfo.InvariantCulture, $"bow spray {side} {id.Value}"), at, turn);
}
