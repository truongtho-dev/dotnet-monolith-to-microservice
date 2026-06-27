namespace PDX.Api.Modules.Inventory;

public sealed record InventoryItemView(
    Guid Id,
    string Name,
    int TotalQuantity,
    int ReservedQuantity,
    int Available,
    decimal UnitPrice);
