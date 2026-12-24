using System.Numerics;
using static VehicleFramework.Display.MarkerPlate;

namespace VehicleFramework.Display;

/// <summary>
/// The marker's arrow (<see cref="VehicleMarker"/>, <see cref="MarkerPlate"/>) with its tip at the origin, its tail pointing along +z and its
/// shaft bent by an angle, positive to the left (+x). The vertices are uploaded once and can't be bent as they are drawn, so there is one arrow
/// for every <see cref="Step"/> of the bend, to half a turn either way.
/// </summary>
static class CourseArrow
{
    /// <summary>
    /// How many bends there are to either side, and what one is more than the last (radians: 5 degrees).
    /// </summary>
    internal const int Bends = 36;
    internal const float Step = MathF.PI / Bends;

    /// <summary>
    /// The lengths of the straight tail and of the head, and of the bent part between them: straight, and bent by half a turn (longer, or the head
    /// came down on the tail). A straight arrow is 1 long.
    /// </summary>
    const float Tail = 0.2f, Head = 0.36f, Middle = 1 - Tail - Head, MiddleTurned = 0.85f;
    /// <summary>
    /// Half the width of the shaft and of the head.
    /// </summary>
    const float ShaftHalf = 0.075f, HeadHalf = 0.21f;
    /// <summary>
    /// The pieces the bent part is made of.
    /// </summary>
    const int Pieces = 24;

    /// <summary>
    /// The arrow bent by <paramref name="bend"/> radians.
    /// </summary>
    internal static float[] Make(float bend)
    {
        var data = new List<float>();
        var (middle, end) = Shaft(bend);
        var way = Way(bend);
        var tip = end + way * Head;
        HeadOf(data, end - tip, way);
        for (int i = 0; i + 1 < middle.Count; i++) Piece(data, middle[i], middle[i + 1], tip);

        // The tail's end.
        var (at, along) = middle[0];
        var side = Side(along);
        Flat(data, Low(at - tip + side * ShaftHalf), Low(at - tip - side * ShaftHalf), High(at - tip - side * (ShaftHalf - Slope) + along * Slope),
            High(at - tip + side * (ShaftHalf - Slope) + along * Slope));
        return [.. data];
    }

    /// <summary>
    /// The shaft's middle line, each point with the way it goes there, and where the head starts.
    /// </summary>
    static (List<(Vector2 At, Vector2 Along)> Line, Vector2 End) Shaft(float bend)
    {
        var line = new List<(Vector2, Vector2)> { (Vector2.Zero, Vector2.UnitY) };
        var at = new Vector2(0, Tail);
        line.Add((at, Vector2.UnitY));
        float piece = float.Lerp(Middle, MiddleTurned, MathF.Abs(bend) / MathF.PI) / Pieces;
        for (int i = 1; i <= Pieces; i++)
        {
            at += Way(bend * (i - 0.5f) / Pieces) * piece;
            line.Add((at, Way(bend * i / Pieces)));
        }

        // Over the head's sloped base, onto its flat top.
        line.Add((at + Way(bend) * Slope, Way(bend)));
        return (line, at);
    }

    /// <summary>
    /// A piece of the shaft: its flat top and its two sloped sides.
    /// </summary>
    static void Piece(List<float> data, (Vector2 At, Vector2 Along) from, (Vector2 At, Vector2 Along) to, Vector2 tip)
    {
        Vector2 a = from.At - tip, b = to.At - tip, left = Side(from.Along), leftOn = Side(to.Along);
        const float Top = ShaftHalf - Slope;
        // The tail's end slopes too.
        var start = from.At == Vector2.Zero ? a + from.Along * Slope : a;
        Flat(data, High(start + left * Top), High(start - left * Top), High(b - leftOn * Top), High(b + leftOn * Top));
        Flat(data, Low(a + left * ShaftHalf), High(start + left * Top), High(b + leftOn * Top), Low(b + leftOn * ShaftHalf));
        Flat(data, High(start - left * Top), Low(a - left * ShaftHalf), Low(b - leftOn * ShaftHalf), High(b - leftOn * Top));
    }

    /// <summary>
    /// The head from the middle of its base, <paramref name="at"/>, to the origin.
    /// </summary>
    static void HeadOf(List<float> data, Vector2 at, Vector2 way)
    {
        var side = Side(way);
        float slant = MathF.Sqrt(HeadHalf * HeadHalf + Head * Head), inside = HeadHalf * Head / (HeadHalf + slant);
        Convex(data, [at + side * HeadHalf, at - side * HeadHalf, Vector2.Zero], at + way * inside, inside);
    }

    /// <summary>
    /// The way <paramref name="angle"/> to the left of +z (X and Z), and the side to the left of a way.
    /// </summary>
    static Vector2 Way(float angle) => new(MathF.Sin(angle), MathF.Cos(angle));
    static Vector2 Side(Vector2 way) => new(way.Y, -way.X);
}
