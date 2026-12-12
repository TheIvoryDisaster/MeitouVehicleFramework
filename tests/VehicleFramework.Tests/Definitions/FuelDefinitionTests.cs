using VehicleFramework.Display;
using VehicleFramework.Vehicles;
using Cars = VehicleFramework.Tests.Simulation.TestVehicles;

namespace VehicleFramework.Tests.Definitions;

/// <summary>
/// What a vehicle's fuel is made of: its components' tanks and burn summed (a tuned engine's as tuned), full tanks in the mass it is designed
/// for, when it takes fuel, a tank of one kind of fuel with its switches as its component says, its item's record holding its litres as
/// charges, and the fuel-only storage a mod can give it.
/// </summary>
public class FuelDefinitionTests
{
    static readonly ComponentDefinition Thirsty = Cars.WeakEngine with { Id = "fuel-engine", Burn = 12 };
    static readonly ComponentDefinition Tank = Cars.Rack with { Id = "fuel-tank", Fuel = 40 };
    static readonly ComponentDefinition TunedThirsty = Cars.TunedEngine with
    {
        Id = "fuel-engine-tuned", Burn = 10,
        Tune = (engine, fitted) => engine with { Burn = engine.Burn * (fitted.Any(f => f.Id == Cars.Boost.Id) ? 2 : 1) },
    };

    /// <summary>
    /// The car with its top speed worked out of its power (its rolling resistance given).
    /// </summary>
    static VehicleDefinition Car(float tank = 20) => Cars.CarDefinition with { Id = "fuel-car", FuelCapacity = tank, Resistance = 0.18f };

    static VehicleDefinition Fitted(VehicleDefinition d, params (string Slot, ComponentDefinition Part)[] parts) =>
        d.WithInstalled(parts.ToDictionary(p => p.Slot, p => p.Part));

    [Fact]
    public void TanksAndBurnAreTheChassisAndItsComponentsSummed()
    {
        var made = Fitted(Car(), (Cars.EngineSlot, Thirsty), (Cars.WheelSlot, Cars.SmallWheels), (Cars.RackSlot, Tank));

        Assert.Equal(60, made.FuelCapacity);
        Assert.Equal(12, made.Burn);
        Assert.True(made.Fuelled);
        Assert.Equal(60 * VehicleDefinition.FuelDensity, made.FuelMass);
    }

    [Fact]
    public void ATunedEngineBurnsAsItIsTuned()
    {
        var plain = Fitted(Car(), (Cars.EngineSlot, TunedThirsty), (Cars.WheelSlot, Cars.SmallWheels));
        var boosted = Fitted(Car(), (Cars.EngineSlot, TunedThirsty), (Cars.UpgradeSlot1, Cars.Boost), (Cars.WheelSlot, Cars.SmallWheels));

        Assert.Equal(10, plain.Burn);
        Assert.Equal(20, boosted.Burn);
    }

    [Fact]
    public void AVehicleWithoutBurnOrWithoutAnEngineNeedsNoFuel()
    {
        Assert.False(Fitted(Car(), (Cars.EngineSlot, Cars.WeakEngine), (Cars.WheelSlot, Cars.SmallWheels)).Fuelled);
        Assert.False((Cars.CarDefinition with { Burn = 5, Power = VehiclePower.Manual() }).Fuelled);
    }

    [Fact]
    public void NegativeFuelOrBurnAndNoFuelUseAreProblems()
    {
        Assert.NotNull((Tank with { Fuel = -1 }).Problem());
        Assert.NotNull((Thirsty with { Burn = -1 }).Problem());
        Assert.NotNull((Thirsty with { Burn = float.NaN }).Problem());
        Assert.Null(Tank.Problem());
        Assert.NotNull((Car() with { FuelUse = 0 }).Problem());
        Assert.NotNull((Car() with { FuelCapacity = -1 }).Problem());
        Assert.Null(Car().Problem());
        // One item, one quantity: a tank holds regular fuel or transport fuel.
        Assert.NotNull((Tank with { FuelCargo = 10 }).Problem());
        Assert.Null((Tank with { Fuel = 0, FuelCargo = 10 }).Problem());
    }

    [Fact]
    public void ATanksSwitchesStartAsItsComponentSaysAndATransportTankIsNeverUsed()
    {
        static FuelTap Default(ComponentDefinition tank) => Assert.Single(Fitted(Car(), (Cars.EngineSlot, Thirsty), (Cars.WheelSlot, Cars.SmallWheels),
            (Cars.RackSlot, tank)).FuelSlots).Default;

        Assert.Equal(new FuelTap(Use: true, Gives: false, Takes: true), Default(Tank));
        Assert.Equal(new FuelTap(Use: false, Gives: true, Takes: false), Default(Tank with { FuelUsed = false, FuelGives = true, FuelTakes = false }));
        Assert.Equal(new FuelTap(Use: false, Gives: true, Takes: true), Default(Tank with { Fuel = 0, FuelCargo = 50, FuelGives = true }));
    }

