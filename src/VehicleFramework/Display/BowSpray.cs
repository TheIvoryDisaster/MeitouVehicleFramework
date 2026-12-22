using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The white water a hull under way throws off its bow (display only): for the hulls nearest the camera that are afloat and going ahead,
/// kept up at both sides of the stem (<c>mod/vehicle_spray.pu</c>). The same water as a wave's on the hull (<see cref="HullSurf"/>):
/// white water that leaves the stem and runs aft along the hull's water line (<see cref="HullOutline"/>), sized by the hull's speed, so
/// it runs faster and further the faster the hull goes; and over it, from the Froude number (its speed over √(g × its length)) where a
/// bow wave breaks, the sheet the bow lifts, thrown out and aft as fast as a share of the hull's speed, so its height goes by the speed
/// (torn clumps and streaks at one speed, falling at a quarter of gravity, hung over the bow as a cloud; thrown out from the hull, the
/// white water stood off it). Its particles stay in the bow's frame (the systems' <c>keep_local</c>): thrown in the world, they fell
/// behind a fast hull and the spray seemed to start half way along it. On tracked points renewed each frame.
/// When a layer stops throwing (the bow out of the water, too slow, hidden by a wave, the hull no longer among the nearest) its effect is
/// not ended but carried on with the bow for as long as its particles live (<see cref="Slot"/>): the engine moves a kept effect only while it
/// emits, so an ended one left its particles hanging in the world where the bow had been, the hull running on through them. The engine
/// cannot stop only the emission, so a carried layer is kept at a size too small to see (<see cref="Quiet"/>): what it still emits is
/// invisible and what it threw lives out as it was (but that it stops growing: the size scales the growth too).
/// </summary>
sealed class BowSpray(ModContext mod)
{
    static readonly string[] Systems = ["vehicle_bow_churn", "vehicle_bow_sheet"];
    const int Churn = 0, Sheet = 1;
    /// <summary>
    /// How many hulls throw spray at once (the nearest to the camera) and how far from it (units).
    /// </summary>
    const int MaxHulls = 4;
    const float Reach = 2500;
    /// <summary>
    /// The Froude numbers the white water and the sheet over it start at.
    /// </summary>
    const float From = 0.12f, SheetFrom = 0.25f;
    /// <summary>
    /// Where the white water leaves, aft of the stem along the water line, and how far aft of that its way along the hull is taken to
    /// (beams); how far out from the hull it is aimed, as a share of its way along it (the white water's and the sheet's).
    /// </summary>
    const float StemAft = 0.04f, Run = 0.4f, Out = 0.12f, SheetOut = 0.6f;
    /// <summary>
    /// The hull's speed the white water is drawn for (units per second) and the least and most it is sized by: the size scales its speed
    /// along the hull, how far it gets and its particles, so it grows with the hull's speed. How long a kept system emits past its last
    /// renewal (seconds).
    /// </summary>
    const float DrawnSpeed = 50, MinSize = 0.35f, MaxSize = 1.8f, Renewal = 0.3f;
    /// <summary>
    /// How high the white water gets at size 1 (units, for whether a wave hides it); the sheet's speed up as a share of the hull's, the
    /// speed the system is drawn at (units per second), and the least and most it is sized by (a planing skiff's spray goes out flat, not
    /// up by its speed).
    /// </summary>
    const float Height = 8, Lift = 0.6f, SheetSpeed = 25, MinSheet = 0.6f, MaxSheet = 1.8f;
    /// <summary>
    /// How long a layer that stopped throwing is carried on with the bow (seconds): past its systems' longest particle life (1 s), so nothing
    /// it threw is left when it ends. The size it is carried at, too small for what it still emits to be seen.
    /// </summary>
    internal const float Coast = 1.25f, Quiet = 1e-3f;
    static readonly int[] Sides = [-1, 1];

    /// <summary>
    /// A layer's effect this frame: kept up throwing, carried on quietly with the bow, or ended.
    /// </summary>
    internal enum Act { Throw, Carry, End }

