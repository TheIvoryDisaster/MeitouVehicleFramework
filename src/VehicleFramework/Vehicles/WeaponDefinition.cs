using System.Numerics;
using VehicleFramework.Audio;

namespace VehicleFramework.Vehicles;

/// <summary>
/// Who works a weapon station (<see cref="WeaponStationDefinition.Operator"/>): the rider of one of its definer's seats, or whoever drives.
/// A weapon always fires in a character's name (its skill, its XP, its crimes): a station nobody works does nothing.
/// </summary>
public readonly record struct WeaponOperator
{
    /// <summary>
    /// The seat, counted among the seats of whatever defines the station (the vehicle's own, or the component's); -1: the driver.
    /// </summary>
    public int SeatIndex { get; private init; }

    /// <summary>
    /// Whoever drives the vehicle now (<see cref="Vehicle.Driver"/>).
    /// </summary>
    public static readonly WeaponOperator Driver = new() { SeatIndex = -1 };

    /// <summary>
    /// The rider of seat <paramref name="index"/> of the station's definer.
    /// </summary>
    public static WeaponOperator Seat(int index) => new() { SeatIndex = index };

    public bool IsDriver => SeatIndex < 0;
}

/// <summary>
/// The player's switches of a weapon (<see cref="SetWeaponSwitch"/>), both on by default.
/// </summary>
public enum WeaponSwitch : byte
{
    /// <summary>
    /// Off, the weapon is out of use: it neither aims nor fires and draws no electricity, and a seat with no other weapon to work is an
    /// ordinary seat.
    /// </summary>
    Armed,
    /// <summary>
    /// Its operator takes targets of its own; off, only the one it is ordered to.
    /// </summary>
    AtWill,
}

/// <summary>
/// Whether a weapon could fire now, else the first thing that keeps it from it (<see cref="WeaponView.Status"/>).
/// </summary>
public enum WeaponStatus : byte
{
    Ready,
    /// <summary>
    /// It has ammunition and is being loaded, or is not ready for another reason of its own.
    /// </summary>
    Reloading,
    Disarmed,
    NoOperator,
    /// <summary>
    /// Somebody sits at its place who can't act (down, or an animal).
    /// </summary>
    OperatorDown,
    NoPower,
    NoAmmo,
}

/// <summary>
/// A mount that aims, as data: a turret of two joints, each within its limits and no faster than <see cref="TurnRate"/>: it turns about
/// the up axis through <see cref="Pivot"/> and then tilts about the axis across through <see cref="Elbow"/>. What stands on it rides the
/// tilting frame. A station's own (an arm that carries guns,
/// <see cref="WeaponStationDefinition.Carriage"/>) or a weapon's (the pintle it stands on by itself, <see cref="WeaponDefinition.Carriage"/>).
/// Its limits are its dead zones: a target outside them is not shot at.
/// </summary>
public sealed record CarriageDefinition
{
    /// <summary>
    /// The point the first joint's axis goes through, in the station's space (units; the station's own point: zero).
    /// </summary>
    public Vector3 Pivot { get; init; }
    /// <summary>
    /// The point the second joint's axis goes through, from <see cref="Pivot"/> in the first joint's frame: the origin of what rides the
    /// carriage.
    /// </summary>
    public Vector3 Elbow { get; init; }
    /// <summary>
    /// How far it turns from the way the station faces, to the left (toward -x) and to the right (radians, each 0 to pi; pi both: all round).
    /// </summary>
    public float Left { get; init; } = MathF.PI;
    public float Right { get; init; } = MathF.PI;
    /// <summary>
    /// How far it tilts down and up from level (radians, each 0 to half pi).
    /// </summary>
    public float Down { get; init; } = 0.35f;
    public float Up { get; init; } = 1;
    /// <summary>
    /// The fastest it turns and tilts (radians a second). A weapon may say its own (<see cref="WeaponFacts.TurnRate"/>).
    /// </summary>
    public float TurnRate { get; init; } = 1.5f;
    /// <summary>
    /// What is drawn of it: fixed in the station's space, moving with its turn and moving with its tilt, each with its joint's frame (the first
    /// joint's origin the <see cref="Pivot"/>, the second's the <see cref="Elbow"/>): its turning parts at the pivot and its tilting ones,
    /// carried by them, at the elbow. A part's <see cref="VehiclePart.Motion"/> is not read here.
    /// </summary>
    public IReadOnlyList<VehiclePart> Fixed { get; init; } = [];
    public IReadOnlyList<VehiclePart> Turning { get; init; } = [];
    public IReadOnlyList<VehiclePart> Tilting { get; init; } = [];
    internal string? Problem()
    {
        if (!(Left >= 0 && Left <= MathF.PI) || !(Right >= 0 && Right <= MathF.PI)) return "A carriage turns 0 to pi to each side.";
        if (!(Down >= 0 && Down <= MathF.PI / 2) || !(Up >= 0 && Up <= MathF.PI / 2)) return "A carriage tilts 0 to half pi down and up.";
        if (!(TurnRate > 0) || !float.IsFinite(TurnRate)) return "A carriage needs a turn rate.";

        return float.IsFinite(Pivot.LengthSquared() + Elbow.LengthSquared()) ? null : "A carriage needs finite pivots.";
    }
}

