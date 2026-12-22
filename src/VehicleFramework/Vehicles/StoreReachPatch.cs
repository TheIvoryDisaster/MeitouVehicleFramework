using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation.Items;

namespace VehicleFramework.Vehicles;

/// <summary>
/// The patch of the engine's reach of a container's grid (PATCHES.md "Reach of a vehicle's inventories"): it measures a fixed distance to one
/// point, and a vehicle's stores go by <see cref="VehicleReach"/>. Every other container is the engine's as ever. Fails safe: without it the
/// engine's distance to the spot beside the vehicle holds.
/// </summary>
static class StoreReachPatch
{
    const string Method = "ContainerFor";

    /// <summary>
    /// What the engine says when a character is too far from a container.
    /// </summary>
    internal const string TooFar = "Out of trading range.";

    static ModContext? _mod;
    static volatile bool _failed;

    /// <summary>
    /// Installs the patch (from the framework's <see cref="IMod.Initialize"/>); refused, it is logged with its reason.
    /// </summary>
    internal static void Install(ModContext mod)
    {
        _mod = mod;
        try
        {
            if (!Apply(mod.Harmony)) mod.LogError("the vehicles' inventories keep the engine's reach: ContainerAccess.ContainerFor is not as expected");
        }
        catch (Exception e)
        {
            mod.LogError($"the vehicles' inventories keep the engine's reach: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// Patches the engine's method with <paramref name="harmony"/>; false when it is not of the shape the patch needs.
    /// </summary>
    internal static bool Apply(Harmony harmony)
    {
        if (Target() is not { } method) return false;

        harmony.Patch(method, prefix: new HarmonyMethod(typeof(StoreReachPatch), nameof(Before)));
        return true;
    }

    /// <summary>
    /// The engine's one method that answers which container a move by hand names and whether the character is near enough; null when it is not
    /// of that shape.
    /// </summary>
    internal static MethodInfo? Target()
    {
        const BindingFlags Own = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var found = typeof(ContainerAccess).GetMethods(Own).Where(m => m.Name == Method).ToArray();
        if (found.Length != 1 || found[0].ReturnType != typeof(Locks.Fixture)) return null;

        return found[0].GetParameters() is [{ Name: "world" } world, { Name: "site" } site, { Name: "who" } who, { Name: "cold", IsOut: true } cold]
            && world.ParameterType == typeof(World) && site.ParameterType == typeof(string) && who.ParameterType == typeof(CharacterId)
            && cold.ParameterType == typeof(CharacterCold).MakeByRefType() ? found[0] : null;
    }

    /// <summary>
    /// A vehicle's store answered by the framework's reach, as the engine answers its own: the container, and the character only when it is near
    /// enough (told otherwise). Anything else goes on to the engine's method.
    /// </summary>
    static bool Before(World world, string site, CharacterId who, ref CharacterCold? cold, ref Locks.Fixture? __result)
    {
        if (_failed) return true;

        try
        {
            if (world.SystemOf<VehicleSystem>() is not { } vehicles || VehicleReach.StoreOf(vehicles, site) is not { } v) return true;
            if (vehicles.Container(world, site) is not { } store) return true;

            var near = world.Characters.TryResolveNext(who, out int slot) && world.Characters.Cold(slot) is { Inventory: not null } c ? c : null;
            if (near is not null && !VehicleReach.Reaches(world, v, slot))
            {
                world.PostAbout(near, TooFar);
                near = null;
            }

            (cold, __result) = (near, store);
            return false;
        }
        catch (Exception e)
        {
            _failed = true;
            _mod?.LogError($"the reach of the vehicles' inventories failed and is the engine's again: {e}");
            return true;
        }
    }
}
