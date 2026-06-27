using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace PDX.Api.Modules.Booking;

public sealed class BookingTypeConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);

        // [MS-EXTRACTION] additive columns consumed by the extracted Booking service (nullable so legacy
        // is unaffected). Unique-but-nullable idempotency key via a filtered index.
        builder.Property(x => x.IdempotencyKey).HasMaxLength(100);
        builder.Property(x => x.Currency).HasMaxLength(3);
        builder.Property(x => x.PaymentRef).HasMaxLength(100);
        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");
        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(i => i.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
