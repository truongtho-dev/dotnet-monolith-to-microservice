using PDX.Api.Modules.Booking;
using PDX.Api.Modules.Inventory;
using PDX.Api.Modules.Payment;
using Microsoft.EntityFrameworkCore;

namespace PDX.Api.Data;

/// <summary>
/// The single shared DbContext for the whole monolith. ALL modules' tables live here, in one
/// schema with cross-module foreign keys (e.g. Payment.BookingId -> Booking.Id). This is the
/// shared-database coupling that the extraction must break.
/// </summary>
public sealed class PdxDbContext : DbContext
{
    public PdxDbContext(DbContextOptions<PdxDbContext> options) : base(options) { }

    public DbSet<Booking> Bookings { get; set; } = null!;
    public DbSet<BookingItem> BookingItems { get; set; } = null!;
    public DbSet<InventoryItem> InventoryItems { get; set; } = null!;
    public DbSet<Payment> Payments { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PdxDbContext).Assembly);
    }
}
