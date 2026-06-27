using PDX.Api.Common;
using PDX.Api.Modules.Inventory;
using Xunit;

namespace PDX.Api.UnitTests;

public class InventoryItemTests
{
    private static InventoryItem NewItem(int total = 10, int reserve = 0)
    {
        var item = new InventoryItem(Guid.NewGuid(), "Test Item", total, 100m);
        if (reserve > 0) item.Reserve(reserve);
        return item;
    }

    [Fact]
    public void Reserve_WithEnoughStock_DecrementsAvailability()
    {
        var item = NewItem(total: 10);

        item.Reserve(3);

        Assert.Equal(3, item.ReservedQuantity);
        Assert.Equal(7, item.Available);
    }

    [Fact]
    public void Reserve_WhenInsufficient_ThrowsInsufficientInventory()
    {
        var item = NewItem(total: 2);

        Assert.Throws<InsufficientInventoryException>(() => item.Reserve(5));
    }

    [Fact]
    public void Reserve_WithNonPositiveQuantity_ThrowsArgument()
    {
        var item = NewItem();

        Assert.Throws<ArgumentException>(() => item.Reserve(0));
    }

    [Fact]
    public void Release_IncreasesAvailability()
    {
        var item = NewItem(total: 10, reserve: 4);

        item.Release(3);

        Assert.Equal(1, item.ReservedQuantity);
        Assert.Equal(9, item.Available);
    }

    [Fact]
    public void Release_NeverGoesBelowZero()
    {
        var item = NewItem(total: 10, reserve: 2);

        item.Release(5);

        Assert.Equal(0, item.ReservedQuantity);
    }
}
