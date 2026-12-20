using System.Numerics;
using Meitou.Modding;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Display;

/// <summary>
/// The vehicles under the pointer, as the engine's world objects (<see cref="ModContext.AddWorldObjects"/>): a right
/// click's target is a vehicle's body box (one with a deck: its other body boxes, so a click on its deck walks there), its quick action sends the
/// selected characters not in it to board it and its menu has its rows (<see cref="VehicleMenus"/>); a left click selects it by its whole body. A
/// right press on a closed deck the selection stands on walks them there over the deck. A vehicle is picked where it is drawn (a hull on the
/// waves, <see cref="DrawnPoses"/>), and a point picked on its deck is taken back to where the simulation has it.
/// </summary>
static class VehiclePicks
{
    /// <summary>
    /// The vehicle under the pick's ray (the nearest not hidden); null for none.
    /// </summary>
    internal static UiWorldObject? Pick(UiPickContext context, DrawnPoses poses)
    {
        var vehicles = context.Snapshot.Vehicles;
        if (vehicles.Count == 0) return null;

        var ray = (context.Origin, context.Direction);
        VehicleSnapshot? best = null;
        float bestT = float.MaxValue;
        foreach (var v in vehicles)
        {
            // A wreck is scenery: nothing to select, board or open.
            if (v.Destroyed) continue;

            var motion = poses.Motion(v.Id);
            var t = context.Purpose == UiPickPurpose.Select ? BodyT(ray, v, motion) : BoxT(ray, v, motion);
            if (t is not { } hit || hit >= bestT || context.Obscured(hit)) continue;

            (best, bestT) = (v, hit);
        }

        return best is { } found ? Picked(context, found, bestT, poses.Moved(found.Id, found.Position)) : null;
    }

    /// <summary>
    /// A ray direction component under this is parallel to the slab's planes.
    /// </summary>
    const float ParallelRay = 1e-6f;

    /// <summary>
    /// A picked vehicle as a world object: its quick action boards it with the selected characters not in it (none: the menu opens).
    /// </summary>
    static UiWorldObject Picked(UiPickContext context, VehicleSnapshot v, float t, Vector3 at)
    {
        var walkers = context.Selected.Where(id => !v.Riders.Contains(id)).ToArray();
        Action? quick = walkers.Length > 0 ? () => context.Enqueue(new BoardOrder(walkers, v.Id) { Tick = context.Tick }) : null;
        return new UiWorldObject(VehicleMenus.ObjectId(v.Id), v.Definition.Text(v.Definition.Name), at, t) { Quick = quick };
    }

    /// <summary>
    /// A right press on a closed deck one of the selected stands on: they walk there over the deck (as a move order); false otherwise.
    /// </summary>
    internal static bool DeckPress(UiPickContext context, ModInterface ui, DrawnPoses poses)
    {
        var ray = (context.Origin, context.Direction);
        foreach (var v in context.Snapshot.Vehicles)
        {
            if (!v.Aboard.Any(context.Selected.Contains)) continue;
            var motion = poses.Motion(v.Id);
            if (FloorT(ray, v, motion) is not { } t || context.Obscured(t)) continue;

            ui.MoveSelection(motion.Back(context.Origin + context.Direction * t), context.Shift);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Where the ray first meets what a passenger stands on: the body's box or the floor of one of the deck's pockets, which lie outside it.
    /// </summary>
    static float? FloorT((Vector3 Origin, Vector3 Direction) ray, VehicleSnapshot v, HullMotion motion)
    {
        float? best = BoxT(ray, v, motion, Vector3.Zero, v.Definition.Size / 2);
        foreach (var floor in VehicleDeckNav.PocketFloors(v.Definition))
            if (BoxT(ray, v, motion, floor.Centre, floor.Size / 2) is { } t && (best is null || t < best)) best = t;

        return best;
    }

    static float? BoxT((Vector3 Origin, Vector3 Direction) ray, VehicleSnapshot v, HullMotion motion)
    {
        if (v.Definition.Deck is null) return BoxT(ray, v, motion, Vector3.Zero, v.Definition.Size / 2);

        float? best = null;
        foreach (var box in v.Definition.Boxes)
            if (BoxT(ray, v, motion, box.Centre, box.Size / 2) is { } t && (best is null || t < best)) best = t;

        return best;
    }

    internal static float? BodyT((Vector3 Origin, Vector3 Direction) ray, VehicleSnapshot v, HullMotion motion)
    {
        float? best = BoxT(ray, v, motion, Vector3.Zero, v.Definition.Size / 2);
        foreach (var box in v.Definition.Boxes)
            if (BoxT(ray, v, motion, box.Centre, box.Size / 2) is { } t && (best is null || t < best)) best = t;

        return best;
    }

    /// <summary>
    /// Where the ray enters the box of the vehicle's space at <paramref name="centre"/> with half size <paramref name="half"/>, the vehicle
    /// drawn with <paramref name="motion"/> (slab test in the box's own space), or null when it misses.
    /// </summary>
    static float? BoxT((Vector3 Origin, Vector3 Direction) ray, VehicleSnapshot v, HullMotion motion, Vector3 centre, Vector3 half)
    {
        var inverse = Quaternion.Conjugate(motion.Turned(v.Rotation));
        var origin = Vector3.Transform(ray.Origin - motion.Moved(v.World(centre)), inverse);
        var direction = Vector3.Transform(ray.Direction, inverse);
        float near = 0, far = float.MaxValue;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = origin[axis], d = direction[axis], h = half[axis];
            if (MathF.Abs(d) < ParallelRay)
            {
                if (MathF.Abs(o) > h) return null;
                continue;
            }

            float t0 = (-h - o) / d, t1 = (h - o) / d;
            (near, far) = (MathF.Max(near, MathF.Min(t0, t1)), MathF.Min(far, MathF.Max(t0, t1)));
            if (near > far) return null;
        }

        return near;
    }
}
