using System.Numerics;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.World;
using Meitou.Game.Rendering.Terrain;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// Tyre tracks in the game's ground trails (PATCHES.md "Tyre tracks"; Meitou's, drawn only with the <c>trails</c>
/// switch on): each new snapshot, every grounded wheel and belt on soft ground near the camera's target presses a furrow from where its contact was to
/// where it is (<see cref="TreadContact"/>), and every foot of a walker that comes down there its sole's print. The engine has no way for a mod to press the ground, so a Harmony postfix on the host's trail update hands the frame's
/// furrows to its trail renderer. Everything it needs of the engine is looked up by name and checked: when a piece is missing or the patch
/// fails, no tracks are pressed and nothing else changes.
/// </summary>
sealed class TyreTracks
{
    /// <summary>
    /// The host type, the class of its own with the trail update (patched), its world GPU field and that one's trail renderer field.
    /// </summary>
    const string HostType = "Meitou.Game.GameHost", OwnerType = "Meitou.Game.Effects.GroundTrails", UpdateMethod = "UpdateTrails", GpuField = "Gpu", TrailsField = "Trails";
    /// <summary>
    /// How far a contact may move between two snapshots and still be pressed as one furrow (units; farther: put there, a new track starts).
    /// </summary>
    const float MaxStep = 40;
    /// <summary>
    /// The mass (kg) whose tyres press as deep as a foot; lighter press less, down to <see cref="LeastDepth"/>; the depth a furrow goes at
    /// most (of the trail's full depth).
    /// </summary>
    const float FullMass = 3000, LeastDepth = 0.5f, MostDepth = 1;
    const int MaxStamps = 128;
    /// <summary>
    /// The tracked wheels (8 each of 64 vehicles) above which the wheels of vehicles that are gone are forgotten.
    /// </summary>
    const int ForgetAbove = 64 * 8;
    /// <summary>
    /// The shortest move of a contact (units) that is pressed as a furrow.
    /// </summary>
    const float MinStep = 1e-3f;
    /// <summary>
    /// The shortest move of a long belt's half (units) that is pressed: its furrow is as wide as the belt lies across its way, which a shorter
    /// one, mostly the body's rocking, does not tell.
    /// </summary>
    const float BeltStep = 0.5f;
    /// <summary>
    /// How far a tyre is still drawn into the ground from the camera's target (the trail renderer's coarse reach).
    /// </summary>
    static readonly float Reach = TerrainTrailRenderer.Reach;

    /// <summary>
    /// The frame's furrows waiting for the trail update; the patch may run on another thread.
    /// </summary>
    static readonly List<TrailStamp> Pending = [];
    /// <summary>
    /// The trail update's field holding the host, the host's world GPU and its trail renderer fields; null until <see cref="Install"/>
    /// succeeds and after a fault.
    /// </summary>
    static volatile FieldInfo? _gpu, _trails, _hostOf;
    static ModContext? _log;
    static bool _ran;

    readonly Dictionary<(int Vehicle, int Wheel, bool Rear), Vector3> _last = [];
    /// <summary>
    /// One vehicle's contacts, reused.
    /// </summary>
    readonly List<TreadContact> _contacts = [];
    /// <summary>
    /// Which of each walker's feet stood at the last snapshot.
    /// </summary>
    readonly Dictionary<int, bool[]> _stood = [];
    /// <summary>
    /// The snapshot last pressed from, and the world.
    /// </summary>
    WorldSnapshot? _pressed;
    int _world = -1;

