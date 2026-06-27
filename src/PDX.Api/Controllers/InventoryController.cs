using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PDX.Api.Data;
using PDX.Api.Modules.Inventory;

namespace PDX.Api.Controllers;

[ApiController]
[Route("api/inventory")]
public sealed class InventoryController : ControllerBase
{
    private readonly PdxDbContext _db;
    private readonly IInventoryService _inventory;

    public InventoryController(PdxDbContext db, IInventoryService inventory)
    {
        _db = db;
        _inventory = inventory;
    }

    /// <summary>List inventory items (handy for trying the booking endpoints).</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var items = await _db.InventoryItems.AsNoTracking()
            .Select(i => new InventoryItemView(
                i.Id, i.Name, i.TotalQuantity, i.ReservedQuantity,
                i.TotalQuantity - i.ReservedQuantity, i.UnitPrice))
            .ToListAsync(ct);
        return Ok(items);
    }

    /// <summary>F-I1 · CheckAvailability.</summary>
    [HttpGet("{itemId:guid}/availability")]
    public async Task<IActionResult> CheckAvailability(Guid itemId, [FromQuery] int quantity, CancellationToken ct)
    {
        var available = await _inventory.CheckAvailabilityAsync(itemId, quantity, ct);
        return Ok(new { itemId, quantity, available });
    }
}
