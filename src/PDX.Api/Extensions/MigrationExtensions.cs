using Microsoft.EntityFrameworkCore;
using PDX.Api.Data;

namespace PDX.Api.Extensions;

public static class MigrationExtensions
{
    public static void ApplyMigrations(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("SelfMigrated"))
            return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PdxDbContext>();
        db.Database.Migrate();
        db.SeedAsync().GetAwaiter().GetResult(); // idempotent reference-data seed
    }
}