    /// <summary>
    /// Patches the host's trail update (from the display's registration). False, with the reason logged, when the engine no longer has what the
    /// patch needs or Harmony refuses it.
    /// </summary>
    internal static bool Install(ModContext mod)
    {
        _log = mod;
        try
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            if (typeof(ModContext).Assembly.GetType(HostType) is not { } host) return Refuse($"the engine has no {HostType}");

            if (host.Assembly.GetType(OwnerType) is not { } owner) return Refuse($"the engine has no {OwnerType}");
            if (owner.GetMethods(Own).Where(m => m.Name == UpdateMethod && m.GetParameters().Length == 0).ToArray() is not [var update])
                return Refuse($"{OwnerType} has no single {UpdateMethod}()");
            if (owner.GetFields(Own).Where(f => f.FieldType == host).ToArray() is not [var hostOf])
                return Refuse($"{OwnerType} has no single field holding its {host.Name}");
            if (host.GetField(GpuField, Own) is not { } gpu) return Refuse($"{HostType}.{GpuField} is gone");
            if (gpu.FieldType.GetField(TrailsField, Own) is not { } trails || trails.FieldType != typeof(TerrainTrailRenderer))
                return Refuse($"{gpu.FieldType.Name}.{TrailsField} is not the trail renderer");

            var postfix = new HarmonyMethod(typeof(TyreTracks), nameof(AfterUpdate));
            mod.Harmony.Patch(update, postfix: postfix);
            if (Harmony.GetPatchInfo(update)?.Postfixes.Any(p => p.owner == mod.Id) != true) return Refuse("the patch was not applied");

            (_hostOf, _gpu, _trails) = (hostOf, gpu, trails);
            return true;
        }
        catch (Exception e)
        {
            return Refuse(e.GetType().Name + ": " + e.Message);
        }
    }

    /// <summary>
    /// Once a frame (host thread): the furrows of the wheels and belts since the last snapshot, with the trails on.
    /// </summary>
    internal void Update(ModFrame frame)
    {
        if (_world != frame.WorldNumber)
        {
            (_world, _pressed) = (frame.WorldNumber, null);
            _last.Clear();
            _stood.Clear();
            lock (Pending) Pending.Clear();
        }

        var snapshot = frame.Snapshot;
        if (_trails is null || !TerrainTrails.Enabled || ReferenceEquals(snapshot, _pressed)) return;

        _pressed = snapshot;
        var focus = frame.CameraTarget;
        lock (Pending)
        {
            foreach (var v in snapshot.Vehicles)
            {
                var flat = new Vector2(v.Position.X - focus.X, v.Position.Z - focus.Z);
                if (flat.LengthSquared() > (Reach + v.Definition.Radius) * (Reach + v.Definition.Radius))
                {
                    _stood.Remove(v.Id.Value);
                    continue;
                }

                if (v.Definition.Walker is { } walker && v.Legs.Length == walker.Legs.Count && !v.Down) Tread(v, walker);
                else _stood.Remove(v.Id.Value);

                _contacts.Clear();
                TreadContact.Of(v, _contacts);
                foreach (var contact in _contacts) Roll(v, contact);
            }
        }

        if (_last.Count > ForgetAbove) Forget(snapshot.Vehicles);
    }

    /// <summary>
    /// One contact: a furrow from its last place to this one when it stands on soft ground and moved, else a new track starts.
    /// </summary>
    void Roll(VehicleSnapshot v, in TreadContact contact)
    {
        var key = (v.Id.Value, contact.Wheel, contact.Rear);
        bool had = _last.Remove(key, out var last);
        if (contact.Soft <= 0) return;

        float length = new Vector2(contact.At.X - last.X, contact.At.Z - last.Z).Length();
        if (had && contact.Run > 0 && length < BeltStep)
        {
            _last[key] = last;
            return;
        }

        _last[key] = contact.At;
        if (!had || length < MinStep || length > MaxStep || Pending.Count >= MaxStamps) return;

        Pending.Add(contact.Furrow(last, v.Definition.Mass + v.Load));
    }

    /// <summary>
    /// A walker's feet: each one that came down since the last snapshot presses its sole's print, as long and wide as the sole and
    /// the way its toes point. One first seen stands and leaves none.
    /// </summary>
    void Tread(VehicleSnapshot v, WalkerDefinition walker)
    {
        bool known = _stood.TryGetValue(v.Id.Value, out var stood) && stood!.Length == v.Legs.Length;
        if (!known) _stood[v.Id.Value] = stood = new bool[v.Legs.Length];
        for (int i = 0; i < v.Legs.Length; i++)
        {
            var (view, leg) = (v.Legs[i], walker.Legs[i]);
            bool landed = known && view.Planted && !stood![i];
            stood![i] = view.Planted;
            float soft = landed && view.Foot.Y > WorldWater.Height ? Softness(view.Ground) : 0;
            if (soft <= 0 || Pending.Count >= MaxStamps) continue;

            var along = new Vector2(MathF.Sin(view.Yaw), MathF.Cos(view.Yaw));
            var centre = new Vector2(view.Foot.X, view.Foot.Z) + along * leg.SoleAhead;
            Pending.Add(new TrailStamp(centre, along, leg.Sole.Y, leg.Sole.X, Depth(v.Definition.Mass + v.Load, soft), TrailKind.Press));
        }
    }

    /// <summary>
    /// How deep a <paramref name="mass"/> (kg) presses ground of a softness (of the trail's full depth).
    /// </summary>
    internal static float Depth(float mass, float soft) => Math.Clamp(mass / FullMass, LeastDepth, MostDepth) * soft;

    /// <summary>
    /// How soft a ground type is for a tyre (0: it leaves nothing): sand the most, the ash, the dry flats and dirt less; grass, rock, floors and
    /// decks not at all.
    /// </summary>
    internal static float Softness(GroundType ground) => ground switch
    {
        GroundType.Sand => 1,
        GroundType.Snow => 0.8f,
        GroundType.Mud => 0.6f,
        GroundType.Dirt => 0.4f,
        _ => 0,
    };

    void Forget(IReadOnlyList<VehicleSnapshot> now)
    {
        foreach (var key in _last.Keys.Where(k => !now.Any(v => v.Id.Value == k.Vehicle)).ToArray()) _last.Remove(key);
        foreach (int id in _stood.Keys.Where(k => !now.Any(v => v.Id.Value == k)).ToArray()) _stood.Remove(id);
    }

    /// <summary>
    /// The postfix: the waiting furrows go to the trail renderer, which the host made or kept this frame (none: the trails are off, they are
    /// dropped). A fault turns the tracks off for the session.
    /// </summary>
    static void AfterUpdate(object __instance)
    {
        if (_gpu is not { } gpu || _trails is not { } field) return;

        try
        {
            if (!_ran)
            {
                _ran = true;
                _log?.Log("the tyre tracks patch runs.");
            }

            lock (Pending)
            {
                if (Pending.Count == 0) return;

                if (_hostOf?.GetValue(__instance) is { } host && gpu.GetValue(host) is { } world && field.GetValue(world) is TerrainTrailRenderer trails)
                    foreach (var stamp in Pending) trails.Stamp(stamp);

                Pending.Clear();
            }
        }
        catch (Exception e)
        {
            _gpu = null;
            _log?.LogError("the tyre tracks patch failed and is off: " + e.GetType().Name + ": " + e.Message);
        }
    }

    static bool Refuse(string reason)
    {
        _log?.LogError("the vehicles' tyre tracks are not available: " + reason + ".");
        return false;
    }
}
