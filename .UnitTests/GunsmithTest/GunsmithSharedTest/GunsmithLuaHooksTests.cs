using Xunit;

namespace GunsmithFramework.Tests;

public sealed class GunsmithLuaHooksTests
{
    [Fact]
    public void SortingWithoutAnActiveLuaCsPluginRemovesTheOldSubscriptionOnce()
    {
        List<string> removed = [];
        GunsmithLuaHooks.Track(new object(), "Legacy", removed.Add);
        GunsmithLuaHooks.OnPackagesSorted();
        GunsmithLuaHooks.OnPackagesSorted();
        Assert.Equal(["Legacy"], removed);
        Assert.False(GunsmithLuaHooks.HasRegisteredHooks);
    }

    [Fact]
    public void SwitchingOwnerAndClearingUnregistersTrackedHooks()
    {
        List<string> removed = [];
        object firstOwner = new();
        object secondOwner = new();

        GunsmithLuaHooks.Track(firstOwner, "First", removed.Add);
        Assert.True(GunsmithLuaHooks.HasRegisteredHooks);
        GunsmithLuaHooks.Track(secondOwner, "Second", removed.Add);
        GunsmithLuaHooks.Clear();

        Assert.Equal(["First", "Second"], removed);
        Assert.False(GunsmithLuaHooks.HasRegisteredHooks);
    }
}
