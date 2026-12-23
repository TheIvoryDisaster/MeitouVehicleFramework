using HarmonyLib;
using Meitou.Game.Ui;
using Meitou.Modding;

namespace VehicleFramework.Display;

/// <summary>
/// Which row of a window's list is lit, left to the window (PATCHES.md "Picked rows"): the engine keeps the number of the row clicked and lights
/// it whatever the window binds, so a list whose rows have changed since shows another row as the picked one. Fails safe: without the patch that
/// is what shows, and what is picked is right all the same.
/// </summary>
static class ListPicks
{
    static ModContext? _mod;
    static string _window = "";

    /// <summary>
    /// The engine's windows (null: the window has not opened yet, or the patch is off).
    /// </summary>
    static MyGuiScreenHost? _screens;

    /// <summary>
    /// Installs the patch for the mod's window <paramref name="window"/> (from the framework's <see cref="IMod.Initialize"/>); refused, it is
    /// logged with its reason.
    /// </summary>
    internal static void Install(ModContext mod, string window)
    {
        (_mod, _window) = (mod, ":" + window);
        try
        {
            if (typeof(MyGuiScreenHost).GetMethod(nameof(MyGuiScreenHost.Open), [typeof(string)]) is { } open)
                mod.Harmony.Patch(open, prefix: new HarmonyMethod(typeof(ListPicks), nameof(BeforeOpen)));
            else
                mod.LogError("the lists of the vehicles' tools may light the wrong row: the engine opens its windows another way");
        }
        catch (Exception e)
        {
            mod.LogError($"the lists of the vehicles' tools may light the wrong row: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// Has the engine forget the row clicked in <paramref name="list"/> of <paramref name="screen"/>, so that the row the window binds is lit
    /// (host thread).
    /// </summary>
    internal static void Release(string screen, string list)
    {
        try
        {
            _screens?.ClearSelection(screen, list);
        }
        catch (Exception e)
        {
            _screens = null;
            _mod?.LogError($"the lists of the vehicles' tools may light the wrong row: {e.Message}");
        }
    }

    /// <summary>
    /// The prefix: remembers the engine's windows as the tools' window opens in them.
    /// </summary>
    static void BeforeOpen(MyGuiScreenHost __instance, string __0)
    {
        if (__0.EndsWith(_window, StringComparison.Ordinal)) _screens = __instance;
    }
}