/// <summary>
/// A weapon's place on a station: in the frame of the station's carriage (its tilting frame's origin the elbow, +z the way it points), or
/// in the station's space when the station has none (the weapon's own carriage stands there). It holds the weapon installed in
/// <see cref="Slot"/>, or a fixed one (<see cref="Weapon"/>).
/// </summary>
public sealed record WeaponPlace(Vector3 Position)
{
    /// <summary>
    /// The slot whose installed weapon stands here: one of the definer's own (a component's <see cref="ComponentDefinition.Slots"/>, a
    /// vehicle's <see cref="VehicleDefinition.Slots"/>). Empty, nothing stands here.
    /// </summary>
    public string? Slot { get; init; }
    /// <summary>
    /// The weapon built in here (null: <see cref="Slot"/>'s).
    /// </summary>
    public WeaponDefinition? Weapon { get; init; }
    /// <summary>
    /// How the weapon is turned in its place (its roll about the barrel: a gun hung on an arm's side).
    /// </summary>
    public Quaternion Rotation { get; init; } = Quaternion.Identity;
}

/// <summary>
/// Something that aims, on a vehicle or on a component (<see cref="VehicleDefinition.Stations"/>, <see cref="ComponentDefinition.Weapons"/>):
/// one operator, one target, one aim. With a <see cref="Carriage"/> of its own it carries its weapons rigidly and aims them together (an
/// arm); without, it is a plain mount for one weapon, which stands on its own carriage (a turret's pedestal). The framework finds its
/// operator, its power and its target (<see cref="Targeting"/>), turns it and asks each weapon whether it fires; what a weapon is and does
/// is the weapon's (<see cref="WeaponDefinition"/>).
/// </summary>
/// <param name="Id">Its id among its definer's stations: a save names it.</param>
/// <param name="Position">Where it stands, in the definer's space (a component's: its mount's).</param>
/// <param name="Yaw">The way it faces at rest (radians from forward toward +x).</param>
public sealed record WeaponStationDefinition(string Id, Vector3 Position, float Yaw)
{
    /// <summary>
    /// The name the interface shows (English, translated through <see cref="VehicleDefinition.Translate"/>; empty: its operator's seat's).
    /// </summary>
    public string Name { get; init; } = "";
    /// <summary>
    /// Who works it.
    /// </summary>
    public WeaponOperator Operator { get; init; } = WeaponOperator.Driver;
    /// <summary>
    /// The carriage its weapons ride (null: a mount for one weapon on that weapon's own carriage).
    /// </summary>
    public CarriageDefinition? Carriage { get; init; }
    /// <summary>
    /// Where its weapons go. Without a <see cref="Carriage"/>: one.
    /// </summary>
    public IReadOnlyList<WeaponPlace> Places { get; init; } = [];
    /// <summary>
    /// The mod's own choice of target (null: the game's turret's, <see cref="WeaponTargeting.Game"/>), asked while one of its weapons fires at
    /// will (<see cref="WeaponSwitch.AtWill"/>).
    /// </summary>
    public IWeaponTargeting? Targeting { get; init; }

    /// <summary>
    /// A mount at <paramref name="position"/> facing <paramref name="yaw"/> for the weapon installed in <paramref name="slot"/>, worked by
    /// <paramref name="operator"/>.
    /// </summary>
    public static WeaponStationDefinition Mount(string id, string slot, Vector3 position, float yaw, WeaponOperator @operator) =>
        new(id, position, yaw) { Operator = @operator, Places = [new WeaponPlace(Vector3.Zero) { Slot = slot }] };

