using System.Reflection;
using Meitou.Modding;

namespace VehicleFramework.Display;

/// <summary>
/// The player's choices for the HUD's docks: buttons beside each dock in HUD Edit Mode (<see cref="Options"/>), rows on the settings' Mods page,
/// kept by the game with its own settings. A dock's place, scale and whether it is there are the engine's to keep.
/// </summary>
sealed class HudSettings
{
    /// <summary>
    /// The docks' titles, which their settings are grouped under.
    /// </summary>
    internal const string Status = "Vehicle status", Toolbar = "Vehicle toolbar";

    [Setting("Vertical", Hint = "The vehicles stand one under the other instead of side by side.", SubGroup = Status)]
    public bool StatusVertical { get; set; } = true;

    [Setting("Compact", Hint = "One line a vehicle: its driver's name and percentages in place of the bars.", SubGroup = Status)]
    public bool StatusCompact { get; set; }

    [Setting("Frameless", Hint = "No plate behind it, and clicks beside its icons reach the world.", SubGroup = Status)]
    public bool StatusFrameless { get; set; }

    [Setting("Vertical", Hint = "The icons stand one under the other instead of side by side.", SubGroup = Toolbar)]
    public bool ToolbarVertical { get; set; }

    /// <summary>
    /// What the button of a setting that is off says, where it is not the setting's own label.
    /// </summary>
    static string OffLabel(string label) => label == "Vertical" ? Texts.Tr("Horizontal") : Texts.Tr(label);

    /// <summary>
    /// The buttons of the dock with the title <paramref name="dock"/>, in the settings' order; <paramref name="group"/> is these settings as registered.
    /// </summary>
    internal static MeitouDockOption[] Options(ModSettingsGroup group, string dock) =>
    [
        .. group.Settings.Where(s => s.SubGroup == dock).Select(s => MeitouDockOption.Toggle(s.Key, s.Label, Texts.Tr(s.Hint), () => s.Get() is true,
            on => s.Set(on), onLabel: Texts.Tr(s.Label), offLabel: OffLabel(s.Label))),
    ];

    /// <summary>
    /// Every text of the settings, which the engine shows through the framework's catalogues.
    /// </summary>
    internal static IEnumerable<string> EveryText() => typeof(HudSettings).GetProperties().Select(p => p.GetCustomAttribute<SettingAttribute>())
        .OfType<SettingAttribute>().SelectMany(s => new[] { s.SubGroup, s.Label, s.Hint }).Distinct();
}