    [Fact]
    public void ATanksRecordHasItsLitresAsChargesSoANewItemIsFull()
    {
        var factory = Simulation.SimWorld.Records([Tank, Thirsty, Tank with { Id = "fuel-cargo-tank", Fuel = 0, FuelCargo = 150 }]);

        var tank = factory.Create(Tank.Id)!;
        Assert.Equal((40f, 40f), (tank.Charges, tank.MaxCharges));
        Assert.Equal(40, FuelTanks.Litres(tank, Tank.Fuel));
        Assert.Equal(150, factory.Create("fuel-cargo-tank")!.MaxCharges);
        // What holds no fuel keeps one charge, as any item.
        Assert.Equal(1, factory.Create(Thirsty.Id)!.MaxCharges);
    }

    [Fact]
    public void TheDesignMassHasFullTanksSoABiggerTankLowersTheTopSpeed()
    {
        var small = Fitted(Car(0), (Cars.EngineSlot, Thirsty), (Cars.WheelSlot, Cars.SmallWheels));
        var big = Fitted(Car(2000), (Cars.EngineSlot, Thirsty), (Cars.WheelSlot, Cars.SmallWheels));

        Assert.Equal(small.Mass, big.Mass);
        Assert.Equal(small.DesignMass + 2000 * VehicleDefinition.FuelDensity, big.DesignMass, 0.01f);
        Assert.True(big.TopSpeed < small.TopSpeed, $"{big.TopSpeed} with the big tank, {small.TopSpeed} without");
    }

    [Fact]
    public void ItTakesFuelFromALitreMissing()
    {
        var d = Fitted(Car(100), (Cars.EngineSlot, Thirsty), (Cars.WheelSlot, Cars.SmallWheels));

        Assert.False(Takes(d, 100));
        Assert.False(Takes(d, 100 - 0.9f * VehicleRefuels.LeastMissing));
        Assert.True(Takes(d, 100 - VehicleRefuels.LeastMissing));
        Assert.True(Takes(d, 0));

        var unfuelled = Fitted(Car(100), (Cars.EngineSlot, Cars.WeakEngine), (Cars.WheelSlot, Cars.SmallWheels));
        Assert.False(Takes(unfuelled, 0));

        static bool Takes(VehicleDefinition d, float level) =>
            VehicleRefuels.Room(new Vehicle(new VehicleId(1), d, default) { OwnFuel = level }, FuelPool.Tanks, spare: false) >= VehicleRefuels.LeastMissing;
    }

    [Fact]
    public void ATooltipShowsAnEnginesBurnAndATanksLitres()
    {
        Assert.Contains(ComponentTexts.Figures(Thirsty), f => f.Value == "12 l/h");
        Assert.Contains(ComponentTexts.Figures(Tank), f => f.Value == "40 l");
        Assert.DoesNotContain(ComponentTexts.Figures(Cars.WeakEngine), f => f.Value.EndsWith(" l/h", StringComparison.Ordinal));
    }

    [Fact]
    public void ATooltipShowsOnlyTheSwitchesThatDifferFromTheUsual()
    {
        Assert.Single(ComponentTexts.Figures(Tank));
        Assert.Equal(4, ComponentTexts.Figures(Tank with { FuelUsed = false, FuelGives = true, FuelTakes = false }).Count());
        // A transport tank is never used, which is no default to tell of.
        Assert.Single(ComponentTexts.Figures(Tank with { Fuel = 0, FuelCargo = 50, FuelUsed = false }));
    }

    [Fact]
    public void AStorageTakesOnlyItsItemsAndAMultiplierOfOneOrMore()
    {
        var cans = new InventoryDefinition(2, 2) { Only = ["fuel"], StackMult = 5 };
        Assert.True(cans.Takes("fuel"));
        Assert.False(cans.Takes("rock"));
        Assert.True(new InventoryDefinition(2, 2).Takes("rock"));
        Assert.True(new InventoryDefinition(2, 2) { Only = [] }.Takes("rock"));

        Assert.Null(cans.Problem());
        Assert.NotNull((cans with { StackMult = 0.5f }).Problem());
        Assert.NotNull((cans with { StackMult = float.PositiveInfinity }).Problem());
        Assert.NotNull((cans with { Only = [" "] }).Problem());
    }
}