    /// <summary>
    /// What is wrong with <paramref name="stations"/> of a definer with <paramref name="seats"/> and <paramref name="slots"/>, or null.
    /// </summary>
    internal static string? Problem(IReadOnlyList<WeaponStationDefinition> stations, IReadOnlyList<SeatDefinition> seats, IReadOnlyList<SlotDefinition> slots)
    {
        if (stations.DistinctBy(s => s.Id).Count() != stations.Count) return "Every weapon station needs an id of its own.";

        foreach (var station in stations)
        {
            if (station.Problem() is { } problem) return problem;
            if (station.Operator is { IsDriver: false, SeatIndex: var seat } && (seat >= seats.Count || seats[seat].Walks))
                return "A weapon station's operator sits in one of its definer's seats, and not a walking one.";
            if (station.Places.Any(p => p.Slot is { } slot && slots.All(own => own.Id != slot))) return "A weapon's place names one of its definer's own slots.";
        }

        return null;
    }

    internal string? Problem()
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Contains('/')) return "A weapon station needs an id, without a '/'.";
        if (!float.IsFinite(Position.LengthSquared() + Yaw)) return "A weapon station needs a finite place.";
        if (Places.Count == 0) return "A weapon station needs a place for a weapon.";
        if (Carriage is null && Places.Count != 1) return "A weapon station without a carriage of its own is a mount for one weapon.";
        if (Places.Any(p => p.Slot is null == p.Weapon is null)) return "A weapon's place names a slot or has a weapon built in, not both.";
        if (Places.Select(p => p.Weapon?.Problem()).FirstOrDefault(p => p is not null) is { } weapon) return weapon;

        return Carriage?.Problem();
    }
}

/// <summary>
/// What makes a component a weapon (<see cref="ComponentDefinition.Weapon"/>), or a weapon built into a station
/// (<see cref="WeaponPlace.Weapon"/>): what it does (<see cref="Behaviour"/>), how it stands by itself and what it looks like. The
/// framework's own: <see cref="TurretWeapon.Of"/> (one of the game's turrets) and <see cref="GunWeapon.Of"/> (a gun that shoots bolts);
/// a mod's own behaviour is an <see cref="IVehicleWeapon"/>.
/// </summary>
public sealed record WeaponDefinition(IVehicleWeapon Behaviour)
{
    /// <summary>
    /// The electricity it draws while it is worked, in the game's power units (0: none). A station gets all its armed weapons ask for or none.
    /// </summary>
    public float Draw { get; init; }
    /// <summary>
    /// One of the game's turrets (null: none): the BUILDING record whose <c>gun turret</c> it is. Its carriage and its look are that
    /// building's, turned as the game turns them; it stands only on a plain mount.
    /// </summary>
    public string? Building { get; init; }
    /// <summary>
    /// The carriage it stands on by itself, on a plain mount (null with no <see cref="Building"/>: it does not turn there).
    /// </summary>
    public CarriageDefinition? Carriage { get; init; }
    /// <summary>
    /// The weapon itself as it is drawn where it stands: its origin its place, +z along the barrel.
    /// </summary>
    public IReadOnlyList<VehiclePart> Parts { get; init; } = [];
    /// <summary>
    /// Where its shots leave, in its own space.
    /// </summary>
    public Vector3 Muzzle { get; init; }
    /// <summary>
    /// The numbers of its own it keeps between ticks (<see cref="WeaponTick.Memory"/>): saved and hashed by the framework.
    /// </summary>
    public int Memory { get; init; }
    /// <summary>
    /// What a shot sounds like (null: silent; one of the game's turrets has the game's own sound). A weapon with a <see cref="SpinSound"/>
    /// plays none of it.
    /// </summary>
    public ShotSoundDefinition? Sound { get; init; }
    /// <summary>
    /// The continuous sound of a weapon that spins (a rotary gun: its motor, and its shots as one buzz while it fires), heard while it spins
    /// or fires (<see cref="WeaponLook"/>) instead of a sound a shot (null: none).
    /// </summary>
    public SpinSoundDefinition? SpinSound { get; init; }
    /// <summary>
    /// The particle effect a shot shows at the muzzle (a <c>.pu</c> system's name; null: none), and for how long (seconds).
    /// </summary>
    public string? Flash { get; init; }
    public float FlashSeconds { get; init; } = 0.3f;
    /// <summary>
    /// The least time between two flashes of this weapon (real seconds; 0: one each tick it fires): a gun firing many shots a second shows
    /// a flash every so often, not a burst of particles a shot.
    /// </summary>
    public float FlashGap { get; init; }
    /// <summary>
    /// What of it turns about its barrel's axis with its spin (<see cref="WeaponLook.Spin"/>; a rotary gun's barrels): drawn in its own space
    /// turned about the axis along +z through <see cref="SpinAxis"/>, at <see cref="SpinRate"/> radians a second at full spin.
    /// </summary>
    public IReadOnlyList<VehiclePart> Spinning { get; init; } = [];
    public Vector3 SpinAxis { get; init; }
    public float SpinRate { get; init; } = 30;
    /// <summary>
    /// The mod's own way of drawing it and its station's carriage, from a number its behaviour gives (<see cref="WeaponLook.Pose"/>): one
    /// that folds, sinks or opens (null: drawn as the station's angles have it). The first of a station's weapons that has one poses it.
    /// </summary>
    public IWeaponPose? Pose { get; init; }
    /// <summary>
    /// The sounds of its mechanism (null: none): a round loaded as its <see cref="WeaponLook.Loads"/> rises, and a motor's hum while its
    /// <see cref="WeaponLook.Pose"/> moves.
    /// </summary>
    public MechanismSoundDefinition? Mechanism { get; init; }
    /// <summary>
    /// How its shots shake its station and the vehicle's body as they are drawn (null: not at all). Display only.
    /// </summary>
    public RecoilDefinition? Recoil { get; init; }
    /// <summary>
    /// The shells it may launch (<see cref="WeaponTick.Launch"/>): a shell is known by its id to the save only as one of a registered weapon's.
    /// </summary>
    public IReadOnlyList<ShellDefinition> Shells { get; init; } = [];
    /// <summary>
    /// The items it uses as ammunition, by record id, in the order it takes them (none: it needs none). They come from the vehicle's ammo store
    /// (<see cref="VehicleDefinition.AmmoGrid"/>, <see cref="WeaponTick.TakeAmmo()"/>), which takes these items and the game's crossbow bolts and
    /// nothing else; worked from a seat whose rider loads them (<see cref="SeatDefinition.LoadsWeapons"/>), first from what that one carries.
    /// </summary>
    public IReadOnlyList<string> Ammo { get; init; } = [];

