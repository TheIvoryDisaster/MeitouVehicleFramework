using System.Numerics;

namespace VehicleFramework.Display;

/// <summary>
/// The marker's steering wheel (<see cref="VehicleMarker"/>) as triangles in the engine's marker layout, six floats a vertex (position, normal):
/// a rim, a hub and three spokes (left, right, down), of diameter 1 round the origin, in the plane of x and y and facing +z. A few plain solids
/// in one colour, so it is made here and is no mesh file.
/// </summary>
static class SteeringWheel
{
    const float Rim = 0.43f, Tube = 0.07f, Hub = 0.13f, HubHalf = 0.05f, SpokeHalf = 0.05f, SpokeThick = 0.03f;
    const int Around = 32, Across = 10;

    internal static float[] Make()
    {
        var data = new List<float>();
        Ring(data);
        Disc(data);
        foreach (float turn in new[] { MathF.PI, 0, -MathF.PI / 2 }) Spoke(data, turn);
        return [.. data];
    }

    static void Ring(List<float> data)
    {
        static (Vector3 At, Vector3 Normal) Point(int i, int j)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / Around);
            var (up, outward) = MathF.SinCos(j * MathF.Tau / Across);
            var normal = new Vector3(c * outward, s * outward, up);
            return (new Vector3(c * Rim, s * Rim, 0) + normal * Tube, normal);
        }

        for (int i = 0; i < Around; i++)
            for (int j = 0; j < Across; j++)
                Quad(data, Point(i, j), Point(i + 1, j), Point(i + 1, j + 1), Point(i, j + 1));
    }

    static void Disc(List<float> data)
    {
        static Vector3 Edge(int i, float z)
        {
            var (s, c) = MathF.SinCos(i * MathF.Tau / Around);
            return new Vector3(c * Hub, s * Hub, z);
        }

        for (int i = 0; i < Around; i++)
        {
            Triangle(data, new(0, 0, HubHalf), Edge(i, HubHalf), Edge(i + 1, HubHalf));
            Triangle(data, new(0, 0, -HubHalf), Edge(i + 1, -HubHalf), Edge(i, -HubHalf));
            Flat(data, Edge(i, -HubHalf), Edge(i + 1, -HubHalf), Edge(i + 1, HubHalf), Edge(i, HubHalf));
        }
    }

    /// <summary>
    /// A flat bar from the hub into the rim, <paramref name="turn"/> radians up from +x.
    /// </summary>
    static void Spoke(List<float> data, float turn)
    {
        var (s, c) = MathF.SinCos(turn);
        Vector3 At(float along, float side, float z) => new(c * along - s * side, s * along + c * side, z);
        Vector3 Near(float side, float z) => At(Hub * 0.8f, side * SpokeHalf, z * SpokeThick);
        Vector3 Far(float side, float z) => At(Rim, side * SpokeHalf, z * SpokeThick);
        Flat(data, Near(-1, 1), Far(-1, 1), Far(1, 1), Near(1, 1));
        Flat(data, Near(1, -1), Far(1, -1), Far(-1, -1), Near(-1, -1));
        Flat(data, Near(1, 1), Far(1, 1), Far(1, -1), Near(1, -1));
        Flat(data, Near(-1, -1), Far(-1, -1), Far(-1, 1), Near(-1, 1));
    }

    static void Flat(List<float> data, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        Triangle(data, a, b, c);
        Triangle(data, a, c, d);
    }

    static void Triangle(List<float> data, Vector3 a, Vector3 b, Vector3 c)
    {
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        Add(data, (a, normal));
        Add(data, (b, normal));
        Add(data, (c, normal));
    }

    static void Quad(List<float> data, (Vector3, Vector3) a, (Vector3, Vector3) b, (Vector3, Vector3) c, (Vector3, Vector3) d)
    {
        foreach (var v in new[] { a, b, c, a, c, d }) Add(data, v);
    }

    static void Add(List<float> data, (Vector3 At, Vector3 Normal) v) => data.AddRange([v.At.X, v.At.Y, v.At.Z, v.Normal.X, v.Normal.Y, v.Normal.Z]);
}