    /// <summary>
    /// One layer on one side of a hull's bow. It plays on one of two tracked points (generations): a kept effect whose tint changes is
    /// restarted by the engine, which would leave the particles it threw behind, so a new tint starts on the other point while the old one is
    /// carried on in its own tint until its particles are gone.
    /// </summary>
    internal sealed class Slot
    {
        /// <summary>
        /// Each generation's tint and how long it is still carried (infinite while it throws); null: none plays there.
        /// </summary>
        readonly (Vector3 Tint, float Left)?[] _plays = new (Vector3, float)?[2];
        int _current;

        /// <summary>
        /// Whether nothing plays on either point.
        /// </summary>
        internal bool Idle => _plays[0] is null && _plays[1] is null;

        /// <summary>
        /// The frame's step, <paramref name="seconds"/> of game time after the last: what each generation does, into <paramref name="acts"/>
        /// (cleared first) with the tint it plays in.
        /// </summary>
        internal void Step(bool throws, Vector3 tint, float seconds, List<(int Generation, Act Act, Vector3 Tint)> acts)
        {
            acts.Clear();
            if (throws && _plays[_current] is { } playing && playing.Tint != tint)
            {
                _plays[_current] = playing with { Left = MathF.Min(playing.Left, Coast + seconds) };
                _current ^= 1;
                // Two changes of tint within a carry: the oldest goes.
                if (_plays[_current] is { } oldest) acts.Add((_current, Act.End, oldest.Tint));
                _plays[_current] = null;
            }

            for (int g = 0; g < 2; g++)
            {
                if (g == _current && throws)
                {
                    _plays[g] = (tint, float.PositiveInfinity);
                    acts.Add((g, Act.Throw, tint));
                    continue;
                }
                if (_plays[g] is not { } play) continue;

                float left = float.IsPositiveInfinity(play.Left) ? Coast : play.Left - seconds;
                if (left > 0)
                {
                    _plays[g] = play with { Left = left };
                    acts.Add((g, Act.Carry, play.Tint));
                }
                else
                {
                    _plays[g] = null;
                    acts.Add((g, Act.End, play.Tint));
                }
            }
        }

        /// <summary>
        /// Ends whatever plays (the hull is gone).
        /// </summary>
        internal void End(List<(int Generation, Act Act, Vector3 Tint)> acts)
        {
            acts.Clear();
            for (int g = 0; g < 2; g++)
                if (_plays[g] is { } play) acts.Add((g, Act.End, play.Tint));
            _plays[0] = _plays[1] = null;
        }
    }

    readonly List<(VehicleSnapshot Vehicle, Vector3 Position, Quaternion Rotation, float Froude, float Distance, bool Wants)> _offered = [];
    readonly Dictionary<(VehicleId Vehicle, int Side, int Layer), Slot> _slots = [];
    readonly HashSet<VehicleId> _seen = [];
    readonly List<(int Generation, Act Act, Vector3 Tint)> _acts = [];
    readonly Func<Vector3, float> _surface = mod.WaterSurface;
    Vector3 _eye;

    /// <summary>
    /// Offers a hull with its screw <paramref name="wet"/> in the water (0: not afloat). Every hull is offered, so that spray it threw is
    /// carried on with it after it stops.
    /// </summary>
    internal void Offer(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 camera, float wet)
    {
        float froude = v.Speed / MathF.Sqrt(VehiclePhysics.Gravity * MathF.Max(v.Definition.Size.Z, 1));
        float d2 = Vector3.DistanceSquared(position, camera);
        _eye = camera;
        bool wants = v.Speed > 0 && wet > 0 && !v.Ramps.Any(r => r.Lowered > 0) && froude > From && d2 <= Reach * Reach;
        if (wants || _slots.Count > 0) _offered.Add((v, position, rotation, froude, d2, wants));
    }