    /// <summary>
    /// Every weapon registered: the components' and those built into the vehicles' and the components' stations.
    /// </summary>
    internal static IEnumerable<WeaponDefinition> Registered(IEnumerable<VehicleDefinition> definitions, IEnumerable<ComponentDefinition> components)
    {
        foreach (var d in definitions)
            foreach (var weapon in BuiltIn(d.Weapons)) yield return weapon;

        foreach (var c in components)
        {
            if (c.Weapon is { } weapon) yield return weapon;
            foreach (var built in BuiltIn(c.Weapons)) yield return built;
        }
    }

    static IEnumerable<WeaponDefinition> BuiltIn(IReadOnlyList<WeaponStationDefinition> stations) =>
        stations.SelectMany(s => s.Places).Select(p => p.Weapon).OfType<WeaponDefinition>();

    internal string? Problem()
    {
        if (Behaviour is null) return "A weapon needs its behaviour.";
        if (!(Draw >= 0) || Memory < 0 || Memory > 64) return "A weapon's draw cannot be negative, and it keeps at most 64 numbers.";
        if (Building is not null && string.IsNullOrWhiteSpace(Building)) return "A turret weapon needs its building.";
        if (Ammo is null || Ammo.Any(string.IsNullOrWhiteSpace)) return "A weapon's ammunition needs item record ids.";
        if (!(FlashGap >= 0) || !float.IsFinite(SpinRate) || !float.IsFinite(SpinAxis.LengthSquared())) return "A weapon's flash gap and spin need finite figures.";
        if (Shells is null || Shells.Any(s => s is null)) return "A weapon's shells need definitions.";
        if (Shells.Select(s => s.Problem()).FirstOrDefault(p => p is not null) is { } shell) return shell;
        if (Recoil?.Problem() is { } recoil) return recoil;

        return Carriage?.Problem();
    }
}

