using System.Globalization;
using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Ui.Hud;
using Meitou.Game.Ui.Kit;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The vehicles' dock in the Meitou UI's HUD, there while a selected character drives: how the driven vehicles are, laid out by
/// <see cref="VehicleHudLayout"/> as the player wants it (<see cref="PlayerSettings"/>). It shows, with the figures in tooltips, and its one button opens a
/// vehicle's window (<paramref name="open"/>).
/// </summary>
sealed class VehicleHud(ModContext mod, DrivenVehicles driven, PlayerSettings settings, Action<VehicleId> open)
{
    internal const string Dock = "vehicles";

    /// <summary>
    /// How far the dock stands from the screen's corner, as the HUD's own do, and its height with one vehicle of all three bars, which its
    /// placeholder in HUD Edit Mode has (logical units).
    /// </summary>
    const float Margin = 16, OneHigh = 104;

    /// <summary>
    /// The text sizes of a vehicle's name, and of its pilot's and the percentages (logical units).
    /// </summary>
    const float NameSize = 12, PilotSize = 11;

    /// <summary>
    /// The height of a line of the interface's font: over its text size, and over the width of its digit 0 (Exo 2 SemiBold's is 0.617 of the text
    /// size). The canvas measures widths only, and the text grows with the player's Font size.
    /// </summary>
    const float DigitShare = 0.617f, LineShare = 1.25f, LinePerDigit = LineShare / DigitShare;

    /// <summary>
    /// How strongly the text's colour shows as the bars' track on the plate: the HUD's own dark one is lost there, and an empty bar would look like
    /// none. With no plate it is the HUD's own.
    /// </summary>
    const float Track = 0.14f;

    /// <summary>
    /// The gauges' colours, a bar's and a brighter one for text. Apart in brightness as well as in hue (the fuel's lightest, the ammunition's
    /// darkest), which the green and amber of the HUD's own bars are not: with red-green colour-blindness they look alike.
    /// </summary>
    static readonly (string Icon, Vector4 Bar, Vector4 Text) s_health = ("ui/toolbar/bar_health.png", UiTokens.Hex(0x5c9140), UiTokens.Hex(0x7fbf5c)),
        s_fuel = ("ui/toolbar/bar_fuel.png", UiTokens.Hex(0xd9a648), UiTokens.Hex(0xf0c878)),
        s_ammunition = ("ui/toolbar/bar_ammo.png", UiTokens.Hex(0x41709e), UiTokens.Hex(0x6ca3da));

    static readonly Vector4 s_outline = new(0, 0, 0, 0.8f);

    /// <summary>
    /// What the dock was last drawn for, which its size is asked with: only the canvas knows the dock's scale and the text's.
    /// </summary>
    HudMetrics _metrics = new(1, NameSize * LineShare, PilotSize * LineShare, 4 * DigitShare * PilotSize);

    internal void Register(ModSettingsGroup group) => mod.MeitouUi.AddHudDock(Dock,
        new(Texts.Tr(PlayerSettings.Status), VehicleHudLayout.BlockWidth + 2 * VehicleHudLayout.Pad, OneHigh, HudAnchor.TopLeft, Margin, Margin)
        {
            Bare = () => settings.StatusFrameless,
            Measure = context => Plan(context)?.Size / _metrics.Scale,
            EditOptions = PlayerSettings.Options(group, PlayerSettings.Status),
        }, Draw);

    HudPlan? Plan(MeitouHudContext context) =>
        VehicleHudLayout.Arrange(driven.Of(context.Snapshot), new(settings.StatusVertical, settings.StatusCompact), _metrics);

    void Draw(MeitouHudContext context, IMeitouCanvas ui, UiRect dock)
    {
        _metrics = new(ui.Scale, Line(ui, NameSize), Line(ui, PilotSize), MathF.Ceiling(ui.MeasureText(Percentage(1), PilotSize)));
        if (Plan(context) is not { } plan) return;

        foreach (var cell in plan.Cells)
        {
            if (cell.Info is null) DrawLine(ui, cell, dock);
            else DrawBlock(ui, cell, dock);
        }
    }

    static float Line(IMeitouCanvas ui, float size) => MathF.Ceiling(ui.MeasureText("0", size) * LinePerDigit);

