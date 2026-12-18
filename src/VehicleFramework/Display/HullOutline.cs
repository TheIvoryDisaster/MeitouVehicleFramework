using System.Numerics;

namespace VehicleFramework.Display;

/// <summary>
/// A hull's water line as drawn, in its frame (x across, z forward): straight sides along its body box, then a pointed bow, each side's
/// end coming in toward the stem by <see cref="BowTaper"/> per unit off the centreline. The surf on it (<see cref="HullSurf"/>) and its
/// bow spray (<see cref="BowSpray"/>) go by it.
/// </summary>
static class HullOutline
{
    /// <summary>
    /// How much shorter the water line ends at the bow per unit off the centreline.
    /// </summary>
    internal const float BowTaper = 0.8f;
    /// <summary>
    /// The probes' spacing in beams, the least (units), and the fewest and most probes a hull has.
    /// </summary>
    const float Spacing = 0.35f, MinSpacing = 8;
    const int MinProbes = 8, MaxProbes = 32;

    /// <summary>
    /// A point of the water line: where it lies and the way out from the hull there (both in the hull's frame, y 0), and the length of water
    /// line it stands for (units).
    /// </summary>
    internal readonly record struct Probe(Vector2 At, Vector2 Out, float Length);

    /// <summary>
    /// Where the water line ends forward at <paramref name="x"/> off the centreline, for a hull <paramref name="length"/> long from its middle.
    /// </summary>
    internal static float Front(float x, float length) => length - MathF.Abs(x) * BowTaper;

    /// <summary>
    /// The point of the water line on <paramref name="side"/> (1 starboard, -1 port) <paramref name="distance"/> aft of the stem along it (units),
    /// and the way out from the hull there.
    /// </summary>
    internal static (Vector2 At, Vector2 Out) FromStem(Vector3 size, int side, float distance)
    {
        float half = size.X / 2, length = size.Z / 2;
        Span<Vector2> line = [new(0, length), new(side * half, MathF.Max(-length, Front(half, length))), new(side * half, -length)];
        var probe = Along(line, distance, 0);
        // Along takes out to the line's left: the port side runs the other way round.
        return (probe.At, side * probe.Out);
    }

    /// <summary>
    /// Points spread evenly along the water line of a hull of <paramref name="size"/> (its body box), from the stern up one side, round
    /// the stem and down the other; the stern's own edge has none.
    /// </summary>
    internal static Probe[] Probes(Vector3 size)
    {
        float half = size.X / 2, length = size.Z / 2;
        float shoulder = MathF.Max(-length, Front(half, length));
        Span<Vector2> line = [new(-half, -length), new(-half, shoulder), new(0, length), new(half, shoulder), new(half, -length)];
        float total = 0;
        for (int i = 1; i < line.Length; i++) total += Vector2.Distance(line[i - 1], line[i]);

        int count = Math.Clamp((int)MathF.Round(total / MathF.Max(Spacing * size.X, MinSpacing)), MinProbes, MaxProbes);
        float step = total / count;
        var probes = new Probe[count];
        for (int p = 0; p < count; p++) probes[p] = Along(line, (p + 0.5f) * step, step);

        return probes;
    }

    /// <summary>
    /// The probe <paramref name="distance"/> along <paramref name="line"/>: its point and the outward normal of its piece.
    /// </summary>
    static Probe Along(ReadOnlySpan<Vector2> line, float distance, float step)
    {
        for (int i = 1; i < line.Length; i++)
        {
            var piece = line[i] - line[i - 1];
            float length = piece.Length();
            if (distance > length && i < line.Length - 1)
            {
                distance -= length;
                continue;
            }

            var along = length > 0 ? piece / length : Vector2.UnitY;
            // The line runs clockwise seen from above (port, stem, starboard), so out is to its left.
            return new Probe(line[i - 1] + along * MathF.Min(distance, length), new Vector2(-along.Y, along.X), step);
        }

        return new Probe(Vector2.Zero, Vector2.UnitY, step);
    }
}