/// <summary>
/// How a weapon's shots shake what carries it (<see cref="WeaponDefinition.Recoil"/>), as drawn only: nothing of it reaches the simulation.
/// Each shot (its station's shot count rising) gives a kick that comes and settles again in a spring's swing, the kicks of a burst or a
/// ripple adding up.
/// </summary>
public sealed record RecoilDefinition
{
    /// <summary>
    /// How far a shot throws its station's aim (radians): its carriage turned and tilted as drawn, or a weapon on no carriage turned about
    /// its place; the muzzle up by this, and to a side and up or down by up to <see cref="Shake"/> of it at random.
    /// </summary>
    public float Kick { get; init; }
    public float Shake { get; init; } = 1;
    /// <summary>
    /// How far a shot pushes the vehicle's body back along the barrel (units), and how far it tips the body about its middle the way a push
    /// at the weapon's place turns it (radians).
    /// </summary>
    public float Push { get; init; }
    public float Tip { get; init; }
    /// <summary>
    /// The seconds from a shot to its kick's full swing on the station and on the body: it has settled again in about four times that.
    /// </summary>
    public float KickSeconds { get; init; } = 0.03f;
    public float BodySeconds { get; init; } = 0.15f;

    internal string? Problem() =>
        Kick >= 0 && Shake >= 0 && Push >= 0 && Tip >= 0 && float.IsFinite(Kick + Shake + Push + Tip) && KickSeconds > 0 && BodySeconds > 0
            && float.IsFinite(KickSeconds + BodySeconds)
            ? null
            : "A weapon's recoil needs finite figures, 0 or more, and its seconds over 0.";
}

/// <summary>
/// How a shot sounds (<see cref="ShotSoundDefinition.Kind"/>).
/// </summary>
public enum ShotKind : byte
{
    /// <summary>
    /// A gun's report (<see cref="ShotSoundDefinition.Calibre"/>).
    /// </summary>
    Gun,
    /// <summary>
    /// A rocket's launch: a short whoosh, deeper and longer the bigger its calibre.
    /// </summary>
    Rocket,
}

/// <summary>
/// A spinning weapon's continuous sound (<see cref="WeaponDefinition.SpinSound"/>): the framework's synthesized motor and firing buzz, or the
/// mod's own voice (<see cref="ISpinVoice"/>).
/// </summary>
public sealed record SpinSoundDefinition
{
    /// <summary>
    /// The motor's whine at full spin (Hz): it rises from a growl with the spin.
    /// </summary>
    public float MotorHz { get; init; } = 220;
    /// <summary>
    /// The size of its shots as heard (as <see cref="ShotSoundDefinition.Calibre"/>; a rotary gun's smaller rounds are under 1).
    /// </summary>
    public float Calibre { get; init; } = 0.6f;
    /// <summary>
    /// How loud it is (dB over the framework's level) and how far it is heard (units).
    /// </summary>
    public float VolumeDb { get; init; }
    public float Reach { get; init; } = 4000;
    /// <summary>
    /// The mod's own sound (null: the framework's), made when the weapon starts to be heard: given the sample rate.
    /// </summary>
    public Func<int, ISpinVoice>? Voice { get; init; }
}

/// <summary>
/// What the display shows of a weapon (<see cref="StationView.Looks"/>, from <see cref="IVehicleWeapon.Look"/>): its spin (0 at rest to 1 at
/// full speed) and the shots a second it fires now (0: it does not fire).
/// </summary>
public readonly record struct WeaponLook(float Spin, float Rate)
{
    /// <summary>
    /// A number of its own for its <see cref="WeaponDefinition.Pose"/> (what it means is the weapon's: how far it is put away, say).
    /// </summary>
    public float Pose { get; init; }
    /// <summary>
    /// How many rounds it holds loaded, already taken from its ammunition: as it rises, its <see cref="WeaponDefinition.Mechanism"/> is heard
    /// loading one, and with any it is not out of ammunition though none is left to take (<see cref="WeaponStatus.NoAmmo"/>).
    /// </summary>
    public int Loads { get; init; }
    /// <summary>
    /// Whether it is being loaded and can't fire until it is (<see cref="WeaponStatus.Reloading"/>).
    /// </summary>
    public bool Loading { get; init; }

    public bool Firing => Rate > 0;
}

