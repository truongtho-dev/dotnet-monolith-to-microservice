namespace PDX.Api.Modules.Inventory;

/// <summary>
/// In-process inventory operations. Called directly by the Booking module within the same
/// transaction/DbContext — there is no network boundary here (legacy coupling).
/// </summary>
public interface IInventoryService
{
    // F-I1
    Task<bool> CheckAvailabilityAsync(Guid itemId, int quantity, CancellationToken ct = default);

    // F-I2 — mutates tracked state; does NOT SaveChanges (Booking transaction commits it)
    Task ReserveAsync(Guid itemId, int quantity, CancellationToken ct = default);

    // F-I3 — mutates tracked state; does NOT SaveChanges
    Task ReleaseAsync(Guid itemId, int quantity, CancellationToken ct = default);

    Task<decimal> GetUnitPriceAsync(Guid itemId, CancellationToken ct = default);
}