    void DrawBlock(IMeitouCanvas ui, HudCell cell, UiRect dock)
    {
        var (v, pilot) = cell.Shown;
        if (cell.Name is { } name) Write(ui, v.Definition.Text(v.Definition.Name), name.RelativeTo(dock, real: false), NameSize, ui.Tokens.BrassLight);
        Write(ui, pilot.Name, cell.Pilot.RelativeTo(dock, real: false), PilotSize, ui.Tokens.GreyedBright);
        foreach (var bar in cell.Bars)
        {
            var (icon, colour, _) = Looks(bar.Gauge);
            if (bar.Icon is { } beside) ui.Image(icon, beside.RelativeTo(dock, real: false));
            ui.Bar($"{v.Id.Value} {bar.Gauge}", bar.Bar.RelativeTo(dock, real: false), bar.Fill, colour,
                settings.StatusFrameless ? null : ui.Tokens.Main with { W = Track });
            if (bar.Mark is { } mark) ui.Fill(mark.RelativeTo(dock, real: false), ui.Tokens.PaperLight);
            ui.Tooltip(bar.Row.RelativeTo(dock, real: false), Figure(v, bar.Gauge));
        }

        if (cell.Info is { } info && ui.ImageButton($"{v.Id.Value} info", info.RelativeTo(dock, real: false), "ui/toolbar/info.png",
            tooltip: Texts.Tr("Vehicle info")) == MeitouClick.Left) open(v.Id);
    }

    void DrawLine(IMeitouCanvas ui, HudCell cell, UiRect dock)
    {
        var (v, pilot) = cell.Shown;
        var line = cell.Pilot.RelativeTo(dock, real: false);
        Ink(ui, ui.FitText(pilot.Name, line.Width, PilotSize), line.X, line.Y, PilotSize, ui.Tokens.BrassLight);
        foreach (var bar in cell.Bars)
        {
            var place = bar.Bar.RelativeTo(dock, real: false);
            string percentage = Percentage(bar.Fill);
            Ink(ui, percentage, place.X + place.Width - ui.MeasureText(percentage, PilotSize), place.Y, PilotSize, Looks(bar.Gauge).Text);
        }

        ui.Tooltip(cell.Box.RelativeTo(dock, real: false),
            string.Join('\n', [v.Definition.Text(v.Definition.Name), pilot.Name, .. cell.Bars.Select(b => Figure(v, b.Gauge))]));
    }

    static (string Icon, Vector4 Bar, Vector4 Text) Looks(HudGauge gauge) => gauge switch
    {
        HudGauge.Health => s_health,
        HudGauge.Fuel => s_fuel,
        _ => s_ammunition,
    };

    /// <summary>
    /// Writes <paramref name="text"/> cut to <paramref name="line"/>, whole in a tooltip then.
    /// </summary>
    void Write(IMeitouCanvas ui, string text, UiRect line, float size, Vector4 ink)
    {
        string fitted = ui.FitText(text, line.Width, size);
        Ink(ui, fitted, line.X, line.Y, size, ink);
        if (fitted != text) ui.Tooltip(line, text);
    }

    /// <summary>
    /// Writes <paramref name="text"/>, outlined in black as the icons are where it stands on the world with no plate behind it.
    /// </summary>
    void Ink(IMeitouCanvas ui, string text, float x, float y, float size, Vector4 ink)
    {
        if (settings.StatusFrameless)
        {
            float off = MathF.Max(1, MathF.Round(ui.Scale));
            foreach (var (dx, dy) in new[] { (-off, -off), (off, -off), (-off, off), (off, off) }) ui.Text(text, x + dx, y + dy, size, s_outline);
        }

        ui.Text(text, x, y, size, ink);
    }

    static string Percentage(float share) => Texts.Tr("{1}%", MathF.Round(share * 100).ToString("0", CultureInfo.InvariantCulture));

    /// <summary>
    /// A gauge's name and figure, in the window's words, as a row of a tooltip (a tab parts its two columns).
    /// </summary>
    static string Figure(VehicleSnapshot v, HudGauge gauge) => gauge switch
    {
        HudGauge.Health => Texts.Tr("Condition") + "\t" + VehicleWindow.Condition(v),
        HudGauge.Fuel => Texts.Tr("Fuel") + "\t" + VehicleWindow.FuelLeft(v),
        _ => Texts.Tr("Ammunition") + "\t" + Percentage(v.AmmoFill ?? 0),
    };
}
