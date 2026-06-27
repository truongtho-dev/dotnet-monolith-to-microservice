using PDX.Api.Common;
using PDX.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace PDX.Api.Modules.Inventory;

public sealed class InventoryService : IInventoryService
{
    private readonly PdxDbContext _db;

    public InventoryService(PdxDbContext db) => _db = db;

    public async Task<bool> CheckAvailabilityAsync(Guid itemId, int quantity, CancellationToken ct = default)
    {
        var item = await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct)
                   ?? throw new NotFoundException("InventoryItem", itemId);
        return item.Available >= quantity;
    }

    public async Task ReserveAsync(Guid itemId, int quantity, CancellationToken ct = default)
    {
        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == itemId, ct)
                   ?? throw new NotFoundException("InventoryItem", itemId);
        item.Reserve(quantity); // throws InsufficientInventoryException -> rolls back the booking
    }

    public async Task ReleaseAsync(Guid itemId, int quantity, CancellationToken ct = default)
    {
        var item = await _db.InventoryItems.FirstOrDefaultAsync(i => i.Id == itemId, ct)
                   ?? throw new NotFoundException("InventoryItem", itemId);
        item.Release(quantity);
    }

    public async Task<decimal> GetUnitPriceAsync(Guid itemId, CancellationToken ct = default)
    {
        var item = await _db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, ct)
                   ?? throw new NotFoundException("InventoryItem", itemId);
        return item.UnitPrice;
    }
}
