using Microsoft.EntityFrameworkCore;
using PDX.Api.Modules.Inventory;

namespace PDX.Api.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(this PdxDbContext db, CancellationToken ct = default)
    {
        (Guid Id, string Name, int TotalQuantity, decimal UnitPrice)[] catalog =
        {
            (Guid.Parse("11111111-1111-1111-1111-111111111111"), "Hotel Room - Deluxe", 10, 1500m),
            (Guid.Parse("22222222-2222-2222-2222-222222222222"), "Flight Seat - Economy", 5, 800m),
            (Guid.Parse("33333333-3333-3333-3333-333333333333"), "Activity Ticket - City Tour", 50, 200m),
        };

        foreach (var (id, name, totalQuantity, unitPrice) in catalog)
        {
            if (!await db.InventoryItems.AnyAsync(i => i.Id == id, ct))
                db.InventoryItems.Add(new InventoryItem(id, name, totalQuantity, unitPrice));
        }

        await db.SaveChangesAsync(ct);
    }
}
