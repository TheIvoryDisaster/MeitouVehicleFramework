# Looks and sound
What makes a vehicle look and sound alive. Nothing here changes how it drives.

```csharp
static VehicleDefinition Dressed(VehicleDefinition buggy) => buggy with
{
    Parts =
    [
        .. buggy.Parts,
        // The steering wheel turns with the front wheels, about its own tilted column.
        new VehiclePart("mycars_buggy_steeringwheel.mesh") { Motion = new PartMotion(PartInput.Steer) { Pivot = new Vector3(-3, 3, 4), Axis = Vector3.Normalize(new Vector3(0, 1, -1)), Turn = 2.5f } },
        // The accelerator goes down.
        new VehiclePart("mycars_buggy_pedal.mesh") { Motion = new PartMotion(PartInput.Throttle) { Slide = new Vector3(0, -0.4f, 0.2f) } },
        // The fan runs with the engine.
        new VehiclePart("mycars_buggy_fan.mesh") { Motion = new PartMotion(PartInput.Engine) { Pivot = new Vector3(0, 0, -12), Axis = Vector3.UnitZ, Rpm = 1200, Blades = 5 } },
    ],
    Lights =
    [
        new VehicleLight(new Vector3(5, 1, 12), new Vector3(0, -0.1f, 1)),
        new VehicleLight(new Vector3(-5, 1, 12), new Vector3(0, -0.1f, 1)),
    ],
    Exhausts = [new ExhaustPipe(new Vector3(4, -1, -12), new Vector3(0, 0.2f, -1))],
    WreckFire = new Vector3(0, 2, -9),
    EngineSound = new EngineSoundDefinition(900, 6500) { Kind = EngineKind.Flat4 },
    Horn = new HornDefinition { Pitch = 500 },
};
```

## Moving parts
A `VehiclePart` with a `Motion` moves with one input: `Steer`, `Throttle`, `Brake`, `Ramp`, `Travel` (the way driven), `Engine`, `Screw` or `Rudder`.

| Field of `PartMotion` | What it does |
|---|---|
| `Pivot`, `Axis`, `Turn` | Turns about that line: `Turn` radians at the full input. |
| `Slide` | Moves by that much at the full input. |
| `Rpm`, `Blades` | For the inputs that go round; with blades, a fast rotor doesn't seem to stand still. |
| `Rate` | Follows slowly, as a heavy rudder does. |
| `Ramp`, `Screw` | Which ramp or screw, when there are several. |
| `Then` | A second motion on top: a screw on an outboard that also swings. |

- **Model the mesh where it sits.** `Pivot` is a point in the vehicle's space, and the mesh turns round it from the place it was modelled at.
- **Wheels, tracks, axles, rotors and legs move by themselves.** See `Wheels`, `Drivetrain`, `Flight.Rotors` and `Walker`.

## Lights, smoke and fire
- `Lights` are lamps lit at night while somebody drives. Give them a `Draw` when they are electric ([Fuel and electricity](fuel-and-electricity.md#electricity)).
- `NavigationLights` are the coloured lights of ships and aircraft: `NavigationLight.PortSide(at)`, `StarboardSide`, `Masthead` and `Stern`. They glow, but light nothing round them.
- `Exhausts` are the pipes' ends. The smoke follows the engine's kind, and `Smoke` changes it.
- `WreckFire` is where the engine burns while the vehicle is broken, `WreckFireSize` how wide that is.

## Sound
The framework makes its sounds itself, so a mod needs no recordings:
- **Engine:** `EngineSoundDefinition(idleRpm, maxRpm)` with a `Kind` (its cylinders) and `Turbo`. Tune it further with `Tone = EngineTone.For(kind) with { ... }`.
- **Horn:** `Pitch` is the lower of its two notes, `Interval` the upper one's ratio to it, `Harmonics` how brassy it is. `Horn = null` is silent.
- **Others** have fields of their own: `Flight.Sound` for rotors, `ShotSoundDefinition` for guns, `Walker.StepVoice` for feet.

The framework's `tools/EngineSound` writes these sounds to WAV files, so you can tune them without starting the game.

### Your own sounds
Every one of them also takes a `Voice` that replaces it. Recordings are the simple case, WAV files in your mod's folder:

```csharp
static VehicleDefinition Recorded(VehicleDefinition buggy, string modFolder)
{
    EngineRecording At(float rpm, string file)
    {
        var (pcm, rate) = Samples.ReadWav(Path.Combine(modFolder, file));
        return new EngineRecording(pcm, rate, rpm);
    }

    var (horn, hornRate) = Samples.ReadWav(Path.Combine(modFolder, "horn.wav"));
    return buggy with
    {
        // Loops recorded at steady engine speeds, blended between.
        EngineSound = new EngineSoundDefinition(800, 6000) { Voice = SampledEngine.Of(At(900, "idle.wav"), At(3000, "mid.wav"), At(5500, "high.wav")) },
        Horn = new HornDefinition { Voice = Samples.Once(horn, hornRate) },
    };
}
```

For a sound made by code, implement `IEngineVoice` (told its rpm and load), `IRotorVoice`, `ISpinVoice` or `IOneShot`.

## Pitfalls
- **A voice runs on the audio thread**: don't load files or allocate there. One that throws goes silent, and the log says why.
- **A particle effect's end takes its particles with it.** For one burst, give the emitter a `duration` and play the effect for as long as its particles live.
- **Record engine loops without gaps**, a whole number of cycles long, or every loop clicks.