    /// <summary>
    /// After the frame's offers, <paramref name="seconds"/> of game time after the last: the nearest hulls' spray kept, the rest carried on
    /// until it is gone, a gone hull's ended.
    /// </summary>
    internal void Show(float seconds)
    {
        _seen.Clear();
        _offered.Sort((a, b) => (b.Wants, a.Distance).CompareTo((a.Wants, b.Distance)));
        bool loaded = Systems.All(mod.HasEffect);
        for (int i = 0; i < _offered.Count; i++)
        {
            var (v, position, rotation, froude, _, wants) = _offered[i];
            Spray(v, position, rotation, froude, loaded && wants && i < MaxHulls, seconds);
            _seen.Add(v.Id);
        }
        _offered.Clear();

        foreach (var key in _slots.Keys.Where(k => !_seen.Contains(k.Vehicle)).ToArray())
        {
            _slots[key].End(_acts);
            Play(key, default, default, 1, _acts);
            _slots.Remove(key);
        }
    }

    void Spray(VehicleSnapshot v, Vector3 position, Quaternion rotation, float froude, bool throws, float seconds)
    {
        if (!throws && !_slots.Keys.Any(k => k.Vehicle == v.Id)) return;

        var d = v.Definition;
        float churn = Math.Clamp(v.Speed / DrawnSpeed, MinSize, MaxSize);
        float sheet = Math.Clamp(Lift * v.Speed / SheetSpeed, MinSheet, MaxSheet);
        var tint = HullSurf.Tint(v.Daylight);
        foreach (int side in Sides)
        {
            var (at, outward) = HullOutline.FromStem(d, side, StemAft * d.Size.X);
            var aft = HullOutline.FromStem(d, side, (StemAft + Run) * d.Size.X).At - at;
            var point = position + Vector3.Transform(new Vector3(at.X, 0, at.Y), rotation);
            point.Y = mod.WaterSurface(point);
            // A wave between the camera and the bow hides it: nothing new is thrown there (what flies is carried on).
            bool seen = throws && !WaterSight.Hidden(_surface, _eye, point, Height * churn);

            var along = Flat(new Vector3(aft.X, 0, aft.Y), rotation);
            var away = Flat(new Vector3(outward.X, 0, outward.Y), rotation);
            Step((v.Id, side, Churn), seen, point, Turn(along + away * Out), churn, tint, seconds);
            Step((v.Id, side, Sheet), seen && froude >= SheetFrom, point, Turn(along + away * SheetOut), sheet, tint, seconds);
        }
    }

    void Step((VehicleId Vehicle, int Side, int Layer) key, bool throws, Vector3 point, Quaternion turn, float size, Vector3 tint, float seconds)
    {
        if (!_slots.TryGetValue(key, out var slot))
        {
            if (!throws) return;
            _slots[key] = slot = new Slot();
        }

        slot.Step(throws, tint, seconds, _acts);
        Play(key, point, turn, size, _acts);
        if (slot.Idle) _slots.Remove(key);
    }

    void Play((VehicleId Vehicle, int Side, int Layer) key, Vector3 point, Quaternion turn, float size, List<(int Generation, Act Act, Vector3 Tint)> acts)
    {
        foreach (var (generation, act, tint) in acts)
        {
            var anchor = Anchor(key.Vehicle, key.Side, key.Layer, generation, point, turn);
            if (act == Act.End) mod.StopEffect(Systems[key.Layer], anchor);
            else mod.KeepEffect(Systems[key.Layer], anchor.Sized(act == Act.Throw ? size : Quiet).LitTranslucent().AtFullResolution(), Renewal, tint);
        }
    }

    static Vector3 Flat(Vector3 local, Quaternion rotation)
    {
        var flat = Vector3.Transform(local, rotation) with { Y = 0 };
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.Zero;
    }

    /// <summary>
    /// A system's +z turned to <paramref name="way"/>.
    /// </summary>
    static Quaternion Turn(Vector3 way) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(way.X, way.Z));

    static EffectAnchor Anchor(VehicleId id, int side, int layer, int generation, Vector3 at, Quaternion turn) =>
        EffectAnchor.Tracked(string.Create(CultureInfo.InvariantCulture, $"bow spray {side} {layer} {generation} {id.Value}"), at, turn);
}
