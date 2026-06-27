using PDX.Api.Common;

namespace PDX.Api.Modules.Inventory;

/// <summary>
/// Inventory aggregate. Available = TotalQuantity - ReservedQuantity.
/// Reserve/Release mutate state but never call SaveChanges — the Booking transaction commits them.
/// </summary>
public class InventoryItem
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = default!;
    public int TotalQuantity { get; private set; }
    public int ReservedQuantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    public int Available => TotalQuantity - ReservedQuantity;

    private InventoryItem() { }

    public InventoryItem(Guid id, string name, int totalQuantity, decimal unitPrice)
    {
        Id = id;
        Name = name;
        TotalQuantity = totalQuantity;
        ReservedQuantity = 0;
        UnitPrice = unitPrice;
    }

    public void Reserve(int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.", nameof(quantity));
        if (Available < quantity)
            throw new InsufficientInventoryException(Id, quantity, Available);
        ReservedQuantity += quantity;
    }

    public void Release(int quantity)
    {
        if (quantity <= 0) throw new ArgumentException("Quantity must be positive.", nameof(quantity));
        ReservedQuantity = Math.Max(0, ReservedQuantity - quantity);
    }
}
