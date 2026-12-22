using System.Numerics;
using Meitou.Data.Ui;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// What a figure of the vehicles' dock tells, in the order they stand in.
/// </summary>
enum HudGauge
{
    Health,
    Fuel,
    Ammunition,
}

/// <summary>
/// How the player wants the vehicles' dock: the vehicles one under the other or side by side, each a block or one line.
/// </summary>
readonly record struct HudLook(bool Vertical, bool Compact);

/// <summary>
/// What the dock is laid out for: the pixels of a logical unit, the height of a line of the vehicle's and of the pilot's name and the width of the
/// longest percentage (pixels), which follow the player's Font size.
/// </summary>
readonly record struct HudMetrics(float Scale, float NameLine, float PilotLine, float Percentage)
{
    /// <summary>
    /// <paramref name="logical"/> units in whole pixels, one at least: bars this thin would else come out of different heights.
    /// </summary>
    internal float Px(float logical) => MathF.Max(1, MathF.Round(logical * Scale));
}

/// <summary>
/// A gauge laid out: what it tells and how full it is (0 to 1), where its bar is (compact: its percentage), its icon and the mark where the vehicle
/// breaks down (null: none).
/// </summary>
readonly record struct HudBar(HudGauge Gauge, float Fill, UiRect Bar, UiRect? Icon, UiRect? Mark)
{
    /// <summary>
    /// The bar with its icon.
    /// </summary>
    internal UiRect Row => Icon is { } icon ? icon with { Width = Bar.X + Bar.Width - icon.X } : Bar;
}

/// <summary>
/// A vehicle laid out: its place, its name's line and the button that opens its window (null: compact, without them), its pilot's name and its gauges.
/// </summary>
sealed record HudCell(DrivenVehicle Shown, UiRect Box, UiRect? Name, UiRect? Info, UiRect Pilot, IReadOnlyList<HudBar> Bars);

/// <summary>
/// The vehicles' dock laid out, in whole pixels from its top-left corner.
/// </summary>
sealed record HudPlan(Vector2 Size, IReadOnlyList<HudCell> Cells);

/// <summary>
/// What the vehicles' dock shows of the driven vehicles, and where: every one of them in one row or one column, however many there are (what
/// doesn't fit on the screen is past its edge, decided by the user). A vehicle is a block, its name, its pilot's and a bar with an icon for each of its
/// gauges, or, compact, one line of its pilot's name and percentages.
/// </summary>
static class VehicleHudLayout
{
    /// <summary>
    /// The space inside the dock's edge and the width of a block (logical units).
    /// </summary>
    internal const float Pad = 8, BlockWidth = 150;

    /// <summary>
    /// The space between two vehicles side by side, between two blocks and between two lines one under the other (logical units).
    /// </summary>
    const float ColumnGap = 14, BlockGap = 10, LineGap = 2;

    /// <summary>
    /// A block's other sizes (logical units): the side of its button and the space before it, the space between the names and the bars, between two
    /// rows of bars and between an icon and its bar, the icon's side, the bar's height and how far the mark reaches over it at either end.
    /// </summary>
    const float InfoSide = 16, InfoGap = 4, TextGap = 3, RowGap = 1, IconGap = 5, IconSide = 18, BarHeight = 8, MarkReach = 2;

    /// <summary>
    /// The width of the pilot's name in a line, and the space before each percentage (logical units).
    /// </summary>
    const float LineNameWidth = 90, PercentageGap = 8;

    const float MarkWidth = 1;

