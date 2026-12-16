using System.Numerics;
using Meitou.Data.World;
using VehicleFramework.Display;
using VehicleFramework.Vehicles;

namespace VehicleFramework.Tests.Display;

public class BlastEffectsTests
{
    static BlastEffect Sample(float y = 200, bool first = true) =>
        new(new Vector3(10, y, 20), Size: 2, Seed: 42, Blast: new BlastDefinition(), First: first);

    [Fact]
    public void NoHooksLeavesStockParticlesActive()
    {
        var failed = new HashSet<Func<BlastEffect, bool>>(ReferenceEqualityComparer.Instance);
        Assert.False(BlastEffects.Notify([], failed, Sample(), _ => { }));
    }

    [Fact]
    public void HookReturningFalseLayersWithoutReplacingStockParticles()
    {
        var seen = new List<BlastEffect>();
        var hooks = new List<Func<BlastEffect, bool>> { e => { seen.Add(e); return false; } };
        var failed = new HashSet<Func<BlastEffect, bool>>(ReferenceEqualityComparer.Instance);
        var blast = Sample(first: false);

        bool replaced = BlastEffects.Notify(hooks, failed, blast, _ => { });

        Assert.False(replaced);
        Assert.Single(seen);
        Assert.False(seen[0].First);
        Assert.Equal(blast.Point, seen[0].Point);
    }

    [Fact]
    public void HookReturningTrueReplacesStockParticlesAndStillRunsLaterHooks()
    {
        int calls = 0;
        var hooks = new List<Func<BlastEffect, bool>>
        {
            _ => { calls++; return true; },
            _ => { calls++; return false; },
        };
        var failed = new HashSet<Func<BlastEffect, bool>>(ReferenceEqualityComparer.Instance);

        bool replaced = BlastEffects.Notify(hooks, failed, Sample(), _ => { });

        Assert.True(replaced);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void ThrowingHookIsLoggedOnceAndCalledNoMore()
    {
        int goodCalls = 0, badCalls = 0;
        var logged = new List<string>();
        Func<BlastEffect, bool> bad = _ => { badCalls++; throw new InvalidOperationException("boom"); };
        var hooks = new List<Func<BlastEffect, bool>> { bad, _ => { goodCalls++; return true; } };
        var failed = new HashSet<Func<BlastEffect, bool>>(ReferenceEqualityComparer.Instance);

        Assert.True(BlastEffects.Notify(hooks, failed, Sample(), logged.Add));
        Assert.True(BlastEffects.Notify(hooks, failed, Sample(), logged.Add));
        Assert.Equal(2, goodCalls);
        Assert.Equal(1, badCalls);
        Assert.Single(logged);
    }

    [Fact]
    public void AddBlastEffectValidatesAndPreservesOrder()
    {
        var mod = new VehicleFrameworkMod();
        Assert.Throws<ArgumentNullException>(() => mod.AddBlastEffect(null!));

        Func<BlastEffect, bool> first = _ => false;
        Func<BlastEffect, bool> second = _ => true;
        mod.AddBlastEffect(first);
        mod.AddBlastEffect(second);

        Assert.Equal([first, second], mod.BlastEffects);
    }

    [Fact]
    public void UnderwaterReflectsWaterHeight()
    {
        Assert.True(Sample(y: WorldWater.Height - 5).Underwater);
        Assert.False(Sample(y: WorldWater.Height + 5).Underwater);
    }
}
