using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PDX.Api.Data;

namespace PDX.Api.IntegrationTests;

/// <summary>
/// Boots the real PDX.Api against a dedicated LocalDB test database. As an xUnit collection
/// fixture it runs once: <see cref="InitializeAsync"/> drops + migrates the test DB to guarantee a
/// clean start; <see cref="ResetAsync"/> wipes transactional data back to the seeded baseline
/// before each test; <see cref="DisposeAsync"/> leaves the DB in place so it can be inspected after
/// a run (the next run re-drops + re-migrates it in <see cref="InitializeAsync"/>).
/// </summary>
public sealed class PdxTestFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // All test settings (test connection string, flags) come from appsettings.Test.json.
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Test.json"), optional: false));

        builder.ConfigureServices((context, services) =>
        {
            var connectionString = context.Configuration.GetConnectionString("PdxDbTest");

            // Re-point the DbContext at the test database read from config.
            var toRemove = services.Where(d =>
                d.ServiceType == typeof(DbContextOptions<PdxDbContext>) ||
                (d.ServiceType.IsGenericType &&
                 d.ServiceType.GetGenericTypeDefinition().Name.Contains("IDbContextOptionsConfiguration")))
                .ToList();
            foreach (var d in toRemove) services.Remove(d);

            services.AddDbContext<PdxDbContext>(options => options.UseSqlServer(connectionString));
        });
    }

    /// <summary>Runs once before the collection's tests: guarantee a clean, migrated database.</summary>
    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PdxDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await db.SeedAsync();
    }

    /// <summary>Reset transactional data to the seeded baseline (no bookings/payments, reservations cleared).</summary>
    public async Task ResetAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PdxDbContext>();
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM Payments; DELETE FROM BookingItems; DELETE FROM Bookings; UPDATE InventoryItems SET ReservedQuantity = 0;");
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
    }
}
