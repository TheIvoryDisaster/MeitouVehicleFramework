# Weapons of your own
When the framework's gun (`GunWeapon`) and the game's turrets (`TurretWeapon`) are not enough, write the weapon's behaviour yourself: a mortar, a rocket launcher, a flamethrower. Read [Weapons](weapons.md) first: stations, mounts and ammunition work the same.

```csharp
// A mortar: one bomb every 4 seconds, never where it would hurt its own side.
public sealed class Mortar : IVehicleWeapon
{
    const int Wait = 0, Numbers = 1;                                // what it keeps in its memory
    const float Range = 1500, MinRange = 300, Reload = 4;

    static readonly ShellDefinition Bomb = new("mycars_bomb")
    {
        Parts = [new VehiclePart("mycars_bomb.mesh")],
        Trail = "mycars_bomb_smoke",
        Blast = ShellDefinition.Warhead with { Reach = 40 },
    };

    public static readonly WeaponDefinition Weapon = new(new Mortar())
    {
        Memory = Numbers,
        Ammo = ["mycars-bombs"],
        Shells = [Bomb],
        Carriage = new CarriageDefinition { Up = 1.2f, TurnRate = 1 },      // it must reach the shell's elevation
        Parts = [new VehiclePart("mycars_mortar.mesh")],
        Muzzle = new Vector3(0, 2, 6),
        Sound = new ShotSoundDefinition { Kind = ShotKind.Rocket },
    };

    // What it is like this tick. The elevation makes it aim high; a shot this fast is not led.
    public WeaponFacts Facts(WeaponTick tick) =>
        new(Range, ShotSpeed: 1e5f) { Ready = tick.Ammo() > 0, Tolerance = 5, Elevation = Bomb.Elevation, MinRange = MinRange };

    // One tick, after the station has aimed.
    public void Work(WeaponTick tick)
    {
        tick.Memory[Wait] = MathF.Max(0, tick.Memory[Wait] - tick.Seconds);
        if (tick.Memory[Wait] > 0 || !tick.Bears || tick.Ammo() == 0) return;

        var point = tick.World.Characters.Previous[tick.Target].Position;
        float reach = Bomb.Blast.Reach;
        if (tick.Station.Crowd(point, reach, reach).Friends > 0 || !tick.Launch(Bomb, point)) return;

        tick.TakeAmmo();
        tick.Memory[Wait] = Reload;
    }

    // The status in the vehicle window while it reloads.
    public WeaponLook Look(ReadOnlySpan<float> memory) => new(0, 0) { Loading = memory[Wait] > 0 };
}
```

Use `Mortar.Weapon` as a component's `Weapon` or as a built-in `WeaponPlace.Weapon`.

## The behaviour
| Member of `IVehicleWeapon` | When it is asked |
|---|---|
| `Facts` | Every tick, before aiming: its range, shot speed, whether it is ready. |
| `Work` | Every tick somebody works it, after aiming. |
| `Unworked` | Every tick nobody works it: let a spin run down. Does nothing by default. |
| `Takes` | Whether it wants this target at all: a launcher that only fires at crowds. |
| `Look` | What the display and the window show: a spin, rounds loaded, reloading. |

| Member of `WeaponTick` | What it gives |
|---|---|
| `Bears`, `CanBear` | On target now; able to be, once the carriage has turned. |
| `Target`, `Aim` | The target's slot (-1: none) and the point aimed at, with its lead. |
| `Shoot`, `Launch` | One of the game's bolts; one of your shells. |
| `Ammo`, `TakeAmmo` | Rounds left, and one used, wherever they come from. |
| `Memory` | Your numbers, `WeaponDefinition.Memory` of them, kept in the save. |
| `Skill`, `Roll` | The operator's skill; a repeatable random number. |
| `Station` | The station's side of it: `Crowd`, `Landing`, `Reaches`, the vehicle. |

## Shells
A `ShellDefinition` is a projectile that flies in an arc and explodes. It is launched to land on a point, falls by its `Gravity`, and bursts on the first building or ground in its way.

- **Its blast** is a `BlastDefinition`. `ShellDefinition.Warhead` kills close by and throws people further out; change its `Reach`, `Cut` and `Blunt` for a bigger or smaller one.
- **It hurts everyone** in reach, the shooter's own side too. `StationTick.Crowd` counts hostiles and friends round a point, so check it before you fire.
- **Buildings shelter** whoever is behind or under them and take no damage. `StationTick.Landing` tells where a shell would really go off, such as on a roof.
- **Scatter** is yours: pass a `LaunchError` made of `Roll` to the longer `Launch`.

## Choosing targets
A station's `Targeting` replaces the game's choice for that station alone. Return a character's slot, or -1 for none:

```csharp
// Only what the player orders it to shoot at.
sealed class OrderedOnly : IWeaponTargeting
{
    public int Choose(StationTick tick) => tick.Ordered;
}
```

## Moving parts of a weapon
`WeaponDefinition.Pose` takes an `IWeaponPose`, display code run for every frame: it gets the `Pose` number your `Look` gave and may move or draw parts. Use it for doors, a rack that folds away or a barrel that slides back. With a `Mechanism` the movement and the loading are heard.

## Pitfalls
- **It is simulation code.** The same world must give the same result everywhere: no clock, no `Random`, no static state. Take chance from `Roll` and keep everything in `Memory`.
- **One object serves every such weapon** in the world, so a field on the class is shared by all of them.
- **Name every shell and item.** A shell that is not in `Shells` is not launched, and an item that is not in `Ammo` does not go into the ammo store.
- **A lofted weapon needs an `Up`** in its carriage that reaches the shell's `Elevation`, or it never bears.
- **Seconds, not ticks.** Count time with `tick.Seconds`.
