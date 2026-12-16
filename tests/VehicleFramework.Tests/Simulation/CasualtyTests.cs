using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Simulation;

/// <summary>
/// The casualty counter's rule (<see cref="CasualtyTally"/>) and what of the world it counts (<see cref="CasualtyWatch"/>): a fight of the
/// player's vehicles starts it at 0, a hostile's down or death near a fighting vehicle counts, a re-down counts again, a death after a down
/// does not, and nothing is counted out of a fight, out of range or of a non-hostile. Off unless the variable is exactly 1.
/// </summary>
public class CasualtyTests
{
    static readonly CharacterId A = new(1, 1), B = new(2, 1);

    [Fact]
    public void ANewFightStartsAtZeroAndCountsOnlyWhileOn()
    {
        var tally = new CasualtyTally();
        tally.KnockedOut(A, counted: true);
        Assert.Equal((0, 0), (tally.Fight, tally.Count));

        tally.WokeUp(A);
        tally.Fights(true);
        tally.KnockedOut(A, counted: true);
        tally.Died(B, counted: true);
        Assert.Equal((1, 2), (tally.Fight, tally.Count));

        tally.Fights(true);
        Assert.Equal((1, 2), (tally.Fight, tally.Count));
        tally.Fights(false);
        tally.Died(new CharacterId(3, 1), counted: true);
        Assert.Equal((1, 2, false), (tally.Fight, tally.Count, tally.Fighting));

        tally.Fights(true);
        Assert.Equal((2, 0), (tally.Fight, tally.Count));
    }

    [Fact]
    public void ADownCountsAgainAfterGettingUpButADeathAfterADownDoesNot()
    {
        var tally = new CasualtyTally();
        tally.Fights(true);
        tally.KnockedOut(A, counted: true);
        tally.KnockedOut(A, counted: true);
        Assert.Equal(1, tally.Count);

        tally.WokeUp(A);
        tally.KnockedOut(A, counted: true);
        Assert.Equal(2, tally.Count);

        tally.Died(A, counted: true);
        Assert.Equal(2, tally.Count);
    }

    [Fact]
    public void ADeathOfOneDownBeforeTheFightOrUncountedIsNotNew()
    {
        var tally = new CasualtyTally();
        tally.KnockedOut(A, counted: true);
        tally.Fights(true);
        tally.KnockedOut(B, counted: false);
        tally.Died(A, counted: true);
        tally.Died(B, counted: true);
        Assert.Equal(0, tally.Count);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("true", false)]
    public void OnlyTheVariableSetToOneTurnsItOn(string? value, bool on) => Assert.Equal(on, CasualtyWatch.Enabled(value));

    [Fact]
    public void ItCountsHostilesNearTheFightingPlayersVehicleOnly()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Car, 0, 0);
        var player = sim.AddCharacter(-20, 0, player: true);
        Assert.True(sim.Seat(id, player));
        var near = Enemy(sim, 500, 0);
        var far = Enemy(sim, 2000, 0);
        var friend = sim.AddCharacter(-500, 0);
        Cold(sim, friend).Faction = sim.World.Player.Faction;
        var watch = new CasualtyWatch();

        // No fight yet: a down is not counted, and the fight starts at 0.
        watch.SlowWorld(sim.World);
        Down(sim, watch, near);
        sim.Get(id).Combat = new CombatState { Fighting = true };
        watch.SlowWorld(sim.World);
        Assert.Equal((1, 0), (watch.Tally.Fight, watch.Tally.Count));

        watch.KnockoutChanged(sim.World, new KnockoutChange(sim.Tick, near, false, 0, false));
        Down(sim, watch, near);
        Down(sim, watch, far);
        Down(sim, watch, friend);
        Down(sim, watch, player);
        Assert.Equal(1, watch.Tally.Count);

        Die(sim, watch, near);
        var other = Enemy(sim, -1000, 300);
        Die(sim, watch, other);
        Assert.Equal(2, watch.Tally.Count);

        sim.Get(id).Combat = new CombatState();
        watch.SlowWorld(sim.World);
        Assert.False(watch.Tally.Fighting);
    }

    [Fact]
    public void AVehicleWithoutThePlayersCharactersIsNoFight()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Car, 0, 0);
        Assert.True(sim.Seat(id, sim.AddCharacter(-20, 0)));
        var watch = new CasualtyWatch();
        sim.Get(id).Combat = new CombatState { Engaged = true };
        watch.SlowWorld(sim.World);
        Assert.Equal(0, watch.Tally.Fight);
    }

    [Fact]
    public void ANewWorldClearsTheLastWorldsFightAndStartsFromNothing()
    {
        using var sim = new SimWorld();
        var id = sim.Spawn(TestVehicles.Car, 0, 0);
        Assert.True(sim.Seat(id, sim.AddCharacter(-20, 0, player: true)));
        var enemy = Enemy(sim, 500, 0);
        var watch = new CasualtyWatch();
        sim.Get(id).Combat = new CombatState { Fighting = true };
        watch.SlowWorld(sim.World);
        Down(sim, watch, enemy);
        Assert.Equal((true, 1), (CasualtyWatch.Latest!.Fighting, CasualtyWatch.Latest.Count));

        // The loaded world's own watch is new; its readiness takes the old fight off the screen before it has one of its own.
        var loaded = new CasualtyWatch();
        loaded.Ready(sim.World, fromSave: true);
        Assert.Same(CasualtyReport.Cleared, CasualtyWatch.Latest);
        Assert.Equal((0, 0, false), (loaded.Tally.Fight, loaded.Tally.Count, loaded.Tally.Fighting));

        loaded.SlowWorld(sim.World);
        Assert.Equal((true, 0), (CasualtyWatch.Latest!.Fighting, CasualtyWatch.Latest.Count));
        Assert.NotEqual(0, CasualtyWatch.Latest.Fight);
    }

    static CharacterCold Cold(SimWorld sim, CharacterId id)
    {
        Assert.True(sim.World.Characters.TryResolveNext(id, out int slot));
        return sim.World.Characters.Cold(slot)!;
    }

    /// <summary>
    /// A character of a faction of its own, which a world with no relation table takes for the player's enemy.
    /// </summary>
    static CharacterId Enemy(SimWorld sim, float x, float z)
    {
        var id = sim.AddCharacter(x, z);
        Cold(sim, id).Faction = sim.World.Player.Faction + 1;
        return id;
    }

    static void Down(SimWorld sim, CasualtyWatch watch, CharacterId id) =>
        watch.KnockoutChanged(sim.World, new KnockoutChange(sim.Tick, id, true, 10, false));

    static void Die(SimWorld sim, CasualtyWatch watch, CharacterId id) =>
        watch.Died(sim.World, new CharacterDeath(sim.Tick, id, "", 0, -1, DeathCause.None, DeathSite.Melee, CharacterId.None, -1));
}
