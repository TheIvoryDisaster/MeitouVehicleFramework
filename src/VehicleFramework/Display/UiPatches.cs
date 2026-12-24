using System.Reflection;
using HarmonyLib;
using Meitou.Modding;

namespace VehicleFramework.Display;

/// <summary>
/// The interface patch of the route map (PATCHES.md "Route map"): the game's interface hidden while the map shows (the engine's F7 switch,
/// which no mod API sets). Fails safe: without it the interface stays.
/// </summary>
static class UiPatches
{
    const string ChannelType = "Meitou.Game.DevTools.Agents.AgentChannel", PollMethod = "PollControl", HiddenField = "InterfaceHidden";

    static ModContext? _mod;
    static volatile object? _channel;
    static FieldInfo? _hidden;

    internal static bool Hides => _hidden is not null && _channel is not null;

    /// <summary>
    /// Installs the patch (from the framework's <see cref="IMod.Initialize"/>); refused, it is logged with its reason.
    /// </summary>
    internal static void Install(ModContext mod)
    {
        _mod = mod;
        const BindingFlags Own = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        try
        {
            var channel = typeof(ModContext).Assembly.GetType(ChannelType);
            var poll = channel?.GetMethods(Own).Where(m => m.Name == PollMethod).ToArray() ?? [];
            var hidden = channel?.GetField(HiddenField, Own);
            if (poll.Length != 1 || hidden?.FieldType != typeof(bool))
            {
                mod.LogError("the route map does not hide the interface: the engine's switch is not where it was");
                return;
            }

            mod.Harmony.Patch(poll[0], prefix: new HarmonyMethod(typeof(UiPatches), nameof(BeforePoll)));
            _hidden = hidden;
        }
        catch (Exception e)
        {
            mod.LogError($"the route map does not hide the interface: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// Hides or shows the game's interface as F7 does (host thread); the state it had, to put back (null: not available).
    /// </summary>
    internal static bool? Hide(bool hide)
    {
        if (_hidden is not { } field || _channel is not { } channel) return null;

        try
        {
            bool was = (bool)field.GetValue(channel)!;
            field.SetValue(channel, hide);
            return was;
        }
        catch (Exception e)
        {
            _hidden = null;
            _mod?.LogError($"the route map's interface switch failed and is off: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// The prefix: remembers the engine's channel object, which holds the interface switch.
    /// </summary>
    static void BeforePoll(object __instance) => _channel ??= __instance;
}

/// <summary>
/// The game's interface hidden for a while and put back as the player had it, through <paramref name="hide"/> (<see cref="UiPatches.Hide"/>).
/// </summary>
sealed class HiddenInterface(Func<bool, bool?> hide)
{
    /// <summary>
    /// Whether the player had it hidden before the first <see cref="Hide"/> (null: not hidden by this).
    /// </summary>
    bool? _was;

    /// <summary>
    /// Hides it, also while it already is: one plan's map can go straight over into the next one's when no frame is drawn in between.
    /// </summary>
    public void Hide()
    {
        bool? was = hide(true);
        _was ??= was;
    }

    public void PutBack()
    {
        if (_was is { } was) hide(was);

        _was = null;
    }
}
