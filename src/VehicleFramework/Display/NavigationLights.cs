using System.Globalization;
using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The vehicles' navigation lights (<see cref="VehicleDefinition.NavigationLights"/>) while they shine (<see cref="VehicleSnapshot.NavigationShine"/>):
/// each a glow of its colour (the lamps' glass glow, <c>vehicle_lamp_glow</c>) seen within its arc from the camera. Display only.
/// </summary>
/// <remarks>
/// The glow's arc is shown through its size, never its tint: the engine restarts a kept effect whose tint changes, while the size is read
/// afresh every frame. Across its edge the glow shrinks to nothing (<see cref="NavigationLight.Seen"/>); outside it, it goes out as a dark
/// light does, its short-lived points fading within 0.25 s.
/// </remarks>
sealed class NavigationLights(ModContext mod)
{
    const string GlowSystem = "vehicle_lamp_glow";
    /// <summary>
    /// How long a renewal keeps a glow, and how far under a glow going out is moved to fade out of sight (units): a stopped effect's particles
    /// stay where it last was, and a moving vehicle would leave them hanging.
    /// </summary>
    const float GlowRenewal = 0.25f, GlowHide = 200;
    readonly HashSet<(int Vehicle, int Light)> _glowing = [];
    /// <summary>
    /// Each glow's anchor name, made once.
    /// </summary>
    readonly Dictionary<(int Vehicle, int Light), string> _names = [];
    /// <summary>
    /// Scratch for <see cref="Forget"/>, reused.
    /// </summary>
    readonly HashSet<int> _present = [];
    readonly List<(int Vehicle, int Light)> _gone = [];

    /// <summary>
    /// <paramref name="v"/>'s navigation lights at its pose this frame, seen from <paramref name="eye"/>.
    /// </summary>
    internal void Offer(VehicleSnapshot v, Vector3 position, Quaternion rotation, Vector3 eye)
    {
        var lights = v.Definition.NavigationLights;
        if (lights.Count == 0) return;

        bool shines = v.NavigationShine;
        var back = Quaternion.Conjugate(rotation);
        for (int i = 0; i < lights.Count; i++)
        {
            var l = lights[i];
            var key = (v.Id.Value, i);
            var at = position + Vector3.Transform(l.Position, rotation);
            float seen = shines ? l.Seen(Vector3.Transform(eye - at, back)) : 0;
            bool glows = seen > 0;
            if (!glows && !_glowing.Remove(key)) continue;

            if (glows) _glowing.Add(key);
            if (!_names.TryGetValue(key, out var name))
                _names[key] = name = string.Create(CultureInfo.InvariantCulture, $"navigation glow {v.Id.Value} {i}");
            var anchor = EffectAnchor.Tracked(name, glows ? at : at - Vector3.UnitY * GlowHide);
            mod.KeepEffect(GlowSystem, anchor.Sized(l.GlowSize * (glows ? seen : 1)), GlowRenewal, l.Colour * l.Glow);
        }
    }

    /// <summary>
    /// Drops what it keeps of vehicles no longer there.
    /// </summary>
    internal void Forget(IReadOnlyList<VehicleSnapshot> now)
    {
        if (_names.Count == 0) return;

        _present.Clear();
        for (int i = 0; i < now.Count; i++) _present.Add(now[i].Id.Value);
        _gone.Clear();
        foreach (var key in _names.Keys)
            if (!_present.Contains(key.Vehicle)) _gone.Add(key);
        foreach (var key in _gone)
        {
            _names.Remove(key);
            _glowing.Remove(key);
        }
    }
}