/// <summary>
/// A weapon's mechanism as it is heard (<see cref="WeaponDefinition.Mechanism"/>), the framework's synthesized sounds: a round sliding home
/// and locking, and an electric motor's hum at <see cref="MotorHz"/>.
/// </summary>
public sealed record MechanismSoundDefinition
{
    public float MotorHz { get; init; } = 95;
    /// <summary>
    /// The size of what is loaded as heard (1: a light rocket; more is heavier and slower).
    /// </summary>
    public float Size { get; init; } = 1;
    /// <summary>
    /// How loud they are (dB over the framework's level) and how far they are heard (units).
    /// </summary>
    public float VolumeDb { get; init; } = -6;
    public float Reach { get; init; } = 1200;
}

/// <summary>
/// A weapon's own way of being drawn (<see cref="WeaponDefinition.Pose"/>): display code of the mod's, run on the host thread for every
/// frame the weapon's station is drawn in. It only reads what it is given and decides nothing of the simulation.
/// </summary>
public interface IWeaponPose
{
    void Apply(ref WeaponPosing posing);
}

/// <summary>
/// What an <see cref="IWeaponPose"/> gets and may change of its station's carriage for a frame.
/// </summary>
public ref struct WeaponPosing
{
    readonly List<Meitou.Modding.ModMesh> _meshes;
    readonly Matrix4x4 _station;

    internal WeaponPosing(List<Meitou.Modding.ModMesh> meshes, in Matrix4x4 station, float value, float yaw, float pitch)
    {
        (_meshes, _station, Value, Yaw, Pitch, Moving) = (meshes, station, value, yaw, pitch, Matrix4x4.Identity);
    }

    /// <summary>
    /// The weapon's own number (<see cref="WeaponLook.Pose"/>), between the last tick's and this one's.
    /// </summary>
    public float Value { get; }
    /// <summary>
    /// The carriage's turn and tilt as they are drawn (radians): the station's, to change.
    /// </summary>
    public float Yaw, Pitch;
    /// <summary>
    /// Where everything of the carriage that moves (its turning and tilting parts, its weapons) is drawn, in the station's space: the
    /// identity, to change.
    /// </summary>
    public Matrix4x4 Moving;

    /// <summary>
    /// Draws <paramref name="part"/> as well, <paramref name="placed"/> in the station's space (after the part's own offset, turn and scale).
    /// </summary>
    public readonly void Draw(VehiclePart part, in Matrix4x4 placed)
    {
        var own = Matrix4x4.CreateScale(part.Scale) * Matrix4x4.CreateFromQuaternion(part.Rotation) * Matrix4x4.CreateTranslation(part.Offset);
        _meshes.Add(new Meitou.Modding.ModMesh(part.Mesh, own * placed * _station));
    }
}

/// <summary>
/// A shot's sound (<see cref="WeaponDefinition.Sound"/>): the framework's synthesized gunshot for a gun of <see cref="Calibre"/>, or the
/// mod's own voice.
/// </summary>
public sealed record ShotSoundDefinition
{
    /// <summary>
    /// The gun's size as it is heard: 1 a heavy machine gun, less a lighter and sharper one, more a cannon's deeper and longer shot.
    /// </summary>
    public float Calibre { get; init; } = 1;
    /// <summary>
    /// What the framework's sound is: a gun's report or a rocket's whoosh.
    /// </summary>
    public ShotKind Kind { get; init; }
    /// <summary>
    /// How loud it is (dB over the framework's level) and how far it is heard (units).
    /// </summary>
    public float VolumeDb { get; init; }
    public float Reach { get; init; } = 4000;
    /// <summary>
    /// The mod's own sound for a shot (null: the framework's), made for each shot heard: given the sample rate.
    /// </summary>
    public Func<int, IOneShot>? Voice { get; init; }
}

/// <summary>
/// A station as a vehicle has it (<see cref="VehicleDefinition.Stations"/>): its definition in the vehicle's space, its id among the
/// vehicle's stations, its operator's seat among the vehicle's and the weapons that stand on it now.
/// </summary>
/// <param name="Id">Its id in the vehicle: its definition's, after its component's slot and a '/' for a component's.</param>
/// <param name="Definition">The station, placed in the vehicle's space.</param>
/// <param name="Seat">Its operator's seat among the vehicle's seats; -1: the driver.</param>
/// <param name="Weapons">The weapons on it, in its places' order (an empty place has none).</param>
public sealed record WeaponStation(string Id, WeaponStationDefinition Definition, int Seat, IReadOnlyList<MountedWeapon> Weapons)
{
    /// <summary>
    /// The carriage that aims it: its own, else its one weapon's (null: it does not turn, or it is one of the game's turrets).
    /// </summary>
    public CarriageDefinition? Carriage => Definition.Carriage ?? (Weapons.Count == 1 ? Weapons[0].Weapon.Carriage : null);