    /// <summary>
    /// The dock for the vehicles <paramref name="driven"/>; null for none.
    /// </summary>
    internal static HudPlan? Arrange(IReadOnlyList<DrivenVehicle> driven, HudLook look, HudMetrics m)
    {
        if (driven.Count == 0) return null;

        // A gauge any of them has keeps its place in every line, so the percentages stand in columns.
        List<HudGauge> gauges = [.. driven.SelectMany(d => Gauges(d.Vehicle)).Select(g => g.Gauge).Distinct().Order()];
        float pad = m.Px(Pad), gap = m.Px(!look.Vertical ? ColumnGap : look.Compact ? LineGap : BlockGap);
        float x = pad, y = pad, right = 0, bottom = 0;
        var cells = new List<HudCell>();
        foreach (var shown in driven)
        {
            var cell = look.Compact ? Line(shown, x, y, gauges, m) : Block(shown, x, y, m);
            cells.Add(cell);
            right = MathF.Max(right, cell.Box.X + cell.Box.Width);
            bottom = MathF.Max(bottom, cell.Box.Y + cell.Box.Height);
            if (look.Vertical) y = bottom + gap;
            else x = right + gap;
        }

        return new(new(right + pad, bottom + pad), cells);
    }

    static HudCell Block(DrivenVehicle shown, float x, float y, HudMetrics m)
    {
        float width = m.Px(BlockWidth), icon = m.Px(IconSide), barAt = icon + m.Px(IconGap), high = m.Px(BarHeight), row = icon + m.Px(RowGap);
        float info = m.Px(InfoSide), pilotAt = y + m.NameLine, barsAt = pilotAt + m.PilotLine + m.Px(TextGap);
        var bars = new List<HudBar>();
        foreach (var (gauge, fill) in Gauges(shown.Vehicle))
        {
            float at = barsAt + bars.Count * row;
            var bar = new UiRect(x + barAt, at + MathF.Floor((icon - high) / 2), width - barAt, high);
            bars.Add(new(gauge, fill, bar, new UiRect(x, at, icon, icon), gauge == HudGauge.Health ? Mark(shown.Vehicle, bar, m) : null));
        }

        // The button stands beside both names: it may be higher than the first one's line.
        float named = width - info - m.Px(InfoGap);
        return new(shown, new(x, y, width, barsAt + bars.Count * row - m.Px(RowGap) - y), new UiRect(x, y, named, m.NameLine),
            new UiRect(x + width - info, y, info, info), new(x, pilotAt, named, m.PilotLine), bars);
    }

    static HudCell Line(DrivenVehicle shown, float x, float y, List<HudGauge> gauges, HudMetrics m)
    {
        float named = m.Px(LineNameWidth), step = m.Px(PercentageGap) + m.Percentage;
        List<HudBar> bars =
        [
            .. Gauges(shown.Vehicle).Select(g => new HudBar(g.Gauge, g.Fill,
                new(x + named + gauges.IndexOf(g.Gauge) * step + m.Px(PercentageGap), y, m.Percentage, m.PilotLine), null, null)),
        ];
        return new(shown, new(x, y, named + gauges.Count * step, m.PilotLine), null, null, new(x, y, named, m.PilotLine), bars);
    }

    /// <summary>
    /// The gauges <paramref name="v"/> has and how full each is: its health, its fuel with tanks for its engine (what is in those the engine
    /// uses, as its window shows it) and its ammunition with weapons that use some.
    /// </summary>
    static IEnumerable<(HudGauge Gauge, float Fill)> Gauges(VehicleSnapshot v)
    {
        yield return (HudGauge.Health, Math.Clamp(v.Health, 0, 1));

        if (v.Definition.Fuelled && v.Tanks.Any(t => !t.Transport && t.Capacity > 0))
            yield return (HudGauge.Fuel, VehicleWindow.UsedCapacity(v) is > 0 and var usable ? Math.Clamp(v.Fuel / usable, 0, 1) : 0);

        if (v.AmmoFill is { } ammunition) yield return (HudGauge.Ammunition, Math.Clamp(ammunition, 0, 1));
    }

    /// <summary>
    /// The mark over the health's <paramref name="bar"/> at the share of health under which <paramref name="v"/> breaks down; null for a vehicle that
    /// never does.
    /// </summary>
    static UiRect? Mark(VehicleSnapshot v, UiRect bar, HudMetrics m)
    {
        float breaks = 1 - v.Definition.BrokenAt, wide = m.Px(MarkWidth), reach = m.Px(MarkReach);
        return breaks is > 0 and < 1 ? new(bar.X + MathF.Round((bar.Width - wide) * breaks), bar.Y - reach, wide, bar.Height + 2 * reach) : null;
    }
}