    /// <summary>
    /// The game's turret it is (a plain mount with such a weapon), else null.
    /// </summary>
    public string? Building => Definition.Carriage is null && Weapons.Count == 1 ? Weapons[0].Weapon.Building : null;

    /// <summary>
    /// The electricity it asks for while it is worked with every weapon armed.
    /// </summary>
    public float Draw => Weapons.Sum(w => w.Weapon.Draw);
}

/// <summary>
/// A weapon on a station (<see cref="WeaponStation.Weapons"/>): what it is, its place there, and the vehicle's slot it is installed in
/// (empty: built in).
/// </summary>
public sealed record MountedWeapon(WeaponDefinition Weapon, WeaponPlace Place, int Index, string Slot = "");

/// <summary>
/// What a weapon tells of itself each tick before its station aims (<see cref="IVehicleWeapon.Facts"/>).
/// </summary>
/// <param name="Range">How far it reaches (units): its station takes no target further off, and the combat AI keeps its distance by it.</param>
/// <param name="ShotSpeed">How fast its shot flies (units a second): the station leads its target by it.</param>
public readonly record struct WeaponFacts(float Range, float ShotSpeed)
{
    /// <summary>
    /// Whether it could shoot now if it bore (loaded, with ammunition): one that is not is no reason to take a target or to stay in a fight.
    /// </summary>
    public bool Ready { get; init; } = true;
    /// <summary>
    /// How fast it lets its carriage turn (radians a second; null: the carriage's own).
    /// </summary>
    public float? TurnRate { get; init; }
    /// <summary>
    /// How far off its aim it may be and still bear (degrees).
    /// </summary>
    public float Tolerance { get; init; } = 1;
    /// <summary>
    /// How it is aimed (radians up from the station's level; null: along the line to the target): lofted, its station turns to the target's
    /// bearing and holds this elevation, and bears by that (<see cref="WeaponAiming.Lofted"/>), as a launcher of shells that fly an arc does.
    /// The carriage's <see cref="CarriageDefinition.Up"/> must reach it, or it never bears.
    /// </summary>
    public float? Elevation { get; init; }
    /// <summary>
    /// The nearest it shoots at (units, level from its station): a nearer target is not borne on.
    /// </summary>
    public float MinRange { get; init; }
}

/// <summary>
/// What a weapon does. One object serves every weapon of its definition: what it keeps of one lies in <see cref="WeaponTick.Memory"/>.
/// Simulation code: deterministic (its randomness from <see cref="WeaponTick.Roll"/>), reading nothing of the display.
/// </summary>
public interface IVehicleWeapon
{
    /// <summary>
    /// What it is like now, asked each tick its station is worked, before the station takes its target and aims.
    /// </summary>
    WeaponFacts Facts(WeaponTick tick);

    /// <summary>
    /// One tick of a worked station, after it aimed: reload, and shoot when it wants to (<see cref="WeaponTick.Bears"/>).
    /// </summary>
    void Work(WeaponTick tick);

    /// <summary>
    /// One tick of a weapon nobody works (no operator, no electricity, disarmed, a wreck) for its own <paramref name="memory"/>: what runs down
    /// by itself (a spin). Nothing by default.
    /// </summary>
    void Unworked(Span<float> memory, float seconds)
    {
    }

    /// <summary>
    /// Whether it would shoot at the character in slot <paramref name="target"/> once it bears, beyond reach and aim (a launcher's crowd
    /// rule): the question its operator's shared choice of target asks of each candidate (<see cref="StationTick.CanBear"/>). True by default.
    /// </summary>
    bool Takes(WeaponTick tick, int target) => true;

    /// <summary>
    /// What the display shows of it (<see cref="WeaponLook"/>), from its own numbers. At rest by default.
    /// </summary>
    WeaponLook Look(ReadOnlySpan<float> memory) => default;
}

/// <summary>
/// A station's choice of target (<see cref="WeaponStationDefinition.Targeting"/>). Simulation code, as <see cref="IVehicleWeapon"/>.
/// </summary>
public interface IWeaponTargeting
{
    /// <summary>
    /// The character's slot the station aims at now; -1: none. Not asked while no weapon of the station fires at will: it then aims only at the
    /// target it is ordered onto.
    /// </summary>
    int Choose(StationTick tick);
}
